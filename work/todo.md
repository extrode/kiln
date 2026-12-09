# Todo — kiln

The unscheduled backlog: everything known to be worth doing that nobody has committed to a date.
Items enter here from anywhere (a review comment, an out-of-scope note, a bug found in passing)
and leave by being promoted into `status/next.md` or dropped with a reason.

Keep it honest rather than tidy. A backlog that only contains things someone intends to do is a
wish list; the value is in recording the ones nobody has got to yet.

## Now-ish

Small, clear, and could be picked up without a design decision.

- Linux as root: `PublisherTests.CleanupThatCannotDeleteDoesNotThrow` fails (root ignores the dir
  mode, so the delete succeeds); `NativeExecTests.FailedExecLeavesSignalStateAsItWas` also failed
  there, likely the SA_RESTORER diff fixed 2026-12-09. Both failed before the clean-lock-gc change too (cloud container, SDK 10.0.405, 2026-12-09).
- `FileLock.IsRunning` treating `Win32Exception` as running (2026-12-09) has no test: it needs a
  process Windows denies access to. Check on wp1 with another user's or an elevated process.
- `release.yml`: a re-run for a moved tag rebuilds and `--skip-duplicate` keeps what an earlier
  failed run already pushed, so one version can mix RID packages from two commits, silently.
- Integration tests hit their 2-minute waits under full-suite load on this Mac (2026-12-09:
  `JitAfterBuildKeepsNative`, `FailedPublishBacksOffThenRetries`; each passed alone).
- `HangTests` attach tests now skip under Yama `ptrace_scope` != 0 (non-root) and on macOS outside
  `_developer` (2026-12-09), and on macOS under GitHub Actions, where createdump hangs 2 min past
  both checks (cause not found). Unverified: whether createdump can dump kiln's NativeAOT process
  on Linux at all (never seen to pass there; ubuntu-latest has ptrace_scope 1).
- Branch pushes to the public `extrode/kiln` trigger no workflow runs (tag pushes do); cause not
  found (2026-12-09). `ci.yml` has `workflow_dispatch` as the workaround.
- Linux `FinishedPublisherIsNotTheScriptsZombie` failed in CI before billing blocked runs; cause
  not found (2026-12-09).
- Review d240db79..34e5d8d0 (2026-12-09), open:
  - `Runner.cs:77` retry catches only `DirectoryNotFoundException`; `clean` moving the entry dir
    between `AtomicFile.Write`'s temp write and `File.Move` throws `FileNotFoundException`, run exits 1.
  - `Commands.cs:166` clean treats an unreadable meta as meta-less and skips the build-lock check.
  - `FileLock.cs:67` `AcquireBuild` spends `limit` on `.gc.lock` then `limit` again: worst case 2x
    `KILN_LOCK_TIMEOUT`, and the gc wait prints no "waiting for" line.
  - `Publisher.cs:181` a leftover undeletable `old-<pid>` plus pid reuse makes `Directory.Move` throw.
  - `DotnetSdk.cs:71` `DOTNET_ROOT_<ARCH>` uses kiln's arch, not the apphost's (osx-x64 kiln under
    Rosetta on an arm64 SDK); `FindSdkDir` runs twice per JIT hit.
  - `boomerang-mirror.yml` uses `StrictHostKeyChecking=accept-new`; pin GitHub's host key instead.

## Later

Real, but needs a decision, a dependency, or more information first. Say which.

- Needs a design call: SDK 10.0.115 (Ubuntu's `dotnet-sdk-10.0`) ignores `-p:RunWorkingDirectory` under
  `dotnet run --no-build` (works with a build), so `RunIntegrationTests.FallbackRunKeepsTheCallersCwd`
  fails there: the fallback runs a Web SDK script in its own dir. Fallback without `--no-build`, or accept on 1xx.
- Needs a 10.0.4xx SDK on Linux: `builds.dotnet.microsoft.com` was blocked in the 2026-12-09 session, so
  the Linux run used Ubuntu's 10.0.115 with `global.json` relaxed locally. Re-run the suite on the pinned band.

- Needs Sy: wp1's sshd resets every connection from the Mac after key exchange
  (OpenSSH_for_Windows_9.5, 2026-11-05, plain `ssh wp1` too); Sy pulls on wp1 by hand meanwhile
  (at `7f30bd6`). Restart sshd (`Restart-Service sshd`; log: `Get-WinEvent -LogName OpenSSH/Operational -MaxEvents 20`).
- Native symbol removal drops `*.dbg` (Linux) and `*.pdb` (Windows) by pattern only; what a publish
  writes there was not measured. Same for the `-p:RunWorkingDirectory` fallback fix on Windows.
- The fallback's `-p:RunWorkingDirectory=<cwd>` also overrides a script's own
  `#:property RunWorkingDirectory` (the exec paths ignore it too). Decide whether to honour it.

- Needs Sy: `docs/migration.md` rows with Target `keep` that use Node (CliSite `watch.mjs`, bench compare
  tools, engine-spike refs, husk node-reference, learning-arabic `build-site.sh`) contradict
  `docs/constitution.md` "No Node"; exempt them in Governance or port them. (review 0b12b37..c1c094a;
  Sy 2026-11-05: leave for now)
- M7: kept cleanup scripts call `deno run -A ~/.claude/tools/worker.js` (flotilla `flotilla-decoupling-s2-s3.ps1`,
  `flotilla-s5a.ps1`, `flotilla-s5b.ps1`; ghosthive `try-live-check.ps1`); they break once Deno is gone unless
  `~/.claude` tooling moves first or they are retired. (review 80c0aaa..1c53406)
- Needs Sy: `extrode.com/jaunty-audit` history rewrite (`scripts/history-rewrite/`, `docs/migration.md` `ask Sy`) says
  "Likely done, so retire"; not verified done, so not retired. (review 80c0aaa..1c53406)
- M7 blockers outside decision 003: `extrode.com/flotilla` Deno tenant build kind installs Deno on tenant
  VMs (drop or replace it); `goosemongoose.com/defs.to` worker tests run on `deno test` (pick a runner).

- Plan option B of decision 003: rebuild the Svelte frontends (the "separate migration" rows
  decision 003 covers) without a JS toolchain. Needs a choice
  of replacement (Blazor, server-rendered C#, plain HTML) before any app is ported.

- `#:project`: transitive `ProjectReference`s outside the project dir are not hashed, so an edit
  there can serve a stale native binary (constitution: invalidate conservatively). Needs csproj
  parsing; decide how deep. (M1 review)
- JIT hit execs the runfile apphost without the build lock; another kiln rebuilding the same path
  can replace the dll mid-load. Needs a read lock or copying the apphost dir into the cache. (M1 review)
- `DOTNET_SYSTEM_IO_DISABLEFILELOCKING=1` silently turns `FileShare.None` locks off. Needs explicit
  `flock` P/Invoke or a startup check. (M1 review)
- `AppContext.GetData("EntryPointFilePath")` is set under JIT but null in the AOT binary, so
  scripts that locate themselves behave differently once native. Needs a way to inject it at publish.
- Needs a decision: a `dotnet` on PATH that is a version-manager shim (asdf, mise, nix) with no
  `sdk/` beside it and no `DOTNET_ROOT` gives a null SDK fingerprint, and null means "trust what was
  built", so an SDK upgrade never rebuilds. Hashing `dotnet --list-sdks` costs a process per run
  (hit-path target < 20 ms). (audit 2026-12-09)
- Floating `#:package X@*` versions are not part of the key; a new package version won't rebuild.
- Background publish holds the per-path build lock (publish rewrites the SDK's runfile caches), so
  edit + rerun during a publish waits for it. Avoidable only by publishing from a copy of the script.
- Publish hang, cause unknown. A `dotnet publish` hung 32 min at 0% CPU (main thread waiting on
  MSBuild, reused `/nodeReuse:true` nodes alive); every foreground run of that path queued behind the
  build lock it held. (jaunty-site port) Since `7b91653` a publish past `KILN_PUBLISH_TIMEOUT` (default
  10 min) is stopped, its stacks go to `<entry>/hang-stacks.txt` (dotnet-stack) or `hang.dmp`
  (createdump), and a line to `publish-errors.log`. Still open: `-nodeReuse:false` /
  `--disable-build-servers`, once a captured stack says whether reused nodes are involved.
  Investigated 2026-10-17, cause not found: no hang in 98 repro runs plus 7 full test-suite runs
  (15 fresh scripts edited mid-publish with foreground runs between, 10 rounds of 6 at once, 10 with
  the script or the cache moved mid-publish, 12 copies of jaunty's check-variant.cs with an include
  edited mid-publish; 4 reused MSBuild nodes alive for the later runs). The one hung process (pid 20699) had no children and no sockets, only pipes; main
  thread in a managed `WaitOne`, MSBuild's logging pump idle. A native `sample` can't show which wait.
  Next time it hangs: read `hang-stacks.txt` in the entry `publish-errors.log` names.
- `CacheKey.Directives` (src/Kiln/CacheKey.cs): `#if false … #endif` disabled text before the
  directives counts as code and ends the scan; Roslyn treats it as trivia, so later `#:include`
  lines would go unhashed. Measure the SDK before changing (review of fix/audit-2026-12-09).
- Windows, unmeasured: `Directory.Move(NativeDir, old-<pid>)` in `Publisher.PublishLocked` may
  fail while `native\x.exe` runs, as the old recursive delete did. Needs a Windows run.

## Dropped

Not doing, with the reason. Kept so the same idea does not get re-raised every quarter.

- (nothing yet)
