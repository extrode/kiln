using Xunit;

namespace Kiln.Tests;

public class CliTests
{
    [Fact]
    public void NoArgsPrintsUsageToStderrAndExits2()
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var rc = Cli.Run([], stdout, stderr);

        Assert.Equal(2, rc);
        Assert.Equal("", stdout.ToString());
        Assert.Contains("usage: kiln <script.cs>", stderr.ToString());
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    public void HelpPrintsUsageToStdoutAndExits0(string flag)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();

        var rc = Cli.Run([flag], stdout, stderr);

        Assert.Equal(0, rc);
        Assert.Contains("usage: kiln <script.cs>", stdout.ToString());
        Assert.Equal("", stderr.ToString());
    }

    sealed class BrokenWriter : StringWriter
    {
        public override void Write(char value) => throw new IOException("write to fd 2: Broken pipe");
        public override void Write(string? value) => throw new IOException("write to fd 2: Broken pipe");
        public override void WriteLine(string? value) => throw new IOException("write to fd 2: Broken pipe");
    }

    [Fact]
    public void ErrorOnABrokenStderrStillExits()
    {
        // The usage error writes to stderr, which throws; reporting that throw must not throw again.
        Assert.Equal(1, Cli.Run(["build"], new StringWriter(), new BrokenWriter()));
    }
}
