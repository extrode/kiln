namespace Kiln;

// Temp file + rename, so a reader sees the old bytes or the new ones. Windows refuses to replace a
// file another process has open without delete sharing (a run reading or touching meta at that
// moment), so the rename is retried there briefly. A write that still fails leaves no temp behind.
internal static class AtomicFile
{
    const int Attempts = 10;
    static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(20);

    internal static void Write(string path, byte[] bytes)
    {
        var tmp = $"{path}.{Environment.ProcessId}.tmp";
        try
        {
            File.WriteAllBytes(tmp, bytes);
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
}
