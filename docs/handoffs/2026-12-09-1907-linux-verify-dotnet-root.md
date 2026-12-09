# Brief (ccc): Linux verification + DOTNET_ROOT for the JIT apphost

**Branch:** `fix/linux-dotnet-root`, off `dev`. Push that branch only; do not merge, do not touch `dev` or `main`.

## Goal
kiln has only been measured on macOS and Windows. Run it on Linux, measure the two layout facts the
code assumes, and fix the apphost `DOTNET_ROOT` gap described below.

1. **Suite on Linux.** Run the whole test suite, `HangTests` included (on macOS they open a password
   dialog; Linux has none). Fix any Linux-only failure in the code under test, not by skipping the test.
   If a failure needs a design call, leave it and report it.
2. **Runfile layout.** `src/Kiln/DotnetSdk.cs` `RunfileApphost` predicts the SDK's per-script build dir as
   `Environment.SpecialFolder.LocalApplicationData/dotnet/runfile/<stem>-<sha256(upper(path))>/bin/debug/<app>`.
   This was measured on macOS and Windows only. Check it on Linux: after `dotnet build hello.cs`, find the real
   apphost (`find / -path '*dotnet/runfile*' -name hello 2>/dev/null`). If the prediction is wrong, fix
   `RunfileApphost` for Linux. A wrong prediction silently sends every run down the slow
   `dotnet run --no-build` fallback.
   Record the measured fact in `docs/architecture/001-sdk-file-based-apps.md`.
3. **DOTNET_ROOT gap (suspected bug).** Measured on macOS, SDK 10.0.404: `dotnet run app.cs` sets
   `DOTNET_ROOT_<ARCH>` (e.g. `DOTNET_ROOT_ARM64`) to its own install root for the app, even when
   `DOTNET_ROOT` is already set. Kiln's JIT path (`src/Kiln/Runner.cs` `Launch` → `src/Kiln/Native.cs`
   `Exec`, an `execv`) execs the SDK's apphost directly and sets nothing. So when the SDK is installed in a
   non-default location without `DOTNET_ROOT` (`dotnet-install.sh` into `~/.dotnet`, the usual CI and Linux
   setup), the apphost should fail with "You must install .NET". It may also pick a different runtime than
   the SDK that built it.
   - Reproduce first: install the SDK with `dotnet-install.sh --channel 10.0` into `~/.dotnet`, put it on
     PATH, unset `DOTNET_ROOT*`, run `kiln hello.cs` twice (the second run is a JIT hit if the native
     publish hasn't finished; `KILN_TRACE=1` prints `kiln: jit`), or run `kiln jit hello.cs`.
   - Fix if reproduced: before exec'ing a **JIT apphost** (not the native binary, not `dotnet` itself), set
     `DOTNET_ROOT_<ARCH>` to the SDK's install root (the dir holding the resolved `dotnet` muxer, see
     `DotnetSdk.FindSdkDir`) unless that variable is already set. Check whether `dotnet run` overrides a
     preset `DOTNET_ROOT_<ARCH>`, and match what it does. `execv` passes the native `environ`, and on
     Unix `Environment.SetEnvironmentVariable` is believed not to change it. Verify that; if true, set it
     through a `setenv` `LibraryImport` in `Native.cs` (AOT-safe, no reflection) or switch to `execve` with
     an explicit envp. Windows uses `Proc.Exec` (`ProcessStartInfo.Environment`); set it there too.
   - If it does not reproduce, change no code and report why (the measured apphost lookup).

## How
1. Read `AGENTS.md`, `docs/constitution.md` (NativeAOT, no new NuGet deps, AOT-safe), `docs/lessons/for-ai.md`,
   `docs/architecture/001-sdk-file-based-apps.md`.
2. The SDK: `global.json` pins 10.0.401 with `rollForward: latestFeature`. If the box has no .NET 10 SDK,
   install it with `dotnet-install.sh --channel 10.0` (into `~/.dotnet`; that is also the repro for step 3).
3. Tests: `dotnet test` (Microsoft.Testing.Platform). To see assertion text for a failure:
   `tests/Kiln.Tests/bin/Debug/net10.0/Kiln.Tests -class Kiln.Tests.<Class>`. Add tests for each fix in
   `tests/Kiln.Tests/` (`ExecTests.cs` / `RunIntegrationTests.cs` show how kiln is run end to end).
   Break-check each new test: revert the fix with a change that alters the file's length, see the test
   fail, restore with `git checkout --`.
4. Never guess names (APIs, env vars, flags): if unsure, say so in the report.
5. `work/todo.md`: one line per thing found and not fixed. `docs/lessons/for-ai.md`: one line per Linux gotcha.
   Commit per working step (conventional prefix, no AI attribution), push the branch.

## Report (last message)
Linux distro + SDK version, test counts before/after (pass/fail/skip), the measured runfile path, whether the
DOTNET_ROOT bug reproduced (exact error text) and the fix, break-check results, anything left open.
