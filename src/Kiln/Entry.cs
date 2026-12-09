namespace Kiln;

// Paths for one cache entry: <root>/<key>/{meta,build.log,publish.lock,publish-failures,native/}.
// The build lock is per script path, because the SDK's runfile dir is keyed by path.
internal sealed record Entry(string Root, string Key, string Script, string AppName)
{
    internal string Dir => Path.Combine(Root, Key);
    internal string MetaPath => Path.Combine(Dir, "meta");
    internal string BuildLogPath => Path.Combine(Dir, "build.log");
    internal string PublishLockPath => Path.Combine(Dir, "publish.lock");
    internal string PublishFailuresPath => Path.Combine(Dir, "publish-failures");
    internal string NativeDir => Path.Combine(Dir, "native");
    internal string NativeBinary => Path.Combine(NativeDir, AppName + (OperatingSystem.IsWindows() ? ".exe" : ""));
    internal string RunfileApphost => DotnetSdk.RunfileApphost(Script, AppName);
    internal string BuildLockPath => Path.Combine(Root, "locks", DotnetSdk.RunfileHash(Script) + ".lock");

    internal static Entry For(string fullPath) => For(CacheDir.Resolve(), fullPath);

    internal static Entry For(string root, string fullPath)
    {
        var bytes = File.ReadAllBytes(fullPath);
        return new(root, CacheKey.Compute(fullPath, bytes), fullPath,
            CacheKey.AssemblyName(bytes) ?? Path.GetFileNameWithoutExtension(fullPath));
    }
}
