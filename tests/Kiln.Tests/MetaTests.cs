using Xunit;

namespace Kiln.Tests;

public class MetaTests
{
    [Fact]
    public void RoundTripsEachState()
    {
        foreach (var state in Enum.GetValues<EntryState>())
        {
            var meta = new Meta(state, new UInt128(1, 2), "/s/script.cs", "/a/b/ünï", 638000000000000000, 4608);
            Assert.Equal(meta, Meta.Parse(meta.Serialize()));
        }
    }

    [Fact]
    public void RejectsCorruptInput()
    {
        var good = new Meta(EntryState.Native, 0, "/s.cs", "/x", 1, 2).Serialize();
        Assert.Null(Meta.Parse([]));
        Assert.Null(Meta.Parse(good.AsSpan(0, good.Length - 1)));
        Assert.Null(Meta.Parse([.. good, 0]));

        var badMagic = (byte[])good.Clone();
        badMagic[0] = (byte)'X';
        Assert.Null(Meta.Parse(badMagic));

        var badState = (byte[])good.Clone();
        badState[5] = 9;
        Assert.Null(Meta.Parse(badState));
    }

    [Fact]
    public void OlderVersionReadsAsAMiss()
    {
        var good = new Meta(EntryState.Native, 0, "/s.cs", "/x", 1, 2).Serialize();
        good[4] = 1;
        Assert.Null(Meta.Parse(good));
    }

    [Fact]
    public void MissingFileReadsAsNull()
    {
        using var d = new TestDir();
        Assert.Null(Meta.TryRead(Path.Combine(d.Path, "nope")));
    }
}
