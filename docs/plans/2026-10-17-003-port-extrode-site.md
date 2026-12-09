# M5-pilot — port extrode.com/extrode.com off Deno (first Kiln port)

## Context
Sy: "start with the simplest project and go from there; test everything so nothing breaks."
Simplest Deno repo in `docs/migration.md`: `~/Developer/extrode.com/extrode.com` — a static site
whose only Deno code is a 65-line dev server (`scripts/serve.js`) and a 5-file test suite
(`tests/*.js`, 805 lines, 41 `Deno.test`s). No CI, no npm/jsr imports. Its rule: nothing from a
package registry (asserted by a test). Porting it makes the repo Deno-free and is the first real
end-to-end use of Kiln. Handoff §4.1: capture behavior → port → verify parity → switch callers →
remove the Deno originals only after Sy confirms.

Work happens in that repo: branch `feat/csharp-tooling` off its `dev`, merged `--no-ff` into its
`dev`, unpushed. Kiln repo gets only the inventory status update + lessons.

## Port
1. **`scripts/serve.cs`** — `#!/usr/bin/env kiln`, `#:sdk Microsoft.NET.Sdk.Web` (framework, no
   NuGet), `WebApplication.CreateSlimBuilder`, one catch-all handler. Same behavior as serve.js:
   - `--port` (8811) / `--root` (src) flags; startup line `serving <root> on http://localhost:<port>/`;
     binds all interfaces like `Deno.serve`; Kestrel logging down to warnings.
   - `/` → `/index.html`; URL-decode path; resolve symlinks in every component (realpath
     equivalent); missing → 404 `Not found\n`; outside root → 403 `Forbidden\n`; directory →
     302 to `<path>/index.html`; else the bytes with the same 7-entry content-type map,
     `application/octet-stream` otherwise.
   - One intentional fix, noted in migration.md: the root check is `root + separator`, so a
     sibling `src2/` no longer passes the prefix test.
2. **`tests/site-tests.cs`** — one Kiln script holding all 41 tests with the same names,
   messages and logic; a ~20-line runner (name → Action, catch, print `ok`/`FAILED` per test,
   summary, exit 1 on any failure, optional name filter arg). Helpers ported 1:1:
   comment stripping, `productCards`, `headingLevels`, `hrefs`, `fetchedUrls`,
   `reducedMotionBlocks`, `customProperties`, WCAG contrast; `[GeneratedRegex]` for every
   regex; SHA-256 via `System.Security.Cryptography`. Paths resolved from the script's own
   location (`#:property` not needed; use `AppContext` + a walk up to the repo root marker
   `AGENTS.md`, since a native binary's location is the Kiln cache, not the repo).
   No `#:package` lines, so the registry rule still holds.

## Verify (nothing switches until all pass)
- **Test parity, green:** `deno test --allow-read tests/` and `kiln tests/site-tests.cs` both pass
  all 41; test-name lists compared.
- **Test parity, red (mutation):** a scratch script in `tmp/` applies ~1 mutation per test to a
  copy of the repo (e.g. delete a product card, swap a heading level, add a CDN `<link>`, flip a
  colour token, add `package.json`, add CRLF to the vendored bundle, set an entry state in
  site.js). For each mutation the set of failing test names from Deno and C# must match exactly,
  and be non-empty. Any mismatch = a porting bug, fixed before moving on.
- **Server parity:** run serve.js (:8811) and serve.cs (:8812) on the same root; a curl matrix
  compares status, content-type, Location and body sha256: `/`, each file type, `/missing`,
  `/assets` (dir redirect), `%2e%2e/` traversal, encoded spaces, a symlink pointing out of
  root, a symlink inside root, `/../` normalisation. Only the documented prefix fix may differ.
- **Kiln itself:** first run JIT, second run native (`KILN_TRACE=1`), `kiln why` on both
  scripts; `dotnet run tests/site-tests.cs` also works without Kiln.
- Structure audit + laws check in both repos.

## Switch callers
- README: commands become `kiln scripts/serve.cs` / `kiln tests/site-tests.cs`
  (`dotnet run <file>` noted as the no-Kiln fallback); file table updated. CHANGELOG entry.
  Historical specs/plans untouched.
- Deno originals (`scripts/serve.js`, `tests/*.js`) **stay**; removal goes in that repo's
  `scripts/cleanup/deno-removal.sh` for Sy to run after confirming.
- `docs/migration.md` rows for this repo → `verified` (→ `switched` once README merged).
- `01-prototypes/.../page.test.js` (Node, "ask Sy") untouched.

## Out of scope / needs Sy
- Putting `kiln` on PATH (e.g. symlink into `~/.local/bin`) — a machine change; until then the
  parity runs call `tmp/kiln-out/kiln` by path.
- Next projects after this one: picked from the inventory by size, one at a time, same flow.
