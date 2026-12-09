using Xunit;

namespace Kiln.Tests;

public class DotnetSdkTests
{
    // Sample measured in M0 against the SDK's own runfile dir name.
    [Fact]
    public void RunfileHashMatchesSdk() =>
        Assert.Equal("989627dc454bbdd0bfb0877dc79bf38ecc460a9c1b4a718de6c7931253172f67",
            DotnetSdk.RunfileHash("/Users/sy/Developer/extrode.com/kiln/tmp/probe/hello.cs"));

    [Fact]
    public void RunfileApphostIsUnderRunfileDir()
    {
        var p = DotnetSdk.RunfileApphost("/x/y/hello.v2.cs", "renamed");
        Assert.EndsWith(Path.Combine("bin", "debug", OperatingSystem.IsWindows() ? "renamed.exe" : "renamed"), p);
        Assert.Contains(Path.Combine("dotnet", "runfile", "hello.v2-"), p);
    }

    [Fact]
    public void QuotedPathEntriesLoseTheirQuotesOnWindows()
    {
        var sep = Path.PathSeparator;
        Assert.Equal(["/a b", "/c"], DotnetSdk.PathDirs($"\"/a b\"{sep}{sep}/c", windows: true));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(["\"/a b\""], DotnetSdk.PathDirs("\"/a b\""));
    }
}
