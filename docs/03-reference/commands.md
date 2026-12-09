# Commands

```
kiln <script.cs> [args...]
kiln build <script.cs>
kiln jit <script.cs> [args...]
kiln ls
kiln why <script.cs>
kiln clean [--older-than 30d]
kiln which <script.cs>
```

`kiln --help` or `kiln -h` prints this usage to stdout and exits 0. With no arguments kiln prints it to stderr and exits 2. A subcommand that needs a script and gets none prints it and exits 2. A script path that does not exist prints `kiln: <script>: no such file` and exits 2.

Kiln has no version flag.

## kiln script.cs [args...]

Runs the script with the arguments after it. A native binary from the cache if there is one, otherwise a JIT build, with a background publish started. The script's exit status is kiln's. See [How it works](../00-overview/how-it-works.md).

Any first argument that is not one of the subcommand names below is taken as a script path. A script named `ls.cs` is fine; one named `ls` is not.

If no .NET SDK is on `PATH` and nothing is cached, kiln prints `.NET SDK not found` and exits 127. If the exec itself fails, it exits 126.

## kiln build script.cs

Publishes the script with NativeAOT now, in the foreground, and prints the publish output. It waits for a running publish of the same script and ignores the failure backoff.

| Exit | Meaning |
|---|---|
| 0 | the native binary is in the cache |
| 1 | the script is not AOT-safe (it will run on the JIT), the publish failed, or the script changed during the publish |
| 2 | no such file |

## kiln jit script.cs [args...]

Runs the script on the JIT build and never uses the native binary or starts a publish. Useful to compare, or to run a script that is not AOT-safe without waiting on a publish.

## kiln ls

Lists the cache entries, most recently used first, with a header:

| Column | Meaning |
|---|---|
| STATE | `native`, `jit-only`, `publishing`, `stale` or `unknown` |
| SIZE | size of the entry's native binary directory, `-` if none |
| LAST USED | when the entry was last run |
| KEY | the first 12 characters of the entry's key |
| SCRIPT | the script's full path |

`stale` means the script is gone or its content changed, so the entry will not be used again; `clean` removes it. `unknown` means the entry has no readable `meta`.

## kiln why script.cs

Says in one line why the script is or is not native:

- not cached, the next run builds it;
- built with another .NET SDK, the next run rebuilds it;
- native, with the binary's path;
- jit-only, with the `IL` warnings from the publish;
- AOT publish in progress, with the publisher's pid;
- not native yet, with the end of the last publish log, and when the next retry is if a failure backoff holds.

## kiln which script.cs

Prints the path of the script's native binary and exits 0. If there is none it prints a message to stderr and exits 1.

## kiln clean [--older-than N{d,h,m}]

Removes cache entries, then prints `kiln: removed N entries (size)`. With `--older-than`, only entries last used longer ago than that. `N` is a whole number followed by `d` (days), `h` (hours) or `m` (minutes), for example `30d`, `12h`, `90m`. A bad value exits 2.

Entries in use are skipped and counted: `skipped N in use`. An entry without a `meta` file younger than 60 seconds is also counted as in use. `clean` also removes the lock files under `locks/`; if a build is running it keeps them and says `kept lock files (a build is running)`.

## Internal commands

`__publish` and `__publish-run` start the detached background publisher. Kiln runs them itself; do not call them.
