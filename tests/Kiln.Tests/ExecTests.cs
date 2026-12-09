using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace Kiln.Tests;

public class NativeExecTests
{
    [Fact]
    public void ExecOfAMissingFileReturnsEnoent()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "execv is Unix-only");
        Assert.Equal(Native.ENOENT, Native.Exec("/nonexistent/kiln-test", ["a"]));
    }

    [DllImport("libc")] static extern nint signal(int sig, nint handler);
    [DllImport("libc")] static extern int sigprocmask(int how, byte[]? set, byte[]? old);

    [Fact]
    public void FailedExecLeavesSignalStateAsItWas()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "execv is Unix-only");
        const int SIGPIPE = 13, SIG_IGN = 1;
        // SIG_BLOCK / SIG_SETMASK: 1 / 3 on macOS, 0 / 2 on Linux.
        int block = OperatingSystem.IsMacOS() ? 1 : 0, setMask = OperatingSystem.IsMacOS() ? 3 : 2;
        var pipe = signal(SIGPIPE, SIG_IGN);
        var saved = new byte[128];
        var winch = new byte[128];
        winch[3] = 1 << 3; // SIGWINCH = 28 on macOS and Linux: bit 27
        sigprocmask(block, winch, saved);
        try
        {
            var before = Actions();
            Native.Exec("/nonexistent/kiln-test", ["a"]);
            var now = new byte[128];
            sigprocmask(block, null, now);
            Assert.Equal(1 << 3, now[3] & (1 << 3));
            Assert.Equal(before, Actions());
            Assert.Equal(SIG_IGN, signal(SIGPIPE, SIG_IGN));
        }
        finally
        {
            sigprocmask(setMask, saved, null);
            signal(SIGPIPE, pipe);
        }
    }

    [DllImport("libc")] static extern int sigaction(int sig, byte[]? act, byte[]? old);

    const int SA_RESTORER = 0x04000000;

    // Every signal's handler, mask and flags, so a reset that is not undone shows as a diff.
    static string Actions()
    {
        var all = new List<string>();
        for (var s = 1; s <= (OperatingSystem.IsMacOS() ? 31 : 64); s++)
        {
            var a = new byte[256];
            if (sigaction(s, null, a) != 0)
                all.Add("-");
            // Linux glibc 64-bit: handler at 0, sa_mask at 8 (128 bytes, of which the kernel fills 8;
            // glibc copies the other 120 from uninitialized stack), sa_flags at 136, sa_restorer at 144.
            // glibc's sigaction adds SA_RESTORER and its own restorer to every action it sets, so a
            // restored never-touched SIG_DFL differs from the original only there: both are left out.
            else if (OperatingSystem.IsLinux())
                all.Add(Convert.ToHexString(a.AsSpan(0, 16)) + (BitConverter.ToInt32(a, 136) & ~SA_RESTORER).ToString("X8"));
            else
                all.Add(Convert.ToHexString(a));
        }
        return string.Join('\n', all);
    }
}

// Unix: kiln replaces itself with the script, so the script's pid, exit status and signals are kiln's.
[Trait("Category", "Integration")]
public class ExecTests
{
    const string Pid = """
        #!/usr/bin/env kiln
        Console.WriteLine(Environment.ProcessId);
        """;

    [Fact]
    public void EveryPathReplacesTheKilnProcess()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows spawns");
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("pid.cs", Pid);

        var miss = KilnProcess.RunWithPid(cache, script);
        Assert.Contains("kiln: miss", miss.Err);
        Assert.Equal($"{miss.Pid}\n", miss.Out);
        KilnProcess.WaitForState(cache, script, EntryState.Native);

        var native = KilnProcess.RunWithPid(cache, script);
        Assert.Contains("kiln: native", native.Err);
        Assert.Equal($"{native.Pid}\n", native.Out);

        var jit = KilnProcess.RunWithPid(cache, "jit", script);
        Assert.Contains("kiln: jit", jit.Err);
        Assert.Equal($"{jit.Pid}\n", jit.Out);
    }

    // Kiln's own lines and the exec'd script's output share one redirected file; Kiln must move the
    // fd offset (write(2)), or the script overwrites its lines from offset 0.
    [Fact]
    public void RedirectedOutputKeepsKilnLinesBeforeTheScripts()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "shell redirect");
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var log = Path.Combine(d.Path, "log");
        var script = d.Write("pid.cs", Pid);

        KilnProcess.RunFile("bash", cache, "-c", $"'{KilnProcess.Exe}' jit '{script}' > '{log}' 2>&1");
        var lines = File.ReadAllLines(log);
        Assert.Equal("kiln: miss", lines[0]);
        Assert.Matches("^[0-9]+$", lines[1]);
    }

    // macOS exec resets Kiln's caught handlers to SIG_DFL but keeps their SA_SIGINFO bit. The
    // script's runtime then saves SIGUSR1's old action as a null sa_sigaction and calls it after
    // each GC suspension of a running thread: a jump to address 0.
    [Fact]
    public void NativeScriptSurvivesGcSuspendingAnotherThread()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows spawns");
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("gc.cs", """
            #!/usr/bin/env kiln
            var busy = new Thread(() => { while (true) _ = new byte[64]; }) { IsBackground = true };
            busy.Start();
            for (var i = 0; i < 200; i++)
                GC.Collect();
            Console.WriteLine("ok");
            """);

        KilnProcess.Run(cache, script);
        KilnProcess.WaitForState(cache, script, EntryState.Native);
        var r = KilnProcess.Run(cache, script);
        Assert.Contains("kiln: native", r.Err);
        Assert.Equal((0, "ok\n"), (r.Code, r.Out));
    }

    // A spawning kiln would report the kill as a normal exit 137.
    [Fact]
    public void ScriptKilledBySignalLeavesKilnKilledBySignal()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix signals");
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("kill.cs", """
            #!/usr/bin/env kiln
            System.Diagnostics.Process.GetCurrentProcess().Kill();
            """);

        var r = KilnProcess.RunFile("perl", cache,
            "-e", "system(@ARGV); print $? & 127", KilnProcess.Exe, "jit", script);
        Assert.Equal("9", r.Out);
    }

    // Bash stops a loop only when its child died of SIGINT; a kiln that caught Ctrl-C and exited
    // 130 would let the loop run on.
    [Fact]
    public void CtrlCStopsAShellLoopOverKiln()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix signals");
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var marks = Path.Combine(d.Path, "marks");
        var script = d.Write("sleep.cs", """
            #!/usr/bin/env kiln
            File.AppendAllText(args[0], "start\n");
            Thread.Sleep(30000);
            """);
        KilnProcess.Run(cache, "jit", script, Path.Combine(d.Path, "warmup"));

        var loop = $"for i in 1 2 3; do '{KilnProcess.Exe}' jit '{script}' '{marks}'; done";
        var r = KilnProcess.RunFile("perl", cache, "-e", """
            my $pid = fork;
            if (!$pid) { setpgrp(0, 0); exec "bash", "-c", $ARGV[0] }
            for (1 .. 300) { last if -e $ARGV[1]; select(undef, undef, undef, 0.1) }
            kill "INT", -$pid;
            waitpid($pid, 0);
            print $? & 127;
            """, loop, marks);
        Assert.Equal("2", r.Out);
        Assert.Equal("start\n", File.ReadAllText(marks));
    }

    // The miss path starts a publisher, then execs the script; a publisher that is the script's own
    // child lingers as a zombie under it once done. Checked from outside: a script that uses
    // Process itself would have .NET reap it.
    [Fact]
    public void FinishedPublisherIsNotTheScriptsZombie()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix process tree");
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var ready = Path.Combine(d.Path, "ready");
        var script = d.Write("zombie.cs", """
            #!/usr/bin/env kiln
            var deadline = DateTime.UtcNow.AddMinutes(2);
            while (!File.Exists(args[0]) && DateTime.UtcNow < deadline)
                Thread.Sleep(200);
            Thread.Sleep(2000);
            File.WriteAllText(args[1], "");
            Thread.Sleep(10000);
            """);

        var psi = new ProcessStartInfo(KilnProcess.Exe) { UseShellExecute = false, RedirectStandardError = true };
        psi.ArgumentList.Add(script);
        // The binary itself: the publish makes an intermediate art/obj/release/native dir long before it.
        psi.ArgumentList.Add(Entry.For(cache, script).NativeBinary);
        psi.ArgumentList.Add(ready);
        psi.Environment["KILN_CACHE_DIR"] = cache;
        using var kiln = Process.Start(psi)!;
        try
        {
            var deadline = DateTime.UtcNow.AddMinutes(3);
            while (!File.Exists(ready) && DateTime.UtcNow < deadline)
                Thread.Sleep(200);
            Assert.True(File.Exists(ready), "script never finished waiting");
            Assert.True(File.Exists(Entry.For(cache, script).NativeBinary), "publish never finished, so there was no publisher to check");

            // The publisher still cleans up after the binary appears; a live child would pass vacuously.
            var exitBy = DateTime.UtcNow.AddMinutes(1);
            while (Children(kiln.Id).Any(stat => !stat.StartsWith('Z')) && DateTime.UtcNow < exitBy)
                Thread.Sleep(200);
            Assert.DoesNotContain(Children(kiln.Id), stat => !stat.StartsWith('Z'));
            Assert.DoesNotContain(Children(kiln.Id), stat => stat.StartsWith('Z'));
        }
        finally
        {
            kiln.Kill();
            kiln.WaitForExit();
        }
    }

    // ps stat of each child of pid.
    static string[] Children(int pid)
    {
        var ps = Process.Start(new ProcessStartInfo("ps", ["-A", "-o", "ppid=,stat="]) { RedirectStandardOutput = true })!;
        var rows = ps.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        ps.WaitForExit();
        return rows.Select(r => r.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(c => c.Length >= 2 && c[0] == pid.ToString()).Select(c => c[1]).ToArray();
    }
}
