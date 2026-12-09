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
}
