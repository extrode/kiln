# Tasklist — kiln

Every task for the body of work underway. `status/` is a three-deep window over this list.
Done tasklists: `work/archive/`.

## Current work: M5 — P1 Deno tools → NativeAOT / Kiln

Source: the P1 index in `docs/migration.md`. Each port: match the original on recorded inputs
(outputs + exit codes, constitution "Testing"), switch the callers, remove the original with `git rm` in the same
port (Sy, 2026-10-17: no per-port confirmation once parity is proven; constitution Governance). Order: CI-called first, they verify on every push.

- [ ] T1 jauntyq + jauntyq-premium `scripts/skip-audit.js` → NativeAOT app — done when: jauntyq ci/release/nightly and jauntyq-premium ci/publish/nightly call the C# tool, parity proven, `.js` originals removed
- [ ] T2 nativeweb `tools/pack.ts` → NativeAOT app — done when: ci.yml and release.yml call it, parity on `--release`/`--print-version`, no pack step or pack test runs on Deno
- [ ] T3 nativeweb `tools/nuget-login.ts` + `tools/release-notes.ts` → Kiln scripts — done when: release.yml calls them, parity proven, their tests in ci.yml (`release-notes.test.ts`) and release.yml no longer run on Deno
- [ ] T4 nativeweb `tools/stamp-check.ts` → NativeAOT app — done when: ci.yml and release.yml run its test via .NET, parity proven; after T2 and T3, no Deno install or `deno` step left in ci.yml or release.yml
- [ ] T5 nativeweb `tools/audit/` (continuous audit, launchd on mm1) → NativeAOT app — done when: mm1's daily job runs the native binary, parity on the ledger/digest
- [ ] T6 riwalqalb.com `usage-watch.ts` + `security-headers.ts` (check-headers) → Kiln scripts — done when: usage-watch.yml and deploy.yml call them, parity proven
- [ ] T7 riwalqalb.com catalogue build → NativeAOT app — done when: Sy approved an S3 NuGet dep (constitution), droplet timers run it, parity proven
- [ ] T8 viewsrc.com/learn `refresh-pypl.ts` → Kiln script — done when: the quarterly workflow calls it, parity proven
- [ ] T9 saaaat.com `precompile-svelte.ts` → Kiln script, core/i18n/geo-data test suites → .NET — done when: `deno task precompile`/`test` no longer needed for them
- [ ] T10 view `src/ui` + epass.io `addon` bundling → Node bundler (constitution Governance 2026-11-05) — done when: no `deno bundle` in either build
