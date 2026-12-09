# 003 — Svelte web apps: C# servers now, JS-free frontends later

Date: 2026-11-05 · Status: accepted (Sy)

## Decision
The rows marked "separate migration" in `docs/migration.md` that are Svelte apps whose build or
server runs on Deno get **option A now**: each server/BFF moves to C# (NativeAOT), and each
frontend build moves from Deno to Node. M7 means "no Deno", not "no JavaScript".

**Option B is the long-term target:** frontends rebuilt without Svelte or a JS toolchain. It gets
its own plan before any app is rewritten (`work/todo.md`).

Three of the "separate migration" rows are not such apps:
- `extrode.com/flotilla` "Deno tenant build kind" installs `/usr/local/bin/deno` on tenant VMs. It
  needs its own removal (drop or replace the build kind) for M7 to hold.
- `extrode.com/ghosthive.com` schema-designer prototype has no Deno BFF and already builds with npm. No
  work under this decision.
- `goosemongoose.com/defs.to` "worker tests" run Cloudflare Worker JS under `deno test`. They need
  a non-Deno test runner for M7 to hold.

## Options weighed
- **A, JS frontend + C# server:** Svelte keeps working and servers become native binaries. Node
  stays installed, but only as a build tool.
- **B, rewrite frontends without Svelte:** no JS runtime anywhere. Months per app, high risk.
- **C, keep Deno for these apps:** no work now. Deno runtime fixes end ~Oct 2027, so this means an
  unpatched runtime in production. Rejected.

## Consequences
- The `view/src/ui` and `epass.io/addon` bundlers (not Svelte apps) move to Node under a separate
  Governance entry, not this decision.
- `docs/constitution.md` banned Node as a build tool everywhere; its Governance section records the
  exception this decision makes (2026-11-05).
- M7's done-when ("`deno` is not installed anywhere") needs the flotilla and defs.to items above
  (`work/todo.md`); Node may remain on build machines.
- The B plan has to choose a replacement for Svelte before any app is ported.
