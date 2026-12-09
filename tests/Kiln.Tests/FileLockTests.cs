using Xunit;

namespace Kiln.Tests;

public class FileLockTests
{
    [Fact]
    public void HeldLockIsNotReacquired()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "locks", "x.lock");
        using var held = FileLock.TryAcquire(path, "test");
        Assert.NotNull(held);
        Assert.Null(FileLock.TryAcquire(path, "test"));
    }

    [Fact]
    public void RealErrorsThrowInsteadOfLookingHeld()
    {
        using var d = new TestDir();
        // ENAMETOOLONG surfaces as an IOException subclass; it must not be mistaken for contention.
        var tooLong = Path.Combine(d.Path, new string('x', 300) + ".lock");
        Assert.ThrowsAny<IOException>(() => FileLock.TryAcquire(tooLong, "test"));
    }

    [Fact]
    public void HolderIsNamedWhileHeld()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "x.lock");
        using (FileLock.TryAcquire(path, "test"))
            Assert.StartsWith($"held by pid {Environment.ProcessId}: test, since ", FileLock.Owner(path));
    }

    [Fact]
    public void HolderIsUnknownWithoutOwnerFile()
    {
        using var d = new TestDir();
        Assert.Equal("holder unknown", FileLock.Owner(Path.Combine(d.Path, "x.lock")));
    }

    [Fact]
    public void AcquireGivesUpAfterTheTimeout()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "x.lock");
        using var held = FileLock.TryAcquire(path, "test");
        var waiting = new StringWriter();
        var e = Assert.ThrowsAny<IOException>(() => FileLock.Acquire(path, "waiter", "the test lock", waiting, TimeSpan.FromSeconds(3)));
        Assert.Contains($"gave up after 3s waiting for the test lock (held by pid {Environment.ProcessId}: test, since ", e.Message);
        var line = Assert.Single(waiting.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith($"kiln: waiting for the test lock (held by pid {Environment.ProcessId}: ", line);
    }

    [Fact]
    public void ReleaseRemovesTheOwnerRecord()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "x.lock");
        FileLock.TryAcquire(path, "test")!.Dispose();
        Assert.False(File.Exists(path + ".owner"));
        Assert.Null(FileLock.HolderPid(path));
    }

    [Fact]
    public void UnwritableOwnerRecordStillLocksAndReleases()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "x.lock");
        Directory.CreateDirectory(path + ".owner");
        using (var held = FileLock.TryAcquire(path, "test"))
        {
            Assert.NotNull(held);
            Assert.Null(FileLock.TryAcquire(path, "test"));
        }
        using var again = FileLock.TryAcquire(path, "test");
        Assert.NotNull(again);
    }

    static string[] LockDirFiles(string dir) =>
        Directory.GetFiles(dir).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void CollectDeletesBuildLocksWhenNoneIsHeld()
    {
        using var d = new TestDir();
        var locks = Path.Combine(d.Path, "locks");
        FileLock.TryAcquireBuild(Path.Combine(locks, "a.lock"), "test")!.Dispose();
        FileLock.TryAcquireBuild(Path.Combine(locks, "b.lock"), "test")!.Dispose();
        File.WriteAllText(Path.Combine(locks, "c.lock.owner"), "stale");
        File.WriteAllText(Path.Combine(locks, "unrelated"), "");

        Assert.Equal(2, FileLock.CollectBuildLocks(locks));
        Assert.Equal([".gc.lock", "unrelated"], LockDirFiles(locks));
        Assert.Equal(0, FileLock.CollectBuildLocks(Path.Combine(d.Path, "absent")));
    }

    [Fact]
    public void CollectSkipsWhileABuildLockIsHeld()
    {
        using var d = new TestDir();
        var locks = Path.Combine(d.Path, "locks");
        FileLock.TryAcquireBuild(Path.Combine(locks, "a.lock"), "test")!.Dispose();
        using (var held = FileLock.TryAcquireBuild(Path.Combine(locks, "b.lock"), "test"))
        {
            Assert.NotNull(held);
            Assert.Null(FileLock.CollectBuildLocks(locks));
            Assert.Equal([".gc.lock", "a.lock", "b.lock", "b.lock.owner"], LockDirFiles(locks));
            // Shared holders don't exclude each other.
            using var other = FileLock.TryAcquireBuild(Path.Combine(locks, "a.lock"), "test");
            Assert.NotNull(other);
        }
        Assert.Equal(2, FileLock.CollectBuildLocks(locks));
    }

    [Fact]
    public void BuildLockStillExcludes()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "locks", "a.lock");
        using var held = FileLock.TryAcquireBuild(path, "test");
        Assert.NotNull(held);
        Assert.Null(FileLock.TryAcquireBuild(path, "test"));
        Assert.Null(FileLock.TryAcquire(path, "test"));
        Assert.ThrowsAny<IOException>(() => FileLock.AcquireBuild(path, "waiter", "the test lock", null, TimeSpan.FromMilliseconds(200)));
    }
}
