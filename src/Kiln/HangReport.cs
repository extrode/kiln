using System.Globalization;

namespace Kiln;

// What a stuck publish was waiting on, captured before it is killed. The one hang seen so far
// (work/todo.md) had no children and its main thread in a managed wait, and only a managed stack
// says which. dotnet-stack prints that stack as text. Without it, createdump writes a heap dump for
// `dotnet-dump analyze`. Either file sits in the cache entry, overwritten by the next hang there.
internal static class HangReport
{
    static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    // One line saying where the stacks went, for the build log.
    internal static string Write(int pid, string? dotnet, string entryDir) =>
        Stacks(pid, entryDir) ?? Dump(pid, dotnet, entryDir)
        ?? "no stacks captured: neither dotnet-stack nor createdump could read the process";

    internal static string? Stacks(int pid, string entryDir)
    {
        if (FindTool("dotnet-stack") is not { } tool)
            return null;
        var (code, output, timedOut) = Proc.Capture(tool, ["report", "-p", pid.ToString(CultureInfo.InvariantCulture)], timeout: Limit);
        if (code != 0 || timedOut)
            return null;
        var path = Path.Combine(entryDir, "hang-stacks.txt");
        File.WriteAllText(path, output);
        return $"managed stacks in {path}";
    }

    internal static string? Dump(int pid, string? dotnet, string entryDir)
    {
        if (DotnetSdk.FindCreatedump(dotnet) is not { } createdump)
            return null;
        var path = Path.Combine(entryDir, "hang.dmp");
        var (code, _, timedOut) = Proc.Capture(createdump, ["-f", path, pid.ToString(CultureInfo.InvariantCulture)], timeout: Limit);
        return code == 0 && !timedOut && File.Exists(path) ? $"heap dump in {path} (open with dotnet-dump analyze)" : null;
    }

    // PATH first, then the global tools dir, which a detached publisher's PATH often lacks.
    internal static string? FindTool(string name)
    {
        var exe = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var dirs = DotnetSdk.PathDirs(Environment.GetEnvironmentVariable("PATH"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet", "tools"));
        foreach (var dir in dirs)
            if (Path.Combine(dir, exe) is var candidate && File.Exists(candidate))
                return candidate;
        return null;
    }
}
