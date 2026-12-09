// Unix: plain write(2) on fds 1/2. Console's first write puts the terminal in keypad-transmit mode
// (ESC[?1h ESC=), which Kiln would never undo because it execs the script instead of exiting; a
// FileStream would pwrite at its own offset and the script would overwrite Kiln's lines in a file.
return OperatingSystem.IsWindows()
    ? Kiln.Cli.Run(args, Console.Out, Console.Error)
    : Kiln.Cli.Run(args, Kiln.FdWriter.For(1), Kiln.FdWriter.For(2));
