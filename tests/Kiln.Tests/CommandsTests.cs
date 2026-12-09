using Xunit;

namespace Kiln.Tests;

public class DescribeTests
{
    [Fact]
    public void UnreadableScriptIsStaleNotACrash()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes");
        using var d = new TestDir();
        var script = d.Write("x.cs", "Console.WriteLine();");
        if (!OperatingSystem.IsWindows()) // for CA1416, which does not read SkipWhen
            File.SetUnixFileMode(script, UnixFileMode.None);
        var meta = new Meta(EntryState.Native, 0, script, "", 0, 0);
        Assert.Equal("stale", Commands.Describe(meta, new string('0', 32)));
    }
}

public class AgeTests
{
    [Fact]
    public void ParsesDaysHoursMinutes()
    {
        Assert.Equal(TimeSpan.FromDays(30), Commands.ParseAge("30d"));
        Assert.Equal(TimeSpan.FromHours(12), Commands.ParseAge("12h"));
        Assert.Equal(TimeSpan.FromMinutes(90), Commands.ParseAge("90m"));
        Assert.Equal(TimeSpan.FromDays(9_999_999), Commands.ParseAge("9999999d"));
        foreach (var bad in new[] { "", "d", "30", "30s", "-1d", "1.5d", "x3d", "999999999d" })
            Assert.Null(Commands.ParseAge(bad));
    }
}

[Trait("Category", "Integration")]
public class CommandsTests
{
    const string Hello = """
        #!/usr/bin/env kiln
        Console.WriteLine("hello");
        """;

    const string Reflective = """
        #!/usr/bin/env kiln
        var t = Type.GetType(args.Length > 0 ? args[0] : "System.Text.StringBuilder");
        Console.WriteLine(t!.Name);
        """;

    [Fact]
    public void LsWhyWhichDescribeNativeAndJitOnlyEntries()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        var refl = d.Write("refl.cs", Reflective);
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        Assert.Equal(1, KilnProcess.Run(cache, "build", refl).Code);

        var ls = KilnProcess.Run(cache, "ls");
        Assert.Equal(0, ls.Code);
        var lines = ls.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("STATE", lines[0]);
        Assert.Contains(lines, l => l.StartsWith("native ") && l.EndsWith(hello));
        Assert.Contains(lines, l => l.StartsWith("jit-only ") && l.EndsWith(refl));

        Assert.Contains($"{hello}: native (", KilnProcess.Run(cache, "why", hello).Out);
        var why = KilnProcess.Run(cache, "why", refl);
        Assert.Equal(0, why.Code);
        Assert.Contains("jit-only", why.Out);
        Assert.Contains("IL2057", why.Out);

        var which = KilnProcess.Run(cache, "which", hello);
        Assert.Equal(0, which.Code);
        Assert.True(File.Exists(which.Out.TrimEnd('\n')), which.Out);
        var notNative = KilnProcess.Run(cache, "which", refl);
        Assert.Equal((1, ""), (notNative.Code, notNative.Out));
        Assert.Contains("has no native binary", notNative.Err);
    }

    [Fact]
    public void LsMarksEditedScriptsStale()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        d.Write("hello.cs", Hello.Replace("hello", "bye"));

        Assert.Contains(KilnProcess.Run(cache, "ls").Out.Split('\n'), l => l.StartsWith("stale ") && l.EndsWith(hello));
        Assert.Contains("not cached", KilnProcess.Run(cache, "why", hello).Out);
    }

    [Fact]
    public void NativeHitMarksTheEntryUsed()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        var meta = Entry.For(cache, hello).MetaPath;
        File.SetLastWriteTimeUtc(meta, DateTime.UtcNow.AddDays(-40));

        Assert.Contains("kiln: native", KilnProcess.Run(cache, hello).Err);
        Assert.True(File.GetLastWriteTimeUtc(meta) > DateTime.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public void CleanByAgeThenAllSkippingBusyEntries()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var oldScript = d.Write("old.cs", Hello);
        var newScript = d.Write("new.cs", Hello.Replace("hello", "new"));
        Assert.Equal(0, KilnProcess.Run(cache, "build", oldScript).Code);
        Assert.Equal(0, KilnProcess.Run(cache, "build", newScript).Code);
        var oldEntry = Entry.For(cache, oldScript);
        var newEntry = Entry.For(cache, newScript);
        File.SetLastWriteTimeUtc(oldEntry.MetaPath, DateTime.UtcNow.AddDays(-40));

        var byAge = KilnProcess.Run(cache, "clean", "--older-than", "30d");
        Assert.Equal((0, "kiln: removed 1 entries"), (byAge.Code, byAge.Out[..23]));
        Assert.False(Directory.Exists(oldEntry.Dir));
        Assert.True(File.Exists(newEntry.NativeBinary));

        using (FileLock.TryAcquire(newEntry.PublishLockPath, "test"))
            Assert.EndsWith("skipped 1 in use\n", KilnProcess.Run(cache, "clean").Out);
        Assert.True(Directory.Exists(newEntry.Dir));
        using (FileLock.TryAcquireBuild(newEntry.BuildLockPath, "test"))
        {
            var held = KilnProcess.Run(cache, "clean").Out;
            Assert.EndsWith("skipped 1 in use\n", held);
            Assert.Contains(", kept lock files (a build is running)", held);
            Assert.True(File.Exists(newEntry.BuildLockPath));
        }
        Assert.True(Directory.Exists(newEntry.Dir));

        var all = KilnProcess.Run(cache, "clean").Out;
        Assert.StartsWith("kiln: removed 1 entries", all);
        Assert.DoesNotContain("kept lock files", all);
        Assert.False(Directory.Exists(newEntry.Dir));
        Assert.Equal([".gc.lock"], Directory.GetFiles(Path.Combine(cache, "locks")).Select(Path.GetFileName));
        Assert.Equal("", KilnProcess.Run(cache, "ls").Out);
        Assert.Equal(2, KilnProcess.Run(cache, "clean", "--older-than", "soon").Code);
        var ancient = KilnProcess.Run(cache, "clean", "--older-than", "9999999d");
        Assert.Equal((0, "kiln: removed 0 entries (0 B)\n"), (ancient.Code, ancient.Out));
    }

    [Fact]
    public void WhyNamesTheRunningPublisher()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        var entry = Entry.For(cache, hello);
        var meta = Meta.TryRead(entry.MetaPath)!;
        (meta with { State = EntryState.Publishing }).Write(entry.MetaPath);

        using (FileLock.TryAcquire(entry.PublishLockPath, "test"))
            Assert.Contains($"AOT publish in progress (pid {Environment.ProcessId})", KilnProcess.Run(cache, "why", hello).Out);
        Assert.Contains("not native yet; the next run publishes it", KilnProcess.Run(cache, "why", hello).Out);
    }

    [Fact]
    public void WhyNamesTheBackoffWhileItHolds()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        var entry = Entry.For(cache, hello);
        (Meta.TryRead(entry.MetaPath)! with { State = EntryState.Publishing }).Write(entry.MetaPath);

        new PublishFailures(2, DateTime.UtcNow.Ticks).Write(entry.PublishFailuresPath);
        var held = KilnProcess.Run(cache, "why", hello).Out;
        Assert.Contains("the last 2 publishes failed; the next run retries in ", held);
        Assert.Contains($"`kiln build {hello}` publishes now", held);
        Assert.DoesNotContain("the next run publishes it", held);

        new PublishFailures(2, DateTime.UtcNow.AddDays(-1).Ticks).Write(entry.PublishFailuresPath);
        Assert.Contains("not native yet; the next run publishes it", KilnProcess.Run(cache, "why", hello).Out);
    }

    [Fact]
    public void WhyNamesTheBackoffForAMissingNativeBinary()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        var entry = Entry.For(cache, hello);
        File.Delete(entry.NativeBinary);

        new PublishFailures(1, DateTime.UtcNow.Ticks).Write(entry.PublishFailuresPath);
        var held = KilnProcess.Run(cache, "why", hello).Out;
        Assert.Contains("native binary is missing; the last 1 publish failed; the next run retries in ", held);
        Assert.DoesNotContain("republishes it", held);

        new PublishFailures(1, DateTime.UtcNow.AddDays(-1).Ticks).Write(entry.PublishFailuresPath);
        Assert.Contains("native binary is missing; the next run republishes it", KilnProcess.Run(cache, "why", hello).Out);
    }

    [Fact]
    public void CleanSkipsAYoungEntryWithoutMeta()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        var entry = Entry.For(cache, hello);
        // A run between making the dir and writing its meta looks like this.
        File.Delete(entry.MetaPath);
        Directory.SetLastWriteTimeUtc(entry.Dir, DateTime.UtcNow);

        Assert.Equal("kiln: removed 0 entries (0 B), skipped 1 in use\n", KilnProcess.Run(cache, "clean").Out);
        Assert.True(Directory.Exists(entry.Dir));

        Directory.SetLastWriteTimeUtc(entry.Dir, DateTime.UtcNow.AddMinutes(-2));
        Assert.StartsWith("kiln: removed 1 entries", KilnProcess.Run(cache, "clean").Out);
        Assert.False(Directory.Exists(entry.Dir));
    }

    // The waiter is a second process: it holds locks/.gc.lock shared while it waits, so `clean`
    // keeps every lock file, the one waited on included.
    [Fact]
    public async Task CleanKeepsLockFilesWhileABuildWaits()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var hello = d.Write("hello.cs", Hello);
        var other = d.Write("other.cs", Hello.Replace("hello", "other"));
        Assert.Equal(0, KilnProcess.Run(cache, "build", hello).Code);
        var helloLock = Entry.For(cache, hello).BuildLockPath;
        var otherLock = Entry.For(cache, other).BuildLockPath;
        Assert.True(File.Exists(helloLock));

        var held = FileLock.TryAcquire(otherLock, "test")!;
        var psi = new System.Diagnostics.ProcessStartInfo(KilnProcess.Exe, ["jit", other])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.Environment["KILN_CACHE_DIR"] = cache;
        using var waiter = System.Diagnostics.Process.Start(psi)!;
        try
        {
            var stdout = waiter.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var line = waiter.StandardError.ReadLine();
            Assert.StartsWith("kiln: waiting for another build of", line);

            var clean = KilnProcess.Run(cache, "clean");
            Assert.Equal("kiln: removed 1 entries", clean.Out[..23]);
            Assert.EndsWith(", kept lock files (a build is running)\n", clean.Out);
            Assert.True(File.Exists(helloLock));
            Assert.True(File.Exists(otherLock));

            held.Dispose();
            Assert.True(waiter.WaitForExit(TimeSpan.FromMinutes(2)), "waiter timed out");
            Assert.Equal((0, "other\n"), (waiter.ExitCode, (await stdout).ReplaceLineEndings("\n")));
        }
        finally
        {
            held.Dispose();
            if (!waiter.HasExited)
                waiter.Kill();
        }

        var after = KilnProcess.Run(cache, "clean").Out;
        Assert.DoesNotContain("kept lock files", after);
        Assert.Equal([".gc.lock"], Directory.GetFiles(Path.Combine(cache, "locks")).Select(Path.GetFileName));
    }

    [Fact]
    public void SizeOfAVanishedDirIsZero()
    {
        using var d = new TestDir();
        Assert.Equal(0, Commands.DirSize(Path.Combine(d.Path, "gone")));
        d.Write("n/a", "12345");
        Assert.Equal(5, Commands.DirSize(Path.Combine(d.Path, "n")));
    }
}
