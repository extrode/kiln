namespace Kiln;

internal enum Os { Linux, MacOS, Windows }

internal static class CacheDir
{
    internal static Os CurrentOs =>
        OperatingSystem.IsWindows() ? Os.Windows : OperatingSystem.IsMacOS() ? Os.MacOS : Os.Linux;

    internal static string Resolve(Func<string, string?> env, Os os, string home)
    {
        if (env("KILN_CACHE_DIR") is { Length: > 0 } overridden)
            return overridden;

        return os switch
        {
            Os.Windows => Path.Combine(env("LOCALAPPDATA") ?? Path.Combine(home, "AppData", "Local"), "kiln"),
            Os.MacOS => Path.Combine(home, "Library", "Caches", "kiln"),
            _ => env("XDG_CACHE_HOME") is { Length: > 0 } xdg
                ? Path.Combine(xdg, "kiln")
                : Path.Combine(home, ".cache", "kiln"),
        };
    }

    internal static string Resolve() =>
        Resolve(Environment.GetEnvironmentVariable, CurrentOs,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
}
