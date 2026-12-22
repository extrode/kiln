# Changelog — kiln

What shipped, newest first. One entry per release, not per commit: the git log already records
every commit, and a changelog that repeats it is read by nobody.

An entry is added when `dev` merges to `main` and gets its semver tag. Work that is merged into
`dev` but not yet released belongs in `status/previous.md`, not here.

Format is [Keep a Changelog](https://keepachangelog.com/), versions are semver. Use only the
sections that apply; drop the empty ones rather than leaving them blank.

## [Unreleased]

Merged into `dev`, not yet tagged.

## [0.2.0] - 2026-12-09

Tagged `v0.2.0` and on nuget.org. Contents as listed below, as the entries were written under Unreleased before the tag.

### Added
- `Extrode.Kiln` on nuget.org: `dotnet tool install -g Extrode.Kiln`. A RID-specific tool: one
  NativeAOT package per RID (osx, linux, linux-musl, win; arm64 and x64) and a framework-dependent
  `any` fallback. `release.yml` packs each RID on its own runner (`scripts/pack-tool.sh`) and
  publishes through nuget.org trusted publishing only when every package is present.
- Package icon, `LICENSE.md` (ISL-P 1.2) and `NOTICE.md` (with ISL-OE 1.2).
- M0: repo layout, constitution, measured .NET 10 file-based app behavior
  (`docs/architecture/001-sdk-file-based-apps.md`), NativeAOT skeleton, GitHub Actions CI.
- M1: `kiln <script>` run path — content-keyed cache, jit hits exec the SDK's apphost directly,
  detached low-priority NativeAOT publish, jit-only fallback on IL trim/AOT diagnostics;
  `kiln jit`, `kiln build`.
- M2: Unix runs `execv` the script on every path, so pid, signals, exit status and TTY are the
  script's; the background publisher detaches through `kiln __publish` (no zombie). Lock waits name
  the holder after 2 s and give up after `KILN_LOCK_TIMEOUT` (default 600 s). `kiln ls`, `why`,
  `which`, `clean [--older-than N{d,h,m}]`. Windows (win-x64) verified.
- M3: migration inventory `docs/migration.md`, signed off 2026-11-05: 415 rows across the repos
  under `~/Developer`, 0 on Deno Deploy, 22 P1. 10 scripts already ported to Kiln with parity
  proven. Decision 003: Svelte web apps keep a Node-built frontend, servers move to C#.

### Fixed
- `kiln clean` deletes `locks/*.lock` (+ `.owner`), which grew by one per script path ever run.
  Build-lock takers hold `locks/.gc.lock` shared; `clean` collects only under a try of it
  exclusive, else prints "kept lock files (a build is running)".
- `kiln clean` no longer moves the entry dir of a run that is about to write its meta (the run
  failed with `DirectoryNotFoundException`): a meta-less entry younger than 60 s counts as in use.
- `kiln why` and lock waits on Windows no longer crash when the lock holder is another user's or
  an elevated process (`Win32Exception` from `Process.HasExited`).
- A script saved with a UTF-8 BOM has its `#:` directives read again; the BOM made line 1 look
  like code, so includes went unhashed and `AssemblyName` was ignored.
- A background publisher that cannot start counts as a failed publish, so later runs back off
  instead of retrying and logging on every run. An `old-*` dir still in use no longer fails the
  next publish.
- `#:` directives are read only before the script's first line of code, as the SDK does (CS9297
  after it). A `#:property AssemblyName=` line inside a later string literal no longer renames the
  predicted binary, which had failed every publish of that script.
- Windows: a native or JIT binary removed between the hit check and the exec rebuilds instead of
  crashing on `Win32Exception`. Meta and failure-record renames retry briefly on a sharing violation,
  and a failed write leaves no `*.tmp` behind.
- A background publisher that can't start is logged to `publish-errors.log` instead of failing the
  run that asked for it. A republish moves the old `native/` aside before swapping the new one in.
- `kiln ls` survives entries removed while it lists. Quoted Windows `PATH` entries find `dotnet`.
  An error while stderr is a closed pipe exits 1 instead of crashing.

---

## [0.1.0] — 2026-10-17

### Added
- (nothing yet)
