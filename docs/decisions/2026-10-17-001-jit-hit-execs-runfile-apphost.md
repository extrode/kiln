# 001 — jit-only hits exec the SDK runfile apphost directly

Date: 2026-10-17 · Status: accepted (Sy)

## Decision
On a jit-only cache hit, Kiln execs the apphost `dotnet run` left in
`~/Library/Application Support/dotnet/runfile/<name>-<sha256(UPPER path)>/bin/debug/<name>`
instead of calling `dotnet run`. Measured: 40 ms vs 205 ms warm (`docs/architecture/001-sdk-file-based-apps.md`).

## Rejected
Always `dotnet run -- args`: simpler, SDK owns freshness, but 5x slower on every jit-only run.

## Consequences (M1 must implement)
- The runfile dir is SDK-internal and keyed by path, not content, so Kiln owns freshness:
  record in `<cache>/<key>/` the apphost path after a successful `dotnet run` build under Kiln's
  lock; exec it only when the current Kiln key equals the recorded one.
- Fall back to `dotnet run <file> -- args` under the per-key lock when the apphost is missing
  (SDK auto-prune, manual delete), the key changed, or the runfile layout differs (other OS,
  other SDK version). Never fail a run because the shortcut is unavailable.
- Runfile path derivation is unverified on Linux/Windows; measure before relying on it there.
