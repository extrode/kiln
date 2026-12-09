# 001 — .NET 10 file-based apps: measured SDK behavior

Measured 2026-10-17 on macOS 26.6 arm64, Homebrew `dotnet` SDK **10.0.401** (runtime 10.0.12).
Probe scripts lived in `tmp/probe/` (scratch). Timings are wall clock, warm disk, single runs.

## Commands

| Command | Exists | Notes |
|---|---|---|
| `dotnet run app.cs [args]` | yes | Also `dotnet run --file app.cs`, and bare `dotnet app.cs` |
| `dotnet build app.cs` | yes | Output in the runfile dir (below), `bin/debug/` |
| `dotnet publish app.cs` | yes | **NativeAOT by default**; output `./artifacts/<name>/` next to the script unless `-o` |
| `dotnet project convert <file>` | yes | Name in the handoff is correct. Options: `-o`, `--force`, `--dry-run`, `--delete-source` |

## Directives

All of these work: `#:package Name@Ver`, `#:property K=V`, `#:sdk Name`, `#:project path.csproj`,
and **`#:include path`** (not in the handoff). `#:include` accepts globs (`#:include lib/*.cs`).
Unknown directives fail the build: `error: Unrecognized directive 'bogus'.`

`#:include` and `#:project` change detection works in `dotnet run` (editing an included file
rebuilds). Kiln's cache key must cover the same set: expand `#:include` globs itself, and for
`#:project` hash the whole project directory (conservative, per handoff).

## Where `dotnet run` builds

`~/Library/Application Support/dotnet/runfile/<name>-<sha256(UPPERCASE full path)>/`
(Linux and Windows: see their sections below). The key is the **path**, not the content. Contents:
`build-start.cache` (path), `build-success.cache` (JSON: directives, SDK + runtime version),
`csc.rsp` (the SDK calls `csc` directly for simple scripts, skipping MSBuild), `bin/debug/<name>`
(apphost) + `<name>.dll`. The SDK self-prunes this directory
(`dotnet-run-file-artifacts-metadata.json` → `LastAutomaticCleanupUtc`).

## Timings (hello world)

| Path | Time |
|---|---|
| `dotnet run` cold (first build) | 962 ms |
| `dotnet run` warm (up to date) | 204–227 ms |
| `dotnet build` warm (no-op) | 736 ms — slower than `run`'s fast up-to-date check |
| runfile apphost exec'd directly | 40 ms |
| `dotnet publish` (AOT) | 3.5 s (2.4 s for `run` with `#:package` + `#:project`) |
| AOT binary, first exec | 451 ms (macOS first-launch check) |
| AOT binary, warm | 19 ms |

AOT binary: 1.1 MB Mach-O + `.dSYM` dir. `-p:PublishAot=false -o dir` gives a normal
framework-dependent publish (1.1 s).

## Findings that change Kiln's design

1. **`dotnet run` already applies AOT defaults to file-based apps.** Reflection JSON
   (`JsonSerializer.Serialize(new { a = 1 })`) throws `Reflection-based serialization has been
   disabled` under plain `dotnet run`, not just after publish. A "jit-only" fallback does not
   rescue such a script unless it sets `#:property PublishAot=false` (verified: then it prints
   `{"a":1}`). So `#:property PublishAot=true` in the handoff's script header is redundant;
   keep it only as documentation.
2. **AOT publish with IL2xxx/IL3xxx warnings exits 0 and produces a binary that crashes**
   (rc 134). Kiln must treat trim/AOT analysis warnings as failure:
   `-p:TreatWarningsAsErrors=true` turns them into errors (ilc exits nonzero → rc 1). Record the
   warnings in `<cache>/<key>/build.log` for `kiln why`.
3. **Parallel cold `dotnet run` of the same file is unsafe.** 4 of 20 runs (5 fresh scripts × 4
   parallel) crashed with `The process cannot access the file '.../build-success.cache' because
   it is being used by another process.` Kiln's per-key lock must cover the JIT build too, not
   only the AOT publish.
4. **Shebang `#!/usr/bin/env dotnet` eats flag-like args.** `./hello.cs -c foo` printed no args
   (`-c` taken as `--configuration`); `dotnet run hello.cs -c foo` shows `dotnet run` help.
   Kiln must always call `dotnet run <file> -- <args>`. `--` is consumed once; a later literal
   `--` passes through.
5. **Publish output must be redirected.** Default publish writes `./artifacts/<name>/` beside the
   script. Kiln passes `-o <cache>/<key>/tmp-<pid>` then renames.
6. **Homebrew SDK links AOT binaries against `/opt/homebrew` dylibs** (`openssl@3`, `brotli`;
   `ld` warns about macOS-12.0 vs newer dylibs). Fine for a machine-local cache; the binaries are
   not portable to machines without those Homebrew packages. Cache key must include RID + SDK
   version (already planned).
7. **JIT-hit shortcut — adopted** (`docs/decisions/2026-10-17-001-jit-hit-execs-runfile-apphost.md`). The runfile apphost runs in 40 ms vs 205 ms for `dotnet run`.
   Kiln execs it on a jit-only hit whose key matches the last successful build, and falls back to
   `dotnet run` otherwise; the runfile dir is SDK-internal and keyed by path, so Kiln owns freshness.

## Measured in M1

- `dotnet build x.cs` cold 1035 ms vs `dotnet run` cold 1442 ms, so a miss builds then execs the apphost.
- `dotnet publish x.cs --artifacts-path <dir>` keeps intermediates out of the runfile dir, **but still
  rewrites its `build-start.cache` / `build-success.cache`** — publish and build of one path must not overlap.
- The runfile dir is keyed by the **unresolved** path: a symlinked script and its target get separate
  dirs (`sym-link.cs` vs `dirlink/sym.cs` hashed as given).
- `#:property AssemblyName=X` renames the apphost and published binary to `X`; the runfile dir keeps
  the script stem.
- `AppContext.GetData("EntryPointFilePath")` is set under JIT, `null` in the AOT binary.
- A held `FileShare.None` lock throws a plain `IOException` with HResult 35 (EWOULDBLOCK, macOS).

## Measured in M2 (exec)

- Native hit through Kiln after `execv`: 18.8 ms vs 9.0 ms for the binary alone (40-run mean, `pid.cs`).
- The exec'd script has the same fds as when run directly (`/dev/fd`: `0,1,2` native, ~23 under the JIT
  for both): nothing Kiln opens survives exec.
- .NET's first `Console` write on Unix sends `ESC[?1h ESC=` (keypad transmit) to a terminal and never
  undoes it; .NET scripts do it themselves too. Kiln writes through raw fds 1/2 so it adds none.
- A .NET script dies by SIGINT/SIGKILL (status shows the signal), so `bash` stops a loop over it.
- A child process left behind by Kiln becomes the exec'd script's child: when it exits it stays a zombie
  (`ZN <defunct>`) until the script ends — unless the script uses `Process`, after which .NET reaps
  all its children.

## Measured in M2 (Windows, wp1: Windows 11 x64, SDK 10.0.401/402)

- Runfile dir: `%TEMP%\dotnet\runfile\<stem>-<sha256(UPPERCASE full path)>\bin\debug\<name>.exe`
  (+ `<name>.dll`), same hash as macOS, different root.
- `kiln.exe` (AOT, win-x64) 2.3 MB. Native hit through Kiln (spawn + wait) 25.1 ms vs 9.6 ms for the
  binary alone (30-run mean); hello-world AOT publish done ~5 s after the first run.
- Program output ends lines with `\r\n`; tests compare normalized line endings.

## Measured on Linux (2026-12-09: Ubuntu 24.04.5 x64, SDK 10.0.115 / runtime 10.0.15)

Ubuntu's `dotnet-sdk-10.0` package (source-built, RID `ubuntu.24.04-x64`), copied to `~/.dotnet` with
`/usr/lib/dotnet` and `/etc/dotnet/install_location*` removed, to stand in for a `dotnet-install.sh`
install (`builds.dotnet.microsoft.com` was unreachable). `global.json` relaxed locally to 10.0.100.

- Runfile dir: `$XDG_DATA_HOME/dotnet/runfile/<stem>-<sha256(UPPERCASE full path)>/bin/debug/<name>`,
  `~/.local/share` when unset: `Environment.SpecialFolder.LocalApplicationData`, same hash as macOS.
  `DotnetSdk.RunfileApphost` predicts it unchanged. With that dir missing the SDK misplaces it (see lessons).
- `dotnet build x.cs -nologo` fails with MSB4025 (`x.cs` loaded as a project file); `--nologo`, `-v q`,
  `-c` are fine. Kiln passes `--nologo`.
- `dotnet run x.cs` gives the app `DOTNET_ROOT_X64=<SDK install root>`; a preset non-empty value is kept,
  an empty one replaced; `DOTNET_ROOT` is left as it is. A runfile apphost exec'd without it, SDK in
  `~/.dotnet`, no `DOTNET_ROOT`: exit 131, `You must install .NET to run this application.` (`.NET
  location: Not found`). The apphost searches `DOTNET_ROOT_X64`, `DOTNET_ROOT`,
  `/etc/dotnet/install_location_x64`, then `/usr/share/dotnet`, and skips a root that does not exist.
  Kiln now sets the variable before exec'ing a JIT apphost.
- `Environment.SetEnvironmentVariable` does not reach the native `environ` (`getenv` returns null,
  JIT and AOT), so `execv` would not pass it; Kiln uses `setenv`.
- `dotnet run --no-build x.cs -p:RunWorkingDirectory=<dir>` is ignored on 10.0.115 (the app starts in the
  Web SDK's script dir); with a build it is honored. 10.0.403 on macOS honored it under `--no-build`.

## Missing SDK

Without `dotnet` on PATH the shebang gives `env: dotnet: No such file or directory`. Kiln should
print a clear message on a miss and still serve native hits.

## Not yet measured

- Linux on a 10.0.4xx SDK (only 10.0.115 measured), and with Microsoft's own (non-source-built) Linux SDK.
- Windows: Ctrl-C isolation of the detached publisher (`CreateNewProcessGroup` + `CreateNoWindow`) — not testable over ssh.
- Official (non-Homebrew) SDK's AOT link dependencies.
- `dotnet run` behavior with stdin as a TTY (piped stdin works: read 5 bytes from `echo -n abcde`).
