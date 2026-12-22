using Xunit;

namespace Kiln.Tests;

public class AtomicFileTests
{
    [Fact]
    public void WriteReplacesTheFile()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "meta");
        AtomicFile.Write(path, [1, 2]);
        AtomicFile.Write(path, [3]);
        Assert.Equal([3], File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(d.Path, "meta*"));
    }

    [Fact]
    public void FailedRenameLeavesNoTempFile()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "meta");
        Directory.CreateDirectory(path);
        Assert.ThrowsAny<Exception>(() => AtomicFile.Write(path, [1]));
        Assert.Empty(Directory.GetFiles(d.Path, "meta*"));
    }

    [Fact]
    public void WriteCreatingDirMakesTheDir()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "entry", "meta");
        AtomicFile.WriteCreatingDir(path, [1]);
        Assert.Equal([1], File.ReadAllBytes(path));
    }

    // `clean` moving the entry dir between the temp write and the rename takes the temp with it.
    [Fact]
    public void WriteCreatingDirSurvivesTheDirMovedBeforeTheRename()
    {
        using var d = new TestDir();
        var dir = Path.Combine(d.Path, "entry");
        var path = Path.Combine(dir, "meta");
        AtomicFile.WriteCreatingDir(path, [1], beforeRename: () => Directory.Move(dir, dir + ".trash"));
        Assert.Equal([1], File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(dir));
    }

    [Fact]
    public void WriteCreatingDirSurvivesTheDirDeletedBeforeTheRename()
    {
        using var d = new TestDir();
        var dir = Path.Combine(d.Path, "entry");
        var path = Path.Combine(dir, "meta");
        AtomicFile.WriteCreatingDir(path, [1], beforeRename: () => Directory.Delete(dir, recursive: true));
        Assert.Equal([1], File.ReadAllBytes(path));
    }

    [Fact]
    public void WriteCreatingDirReportsOtherErrors()
    {
        using var d = new TestDir();
        var dir = Path.Combine(d.Path, "entry");
        var path = Path.Combine(dir, "meta");
        Directory.CreateDirectory(path); // the rename target is a dir: not a vanished-dir error
        // Windows reports a rename onto a dir as UnauthorizedAccessException, Unix as IOException.
        var e = Record.Exception(() => AtomicFile.WriteCreatingDir(path, [1]));
        Assert.True(e is IOException or UnauthorizedAccessException, $"got {e?.GetType().Name ?? "no exception"}");
    }
}
