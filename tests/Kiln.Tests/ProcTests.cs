using Xunit;

namespace Kiln.Tests;

public class ProcTests
{
    [Fact]
    public void ExecOfAMissingFileIsNullNotAThrow()
    {
        using var d = new TestDir();
        Assert.Null(Proc.Exec(Path.Combine(d.Path, "gone"), []));
    }

    [Fact]
    public void ExecReturnsTheChildsExitCode()
    {
        var (file, args) = OperatingSystem.IsWindows() ? ("cmd.exe", new[] { "/c", "exit 7" }) : ("/bin/sh", new[] { "-c", "exit 7" });
        Assert.Equal(7, Proc.Exec(file, args));
    }
}
