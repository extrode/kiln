using System.Buffers.Binary;

namespace Kiln;

// Consecutive failed publishes of one entry, so a publish that keeps failing (offline restore, full
// disk) is not restarted by every run. "<entry>/publish-failures": i32 count | i64 UTC ticks of the
// last failure. Missing or unreadable means no backoff.
internal readonly record struct PublishFailures(int Count, long LastTicks)
{
    const int Size = 4 + 8;
    static readonly TimeSpan First = TimeSpan.FromMinutes(1);
    static readonly TimeSpan Cap = TimeSpan.FromDays(1);

    // 1 min after the first failure, doubling per failure, capped at a day.
    internal static TimeSpan Delay(int count)
    {
        if (count <= 0)
            return TimeSpan.Zero;
        var delay = First;
        for (var i = 1; i < count && delay < Cap; i++)
            delay *= 2;
        return delay < Cap ? delay : Cap;
    }

    // A last failure in the future (clock moved back) holds nothing, so a bad clock can't stop publishing.
    internal bool Holds(DateTime nowUtc)
    {
        var elapsed = nowUtc.Ticks - LastTicks;
        return elapsed >= 0 && elapsed < Delay(Count).Ticks;
    }

    internal static PublishFailures? Parse(ReadOnlySpan<byte> buf)
    {
        if (buf.Length != Size)
            return null;
        var count = BinaryPrimitives.ReadInt32LittleEndian(buf);
        var ticks = BinaryPrimitives.ReadInt64LittleEndian(buf[4..]);
        return count > 0 && ticks >= 0 && ticks <= DateTime.MaxValue.Ticks ? new(count, ticks) : null;
    }

    internal byte[] Serialize()
    {
        var buf = new byte[Size];
        BinaryPrimitives.WriteInt32LittleEndian(buf, Count);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(4), LastTicks);
        return buf;
    }

    internal static PublishFailures? TryRead(string path)
    {
        try { return Parse(File.ReadAllBytes(path)); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal void Write(string path) => AtomicFile.Write(path, Serialize());

    // Failed adds one; Native or JitOnly clears the count. Skipped (lost the lock race to another
    // publisher) says nothing, so it keeps the count; clearing it would reset the doubling whenever
    // two runs overlap. Best effort: a lost record only means an earlier retry.
    internal static void Record(string path, PublishResult result, DateTime nowUtc)
    {
        try
        {
            if (result == PublishResult.Skipped)
                return;
            if (result != PublishResult.Failed)
                File.Delete(path);
            else if (TryRead(path) is { } last)
                new PublishFailures(last.Count == int.MaxValue ? last.Count : last.Count + 1, nowUtc.Ticks).Write(path);
            else
                new PublishFailures(1, nowUtc.Ticks).Write(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
