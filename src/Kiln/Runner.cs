using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Kiln;

internal static class Runner
{
    internal static int Run(string script, string[] args, bool forceJit, TextWriter stderr)
    {
        var full = Path.GetFullPath(script);
        if (!File.Exists(full))
        {
            stderr.WriteLine($"kiln: {script}: no such file");
            return 2;
        }
        var entry = Entry.For(full);
        var dotnet = DotnetSdk.FindDotnet();
        var sdk = DotnetSdk.Fingerprint(dotnet);

        var meta = Meta.TryRead(entry.MetaPath);
        if (!forceJit && IsNativeHit(meta, entry, sdk))
        {
            Trace(stderr, "native");
            Meta.Touch(entry.MetaPath);
            if (Launch(entry.NativeBinary, args, stderr) is { } code)
                return code;
        }
        else if (IsJitHit(meta, sdk))
        {
            Trace(stderr, "jit");
            Meta.Touch(entry.MetaPath);
            // Restarting is a no-op while another publisher holds the entry.
            if (!forceJit && NeedsPublish(meta!, entry) && !BackingOff(entry))
                Publisher.StartDetached(full);
            if (Launch(meta!.Apphost, args, stderr, DotnetSdk.ApphostDotnetRoot(dotnet)) is { } code)
                return code;
        }

        if (dotnet is null)
        {
            stderr.WriteLine($"kiln: .NET SDK not found (needed to build {script}); install .NET 10");
            return 127;
        }

        string? apphost = null;
        var state = EntryState.Publishing;
        var nativeHit = false;
        using (FileLock.AcquireBuild(entry.BuildLockPath, $"build of {full}", $"another build of {script}", stderr))
        {
            meta = Meta.TryRead(entry.MetaPath);
            if (!forceJit && IsNativeHit(meta, entry, sdk))
                nativeHit = true;
            else
            {
                // Keep what the publisher already decided; only a lost native binary needs a republish.
                if (meta is { State: not EntryState.Publishing } && SdkMatches(meta, sdk) && !NeedsPublish(meta, entry))
                    state = meta.State;
                if (IsJitHit(meta, sdk))
                    apphost = meta!.Apphost;
                else
                {
                    // `--nologo`: SDK 10.0.115 (Ubuntu's package) loads `x.cs -nologo` as an MSBuild project (MSB4025).
                    var (code, output, _) = Proc.Capture(dotnet, ["build", full, "-v", "q", "--nologo"]);
                    if (code != 0)
                    {
                        stderr.Write(output);
                        return code;
                    }
                    if (Meta.DllStamp(entry.RunfileApphost) is { } stamp)
                    {
                        apphost = entry.RunfileApphost;
                        var built = new Meta(state, sdk ?? 0, full, apphost, stamp.Ticks, stamp.Size);
                        Directory.CreateDirectory(entry.Dir);
                        // `clean` may move a meta-less entry dir that already existed (e.g. a failed
                        // publish left it) between these two lines. The dir made by the retry is
                        // new, and `clean` leaves a young meta-less dir alone.
                        try { built.Write(entry.MetaPath); }
                        catch (DirectoryNotFoundException)
                        {
                            Directory.CreateDirectory(entry.Dir);
                            built.Write(entry.MetaPath);
                        }
                    }
                }
            }
        }
        if (nativeHit)
        {
            Trace(stderr, "native");
            return Launch(entry.NativeBinary, args, stderr) ?? NoSuchFile(entry.NativeBinary, stderr);
        }

        Trace(stderr, "miss");
        if (!forceJit && state == EntryState.Publishing && !BackingOff(entry))
            Publisher.StartDetached(full);
        // Runfile layout not where M0 measured it (other OS/SDK): the build is done, let the SDK run it.
        return apphost is not null
            ? Launch(apphost, args, stderr, DotnetSdk.ApphostDotnetRoot(dotnet)) ?? NoSuchFile(apphost, stderr)
            : Launch(dotnet, ["run", "--no-build", full, RunWorkingDirectory(Environment.CurrentDirectory), "--", .. args], stderr) ?? NoSuchFile(dotnet, stderr);
    }

    // The Web SDK points RunWorkingDirectory at the script's dir; the exec paths keep the caller's cwd.
    // A global -p wins over the SDK and needs no rebuild (measured, SDK 10.0.403). MSBuild unescapes
    // %XX in it, so `%` is escaped; `;` and `,` pass through as they are.
    static string RunWorkingDirectory(string cwd) => $"-p:RunWorkingDirectory={cwd.Replace("%", "%25")}";

    // Unix: becomes `file` (signals, exit status and the TTY are the script's) and returns only on
    // failure. Null means the file vanished after the hit check (a publish or `clean` replaced it),
    // so the caller rebuilds. Windows: spawns, waits, returns the exit code. `env` is set for `file`
    // only (Unix: in the native environ, which a failed exec leaves set; the value is the SDK's own root).
    static int? Launch(string file, string[] args, TextWriter stderr, (string Name, string Value)? env = null)
    {
        if (OperatingSystem.IsWindows())
        {
            try { return Proc.Exec(file, args, env); }
            catch (Win32Exception ex)
            {
                stderr.WriteLine($"kiln: exec {file}: {ex.Message}");
                return 126;
            }
        }
        if (env is { } e)
            Native.SetEnv(e.Name, e.Value, 1);
        stderr.Flush();
        var errno = Native.Exec(file, args);
        if (errno == Native.ENOENT)
            return null;
        stderr.WriteLine($"kiln: exec {file}: {Marshal.GetPInvokeErrorMessage(errno)}");
        return 126;
    }

    static int NoSuchFile(string file, TextWriter stderr)
    {
        stderr.WriteLine($"kiln: exec {file}: {Marshal.GetPInvokeErrorMessage(Native.ENOENT)}");
        return 127;
    }

    // After a failed publish, runs wait out its backoff before starting another; `kiln build` doesn't.
    static bool BackingOff(Entry entry) =>
        PublishFailures.TryRead(entry.PublishFailuresPath) is { } failures && failures.Holds(DateTime.UtcNow);

    static bool NeedsPublish(Meta meta, Entry entry) =>
        meta.State == EntryState.Publishing
        || (meta.State == EntryState.Native && !File.Exists(entry.NativeBinary));

    internal static bool IsNativeHit(Meta? meta, Entry entry, UInt128? sdk) =>
        meta is { State: EntryState.Native }
        && SdkMatches(meta, sdk)
        && File.Exists(entry.NativeBinary);

    static bool IsJitHit(Meta? meta, UInt128? sdk) =>
        meta is { Apphost.Length: > 0 }
        && SdkMatches(meta, sdk)
        && Meta.DllStamp(meta.Apphost) is { } stamp
        && stamp.Ticks == meta.DllTicks
        && stamp.Size == meta.DllSize
        && File.Exists(meta.Apphost);

    // No SDK installed: trust what was built. SDK changed: rebuild.
    internal static bool SdkMatches(Meta meta, UInt128? sdk) => sdk is null || sdk == meta.SdkFingerprint;

    static void Trace(TextWriter stderr, string path)
    {
        if (Environment.GetEnvironmentVariable("KILN_TRACE") == "1")
            stderr.WriteLine($"kiln: {path}");
    }
}
