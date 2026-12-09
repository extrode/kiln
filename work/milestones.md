# Milestones — kiln

Detail and "done when" criteria: `docs/handoffs/2026-10-17-kiln-handoff.md` §6.
Hard date: Deno Deploy shuts down ~Apr 2027 (M4 must land well before). Deno runtime fixes end ~Oct 2027.

| # | Milestone | Target | Status | Notes |
|---|-----------|--------|--------|-------|
| M0 | Repo, CI, SDK behavior notes | 1 day | shipped | 2026-10-17; CI on GitHub, jobs refused by Actions billing (Sy: leave as is) |
| M1 | Kiln: run, cache key, JIT path, background AOT, jit-only fallback | 3–5 days | shipped | 2026-10-17 |
| M2 | Kiln: locking, atomic writes, execve, ls/why/clean/build/which, Windows | 3–5 days | shipped | 2026-10-17; Windows verified on wp1, CI still unrun |
| M3 | Inventory → `docs/migration.md`, Sy signs off | 1–2 days | shipped | 2026-11-05; 415 rows, signed off |
| M4 | P0: Deno Deploy apps → NativeAOT on Hetzner/Incus | before Apr 2027 | empty | 0 Deploy apps in the signed-off inventory (2026-11-05) |
| M5 | P1: Deno tools/services → NativeAOT; Deno scripts → Kiln | — | next | `work/tasklist.md`, 10 tasks |
| M6 | P2: remaining Deno/bash/Python → Kiln | — | planned | |
| M7 | Remove Deno everywhere | before Oct 2027 | planned | Deno only; Svelte frontends build on Node (decision 003). Check bayan spec 015 replaced `plan-strings-check.js` |
