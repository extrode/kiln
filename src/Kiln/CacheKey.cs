using System.Buffers.Binary;
using System.IO.Enumeration;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using System.Text;

namespace Kiln;

// Content key for a script: everything that can change what `dotnet build/publish` produces.
// SDK version is deliberately absent (see Meta.SdkFingerprint) so native hits work without an SDK.
internal static class CacheKey
{
    const int FormatVersion = 1;

    static readonly string[] ImplicitBuildFiles =
    [
        "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "global.json",
        "NuGet.config", "nuget.config", "NuGet.Config", ".editorconfig",
    ];

    internal static string Compute(string fullPath) => Compute(fullPath, File.ReadAllBytes(fullPath));

    internal static string Compute(string fullPath, byte[] script)
    {
        var h = new XxHash128();
        Str(h, $"kiln/{FormatVersion}/{RuntimeInformation.RuntimeIdentifier}");
        Str(h, fullPath);
        Bytes(h, script);
        var dir = Path.GetDirectoryName(fullPath)!;
        foreach (var (kind, value) in Directives(script))
        {
            Str(h, kind);
            Str(h, value);
            if (kind == "include")
                HashInclude(h, dir, value);
            else if (kind == "project")
                HashProject(h, Path.GetFullPath(Path.Combine(dir, value)));
        }
        HashImplicitBuildFiles(h, dir);
        return Convert.ToHexStringLower(h.GetCurrentHash());
    }

    // `#:property AssemblyName=X` renames the apphost and the published binary (measured).
    internal static string? AssemblyName(ReadOnlySpan<byte> script)
    {
        string? name = null;
        foreach (var (kind, value) in Directives(script))
            if (kind == "property" && value.StartsWith("AssemblyName=", StringComparison.OrdinalIgnoreCase))
                name = value["AssemblyName=".Length..].Trim();
        return string.IsNullOrEmpty(name) ? null : name;
    }

    static void HashImplicitBuildFiles(XxHash128 h, string dir)
    {
        for (var d = dir; d is not null; d = Path.GetDirectoryName(d))
            foreach (var name in ImplicitBuildFiles)
            {
                var p = Path.Combine(d, name);
                if (File.Exists(p))
                    HashFile(h, p);
            }
    }

    // The SDK reads `#:` directives only before the first token (CS9297 after it; comments and other `#`
    // lines may come first, measured SDK 10.0.404), so the scan stops at the first line of code: a
    // `#:` line inside a later string literal is not a directive.
    internal static List<(string Kind, string Value)> Directives(ReadOnlySpan<byte> script)
    {
        var result = new List<(string, string)>();
        var inComment = false;
        // The SDK reads past a UTF-8 BOM; left in place it would make line 1 look like code.
        if (script.StartsWith("\uFEFF"u8))
            script = script[3..];
        while (!script.IsEmpty)
        {
            var nl = script.IndexOf((byte)'\n');
            var line = nl < 0 ? script : script[..nl];
            script = nl < 0 ? default : script[(nl + 1)..];
            line = line.Trim(" \t\r"u8);
            if (inComment || line.StartsWith("/*"u8))
            {
                if (!SkipBlockComments(ref line, ref inComment))
                    break;
                continue;
            }
            if (line.IsEmpty || line.StartsWith("//"u8) || (line[0] == (byte)'#' && !line.StartsWith("#:"u8)))
                continue;
            if (!line.StartsWith("#:"u8))
                break;
            line = line[2..];
            if (TryValue(line, "include"u8, out var value))
                result.Add(("include", value));
            else if (TryValue(line, "project"u8, out value))
                result.Add(("project", value));
            else if (TryValue(line, "property"u8, out value))
                result.Add(("property", value));
        }
        return result;
    }

    // Consumes block comments from the start of `line` (continuing one opened on an earlier line).
    // False when code follows a comment on the same line.
    static bool SkipBlockComments(ref ReadOnlySpan<byte> line, ref bool inComment)
    {
        while (true)
        {
            if (inComment)
            {
                var end = line.IndexOf("*/"u8);
                if (end < 0)
                    return true;
                line = line[(end + 2)..].TrimStart(" \t"u8);
                inComment = false;
            }
            if (line.IsEmpty || line.StartsWith("//"u8))
                return true;
            if (!line.StartsWith("/*"u8))
                return false;
            line = line[2..];
            inComment = true;
        }
    }

    static bool TryValue(ReadOnlySpan<byte> line, ReadOnlySpan<byte> name, out string value)
    {
        value = "";
        if (!line.StartsWith(name) || line.Length == name.Length || line[name.Length] is not ((byte)' ' or (byte)'\t'))
            return false;
        value = Encoding.UTF8.GetString(line[name.Length..].Trim(" \t"u8));
        return true;
    }

    static void HashInclude(XxHash128 h, string dir, string pattern)
    {
        var full = Path.GetFullPath(Path.Combine(dir, pattern));
        var wildcard = full.AsSpan().IndexOfAny('*', '?');
        if (wildcard < 0)
        {
            HashFile(h, full);
            return;
        }
        var parent = Path.GetDirectoryName(full)!;
        if (parent.AsSpan().IndexOfAny('*', '?') >= 0)
        {
            // Wildcard above the leaf (e.g. **/*.cs): hash the whole tree under the fixed prefix.
            HashTree(h, Path.GetDirectoryName(full[..wildcard])!);
            return;
        }
        if (!Directory.Exists(parent))
            return;
        var leaf = Path.GetFileName(full);
        var matches = new List<string>();
        foreach (var f in Directory.EnumerateFiles(parent))
            if (FileSystemName.MatchesSimpleExpression(leaf, Path.GetFileName(f)))
                matches.Add(f);
        matches.Sort(StringComparer.Ordinal);
        foreach (var f in matches)
            HashFile(h, f);
    }

    // Transitive ProjectReferences outside the project dir are not followed (work/todo.md).
    static void HashProject(XxHash128 h, string target)
    {
        var dir = File.Exists(target) ? Path.GetDirectoryName(target)! : target;
        HashTree(h, dir);
        HashImplicitBuildFiles(h, dir);
    }

    // Size + mtime per file rather than bytes: project trees can be large and this runs on every invocation.
    // Build output and dot-dirs (.git, .vs, .idea) churn on their own and would make every run a miss.
    static void HashTree(XxHash128 h, string root)
    {
        if (!Directory.Exists(root))
        {
            Str(h, "missing:" + root);
            return;
        }
        var entries = new FileSystemEnumerable<(string Path, long Size, long Ticks)>(
            root,
            (ref FileSystemEntry e) => (e.ToFullPath(), e.Length, e.LastWriteTimeUtc.UtcTicks),
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true })
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory,
            ShouldRecursePredicate = (ref FileSystemEntry e) =>
                e.FileName is not ("bin" or "obj" or "artifacts") && !e.FileName.StartsWith('.'),
        };
        var list = new List<(string Path, long Size, long Ticks)>(entries);
        list.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        foreach (var (path, size, ticks) in list)
        {
            Str(h, path);
            Long(h, size);
            Long(h, ticks);
        }
    }

    static void HashFile(XxHash128 h, string path)
    {
        if (!File.Exists(path))
        {
            Str(h, "missing:" + path);
            return;
        }
        Str(h, path);
        Bytes(h, File.ReadAllBytes(path));
    }

    static void Bytes(XxHash128 h, ReadOnlySpan<byte> bytes)
    {
        Long(h, bytes.Length);
        h.Append(bytes);
    }

    static void Long(XxHash128 h, long value)
    {
        Span<byte> buf = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buf, value);
        h.Append(buf);
    }

    static void Str(XxHash128 h, string s) => Bytes(h, Encoding.UTF8.GetBytes(s));
}
