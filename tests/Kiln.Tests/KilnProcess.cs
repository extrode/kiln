using System.Diagnostics;
using Xunit;

namespace Kiln.Tests;

// Runs the real kiln apphost built next to the tests.
static class KilnProcess
{
    internal static string Exe => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "kiln.exe" : "kiln");

    internal static (int Code, string Out, string Err) Run(string cache, params string[] args)
    {
        var r = RunWithPid(cache, args);
        return (r.Code, r.Out, r.Err);
    }

    internal static (int Code, string Out, string Err, int Pid) RunWithPid(string cache, params string[] args) =>
        RunFile(Exe, cache, args);

    internal static (int Code, string Out, string Err, int Pid) RunFile(string file, string cache, params string[] args) =>
        RunFile(file, cache, new Dictionary<string, string>(), args);

    internal static (int Code, string Out, string Err, int Pid) RunFile(string file, string cache, Dictionary<string, string> env, params string[] args) =>
        RunFileIn(null, file, cache, env, args);

    internal static (int Code, string Out, string Err, int Pid) RunFileIn(string? cwd, string file, string cache, Dictionary<string, string> env, params string[] args)
    {
        var psi = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = cwd ?? "",
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        psi.Environment["KILN_CACHE_DIR"] = cache;
        psi.Environment["KILN_TRACE"] = "1";
        foreach (var (k, v) in env)
            psi.Environment[k] = v;
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        Assert.True(p.WaitForExit(TimeSpan.FromMinutes(2)), "kiln timed out");
        return (p.ExitCode, stdout.Result.ReplaceLineEndings("\n"), stderr.Result.ReplaceLineEndings("\n"), p.Id);
    }

    internal static Meta WaitForState(string cache, string script, EntryState state)
    {
        var path = Entry.For(cache, script).MetaPath;
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (DateTime.UtcNow < deadline)
        {
            if (Meta.TryRead(path) is { } m && m.State == state)
                return m;
            Thread.Sleep(200);
        }
        throw new TimeoutException($"{script} never reached {state}");
    }
}
