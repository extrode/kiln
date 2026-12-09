using Xunit;

namespace Kiln.Tests;

public class PublishFailuresTests
{
    static readonly DateTime Now = new(2026, 11, 5, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void RoundTrips()
    {
        var f = new PublishFailures(3, Now.Ticks);
        Assert.Equal(f, PublishFailures.Parse(f.Serialize()));
    }

    [Fact]
    public void CorruptMeansNoBackoff()
    {
        Assert.Null(PublishFailures.Parse([]));
        Assert.Null(PublishFailures.Parse(new byte[11]));
        Assert.Null(PublishFailures.Parse(new byte[13]));
        Assert.Null(PublishFailures.Parse(new PublishFailures(0, Now.Ticks).Serialize()));
        Assert.Null(PublishFailures.Parse(new PublishFailures(-1, Now.Ticks).Serialize()));
        Assert.Null(PublishFailures.Parse(new PublishFailures(1, -1).Serialize()));
        Assert.Null(PublishFailures.Parse(new PublishFailures(1, long.MaxValue).Serialize()));
        Assert.Null(PublishFailures.TryRead(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n"))));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(11, 1024)]
    [InlineData(12, 1440)]
    [InlineData(int.MaxValue, 1440)]
    public void DelayDoublesUpToADay(int count, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), PublishFailures.Delay(count));

    [Fact]
    public void HoldsOnlyInsideTheWindow()
    {
        var f = new PublishFailures(2, Now.Ticks);
        Assert.True(f.Holds(Now));
        Assert.True(f.Holds(Now.AddMinutes(2).AddTicks(-1)));
        Assert.False(f.Holds(Now.AddMinutes(2)));
        Assert.False(f.Holds(Now.AddTicks(-1)));
        Assert.True(new PublishFailures(int.MaxValue, 0).Holds(new DateTime(TimeSpan.FromHours(23).Ticks)));
        Assert.False(new PublishFailures(int.MaxValue, 0).Holds(DateTime.MaxValue));
        Assert.False(new PublishFailures(1, DateTime.MaxValue.Ticks).Holds(DateTime.MinValue));
    }

    [Fact]
    public void FailuresCountUpSkipKeepsSuccessClears()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "publish-failures");
        PublishFailures.Record(path, PublishResult.Failed, Now);
        Assert.Equal(new PublishFailures(1, Now.Ticks), PublishFailures.TryRead(path));
        PublishFailures.Record(path, PublishResult.Failed, Now.AddMinutes(5));
        Assert.Equal(new PublishFailures(2, Now.AddMinutes(5).Ticks), PublishFailures.TryRead(path));
        PublishFailures.Record(path, PublishResult.Skipped, Now);
        Assert.Equal(new PublishFailures(2, Now.AddMinutes(5).Ticks), PublishFailures.TryRead(path));
        foreach (var result in new[] { PublishResult.Native, PublishResult.JitOnly })
        {
            PublishFailures.Record(path, PublishResult.Failed, Now);
            PublishFailures.Record(path, result, Now);
            Assert.False(File.Exists(path), $"{result} kept the backoff");
        }
        Assert.Empty(Directory.EnumerateFiles(d.Path, "*.tmp"));
    }

    [Fact]
    public void CountStopsAtMax()
    {
        using var d = new TestDir();
        var path = Path.Combine(d.Path, "publish-failures");
        new PublishFailures(int.MaxValue, 0).Write(path);
        PublishFailures.Record(path, PublishResult.Failed, Now);
        Assert.Equal(new PublishFailures(int.MaxValue, Now.Ticks), PublishFailures.TryRead(path));
    }

    [Fact]
    public void MissingEntryDirIsNotAnError() =>
        PublishFailures.Record(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n"), "publish-failures"), PublishResult.Failed, Now);
}
