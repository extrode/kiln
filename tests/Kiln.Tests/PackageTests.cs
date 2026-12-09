using System.IO.Compression;
using System.Text.RegularExpressions;
using Xunit;

namespace Kiln.Tests;

// The Extrode.Kiln tool package and the release workflow that publishes it.
public class PackageTests
{
    static readonly string Root = FindRoot();

    static string FindRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(dir, "Kiln.slnx")))
            dir = Path.GetDirectoryName(dir) ?? throw new InvalidOperationException("repo root not found");
        return dir;
    }

    static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Root, .. parts])).Replace("\r\n", "\n");

    static string Version => Regex.Match(Read("Directory.Build.props"), "<Version>(.*)</Version>").Groups[1].Value;

    static string[] Rids => Regex.Match(Read("src", "Kiln", "Kiln.csproj"), "<ToolPackageRuntimeIdentifiers>(.*)</ToolPackageRuntimeIdentifiers>")
        .Groups[1].Value.Split(';');

    [Fact]
    public void PointerPackageNamesEveryRidAndCarriesTheMetadata()
    {
        using var d = new TestDir();
        var feed = Path.Combine(d.Path, "feed");
        var (code, output, _) = Proc.Capture(DotnetSdk.FindDotnet()!, ["pack", Path.Combine(Root, "src", "Kiln"), "-c", "Release",
            "-o", feed, "--artifacts-path", Path.Combine(d.Path, "art"), "-nologo", "-nodeReuse:false"], timeout: TimeSpan.FromMinutes(5));
        Assert.True(code == 0, output);

        using var zip = ZipFile.OpenRead(Path.Combine(feed, $"Extrode.Kiln.{Version}.nupkg"));
        var entries = zip.Entries.Select(e => e.FullName).ToList();
        foreach (var f in new[] { "kiln-icon-128.png", "LICENSE.md", "NOTICE.md", "README.md" })
            Assert.Contains(f, entries);

        using var settings = new StreamReader(zip.GetEntry("tools/any/any/DotnetToolSettings.xml")!.Open());
        var xml = settings.ReadToEnd();
        Assert.Contains("""<Command Name="kiln" />""", xml);
        Assert.Equal(9, Rids.Length);
        foreach (var rid in Rids)
            Assert.Contains($"""<RuntimeIdentifierPackage RuntimeIdentifier="{rid}" Id="Extrode.Kiln.{rid}" />""", xml);

        using var nuspec = new StreamReader(zip.GetEntry("Extrode.Kiln.nuspec")!.Open());
        var spec = nuspec.ReadToEnd();
        Assert.Contains("<icon>kiln-icon-128.png</icon>", spec);
        Assert.Contains("""<license type="file">LICENSE.md</license>""", spec);
    }

    // The pointer sends each RID to its own package; one missing from the release breaks installs there.
    // A tag can move under a workflow; the mirror job holds a deploy key and release jobs hold publish keys.
    [Theory]
    [InlineData("release.yml")]
    [InlineData("ci.yml")]
    [InlineData("boomerang-mirror.yml")]
    public void WorkflowActionsArePinnedByCommit(string file)
    {
        var uses = Regex.Matches(Read(".github", "workflows", file), @"uses: (\S+)");
        Assert.NotEmpty(uses);
        foreach (var ref_ in uses.Select(m => m.Groups[1].Value).Where(u => !u.StartsWith("./")))
            Assert.Matches("@[0-9a-f]{40}$", ref_);
    }

    // The Alpine jobs install their own SDK; an exact version misses the patches setup-dotnet gets (NU1903 on 10.0.401).
    [Fact]
    public void AlpineSdkFollowsTheGlobalJsonFeatureBand()
    {
        var pin = Regex.Match(Read("global.json"), "\"version\": \"(\\d+\\.\\d+\\.\\d)\\d\\d\"").Groups[1].Value;
        Assert.NotEmpty(pin);
        var release = Read(".github", "workflows", "release.yml");
        Assert.Contains($"dotnet-install.sh --channel {pin}xx ", release);
        Assert.DoesNotContain("dotnet-install.sh --jsonfile", release);
    }

    [Fact]
    public void ReleasePacksEveryRidThePointerNames()
    {
        var release = Read(".github", "workflows", "release.yml");
        Assert.Contains("- { target: pointer, ", release);
        foreach (var rid in Rids.Where(r => r != "any"))
            Assert.Contains($"- {{ target: {rid}, ", release);
        Assert.Contains("\n    needs: [ci, pack]\n", release);
        Assert.Contains("- name: Guard - every RID the pointer names has its package", release);
        Assert.Contains("uses: ./.github/workflows/ci.yml", release);
        Assert.Contains("workflow_call:", Read(".github", "workflows", "ci.yml"));
    }

    [Fact]
    public void IconIsA128PixelPng()
    {
        var png = File.ReadAllBytes(Path.Combine(Root, "docs", "assets", "kiln-icon-128.png"));
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
        Assert.Equal(128, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(128, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
    }
}
