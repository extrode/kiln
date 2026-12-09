using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace Kiln.Tests;

public class HangTests
{
    [Fact]
    public void CaptureStopsAChildPastItsTimeout()
    {
        var (file, args) = OperatingSystem.IsWindows()
            ? ("cmd.exe", new[] { "/c", "ping -n 60 127.0.0.1 >nul" })
            : ("/bin/sh", new[] { "-c", "sleep 60" });
        int? seen = null;
        var clock = Stopwatch.StartNew();
        var (_, _, timedOut) = Proc.Capture(file, args, timeout: TimeSpan.FromSeconds(1), onTimeout: pid => seen = pid);
        Assert.True(timedOut);
        Assert.NotNull(seen);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed}");
    }

    [Fact]
    public void CaptureWithinItsTimeoutReportsTheExitCode()
    {
        var (file, args) = OperatingSystem.IsWindows() ? ("cmd.exe", new[] { "/c", "echo hi& exit 3" }) : ("/bin/sh", new[] { "-c", "echo hi; exit 3" });
        var (code, output, timedOut) = Proc.Capture(file, args, timeout: TimeSpan.FromMinutes(1), onTimeout: _ => Assert.Fail("timed out"));
        Assert.False(timedOut);
        Assert.Equal(3, code);
        Assert.Equal("hi", output.Trim());
    }

    // The publish's own children (MSBuild nodes, the compiler server) must not outlive it.
    [Fact]
    public void TimeoutKillsTheWholeTree()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix process tree");
        using var d = new TestDir();
        var pidFile = Path.Combine(d.Path, "grandchild");
        var clock = Stopwatch.StartNew();
        var (_, _, timedOut) = Proc.Capture("/bin/sh", ["-c", $"sleep 60 & echo $! > '{pidFile}'; wait"], timeout: TimeSpan.FromSeconds(2));
        Assert.True(timedOut);
        // A surviving grandchild holds the output pipe open, and Capture waits for it to close.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"took {clock.Elapsed}");
        var grandchild = int.Parse(File.ReadAllText(pidFile).Trim());
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (Alive(grandchild) && DateTime.UtcNow < deadline)
            Thread.Sleep(100);
        Assert.False(Alive(grandchild), $"grandchild {grandchild} outlived the timeout");
    }

    static bool Alive(int pid)
    {
        using var ps = Process.Start(new ProcessStartInfo("ps", ["-o", "stat=", "-p", pid.ToString()]) { RedirectStandardOutput = true })!;
        var stat = ps.StandardOutput.ReadToEnd().Trim();
        ps.WaitForExit();
        return stat.Length > 0 && !stat.StartsWith('Z');
    }

    [Fact]
    public void StacksNameWhatTheProcessWaitsOn()
    {
        Assert.SkipWhen(HangReport.FindTool("dotnet-stack") is null, "dotnet-stack not installed");
        var blocked = AttachBlocked(ptrace: false);
        Assert.SkipWhen(blocked is not null, blocked ?? "");
        using var d = new TestDir();
        var (waiter, held) = KilnWaitingOnALock(d);
        try
        {
            var line = HangReport.Stacks(waiter.Id, d.Path);
            Assert.Equal($"managed stacks in {Path.Combine(d.Path, "hang-stacks.txt")}", line);
            Assert.Contains("FileLock.Acquire", File.ReadAllText(Path.Combine(d.Path, "hang-stacks.txt")));
        }
        finally { Release(waiter, held); }
    }

    [Fact]
    public void DumpWritesAHeapDump()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' createdump takes no pid");
        var dotnet = DotnetSdk.FindDotnet();
        Assert.SkipWhen(DotnetSdk.FindCreatedump(dotnet) is null, "no createdump in the SDK's runtimes");
        var blocked = AttachBlocked(ptrace: true);
        Assert.SkipWhen(blocked is not null, blocked ?? "");
        using var d = new TestDir();
        var (waiter, held) = KilnWaitingOnALock(d);
        try
        {
            var line = HangReport.Dump(waiter.Id, dotnet, d.Path);
            var path = Path.Combine(d.Path, "hang.dmp");
            Assert.Equal($"heap dump in {path} (open with dotnet-dump analyze)", line);
            Assert.True(new FileInfo(path).Length > 1_000_000);
        }
        finally { Release(waiter, held); }
    }

    [Fact]
    public void NoCreatedumpOnWindows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");
        Assert.Null(DotnetSdk.FindCreatedump(DotnetSdk.FindDotnet()));
    }

    [Fact]
    public void FindCreatedumpTakesTheNewestRuntime()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' createdump takes no pid");
        Assert.SkipWhen(DotnetSdk.FindDotnet() is null, "no SDK on PATH");
        var found = DotnetSdk.FindCreatedump(DotnetSdk.FindDotnet());
        Assert.NotNull(found);
        var shared = Path.GetDirectoryName(Path.GetDirectoryName(found))!;
        var newest = Directory.EnumerateDirectories(shared)
            .Select(x => Version.TryParse(Path.GetFileName(x).Split('-')[0], out var v) ? v : null)
            .Where(v => v is not null)
            .Max();
        Assert.Equal(newest, Version.Parse(Path.GetFileName(Path.GetDirectoryName(found))!.Split('-')[0]));
    }

    // A stuck publish, faked: a `dotnet` that never exits. The publish must give up, say so, and free
    // the entry's locks for the next run.
    [Fact]
    public void StuckPublishIsStoppedAndFreesItsLocks()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake dotnet is a shell script");
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var fake = Path.Combine(d.Path, "fake-sdk");
        Directory.CreateDirectory(Path.Combine(fake, "sdk", "10.0.100"));
        File.WriteAllText(Path.Combine(fake, "dotnet"), "#!/bin/sh\nexec sleep 60\n");
        if (!OperatingSystem.IsWindows()) // for CA1416, which does not read SkipWhen
            File.SetUnixFileMode(Path.Combine(fake, "dotnet"), (UnixFileMode)0b111_101_101);
        var script = d.Write("stuck.cs", "Console.WriteLine(1);\n");

        var clock = Stopwatch.StartNew();
        var (code, _, err, _) = KilnProcess.RunFile(KilnProcess.Exe, cache,
            new Dictionary<string, string> { ["PATH"] = $"{fake}:/usr/bin:/bin", ["KILN_PUBLISH_TIMEOUT"] = "2" },
            "build", script);

        Assert.Equal(1, code);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(50), $"took {clock.Elapsed}");
        Assert.Contains("kiln: publish stopped after 2s without finishing; no stacks captured", err);
        Assert.Contains("publish stopped after 2s", File.ReadAllText(Path.Combine(cache, "publish-errors.log")));
        var entry = Entry.For(cache, script);
        using var publishLock = FileLock.TryAcquire(entry.PublishLockPath, "test");
        using var buildLock = FileLock.TryAcquire(entry.BuildLockPath, "test");
        Assert.NotNull(publishLock);
        Assert.NotNull(buildLock);
    }

    [DllImport("libc")] static extern uint geteuid();

    // Why attaching to another process would fail or hang here, or null when it is allowed.
    // macOS asks for a password unless developer mode is on and the user is in _developer; with no
    // one to answer (a CI runner) the attach hangs until the 2-minute limit. On Linux only ptrace
    // (createdump) is limited, not dotnet-stack's diagnostics socket: Yama blocks a non-child unless
    // ptrace_scope is 0, or the caller holds CAP_SYS_PTRACE at scope 1-2 (root in a default Docker
    // container does not).
    static string? AttachBlocked(bool ptrace)
    {
        if (OperatingSystem.IsMacOS())
        {
            if (!Output("/usr/sbin/DevToolsSecurity", "-status").Contains("currently enabled", StringComparison.Ordinal))
                return "macOS developer mode is off: attaching would open a password dialog (sudo DevToolsSecurity -enable)";
            if (geteuid() != 0 && !Output("/usr/bin/id", "-Gn").Split().Contains("_developer"))
                return "not in the _developer group: attaching would open a password dialog";
            // Measured 2026-12-09: macos-latest passes both checks and createdump still waits out the limit.
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
                return "GitHub's macOS runners hang on attach (cause not found)";
            return null;
        }
        if (ptrace && OperatingSystem.IsLinux() && File.Exists(YamaScope))
        {
            var scope = File.ReadAllText(YamaScope).Trim();
            if (scope != "0" && (scope == "3" || !HasSysPtrace()))
                return $"{YamaScope} is {scope} and CAP_SYS_PTRACE is not held: only a parent may attach";
        }
        return null;
    }

    const string YamaScope = "/proc/sys/kernel/yama/ptrace_scope";
    const int CapSysPtrace = 19;

    static bool HasSysPtrace() =>
        File.ReadLines("/proc/self/status").FirstOrDefault(l => l.StartsWith("CapEff:", StringComparison.Ordinal)) is { } line
        && (Convert.ToUInt64(line["CapEff:".Length..].Trim(), 16) >> CapSysPtrace & 1) == 1;

    static string Output(string file, string arg)
    {
        using var p = Process.Start(new ProcessStartInfo(file, [arg]) { RedirectStandardOutput = true })!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return output;
    }

    // A kiln run blocked on the script's build lock, which the test holds: a live .NET process
    // parked in FileLock.Acquire.
    static (Process Waiter, IDisposable Held) KilnWaitingOnALock(TestDir d)
    {
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("waits.cs", "Console.WriteLine(1);\n");
        var held = FileLock.TryAcquire(Entry.For(cache, script).BuildLockPath, "test")!;
        var psi = new ProcessStartInfo(KilnProcess.Exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add(script);
        psi.Environment["KILN_CACHE_DIR"] = cache;
        var p = Process.Start(psi)!;
        // "waiting for" is printed once the wait is past FileLock's 2 s patience.
        var line = p.StandardError.ReadLine();
        Assert.StartsWith("kiln: waiting for another build of", line);
        return (p, held);
    }

    // Freed, the waiting run builds and runs its script and exits by itself.
    static void Release(Process waiter, IDisposable held)
    {
        held.Dispose();
        Assert.True(waiter.WaitForExit(TimeSpan.FromMinutes(2)), "the waiting kiln run never finished");
        waiter.Dispose();
    }
}
