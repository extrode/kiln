# Constitution — kiln

Binding project rules. Changing one is a deliberate governance act: record change + date + why
under Governance. Source: `docs/handoffs/2026-10-17-kiln-handoff.md`.

Status: draft · Last reviewed: 2026-11-05

## Stack constraints
- No Node, no Bun, no Deno — not as a runtime, not as a build tool, not in CI.
- .NET 10. Kiln itself is NativeAOT, single binary, zero third-party runtime dependencies.
- Ask Sy before adding any NuGet dependency to Kiln. Migrated items: BCL first, then AOT-safe packages.
- AOT-safe by default, scripts included: `System.Text.Json` source-gen only, no `dynamic`,
  no `Assembly.Load`, no reflection-based DI scanning. Regex only via `[GeneratedRegex]`.
- Data access: JauntyQ (not Dapper / Dapper.AOT).

## Architecture invariants
- Kiln is a thin launcher over `dotnet run app.cs`. No custom directive syntax, no new language, no REPL.
- Cache-hit path: `XxHash128`, no JSON parsing, allocation-light, target < 20 ms overhead.
- Unix native hit replaces the process via `execve`. Windows spawns, forwards stdio, propagates exit code.
- Cache writes are temp-path + atomic rename under a per-key lock.
- When dependency tracking is uncertain, invalidate the cache.

## Migration
- Inventory (M3) needs Sy's sign-off before any porting.
- Never delete an original script or tool without Sy's explicit confirmation.
- Trivial shell one-liners: list and ask, don't port.

## Testing
- Kiln: tests for cache keying, invalidation, locking, fallback, exec behavior.
- Ported items: parity verified against the original (outputs + exit codes).

## Governance
- Supersedes ad-hoc practices. To change a rule: record the change + date + why, right here.
- 2026-10-17 (Sy, in session; recorded here 2026-11-05): "Never delete an original without explicit
  confirmation" is narrowed for ports. Once parity is proven, the port removes the original with
  `git rm` and reports it; no per-port confirmation. Why: Sy asked why the per-port question kept
  coming after every answer was yes. Supersedes the confirmation step in the 2026-10-17 handoff and
  plans. Untracked files still go in a cleanup script. (The 2026-11-05 approval of the 10 ports was
  about the inventory sign-off, not this rule.)
- 2026-11-05 (Sy, decision 003): "No Node" is relaxed for one case. Svelte frontends of migrated
  web apps may build on Node (as a build tool only, CI included) until option B replaces them.
  Why: rewriting the frontends now costs months per app; Deno is the runtime that must go.
  Kiln itself and every ported script or service stay Node-free.
- 2026-11-05 (Sy, inventory group rules): exception to "every ported script stays Node-free" above.
  Browser bundling done with `deno bundle` (view `src/ui`, epass.io `addon`) moves to a Node bundler,
  as a build tool only (CI included). Why: the output is browser JS; a C# port would not
  bundle it, and Deno must go.
