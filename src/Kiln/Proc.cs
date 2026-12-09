using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Kiln;

internal static class Proc
{
    // Windows: runs a child on the inherited stdio and returns its exit code. Ctrl-C reaches every
    // process on the console; Kiln ignores it and reports the child's code. Unix uses Native.Exec.
    // Null when `file` is gone (a publish or `clean` removed it after the hit check), as Native.Exec's ENOENT.
    internal static int? Exec(string file, IEnumerable<string> args, (string Name, string Value)? env = null)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        if (env is { } kv)
            psi.Environment[kv.Name] = kv.Value;
        using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => c.Cancel = true);
        Process p;
        try { p = Process.Start(psi)!; }
        catch (Win32Exception e) when (e.NativeErrorCode is FileNotFound or PathNotFound) { return null; }
        using (p)
        {
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    // ERROR_FILE_NOT_FOUND / ERROR_PATH_NOT_FOUND on Windows; 2 is also ENOENT on Unix.
    const int FileNotFound = 2, PathNotFound = 3;

    // Past `timeout`, `onTimeout` gets the child's pid while it is still alive (to record what it is
    // stuck on), then the child's whole tree is killed and TimedOut is set.
    internal static (int Code, string Output, bool TimedOut) Capture(string file, IEnumerable<string> args, Action<string>? onLine = null,
        TimeSpan? timeout = null, Action<int>? onTimeout = null)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        var output = new StringBuilder();
        void Line(string? s)
        {
            if (s is null)
                return;
            lock (output)
            {
                output.AppendLine(s);
                onLine?.Invoke(s);
            }
        }
        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => Line(e.Data);
        p.ErrorDataReceived += (_, e) => Line(e.Data);
        p.Start();
        p.StandardInput.Close();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (timeout is { } limit && !p.WaitForExit(limit))
        {
            onTimeout?.Invoke(p.Id);
            try { p.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { /* exited meanwhile */ }
            p.WaitForExit();
            return (-1, output.ToString(), true);
        }
        // The parameterless wait also drains the async readers, so `output` is complete.
        p.WaitForExit();
        return (p.ExitCode, output.ToString(), false);
    }
}
