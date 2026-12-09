using Xunit;

namespace Kiln.Tests;

public class CacheDirTests
{
    static Func<string, string?> Env(params (string Key, string Value)[] vars) =>
        name => vars.FirstOrDefault(v => v.Key == name).Value;

    [Fact]
    public void OverrideWinsEverywhere()
    {
        foreach (var os in Enum.GetValues<Os>())
            Assert.Equal("/x", CacheDir.Resolve(Env(("KILN_CACHE_DIR", "/x"), ("XDG_CACHE_HOME", "/y")), os, "/home/u"));
    }

    [Fact]
    public void LinuxUsesXdgThenDotCache()
    {
        Assert.Equal(Path.Combine("/xdg", "kiln"), CacheDir.Resolve(Env(("XDG_CACHE_HOME", "/xdg")), Os.Linux, "/home/u"));
        Assert.Equal(Path.Combine("/home/u", ".cache", "kiln"), CacheDir.Resolve(Env(), Os.Linux, "/home/u"));
    }

    [Fact]
    public void MacUsesLibraryCaches() =>
        Assert.Equal(Path.Combine("/Users/u", "Library", "Caches", "kiln"),
            CacheDir.Resolve(Env(("XDG_CACHE_HOME", "/xdg")), Os.MacOS, "/Users/u"));

    [Fact]
    public void WindowsUsesLocalAppData() =>
        Assert.Equal(Path.Combine("C:/la", "kiln"), CacheDir.Resolve(Env(("LOCALAPPDATA", "C:/la")), Os.Windows, "C:/u"));
}
