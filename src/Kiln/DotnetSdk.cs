using System.IO.Hashing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Kiln;

// Locating the SDK, fingerprinting it, and predicting where `dotnet build x.cs` puts its apphost.
internal static class DotnetSdk
{
    static readonly string ExeName = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    internal static string? FindDotnet()
    {
        foreach (var dir in PathDirs(Environment.GetEnvironmentVariable("PATH")))
        {
            var candidate = Path.Combine(dir, ExeName);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    // Windows allows a quoted PATH entry ("C:\Program Files\dotnet"); the quotes are not part of the dir.
    internal static IEnumerable<string> PathDirs(string? path, bool windows = false)
    {
        windows |= OperatingSystem.IsWindows();
        foreach (var dir in (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            if ((windows ? dir.Trim('"') : dir) is { Length: > 0 } d)
                yield return d;
    }

    // Hash of the installed SDK version directory names; null when no SDK can be found.
    internal static UInt128? Fingerprint(string? dotnet)
    {
        var sdkDir = FindSdkDir(dotnet);
        if (sdkDir is null)
            return null;
        var names = new List<string>();
        foreach (var d in Directory.EnumerateDirectories(sdkDir))
            names.Add(Path.GetFileName(d));
        names.Sort(StringComparer.Ordinal);
        var hash = new XxHash128();
        foreach (var n in names)
            hash.Append(Encoding.UTF8.GetBytes(n + "\n"));
        return hash.GetCurrentHashAsUInt128();
    }

    // The dotnet on PATH is the one that builds, so its install wins over DOTNET_ROOT.
    static string? FindSdkDir(string? dotnet)
    {
        if (dotnet is not null)
        {
            var real = new FileInfo(dotnet).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? dotnet;
            var dir = Path.GetDirectoryName(real)!;
            // Homebrew's `dotnet` is a wrapper script in bin/ that execs libexec/dotnet.
            foreach (var candidate in new[] { Path.Combine(dir, "sdk"), Path.Combine(dir, "..", "libexec", "sdk") })
                if (Directory.Exists(candidate))
                    return Path.GetFullPath(candidate);
        }
        if (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } root
            && Directory.Exists(Path.Combine(root, "sdk")))
            return Path.Combine(root, "sdk");
        return null;
    }

    // `dotnet run` gives the app DOTNET_ROOT_<ARCH> = its own install root unless that is already set
    // non-empty (measured, SDK 10.0.115 Linux; macOS 10.0.404 sets it too); an apphost exec'd directly gets
    // nothing, and fails with "You must install .NET" when the SDK is outside the default location.
    // Null when the variable is set or the install root is unknown.
    internal static (string Name, string Value)? ApphostDotnetRoot(string? dotnet)
    {
        var name = "DOTNET_ROOT_" + RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant();
        if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } || FindSdkDir(dotnet) is not { } sdkDir)
            return null;
        return (name, Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(sdkDir))!);
    }

    // createdump ships inside each runtime. The SDK runs on the newest one installed, so that
    // runtime's createdump matches a stuck `dotnet publish`. Windows' createdump refuses a pid
    // ("The pid argument is no longer supported", 10.0.13): it only serves the runtime's own crashes.
    internal static string? FindCreatedump(string? dotnet)
    {
        if (OperatingSystem.IsWindows() || FindSdkDir(dotnet) is not { } sdkDir)
            return null;
        var shared = Path.Combine(sdkDir, "..", "shared", "Microsoft.NETCore.App");
        if (!Directory.Exists(shared))
            return null;
        var exe = OperatingSystem.IsWindows() ? "createdump.exe" : "createdump";
        string? best = null;
        Version? bestVersion = null;
        foreach (var d in Directory.EnumerateDirectories(shared))
        {
            // "10.0.0-rc.2.25502.107" sorts by its numeric part.
            if (!Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) || !File.Exists(Path.Combine(d, exe)))
                continue;
            if (bestVersion is null || v > bestVersion)
                (best, bestVersion) = (Path.GetFullPath(Path.Combine(d, exe)), v);
        }
        return best;
    }

    // The SDK keys its per-script build dir by SHA-256 of the upper-cased full path (measured, M0).
    internal static string RunfileHash(string fullPath) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath.ToUpperInvariant())));

    // The dir is named for the script stem; the apphost inside it for the assembly name.
    // Measured: macOS ~/Library/Application Support/dotnet/runfile, Windows %TEMP%\dotnet\runfile.
    internal static string RunfileApphost(string fullPath, string appName)
    {
        var stem = Path.GetFileNameWithoutExtension(fullPath);
        var root = Path.Combine(
            OperatingSystem.IsWindows() ? Path.GetTempPath() : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "dotnet", "runfile");
        var exe = OperatingSystem.IsWindows() ? appName + ".exe" : appName;
        return Path.Combine(root, $"{stem}-{RunfileHash(fullPath)}", "bin", "debug", exe);
    }
}
