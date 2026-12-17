using Xunit;

namespace Kiln.Tests;

public class PublisherTests
{
    [System.Runtime.InteropServices.DllImport("libc")] static extern uint geteuid();

    [Fact]
    public void CleanPublishIsNative() =>
        Assert.Equal(PublishResult.Native, Publisher.Classify(0, "  ld: warning: building for macOS-12.0\n  a.cs -> /x/\n"));

    [Fact]
    public void TrimOrAotWarningIsJitOnly() =>
        Assert.Equal(PublishResult.JitOnly, Publisher.Classify(0, "a.cs(3): Trim analysis warning IL2026: Program.<Main>$...\n"));

    [Fact]
    public void AotErrorIsJitOnly() =>
        Assert.Equal(PublishResult.JitOnly, Publisher.Classify(1, "a.cs(3): AOT analysis error IL3050: ...\n"));

    [Fact]
    public void FailureWithoutIlDiagnosticsIsRetryable() =>
        Assert.Equal(PublishResult.Failed, Publisher.Classify(1, "error NU1301: Unable to load the service index\n"));

    [Fact]
    public void ThrowRecordsOneFailureAndPropagates()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "publish-failures");
        Assert.Throws<InvalidOperationException>(() =>
            Publisher.RecordingThrowAsFailed(path, () => throw new InvalidOperationException()));
        Assert.Equal(1, PublishFailures.TryRead(path)!.Value.Count);
        Assert.Equal(PublishResult.Native, Publisher.RecordingThrowAsFailed(path, () => PublishResult.Native));
        Assert.Equal(1, PublishFailures.TryRead(path)!.Value.Count);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void CleanupThatCannotDeleteDoesNotThrow()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix permissions");
        // Root ignores the dir mode, so the delete succeeds and there is nothing to test.
        Assert.SkipWhen(geteuid() == 0, "root can delete from a read-only dir");
        using var d = new TestDir();
        var locked = Path.Combine(d.Path, "art", "locked");
        Directory.CreateDirectory(locked);
        File.WriteAllText(Path.Combine(locked, "f"), "");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Publisher.TryDelete(Path.Combine(d.Path, "art"), Path.Combine(d.Path, "absent"));
            Assert.True(File.Exists(Path.Combine(locked, "f")));
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void PublisherThatCannotStartIsLoggedNotThrown()
    {
        using var d = new TestDir();
        Publisher.StartDetached(Path.Combine(d.Path, "x.cs"), Path.Combine(d.Path, "no-such-kiln"), d.Path);
        Assert.Contains("could not start the background publish", File.ReadAllText(Path.Combine(d.Path, "publish-errors.log")));
    }

    [Fact]
    public void PublisherThatCannotStartBacksOff()
    {
        using var d = new TestDir();
        var script = d.Write("x.cs", "var x = 1;\n");
        var entry = Entry.For(d.Path, script);
        Directory.CreateDirectory(entry.Dir);
        Publisher.StartDetached(script, Path.Combine(d.Path, "no-such-kiln"), d.Path);
        Assert.Equal(1, PublishFailures.TryRead(entry.PublishFailuresPath)?.Count);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void LeftoverThatCannotBeDeletedDoesNotFailThePublish()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes");
        Assert.SkipWhen(geteuid() == 0, "root can delete from a read-only dir");
        using var d = new TestDir();
        var entry = new Entry(d.Path, "k", Path.Combine(d.Path, "x.cs"), "x");
        var locked = Path.Combine(entry.Dir, "old-1", "sub");
        Directory.CreateDirectory(locked);
        File.WriteAllText(Path.Combine(locked, "f"), "");
        Directory.CreateDirectory(Path.Combine(entry.Dir, "tmp-2"));
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Publisher.RemoveLeftovers(entry);
            Assert.False(Directory.Exists(Path.Combine(entry.Dir, "tmp-2")));
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
