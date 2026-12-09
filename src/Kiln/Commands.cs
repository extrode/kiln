namespace Kiln;

// Cache management: ls, why, which, clean. None of these are on the run path.
internal static class Commands
{
    internal static int Ls(TextWriter stdout)
    {
        var root = CacheDir.Resolve();
        var rows = new List<(DateTime Used, string Line)>();
        foreach (var dir in Entries(root))
        {
            var key = Path.GetFileName(dir);
            var metaPath = Path.Combine(dir, "meta");
            var meta = Meta.TryRead(metaPath);
            // A missing path reads as 1601-01-01 rather than throwing, so an entry cleaned meanwhile lists, not fails.
            var used = File.Exists(metaPath) ? File.GetLastWriteTime(metaPath) : Directory.GetLastWriteTime(dir);
            var native = Path.Combine(dir, "native");
            var size = Directory.Exists(native) ? Human(DirSize(native)) : "-";
            rows.Add((used, $"{Describe(meta, key),-10} {size,7}  {used:yyyy-MM-dd HH:mm}  {key[..12]}  {meta?.Script ?? "?"}"));
        }
        if (rows.Count > 0)
            stdout.WriteLine($"{"STATE",-10} {"SIZE",7}  {"LAST USED",-16}  {"KEY",-12}  SCRIPT");
        foreach (var (_, line) in rows.OrderByDescending(r => r.Used))
            stdout.WriteLine(line);
        return 0;
    }

    // Stale: the script is gone, unreadable, or now hashes to another key (edited); `clean` reclaims it.
    internal static string Describe(Meta? meta, string key)
    {
        if (meta is null)
            return "unknown";
        try
        {
            if (!File.Exists(meta.Script) || CacheKey.Compute(meta.Script) != key)
                return "stale";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "stale";
        }
        return meta.State switch
        {
            EntryState.Native => "native",
            EntryState.JitOnly => "jit-only",
            _ => "publishing",
        };
    }

    internal static int Why(string script, TextWriter stdout, TextWriter stderr)
    {
        if (Resolve(script, stderr) is not { } entry)
            return 2;
        var meta = Meta.TryRead(entry.MetaPath);
        var sdk = DotnetSdk.Fingerprint(DotnetSdk.FindDotnet());
        if (meta is null)
            stdout.WriteLine($"{script}: not cached; the next run builds it");
        else if (!Runner.SdkMatches(meta, sdk))
            stdout.WriteLine($"{script}: built with another .NET SDK; the next run rebuilds it");
        else if (meta.State == EntryState.Native)
            stdout.WriteLine(File.Exists(entry.NativeBinary)
                ? $"{script}: native ({entry.NativeBinary})"
                : $"{script}: native binary is missing; {NextPublish(script, entry, "republishes")}");
        else if (meta.State == EntryState.JitOnly)
        {
            stdout.WriteLine($"{script}: jit-only; the AOT publish reported:");
            foreach (var line in IlLines(entry.BuildLogPath))
                stdout.WriteLine($"  {line}");
        }
        else
        {
            if (FileLock.HolderPid(entry.PublishLockPath) is { } pid)
                stdout.WriteLine($"{script}: AOT publish in progress (pid {pid})");
            else if (File.Exists(entry.BuildLogPath))
            {
                // The log may predate the current state (e.g. an SDK change reset it), so no verdict.
                stdout.WriteLine($"{script}: not native yet; {NextPublish(script, entry)}. The last publish log ends:");
                foreach (var line in File.ReadLines(entry.BuildLogPath).TakeLast(20))
                    stdout.WriteLine($"  {line}");
            }
            else
                stdout.WriteLine($"{script}: not native yet; {NextPublish(script, entry)}");
        }
        return 0;
    }

    // While a publish-failure backoff holds, the next run does not publish.
    static string NextPublish(string script, Entry entry, string verb = "publishes")
    {
        var at = DateTime.UtcNow;
        if (PublishFailures.TryRead(entry.PublishFailuresPath) is not { } f || !f.Holds(at))
            return $"the next run {verb} it";
        var due = new DateTime(f.LastTicks, DateTimeKind.Utc) + PublishFailures.Delay(f.Count);
        var left = due - at;
        var when = left < TimeSpan.FromHours(1) ? $"in {Math.Ceiling(left.TotalMinutes):0}m" : $"{due:u}";
        return $"the last {f.Count} publish{(f.Count == 1 ? "" : "es")} failed; the next run retries {when}, or `kiln build {script}` publishes now";
    }

    // One line per distinct diagnostic: MSBuild repeats each warning in its summary.
    static IEnumerable<string> IlLines(string buildLog)
    {
        if (!File.Exists(buildLog))
            return ["(no build log)"];
        return File.ReadLines(buildLog)
            .Where(l => l.Contains("warning IL", StringComparison.Ordinal) || l.Contains("error IL", StringComparison.Ordinal))
            .Select(l => l.Trim())
            .Distinct();
    }

    internal static int Which(string script, TextWriter stdout, TextWriter stderr)
    {
        if (Resolve(script, stderr) is not { } entry)
            return 2;
        var meta = Meta.TryRead(entry.MetaPath);
        if (Runner.IsNativeHit(meta, entry, DotnetSdk.Fingerprint(DotnetSdk.FindDotnet())))
        {
            stdout.WriteLine(entry.NativeBinary);
            return 0;
        }
        stderr.WriteLine($"kiln: {script} has no native binary (see kiln why {script})");
        return 1;
    }

    internal static int Clean(string[] args, TextWriter stdout, TextWriter stderr)
    {
        TimeSpan? olderThan = null;
        if (args is ["--older-than", var spec])
        {
            if (ParseAge(spec) is not { } age)
            {
                stderr.WriteLine($"kiln: bad age '{spec}'; use e.g. 30d, 12h, 90m");
                return 2;
            }
            olderThan = age;
        }
        else if (args.Length > 0)
        {
            stderr.WriteLine(Cli.Usage);
            return 2;
        }

        var root = CacheDir.Resolve();
        if (!Directory.Exists(root))
        {
            stdout.WriteLine("kiln: removed 0 entries");
            return 0;
        }
        foreach (var trash in Directory.EnumerateDirectories(root, ".trash-*"))
            TryDelete(trash);

        var now = DateTime.UtcNow;
        var cutoff = olderThan is { } span && span < now - DateTime.MinValue ? now - span : DateTime.MinValue;
        int removed = 0, busy = 0;
        var buildLocks = Path.Combine(root, "locks");
        long bytes = 0;
        foreach (var dir in Entries(root))
        {
            var metaPath = Path.Combine(dir, "meta");
            var used = File.Exists(metaPath) ? File.GetLastWriteTimeUtc(metaPath) : Directory.GetLastWriteTimeUtc(dir);
            if (olderThan is not null && used > cutoff)
                continue;
            // Held across the rename: the publish lock keeps publishers out of this entry, the
            // script's build lock keeps a run from writing its meta into it. Meta is read under the
            // publish lock, since publishers write it under that lock.
            using var publishing = FileLock.TryAcquire(Path.Combine(dir, "publish.lock"), "kiln clean");
            var meta = publishing is null ? null : Meta.TryRead(metaPath);
            using var building = publishing is null || meta is null
                ? null
                : FileLock.TryAcquireBuild(Path.Combine(buildLocks, DotnetSdk.RunfileHash(meta.Script) + ".lock"), "kiln clean");
            // With no meta there is no script, so no build lock to take: a run that just made this
            // dir may be about to write its meta. `used` was read before our lock files touched the
            // dir, so it is the dir's own age.
            if (publishing is null
                || (meta is not null && building is null)
                || (meta is null && now - used < MetaGrace))
            {
                busy++;
                continue;
            }
            var size = DirSize(dir);
            // Rename first: a concurrent run then sees the whole entry or none of it.
            var trash = Path.Combine(root, $".trash-{Environment.ProcessId}-{Path.GetFileName(dir)}");
            // Windows won't rename a directory with an open file in it, our lock included. That same
            // rule fails the move if a publisher opens the lock after we let go.
            if (OperatingSystem.IsWindows())
                publishing.Dispose();
            try { Directory.Move(dir, trash); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                busy++;
                continue;
            }
            publishing.Dispose();
            TryDelete(trash);
            removed++;
            bytes += size;
        }
        var locksKept = FileLock.CollectBuildLocks(buildLocks) is null;
        stdout.WriteLine($"kiln: removed {removed} entries ({Human(bytes)})"
            + (locksKept ? ", kept lock files (a build is running)" : "")
            + (busy > 0 ? $", skipped {busy} in use" : ""));
        return 0;
    }

    // A run writes meta right after making the entry dir (no build in between), so a meta-less dir
    // a minute old is not a run in progress; the margin is for a stalled machine and clock skew on
    // network disks. A meta-less entry left by a failed publish is then reclaimed a minute later.
    static readonly TimeSpan MetaGrace = TimeSpan.FromSeconds(60);

    internal static TimeSpan? ParseAge(string spec)
    {
        if (spec.Length < 2 || !int.TryParse(spec.AsSpan(0, spec.Length - 1), out var n) || n < 0)
            return null;
        try
        {
            return spec[^1] switch
            {
                'd' => TimeSpan.FromDays(n),
                'h' => TimeSpan.FromHours(n),
                'm' => TimeSpan.FromMinutes(n),
                _ => null,
            };
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    static Entry? Resolve(string script, TextWriter stderr)
    {
        var full = Path.GetFullPath(script);
        if (File.Exists(full))
            return Entry.For(full);
        stderr.WriteLine($"kiln: {script}: no such file");
        return null;
    }

    // Entry dirs are named by their 32-hex-digit key; `locks/` and `.trash-*` are not entries.
    static IEnumerable<string> Entries(string root) =>
        Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Where(d => Path.GetFileName(d) is { Length: 32 } n && n.All(char.IsAsciiHexDigitLower))
            : [];

    // A publish or `clean` can move files out from under the walk; what's gone counts as nothing.
    internal static long DirSize(string dir)
    {
        long total = 0;
        try
        {
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*",
                         new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 }))
            {
                try { total += f.Length; }
                catch (IOException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return total;
    }

    static string Human(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.0} K",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:0.0} M",
        _ => $"{bytes / 1024.0 / 1024 / 1024:0.0} G",
    };

    static void TryDelete(string dir)
    {
        try { Directory.Delete(dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
