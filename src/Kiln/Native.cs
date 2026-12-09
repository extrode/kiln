using System.Runtime.InteropServices;

namespace Kiln;

internal static unsafe partial class Native
{
    internal const int ENOENT = 2;
    const int SIGPIPE = 13;
    const nint SIG_IGN = 1;
    // >= sizeof(struct sigaction): 16 on macOS, 152 on Linux glibc. The handler is at offset 0 on both.
    const int SigactionSize = 256;

    // New session: the background publisher must not get the foreground's Ctrl-C.
    [LibraryImport("libc", EntryPoint = "setsid", SetLastError = true)]
    internal static partial int SetSid();

    // Changes the native environ that execv passes on; Environment.SetEnvironmentVariable does not
    // on Unix (measured, .NET 10.0.15 JIT and AOT).
    [LibraryImport("libc", EntryPoint = "setenv", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    internal static partial int SetEnv(string name, string value, int overwrite);

    [LibraryImport("libc", EntryPoint = "execv", SetLastError = true)]
    private static partial int Execv(byte* path, byte** argv);

    [LibraryImport("libc", EntryPoint = "sigaction")]
    private static partial int SigAction(int sig, byte* act, byte* old);

    [LibraryImport("libc", EntryPoint = "sigprocmask")]
    private static partial int SigProcMask(int how, byte* set, byte* old);

    // Replaces this process with `file`. Returns only on failure, with errno.
    internal static int Exec(string file, IReadOnlyList<string> args)
    {
        var argv = new nint[args.Count + 2];
        // Linux has realtime signals up to 64; macOS stops at 31.
        var signals = OperatingSystem.IsMacOS() ? 31 : 64;
        var saved = new byte[(signals + 1) * SigactionSize];
        var reset = new bool[signals + 1];
        try
        {
            argv[0] = Marshal.StringToCoTaskMemUTF8(file);
            for (var i = 0; i < args.Count; i++)
                argv[i + 1] = Marshal.StringToCoTaskMemUTF8(args[i]);

            // No managed allocation from here to the exec: a GC now would suspend threads with a
            // signal whose handler is about to be reset.
            fixed (byte* old = saved)
            fixed (nint* p = argv)
            {
                // Ignored dispositions and the signal mask survive exec; the .NET runtime ignores
                // SIGPIPE. Caught handlers become SIG_DFL, but macOS keeps their flags, so the
                // script's runtime would see SIGUSR1 as SA_SIGINFO with a null handler and call
                // it. Every handler but an ignore inherited from Kiln's parent is reset to a
                // plain SIG_DFL. All of it is put back if the exec fails, since Kiln carries on.
                // Everything is blocked while handlers are swapped, so a signal in between (a child's
                // SIGCHLD, a GC's SIGUSR1) waits for the restored handler instead of meeting SIG_DFL.
                var setMask = OperatingSystem.IsMacOS() ? 3 : 2; // SIG_SETMASK
                var empty = stackalloc byte[128]; // >= sizeof(sigset_t) on Linux (128) and macOS (4)
                var full = stackalloc byte[128];
                var mask = stackalloc byte[128];
                new Span<byte>(empty, 128).Clear();
                new Span<byte>(full, 128).Fill(0xff);
                SigProcMask(setMask, full, mask);
                var dfl = stackalloc byte[SigactionSize];
                new Span<byte>(dfl, SigactionSize).Clear();
                for (var s = 1; s <= signals; s++)
                {
                    var o = old + s * SigactionSize;
                    if (SigAction(s, null, o) != 0 || (*(nint*)o == SIG_IGN && s != SIGPIPE))
                        continue;
                    reset[s] = SigAction(s, dfl, null) == 0;
                }
                SigProcMask(setMask, empty, null);

                Execv((byte*)argv[0], (byte**)p);
                var errno = Marshal.GetLastPInvokeError();
                SigProcMask(setMask, full, null);
                for (var s = 1; s <= signals; s++)
                    if (reset[s])
                        SigAction(s, old + s * SigactionSize, null);
                SigProcMask(setMask, mask, null);
                return errno;
            }
        }
        finally
        {
            foreach (var a in argv)
                Marshal.FreeCoTaskMem(a);
        }
    }
}
