namespace Kiln;

// Temp file + rename, so a reader sees the old bytes or the new ones. Windows refuses to replace a
// file another process has open without delete sharing (a run reading or touching meta at that
// moment), so the rename is retried there briefly. A write that still fails leaves no temp behind.
internal static class AtomicFile
{
    const int Attempts = 10;
    static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(20);

    // `beforeRename` lets a test move the dir between the temp write and the rename.
    internal static void Write(string path, byte[] bytes, Action? beforeRename = null)
    {
        var tmp = $"{path}.{Environment.ProcessId}.tmp";
        try
        {
            File.WriteAllBytes(tmp, bytes);
            beforeRename?.Invoke();
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(tmp, path, overwrite: true);
                    return;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException
                    && OperatingSystem.IsWindows() && attempt < Attempts)
                {
                    Thread.Sleep(Pause);
                }
            }
        }
        catch
        {
            try { File.Delete(tmp); }
            catch (Exception) { /* the original error is the one to report */ }
            throw;
        }
    }

    // Creates the parent dir first. `clean` may move a meta-less dir away (e.g. one a failed publish
    // left) before the temp write (DirectoryNotFoundException) or between it and the rename (the temp
    // left with the dir: FileNotFoundException). Either way it retries once in a new dir, which
    // `clean` leaves alone because a young meta-less dir is skipped.
    internal static void WriteCreatingDir(string path, byte[] bytes, Action? beforeRename = null)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        try { Write(path, bytes, beforeRename); }
        catch (Exception e) when (e is DirectoryNotFoundException or FileNotFoundException)
        {
            Directory.CreateDirectory(dir);
            Write(path, bytes);
        }
    }
}
