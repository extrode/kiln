using System.ComponentModel;
using System.Diagnostics;

namespace Kiln;

internal enum PublishResult { Native, JitOnly, Failed, Skipped }

internal static class Publisher
{
    // Waits only for the `__publish` middleman, which exits at once. The real publisher it starts
    // is then adopted by init: Kiln is about to exec the script, and a direct child would stay a
    // zombie under the script's pid until the script exits.
    // Best effort: a publisher that cannot start (kiln moved or replaced on disk, no processes left)
    // must not stop the run that asked for it.
    internal static void StartDetached(string fullPath, string? self = null, string? cacheRoot = null)
    {
        try
        {
            using var p = Process.Start(Self("__publish", fullPath, self ?? Environment.ProcessPath!))!;
            p.WaitForExit();
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            LogError(fullPath, $"could not start the background publish: {e.Message}", cacheRoot);
            // Counted as a failed publish, so later runs back off instead of retrying (and logging) every time.
            try { PublishFailures.Record(Entry.For(cacheRoot ?? CacheDir.Resolve(), fullPath).PublishFailuresPath, PublishResult.Failed, DateTime.UtcNow); }
            catch (Exception) { /* the run goes on regardless */ }
        }
    }

    // `__publish`: leave the caller's session (no Ctrl-C from its terminal), start the publisher, exit.
    internal static int Detach(string fullPath)
    {
        if (!OperatingSystem.IsWindows())
            Native.SetSid();
        Process.Start(Self("__publish-run", fullPath, Environment.ProcessPath!))?.Dispose();
        return 0;
    }

    static ProcessStartInfo Self(string command, string fullPath, string self)
    {
        // Pipes, not inherited stdio: a background child holding the terminal's stdout would keep
        // `kiln x.cs | head` open until the publish finished.
        var psi = new ProcessStartInfo(self)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // Windows has no setsid: a new process group keeps the console's Ctrl-C away, and no console
        // keeps closing the window from killing the publish.
        if (OperatingSystem.IsWindows())
        {
            psi.CreateNewProcessGroup = true;
            psi.CreateNoWindow = true;
        }
        if (string.Equals(Path.GetFileNameWithoutExtension(self), "dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "kiln.dll"));
        psi.ArgumentList.Add(command);
        psi.ArgumentList.Add(fullPath);
        return psi;
    }

    // `__publish-run`: the detached publisher. Writes nothing to stdio: the parent is gone.
    internal static int RunDetached(string fullPath)
    {
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception) { /* priority is best effort */ }
        try { Publish(fullPath, echo: null, wait: false); }
        catch (Exception e) { LogError(fullPath, e.ToString()); }
        return 0;
    }

    static void LogError(string fullPath, string message, string? cacheRoot = null)
    {
        try { File.AppendAllText(Path.Combine(cacheRoot ?? CacheDir.Resolve(), "publish-errors.log"), $"{DateTime.UtcNow:O} {fullPath}: {message}\n"); }
        catch (Exception) { /* nowhere left to report */ }
    }

    // A publish that outlives this is stuck, not slow: the ones measured so far took 2-7 s.
    // KILN_PUBLISH_TIMEOUT in seconds overrides it.
    internal static TimeSpan Timeout() =>
        int.TryParse(Environment.GetEnvironmentVariable("KILN_PUBLISH_TIMEOUT"), out var s) && s > 0
            ? TimeSpan.FromSeconds(s)
            : TimeSpan.FromMinutes(10);

    // Failed leaves the entry's meta untouched, so a run after the backoff retries (offline restore, full disk).
    // Skipped: another publisher holds the entry (wait: false) or the script changed mid-publish.
    internal static PublishResult Publish(string fullPath, TextWriter? echo, bool wait)
    {
        var entry = Entry.For(fullPath);
        Directory.CreateDirectory(entry.Dir);
        using var publishLock = wait
            ? FileLock.Acquire(entry.PublishLockPath, $"kiln build of {fullPath}", $"another publish of {fullPath}", echo)
            : FileLock.TryAcquire(entry.PublishLockPath, $"background publish of {fullPath}");
        if (publishLock is null)
            return PublishResult.Skipped;
        // Recorded under the publish lock, so a publisher that got the lock after this one cannot
        // have its result overwritten by this one's late write.
        var result = RecordingThrowAsFailed(entry.PublishFailuresPath, () => PublishLocked(entry, fullPath, echo));
        PublishFailures.Record(entry.PublishFailuresPath, result, DateTime.UtcNow);
        return result;
    }

    // A throw is a failed publish too: record it before it propagates, or it adds no backoff.
    internal static PublishResult RecordingThrowAsFailed(string failuresPath, Func<PublishResult> publish)
    {
        try { return publish(); }
        catch (Exception)
        {
            PublishFailures.Record(failuresPath, PublishResult.Failed, DateTime.UtcNow);
            throw;
        }
    }

    static PublishResult PublishLocked(Entry entry, string fullPath, TextWriter? echo)
    {
        RemoveLeftovers(entry);

        var dotnet = DotnetSdk.FindDotnet();
        if (dotnet is null)
        {
            echo?.WriteLine("kiln: .NET SDK not found");
            return PublishResult.Failed;
        }
        var sdk = DotnetSdk.Fingerprint(dotnet);
        if (Meta.TryRead(entry.MetaPath) is { State: EntryState.Native } existing
            && Runner.SdkMatches(existing, sdk)
            && File.Exists(entry.NativeBinary))
            return PublishResult.Native;

        var tmp = Path.Combine(entry.Dir, $"tmp-{Environment.ProcessId}");
        var art = Path.Combine(entry.Dir, "art");
        try
        {
            // The build lock covers the meta write too: publish rewrites the SDK's runfile caches,
            // and every meta write for this script happens under this lock.
            using var log = new StreamWriter(entry.BuildLogPath, append: false);
            using var buildLock = FileLock.AcquireBuild(entry.BuildLockPath, $"AOT publish of {fullPath}", $"a build of {fullPath}", echo);
            var limit = Timeout();
            string? hang = null;
            // `--nologo`, not `-nologo`: see Runner's build call.
            var (code, output, timedOut) = Proc.Capture(dotnet,
                ["publish", fullPath, "-c", "Release", "--artifacts-path", art, "-o", tmp, "--nologo"],
                line =>
                {
                    log.WriteLine(line);
                    echo?.WriteLine(line);
                },
                limit,
                pid => hang = HangReport.Write(pid, dotnet, entry.Dir));
            if (timedOut)
            {
                // Failed, so a run after the backoff retries: the one hang seen so far did not repeat.
                var message = $"kiln: publish stopped after {limit.TotalSeconds:0}s without finishing; {hang}";
                log.WriteLine(message);
                echo?.WriteLine(message);
                LogError(fullPath, message);
                return PublishResult.Failed;
            }

            if (!File.Exists(fullPath) || Entry.For(entry.Root, fullPath).Key != entry.Key)
                return PublishResult.Skipped;
            var result = Classify(code, output);
            var built = Path.Combine(tmp, Path.GetFileName(entry.NativeBinary));
            if (result == PublishResult.Native && !File.Exists(built))
            {
                log.WriteLine($"kiln: publish succeeded but {built} is missing");
                result = PublishResult.Failed;
            }
            if (result == PublishResult.Failed)
                return result;

            if (result == PublishResult.Native)
            {
                RemoveSymbols(tmp);
                // Moved aside, not deleted in place: the gap without native/ is two renames, not a
                // recursive delete, and an old dir that can't be deleted yet (a run still using it)
                // goes at the next publish (RemoveLeftovers) instead of failing this one.
                var old = Path.Combine(entry.Dir, $"old-{Environment.ProcessId}");
                if (Directory.Exists(entry.NativeDir))
                    Directory.Move(entry.NativeDir, old);
                Directory.Move(tmp, entry.NativeDir);
                TryDelete(old);
            }
            // Re-read: a foreground run may have recorded a newer apphost stamp during the publish.
            var current = Meta.TryRead(entry.MetaPath);
            new Meta(result == PublishResult.Native ? EntryState.Native : EntryState.JitOnly, sdk ?? 0, fullPath,
                    current?.Apphost ?? "", current?.DllTicks ?? 0, current?.DllSize ?? 0)
                .Write(entry.MetaPath);
            return result;
        }
        finally
        {
            // Best effort: a throw here would turn a finished publish into a recorded failure, and
            // RemoveLeftovers clears what stays behind at the next publish.
            TryDelete(tmp, art);
        }
    }

    internal static void TryDelete(params string[] dirs)
    {
        foreach (var d in dirs)
        {
            try
            {
                if (Directory.Exists(d))
                    Directory.Delete(d, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // Only called under the entry's publish lock, so no live publisher owns these.
    internal static void RemoveLeftovers(Entry entry)
    {
        foreach (var pattern in new[] { "tmp-*", "old-*" })
            foreach (var d in Directory.EnumerateDirectories(entry.Dir, pattern))
                TryDelete(d); // an old-* dir a run still uses goes at a later publish
        var art = Path.Combine(entry.Dir, "art");
        if (Directory.Exists(art))
            Directory.Delete(art, recursive: true);
    }

    // Debug symbols beside the binary: a 5.3 M .dSYM next to a 1.1 M binary for hello world (macOS,
    // SDK 10.0.403). NativeAOT stack traces name methods from metadata in the binary, not from these.
    static void RemoveSymbols(string dir)
    {
        foreach (var d in Directory.EnumerateDirectories(dir, "*.dSYM"))
            Directory.Delete(d, recursive: true);
        foreach (var pattern in new[] { "*.dbg", "*.pdb" })
            foreach (var f in Directory.EnumerateFiles(dir, pattern))
                File.Delete(f);
    }

    // AOT publish exits 0 despite trim/AOT analysis warnings, and the binary then fails at runtime (M0).
    // Any other failure (restore offline, disk full) says nothing about the script.
    internal static PublishResult Classify(int exitCode, string output) =>
        output.Contains("warning IL", StringComparison.Ordinal) || output.Contains("error IL", StringComparison.Ordinal)
            ? PublishResult.JitOnly
            : exitCode == 0 ? PublishResult.Native : PublishResult.Failed;
}
