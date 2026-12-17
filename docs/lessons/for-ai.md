# Lessons Learned — for AI agents

READ THIS BEFORE STARTING WORK on this repo. Concrete, mistake-preventing facts an agent needs so
it does not repeat a past error. Distinct from docs/constitution.md (binding rules) — these are
hard-won gotchas.

When you (an agent) learn something that would have saved you a mistake — a build flag, a
non-obvious dependency, a trap in the codebase — APPEND it here (one terse imperative line) so the
next agent doesn't hit it. Keep entries true; delete stale ones.

- Fresh repo: pre-commit refuses the root commit on `main`; make it once with `GIT_ALLOW_PROTECTED=1 git commit --allow-empty -m "chore: initial empty commit"`, then branch `dev`.
- File-based apps: always `dotnet run app.cs -- args` (flag-like args get eaten otherwise); never run the same cold script in parallel without a lock (`build-success.cache` race).
- AOT publish of a `.cs` file exits 0 despite IL2026/IL3050 and the binary crashes at runtime; publish with `-p:TreatWarningsAsErrors=true`.
- Tests run on Microsoft.Testing.Platform (`global.json` `test.runner`); xunit.v3 4.x refuses VSTest on SDK 10. Filter by trait: `dotnet test -- --filter-trait "Law=L001"` (exit 8 = zero tests ran).
- Scripts under this repo inherit its `Directory.Build.props` (`TreatWarningsAsErrors`): test fixtures write an empty `<Project />` props at their root (`tests/Kiln.Tests/TestDir.cs`).
- A shebang must stay on line 1 of a file-based app; a directive above it is a compile error.
- Kiln integration tests that start a background publish must wait for it (`WaitForState`) before the fixture dir is deleted.
- Mutation tests: `if (true) return …;` fails the build (CS0162 unreachable + TreatWarningsAsErrors); use a condition the compiler can't fold, e.g. `|| Environment.ProcessId > 0`.
- A .NET script that uses `Process` reaps every child it has, so zombie checks must run `ps` from outside the script.
- Windows checks: `ssh wp1` (PowerShell, SDK 10.0.401/402, VS for AOT). Ship code by `git bundle` + `scp`, never a push; `scripts/wp1-sync.sh '<pwsh cmd>'` does both and runs the command.
- MTP filters of different kinds AND together (`--filter-class X --filter-method Y` runs nothing → exit 8); in zsh pass each flag and value as separate words.
- MTP's `dotnet test` output hides assertion text for failures here; run `tests/Kiln.Tests/bin/Debug/net10.0/Kiln.Tests -class <Class>` (xunit native flags) to see the exception.
- .NET 10 `TimeSpan.FromDays(int)` etc. throw `ArgumentOutOfRangeException` on overflow, not `OverflowException`.
- Don't `git stash -u` over a `git mv` whose old path was re-created untracked: the pop fails ("already exists, no checkout") and leaves the stash; dry-run cleanup scripts after the merge to `dev` instead of switching branches.
- `#:sdk Microsoft.NET.Sdk.Web` makes `dotnet run app.cs` start the app in the script's directory, not the caller's; `#:property RunWorkingDirectory=$(MSBuildStartupDirectory)` restores it. Under Kiln's exec paths the cwd is kept, so this only shows under `dotnet run`.
- `s.Split('/', '\\', StringSplitOptions.RemoveEmptyEntries)` binds `'\\'` as the `int count` overload: it never splits on backslash, which only breaks on Windows. Use `Split(['/', '\\'], ...)`.
- A bash `&` background job has SIGINT ignored, and the ignore survives exec: `kill -INT` on it proves nothing. Test Ctrl-C with `(trap - INT; exec cmd) &` or SIGTERM.
- On wp1 the ssh shell is PowerShell and expands `$x` inside the command: write a `.ps1`, `scp` it, run `powershell -NoProfile -ExecutionPolicy Bypass -File x.ps1`.
- Port parity recipe (first used on extrode.com): compare test-name lists; a mutation table applied to a scratch copy, failing-name sets diffed per mutation (plus negative controls); a curl matrix against both servers on the same root. Harnesses in `~/Developer/extrode.com/extrode.com/tmp/{mut,srv}/`.
- The Write tool turns `\uXXXX` in content into the literal character; U+2028/U+2029 inside a C# char or string literal is then a line break (CS1010). After writing C# with escapes, grep for non-ASCII and re-escape with a script.
- A script that needs its own location (`import.meta.url`, `__file__`): `static string ScriptPath([CallerFilePath] string p = "") => p;` gives the source path under `dotnet run`, Kiln JIT and Kiln native (the cache key includes the full path, so a moved repo recompiles).
- `System.Uri` is not the WHATWG URL parser: it reads `//x` as a host and re-escapes a stray `%`. To match `new URL(...).pathname`, remove dot segments (`.`, `%2e`, `..`, `.%2e`) by hand on `RawTarget`.
- Kestrel answers a request whose path holds `%00` with 400 before the handler runs; no handler can match another server's answer there.
- Python parity in C#: Python `\s`/`strip()` include `\x1c`-`\x1f` (.NET's don't); Python `\w`/`\b` is `isalnum()` (letters + all numbers, no combining marks) and `re.I` folds `ſ` to `s`; `len`/slices count code points; `open()` translates `\r\n` and `\r`; `html.unescape` needs the full HTML5 table, not `WebUtility.HtmlDecode`. Spell each out, then prove with a mutation table + differential fuzz.
- A Kiln background `dotnet publish` can hang at 0% CPU (seen 2026-10-17, also in the test suite's `zombie.cs` runs), and later runs of that path wait on its build lock. Harnesses that run a script hundreds of times: `kiln build <script>` first (foreground publish worked every time), then run. `MSBUILDDISABLENODEREUSE=1` did not help. See work/todo.md.
- Break-the-code checks restore with `git checkout --`, which also wipes uncommitted work in that file. Confirm the commit landed (`git log -1`, clean `git status`) before the first break: a chained `git commit && break...` whose line fails to parse never commits, and the restore then reverts the feature. And never pipe a break script into `head`: SIGPIPE stops it before its restore runs.
- macOS `execve` resets caught handlers to SIG_DFL but keeps their SA_SIGINFO bit. A .NET child chains its GC-suspension handler (SIGUSR1) to that "previous" action and jumps to address 0: exit 139, only with a second running thread, only when exec'd from a .NET process. Probes that read sigaction from inside a .NET child see their own runtime's handlers, never the inherited state; reproduce with a GC.Collect loop beside a busy thread instead.
- wp1 over ssh: use plain `ssh wp1` (as `scripts/wp1-sync.sh` does). On 2026-11-05 calls with `-o BatchMode=yes -o ConnectTimeout=10` got `Connection reset by 192.168.1.32 port 22` three times while plain `ssh wp1` worked at once; retry plain before calling wp1 down. Later that day plain `ssh wp1` reset too, after key exchange and before auth (`ssh -v`): that is wp1's sshd, not the client options; restarting sshd is Sy's.
- macOS: a test that attaches to a process (`dotnet-stack`, `createdump`) opens a "Developer Tools Access" password dialog on Sy's screen. Tell Sy before running HangTests.
- `dotnet run --no-build app.cs -p:RunWorkingDirectory=<dir>` overrides the Web SDK's cwd without a rebuild (SDK 10.0.403); MSBuild unescapes `%XX` in a `-p` value, so escape `%` as `%25` (`;` and `,` pass through raw).
- To force Kiln's `dotnet run --no-build` fallback in a test, name the assembly with an MSBuild expression (`#:property AssemblyName=$(MSBuildProjectName)x`): Kiln can't predict the apphost path, so no meta is written and every run takes the fallback.
- NativeAOT stack traces name methods (`at Inner.Boom() + 0x30`) from metadata in the binary; deleting the publish's `.dSYM` changes nothing in them (measured macOS, SDK 10.0.403).
- Linux: `SIG_BLOCK` is 0 (macOS 1), `SIG_SETMASK` 2 (macOS 3). glibc's `sigaction` copies a 128-byte `sa_mask` of which the kernel fills 8; the other 120 bytes are stack garbage, so compare handler, first 8 mask bytes and flags (offsets 0-16, 136-140), never the raw struct. glibc also adds `SA_RESTORER` (0x04000000) and a restorer pointer to every action it sets, so a restored never-touched SIG_DFL differs from the original: mask that bit, skip the restorer.
- SDK 10.0.115 treats `dotnet build x.cs -nologo` (single dash) as loading `x.cs` as a project (MSB4025); pass `--nologo`.
- On Unix `Environment.SetEnvironmentVariable` changes only the managed copy; `execv` and P/Invoke `getenv` see the native environ. Use `setenv` (`Native.SetEnv`) before an exec.
- A JIT apphost (kiln's Debug build, the test host, runfile apphosts) started outside `dotnet` needs `DOTNET_ROOT` when the SDK isn't in a default/registered location: export `DOTNET_ROOT` before running `tests/Kiln.Tests/bin/Debug/net10.0/Kiln.Tests` directly.
- Linux SDK 10.0.115 with `$XDG_DATA_HOME` (or `~/.local/share`) missing: `dotnet build x.cs` puts the runfile dir beside the script, `dotnet run x.cs` fails (CS2011, no `csc.rsp`), and Kiln's first run fails too (its `dotnet build` exits nonzero); the second works because restore created the dir. SDK behavior, not Kiln's; `mkdir -p ~/.local/share` on fresh CI users.
- Root Linux containers: permission tests (a 0500 dir that "can't" be deleted) fail as root; skip them with `Assert.SkipWhen(geteuid() == 0, ...)` as `PublisherTests` does.
- A build lock (`locks/<sha>.lock`) is taken only via `FileLock.AcquireBuild`/`TryAcquireBuild`, which hold `locks/.gc.lock` shared; a raw `TryAcquire` on one is invisible to `clean`, which may delete the file under you. Tests that fake a holder with raw `TryAcquire` must not run `clean` meanwhile.
- .NET on Linux: `FileShare.None` is `flock(LOCK_EX)`, any other share `LOCK_SH`; read `/proc/locks` (`FLOCK ADVISORY READ|WRITE`) to see which you got (SDK 10.0.405).
- Cloud sandbox without .NET: `dot.net`/`builds.dotnet.microsoft.com` are blocked and Ubuntu's `dotnet-sdk-10.0` is 10.0.1xx (global.json wants 10.0.401+). `dpkg-deb -x` the Debian 12 debs from `packages.microsoft.com/debian/12/prod/pool/main` (`dotnet-sdk-10.0` + its `*-10.0` runtime/pack deps + `dotnet-host`) into `~/.dotnet`.
- Homebrew's `dotnet` (`/opt/homebrew/bin`, SDK 11 only since 2026-11-25) is ahead of `/usr/local/share/dotnet` on Sy's PATH, so `dotnet build` here fails on `global.json` 10.0.401: prefix `PATH=/usr/local/share/dotnet:$PATH`.
- `#:` directives count only before the first token (CS9297 after it); comments, blank lines and other `#` lines may precede them (measured SDK 10.0.404). `CacheKey.Directives` follows that.
- `dotnet run app.cs` sets `DOTNET_ROOT_<ARCH>` (e.g. `DOTNET_ROOT_ARM64`) to its install root for the app, even when `DOTNET_ROOT` is set (measured SDK 10.0.404); Kiln sets it before exec'ing a JIT apphost (`DotnetSdk.ApphostDotnetRoot`).
- `File.Move(src, dst)` whose source dir was moved or deleted throws `FileNotFoundException` (naming `src`), not `DirectoryNotFoundException`; a retry for a vanished dir must catch both (Linux, SDK 10.0.405).
