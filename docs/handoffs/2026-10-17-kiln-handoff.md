# HANDOFF — Kiln + migrating all scripts and tools to C#

> Working name: **Kiln**. Scripts go in soft (JIT, instant iteration) and come out fired (NativeAOT, instant start). Name settled: `kiln`, published as `cskiln` where `kiln` is taken (`docs/decisions/2026-10-17-002-name-kiln-package-cskiln.md`).
>
> This document is the full context for Claude Code. Read it end to end before writing code.

## 1. Why this exists

- **Deno is ending:** the Deno team joined Cloudflare (announced 9 Oct 2026). The runtime gets about one more year of bug and security fixes (until about Oct 2027), then development stops. **Deno Deploy shuts down after six months (around Apr 2027).**
- **Hard constraint: no Node, no Bun, no Deno.**
- Everything moves to C# / .NET 10:
  - **Deno tools and services** (long-lived, deployed, or performance-relevant) → **C# NativeAOT apps**.
  - **Scripts** (ad-hoc automation, glue, one-off tasks) → **C# file-based scripts** (`app.cs`), run through **Kiln**.
- Browser TypeScript is **not** part of this. It's handled by the separate **Pare** project (TS type stripper).
- The Svelte + Deno BFF web app is **not** part of this either. It's being replaced by the HTMX + Alpine + ASP.NET Core NativeAOT stack, a separate migration. Only flag it in the inventory.

## 2. What Kiln is (and isn't)

Kiln is a **thin launcher on top of .NET 10 file-based apps** (`dotnet run app.cs`). It is **not** a new language or runtime, and it reuses everything that exists:

| Reused as-is | Kiln adds |
|---|---|
| `dotnet run app.cs`, `#:package`, `#:sdk`, `#:property`, `#:project`, `#:include` directives, shebangs | A **content-addressed cache of NativeAOT binaries** |
| NuGet | **Background AOT publishing** so the second run onward starts natively |
| `dotnet publish -p:PublishAot=true` | Automatic **JIT fallback** when a script isn't AOT-safe |
| | Cache management commands |

### Run flow

```
kiln script.cs [args]          (or a shebang: #!/usr/bin/env kiln)
 1. key = hash(script bytes + all #: directives + included/referenced files + SDK version + RID)
 2. cache hit, native binary  → exec it directly (target: < 20 ms total overhead)
 3. cache hit, "jit-only"     → dotnet run script.cs -- [args]
 4. cache miss                → dotnet run script.cs -- [args]  (foreground, under the per-key lock)
                                and in the background: dotnet publish -p:TreatWarningsAsErrors=true -o <tmp> → cache
                                (on AOT failure or any IL2xxx/IL3xxx warning: record jit-only + the reason)
```

### Commands

```
kiln <script.cs> [args...]     run (default)
kiln build <script.cs>         AOT-publish now, in the foreground; show errors
kiln jit <script.cs> [args]    force the JIT path (debugging)
kiln ls                        list cached scripts: path, key, native|jit-only, size, last used
kiln why <script.cs>           why is it jit-only? (show recorded AOT/trim warnings)
kiln clean [--older-than 30d]  prune the cache
kiln which <script.cs>         print the cached binary path
```

### Requirements

- Kiln itself: **.NET 10, NativeAOT, zero third-party runtime dependencies**, single binary.
- Hot path (cache hit) must be **allocation-light and fast**: hash with `XxHash128` (System.IO.Hashing), read only what's needed, and no JSON parsing on the hit path (use a tiny binary metadata record or a fixed-layout file).
- **Unix: replace the process with `execve`** (P/Invoke) on a native hit, so signals, exit codes, stdin/stdout, and TTY behave exactly like the script binary. **Windows:** spawn, forward stdio, and propagate the exit code.
- Cache dir: `$XDG_CACHE_HOME/kiln` or `~/.cache/kiln` (Linux), `~/Library/Caches/kiln` (macOS), `%LOCALAPPDATA%\kiln` (Windows).
- **Concurrency:** a per-key lock file so parallel invocations don't double-publish or read half-written binaries. Write to a temp path and rename atomically.
- Background publish must outlive the foreground run: detach it, log to `<cache>/<key>/build.log`, and use low priority (`nice`).
- Cache invalidation must include `#:project` references and any files they pull in. If dependency tracking is uncertain, **invalidate conservatively**.
- Clear errors when the `dotnet` SDK is missing (Kiln needs the SDK for misses; native hits don't).

### Out of scope

- No REPL (maybe later).
- No custom directive syntax. Only what the SDK supports.
- No Python bridge yet. CSnakes is a future option for scripts that need Python libraries, and those are inherently jit-only.

> **SDK corrections (2026-10-17, see `docs/architecture/001-sdk-file-based-apps.md`):** `#:include`
> exists and takes globs; `dotnet run` itself applies AOT defaults (reflection JSON is off even under
> JIT); AOT publish with trim warnings exits 0 but the binary crashes; parallel cold `dotnet run` of one
> file races; flag-like args need `--`.

## 3. Migration: inventory first

### 3.1 Find everything

Sy will point Claude Code at the repos and directories that hold scripts and tools. Search for:

- Deno: `deno.json`, `deno.jsonc`, `deno.lock`, `*.ts` / `*.js` with `Deno.` usage, `jsr:` or `npm:` imports, `#!/usr/bin/env -S deno` shebangs, `deno task` entries.
- Deno Deploy: `deployctl` usage, Deploy config, GitHub Actions deploying to Deploy. **Highest priority.**
- Other scripts: `*.sh`, `*.py`, `*.ps1`, Makefile targets with real logic, CI steps with inline scripts.
- Scheduled jobs: crontab, systemd timers, `Deno.cron`, CI schedules.

### 3.2 Produce `docs/migration.md`

One row per item:

| Item | Location | Kind | Target | Deps (Deno/npm/jsr/system) | Callers / schedule | Priority | Status |
|---|---|---|---|---|---|---|---|

- **Kind:** Deno tool/service, Deno script, Deno Deploy app, bash, Python, other.
- **Target:** `NativeAOT app` or `C# script (Kiln)` (see rules below).
- **Priority:** P0 = on Deno Deploy (6-month deadline); P1 = Deno runtime, run often or in prod; P2 = everything else.
- **Status:** todo / ported / verified / switched / old removed.

**Stop after the inventory and get Sy's sign-off** before porting anything.

### 3.3 Classification rules

| → **NativeAOT app** (its own project, `PublishAot=true`) | → **C# script via Kiln** (single `.cs` file) |
|---|---|
| Long-running: servers, daemons, bots, watchers | Runs and exits |
| Deployed somewhere, or called by other systems | Run by Sy or by CI |
| Multiple files or real internal structure | Fits in one file (~500 lines or fewer) |
| Performance or startup time matters in production | Glue, automation, data munging |
| Needs tests | Verified by running it |

When unsure, pick the script. A script graduates to an app with `dotnet project convert app.cs` (the .NET 10 SDK command; verify the exact name).

Trivial shell one-liners (e.g. a wrapper that only runs `git pull && make`) → **list them and ask Sy**. Don't port automatically.

## 4. Porting rules

### 4.1 Per-item workflow

1. **Capture current behavior:** arguments, env vars, inputs, outputs, exit codes, side effects. Where possible, record **golden outputs** by running the original on sample inputs.
2. Port.
3. **Verify parity:** run both on the same inputs and diff outputs and exit codes. Note intentional differences in `docs/migration.md`.
4. **Switch callers** (cron, CI, systemd, docs, shell aliases).
5. Remove the Deno version **only after Sy confirms**.

### 4.2 Code rules (both targets)

- **AOT-safe by default, scripts included**, so Kiln can fire them:
  - `System.Text.Json` with **source-generated** `JsonSerializerContext` only. No reflection serialization.
  - No `dynamic`, no `Assembly.Load`, no reflection-based DI scanning.
  - Prefer NuGet packages that declare trim/AOT compatibility. Check before adding.
- **Performance-first:** spans, pooled buffers, `IAsyncEnumerable` streaming, no LINQ in hot loops, no regex where a span scan works (when regex is needed, use `[GeneratedRegex]`).
- Scripts stay readable. Being one file is the point, so don't over-architect them.
- Arguments: `System.CommandLine` (AOT-compatible) for apps and complex scripts; plain `args` parsing for trivial scripts.
- Every script starts with a shebang and directives:

```csharp
#!/usr/bin/env kiln
#:property PublishAot=true   # redundant: file-based apps default to it; kept as a marker
#:package Some.Package@1.2.3

// one-line description of what this does
```

### 4.3 Deno → .NET mapping

| Deno / JS | .NET |
|---|---|
| `Deno.args` | `args` |
| `Deno.env.get("X")` | `Environment.GetEnvironmentVariable("X")` |
| `Deno.exit(n)` | `return n;` from top-level code, or `Environment.Exit(n)` |
| `Deno.readTextFile` / `writeTextFile` | `File.ReadAllTextAsync` / `WriteAllTextAsync` (or streams for large files) |
| `Deno.readDir`, `walk` (`@std/fs`) | `Directory.EnumerateFileSystemEntries`, `EnumerationOptions { RecurseSubdirectories = true }` |
| `@std/path` | `System.IO.Path` |
| `fetch` | `HttpClient` (one static instance) |
| `Deno.serve` | ASP.NET Core `WebApplication.CreateSlimBuilder` + minimal APIs (AOT) |
| `Deno.Command` | `System.Diagnostics.Process` (or CliWrap if it's AOT-safe; check) |
| `Deno.cron` | systemd timer + a Kiln script, or `BackgroundService` + `PeriodicTimer` inside an app |
| Deno KV | SQLite through JauntyQ (Sy's micro-ORM; **not** Dapper or Dapper.AOT) |
| `@std/cli` `parseArgs` | `System.CommandLine` |
| `JSON.parse` / `stringify` | `System.Text.Json` + source-gen context |
| `@std/csv` | `Sep` or a hand-rolled span parser |
| `@std/dotenv` | Small helper, or `Microsoft.Extensions.Configuration` in apps |
| `crypto.subtle`, `@std/crypto` | `System.Security.Cryptography` |
| `setTimeout` / `setInterval` | `Task.Delay` / `PeriodicTimer` |
| npm package X | Find an AOT-safe NuGet equivalent. If none exists, reimplement the needed subset. **List these in `docs/migration.md` for Sy to review.** |

### 4.4 Deployment (NativeAOT apps)

- Target infrastructure: **Hetzner + Incus/LXC**. Publish `linux-x64` (and `linux-arm64` where needed), run under systemd.
- Deno Deploy apps (P0): port, deploy to Hetzner/Incus, switch DNS, then decommission Deploy. Do this well before the shutdown date.

## 5. Repo layout

```
kiln/
├─ src/Kiln/                 # the launcher (NativeAOT)
├─ tests/Kiln.Tests/         # cache keying, invalidation, locking, fallback, exec behavior
├─ scripts/                  # migrated C# scripts (or keep each script next to its project; decide in M2)
├─ docs/migration.md         # inventory + status (§3.2)
├─ docs/handoffs/            # this file + dated session handoffs (replaces PROGRESS.md)
└─ work/                     # tasklist, status window (done / current / next), todo
```

> 2026-10-17: originally `MIGRATION.md`, `PROGRESS.md`, `HANDOFF.md` at the root. Moved to fit Sy's
> standard repo layout (root holds only README/AGENTS/CHANGELOG/CLAUDE).

Migrated NativeAOT apps live in their own repos/projects unless Sy says otherwise.

## 6. Milestones

| # | Milestone | Done when | Est. |
|---|---|---|---|
| M0 | Repo, CI, `work/status/`; confirm .NET 10 file-based app features in the installed SDK (directives, shebang, `dotnet project convert`) | Notes on actual SDK behavior recorded | 1 day |
| M1 | Kiln: run, cache key, JIT path, background AOT publish, jit-only fallback | Second run of a hello-world script execs natively | 3–5 days |
| M2 | Kiln: locking, atomic writes, `execve`, `ls`/`why`/`clean`/`build`/`which`, Windows path | Tests green; parallel invocations safe | 3–5 days |
| M3 | Inventory → `docs/migration.md` | **Sy signs off** | 1–2 days |
| M4 | P0: Deno Deploy apps → NativeAOT on Hetzner/Incus | Live, DNS switched, Deploy decommissioned | depends on inventory |
| M5 | P1: Deno tools/services → NativeAOT; Deno scripts → Kiln | Parity verified, callers switched | depends on inventory |
| M6 | P2: remaining Deno, bash, and Python scripts → Kiln | Same as M5 | depends on inventory |
| M7 | Remove Deno from all machines, CI images, and docs | `deno` is not installed anywhere | 1 day |

## 7. Working agreements for Claude Code

- One milestone per session. Each session: update `work/status/` and write a dated handoff in `docs/handoffs/` (done, next, open questions).
- **Never delete an original script or tool** without Sy's explicit confirmation.
- Ask before adding any NuGet dependency to Kiln. In migrated items, prefer the BCL, then AOT-safe packages.
- Keep explanations in commits, PRs, and summaries short and to the point.
- If something here turns out to be wrong (SDK directive names, command names), fix this file and log it in the session handoff.

## 8. Cloud environment setup

```bash
curl -sSL https://dot.net/v1/dotnet-install.sh -o dotnet-install.sh
bash dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet"
export PATH="$HOME/.dotnet:$PATH"
dotnet --info
```

NativeAOT on Linux needs `clang` and `zlib1g-dev`. Install them if AOT publish fails.

**Note:** the cloud container can only see repos connected to the session. For the inventory (M3), Sy must connect or clone every repo that holds scripts. Scripts that live only on Sy's machines (e.g. in `~/bin` or the M1 Mini) must be pushed to a repo first.
