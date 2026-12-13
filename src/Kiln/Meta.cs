using System.Buffers.Binary;
using System.Text;

namespace Kiln;

internal enum EntryState : byte { Native = 1, JitOnly = 2, Publishing = 3 }

// Fixed-layout cache record, read on every run, so no JSON:
// "KILN" | u8 version | u8 state | 16B sdk fingerprint | u16 len | script path | u16 len | apphost path
// | i64 dll mtime ticks | i64 dll size. Paths are UTF-8. The file's mtime is the entry's last use.
internal sealed record Meta(EntryState State, UInt128 SdkFingerprint, string Script, string Apphost, long DllTicks, long DllSize)
{
    const byte Version = 2;
    const int HeaderSize = 4 + 1 + 1 + 16;
    static ReadOnlySpan<byte> Magic => "KILN"u8;

    internal byte[] Serialize()
    {
        var script = Encoding.UTF8.GetBytes(Script);
        var apphost = Encoding.UTF8.GetBytes(Apphost);
        var buf = new byte[HeaderSize + 2 + script.Length + 2 + apphost.Length + 16];
        Magic.CopyTo(buf);
        buf[4] = Version;
        buf[5] = (byte)State;
        BinaryPrimitives.WriteUInt128LittleEndian(buf.AsSpan(6), SdkFingerprint);
        var at = HeaderSize;
        foreach (var path in (ReadOnlySpan<byte[]>)[script, apphost])
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(at), checked((ushort)path.Length));
            path.CopyTo(buf.AsSpan(at + 2));
            at += 2 + path.Length;
        }
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(at), DllTicks);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(at + 8), DllSize);
        return buf;
    }

    internal static Meta? Parse(ReadOnlySpan<byte> buf)
    {
        if (buf.Length < HeaderSize || !buf[..4].SequenceEqual(Magic) || buf[4] != Version)
            return null;
        var state = (EntryState)buf[5];
        if (state is not (EntryState.Native or EntryState.JitOnly or EntryState.Publishing))
            return null;
        var at = HeaderSize;
        if (!TryPath(buf, ref at, out var script) || !TryPath(buf, ref at, out var apphost) || buf.Length != at + 16)
            return null;
        return new Meta(
            state,
            BinaryPrimitives.ReadUInt128LittleEndian(buf[6..]),
            script,
            apphost,
            BinaryPrimitives.ReadInt64LittleEndian(buf[at..]),
            BinaryPrimitives.ReadInt64LittleEndian(buf[(at + 8)..]));
    }

    static bool TryPath(ReadOnlySpan<byte> buf, ref int at, out string path)
    {
        path = "";
        if (buf.Length < at + 2)
            return false;
        var len = BinaryPrimitives.ReadUInt16LittleEndian(buf[at..]);
        if (buf.Length < at + 2 + len)
            return false;
        path = Encoding.UTF8.GetString(buf.Slice(at + 2, len));
        at += 2 + len;
        return true;
    }

    internal static Meta? TryRead(string path)
    {
        try { return Parse(File.ReadAllBytes(path)); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    // Marks the entry used; best effort, a read-only cache still runs.
    internal static void Touch(string path)
    {
        try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal void Write(string path) => AtomicFile.Write(path, Serialize());

    // For the run path, where `clean` may move the entry dir mid-write: see AtomicFile.WriteCreatingDir.
    internal void WriteCreatingDir(string path) => AtomicFile.WriteCreatingDir(path, Serialize());

    // Identifies one build of the runfile dll; the runfile dir is keyed by path, not content.
    internal static (long Ticks, long Size)? DllStamp(string apphost)
    {
        var dll = OperatingSystem.IsWindows() ? Path.ChangeExtension(apphost, ".dll") : apphost + ".dll";
        var info = new FileInfo(dll);
        return info.Exists ? (info.LastWriteTimeUtc.Ticks, info.Length) : null;
    }
}
