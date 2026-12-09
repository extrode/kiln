using System.Diagnostics;

namespace Kiln;

// Exclusive cross-process lock: FileShare.None is enforced with flock on Unix, so a lock dies with
// its holder and is never stale. What can still hang a run is a live holder that is wedged (a stuck
// build) or slow (a first AOT publish): Acquire says who it waits for and gives up eventually.
//
// Build locks (<cache>/locks/<sha>.lock) are also collected by `clean`. Deleting a lock file is only
// safe when nobody holds or waits on it: a waiter that already opened the old file would get it while
// a newcomer locks a new file at the same path. So every build-lock taker holds `locks/.gc.lock`
// shared for as long as it holds or waits, and `clean` deletes lock files only under a try of it
// exclusive. Unix: .NET maps FileShare.None to flock(LOCK_EX) and any other share to LOCK_SH
// (measured on Linux, SDK 10.0.405). Windows: share modes, and shared openers only read.
internal static class FileLock
{
    const string GcName = ".gc.lock";

    static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    // A held lock surfaces as a plain IOException carrying EWOULDBLOCK (macOS 35, Linux 11) or a
    // Windows sharing/lock violation. Anything else (read-only dir, disk full) is a real error.
    static bool IsHeld(IOException e) =>
        e.GetType() == typeof(IOException)
        && e.HResult is 35 or 11 or unchecked((int)0x80070020) or unchecked((int)0x80070021);

    // The holder's identity sits beside the lock (the lock file itself can't be read while held) and
    // is removed before release, so it names a current holder or nobody.
    static string OwnerPath(string path) => path + ".owner";

    // `role` says what the holder is doing, e.g. "background publish of x.cs". Never the command
    // line: script arguments can be secrets, and the owner file is readable by others.
    internal static Held? TryAcquire(string path, string role) => TryAcquire(path, role, gc: null);

    static Held? TryAcquire(string path, string role, FileStream? gc)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        FileStream stream;
        try { stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException e) when (IsHeld(e)) { return null; }
        try { File.WriteAllText(OwnerPath(path), $"{Environment.ProcessId}\n{role}\n{DateTime.UtcNow:O}\n"); }
        catch (Exception) { /* only feeds messages; the lock is what matters */ }
        return new Held(path, stream, gc);
    }

    // `gc`: the shared hold on locks/.gc.lock, let go after the lock itself.
    internal sealed class Held(string path, FileStream stream, FileStream? gc = null) : IDisposable
    {
        public void Dispose()
        {
            try { File.Delete(OwnerPath(path)); }
            catch (Exception) { /* a stale owner file only misleads a message */ }
            stream.Dispose();
            gc?.Dispose();
        }
    }

    // A build lock, taken only through these two so `clean` can collect lock files (see top).
    internal static Held? TryAcquireBuild(string path, string role)
    {
        if (TryOpenGc(path, exclusive: false) is not { } gc)
            return null;
        try { return TryAcquire(path, role, gc) ?? Release(gc); }
        catch { gc.Dispose(); throw; }
    }

    internal static Held AcquireBuild(string path, string role, string what, TextWriter? waiting, TimeSpan? timeout = null)
    {
        var limit = timeout ?? Timeout();
        var started = Stopwatch.StartNew();
        // Held exclusive only by `clean` while it deletes files, so this wait is milliseconds.
        FileStream? gc;
        while ((gc = TryOpenGc(path, exclusive: false)) is null)
        {
            if (started.Elapsed >= limit)
                throw new IOException($"gave up after {limit.TotalSeconds:0}s waiting for kiln clean to finish with {GcPath(path)}");
            Thread.Sleep(50);
        }
        try { return Acquire(path, role, what, waiting, limit, gc); }
        catch { gc.Dispose(); throw; }
    }

    static Held? Release(FileStream gc)
    {
        gc.Dispose();
        return null;
    }

    static string GcPath(string buildLock) => Path.Combine(Path.GetDirectoryName(buildLock)!, GcName);

    static FileStream? TryOpenGc(string buildLock, bool exclusive)
    {
        var path = GcPath(buildLock);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            return exclusive
                ? new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)
                : new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite);
        }
        catch (IOException e) when (IsHeld(e)) { return null; }
    }

    // Deletes every build lock file (+ owner) in `locksDir`. All of them, not just those of removed
    // entries: under the exclusive .gc.lock none is held or waited on, and a lock file costs nothing
    // to recreate, while mapping a lock to its entry needs the entry's meta, which may be missing.
    // Null: a build holds or waits on a lock, so nothing was deleted.
    internal static int? CollectBuildLocks(string locksDir)
    {
        if (!Directory.Exists(locksDir))
            return 0;
        using var gc = TryOpenGc(Path.Combine(locksDir, GcName), exclusive: true);
        if (gc is null)
            return null;
        var removed = 0;
        foreach (var file in Directory.GetFiles(locksDir))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith(GcName, StringComparison.Ordinal)
                || !(name.EndsWith(".lock", StringComparison.Ordinal) || name.EndsWith(".lock.owner", StringComparison.Ordinal)))
                continue;
            try
            {
                File.Delete(file);
                if (name.EndsWith(".lock", StringComparison.Ordinal))
                    removed++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }

    // Waits for the lock; after Patience, tells `waiting` once who holds it. Throws IOException
    // after `timeout` (default: KILN_LOCK_TIMEOUT seconds, else 600), which the CLI reports as exit 1.
    internal static Held Acquire(string path, string role, string what, TextWriter? waiting, TimeSpan? timeout = null) =>
        Acquire(path, role, what, waiting, timeout ?? Timeout(), gc: null);

    static Held Acquire(string path, string role, string what, TextWriter? waiting, TimeSpan limit, FileStream? gc)
    {
        var started = Stopwatch.StartNew();
        var told = false;
        while (true)
        {
            if (TryAcquire(path, role, gc) is { } held)
                return held;
            if (!told && started.Elapsed >= Patience)
            {
                waiting?.WriteLine($"kiln: waiting for {what} ({Owner(path)})");
                told = true;
            }
            if (started.Elapsed >= limit)
                throw new IOException(
                    $"gave up after {limit.TotalSeconds:0}s waiting for {what} ({Owner(path)}); set KILN_LOCK_TIMEOUT to wait longer");
            Thread.Sleep(50);
        }
    }

    static TimeSpan Timeout() =>
        int.TryParse(Environment.GetEnvironmentVariable("KILN_LOCK_TIMEOUT"), out var s) && s >= 0
            ? TimeSpan.FromSeconds(s)
            : TimeSpan.FromMinutes(10);

    // Pid of a running holder per the owner file, without touching the lock (taking it to look
    // would make a publisher starting meanwhile skip its work).
    internal static int? HolderPid(string path) =>
        ReadOwner(path) is [var pid, ..] && int.TryParse(pid, out var n) && IsRunning(n) ? n : null;

    static string[] ReadOwner(string path)
    {
        try { return File.ReadAllLines(OwnerPath(path)); }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    internal static string Owner(string path)
    {
        var lines = ReadOwner(path);
        if (lines.Length < 3 || HolderPid(path) is not { } pid)
            return "holder unknown";
        var since = DateTime.TryParse(lines[2], null, System.Globalization.DateTimeStyles.RoundtripKind, out var t)
            ? $", since {t.ToLocalTime():HH:mm:ss}"
            : "";
        return $"held by pid {pid}: {lines[1]}{since}";
    }

    // Win32Exception: Windows denies access to another user's or an elevated process. It exists,
    // so it counts as running.
    static bool IsRunning(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }
    }
}
