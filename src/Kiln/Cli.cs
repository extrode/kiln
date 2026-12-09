namespace Kiln;

internal static class Cli
{
    internal const string Usage = """
        usage: kiln <script.cs> [args...]
               kiln build <script.cs>
               kiln jit <script.cs> [args...]
               kiln ls
               kiln why <script.cs>
               kiln clean [--older-than 30d]
               kiln which <script.cs>
        """;

    internal static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        try { return Dispatch(args, stdout, stderr); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The error may be stderr itself (closed pipe): then there is nowhere to say it.
            try { stderr.WriteLine($"kiln: {e.Message}"); }
            catch (IOException) { }
            return 1;
        }
    }

    static int Dispatch(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            (args.Length == 0 ? stderr : stdout).WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        switch (args[0])
        {
            case "jit" or "build" or "why" or "which" or "__publish" or "__publish-run" when args.Length < 2:
                stderr.WriteLine(Usage);
                return 2;
            case "jit":
                return Runner.Run(args[1], args[2..], forceJit: true, stderr);
            case "build":
                return Build(args[1], stderr);
            case "__publish":
                return Publisher.Detach(args[1]);
            case "__publish-run":
                return Publisher.RunDetached(args[1]);
            case "ls":
                return Commands.Ls(stdout);
            case "why":
                return Commands.Why(args[1], stdout, stderr);
            case "which":
                return Commands.Which(args[1], stdout, stderr);
            case "clean":
                return Commands.Clean(args[1..], stdout, stderr);
            default:
                return Runner.Run(args[0], args[1..], forceJit: false, stderr);
        }
    }

    static int Build(string script, TextWriter stderr)
    {
        var full = Path.GetFullPath(script);
        if (!File.Exists(full))
        {
            stderr.WriteLine($"kiln: {script}: no such file");
            return 2;
        }
        switch (Publisher.Publish(full, stderr, wait: true))
        {
            case PublishResult.Native:
                return 0;
            case PublishResult.JitOnly:
                stderr.WriteLine($"kiln: {script} is not AOT-safe; it will run on the JIT (see IL warnings above)");
                return 1;
            case PublishResult.Skipped:
                stderr.WriteLine($"kiln: {script} changed during the publish; run kiln build again");
                return 1;
            default:
                stderr.WriteLine($"kiln: publishing {script} failed (see output above)");
                return 1;
        }
    }
}
