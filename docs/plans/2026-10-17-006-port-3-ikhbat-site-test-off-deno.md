# Port 3: ikhbat.org/ikhbat.org site test off Deno

## Context
Sy: "start with the simplest project and go from there; test everything so nothing breaks."
Ports 1 and 2 are done, and their originals are removed. The smallest remaining repo with real Deno
use in `docs/migration.md` is `~/Developer/ikhbat.org/ikhbat.org`, with one row:

| Item | Lines | Job | Callers |
|---|---|---|---|
| `tests/site.test.ts` (Deno, jsr:@std/assert, jsr:@std/path) | 56 | checks the generated `site/`: local links/images resolve, in-page anchors hit an id, every img has alt/width/height, every English page has an Arabic twin, and two riwalqalb checks | README (3 places), `work/tasklist.md` T1 (historical, left as-is) |

Baseline (measured): `deno test -A tests/` → 33 passed, 0 failed; 10 pages (5 en + 5 ar).
The repo is on `dev` with a clean tree. Its main workflow is Windows (`ikhbatgen.exe`, win-x64).

The other one-row repos (offstage-windows, walledgarden, arabic-morphology-analyzer) hold one-off
or cleanup scripts marked "likely retire". They are **not** ports; I'll ask about them separately.

## Port
`tests/site-tests.cs`, following the pattern of extrode.com's `tests/site-tests.cs`:
- header `#!/usr/bin/env kiln`; root from `[CallerFilePath]`; a `Test(name, body)` list; optional
  name-filter arg; the `ok | N passed | M failed` summary; exit 1 on any failure.
- The same 33 test names, generated per page, in the same order as Deno's.
- Semantics kept:
  - pages = `*.html` directly in `site/` and `site/ar/`;
  - attrs regex `\s<name>="([^"]*)"`;
  - skip `^(https?:|mailto:|#)`;
  - strip `#fragment`;
  - a leading `/` resolves from the site root, anything else from the page's dir;
  - pass if it's a file, or a dir holding `index.html`;
  - `ids.includes` checks list membership;
  - the Arabic twin test compares sorted basename lists;
  - the riwalqalb section test compares id lists in order.
- No `#:package`: BCL only, so no NuGet and native AOT is possible.

## Verify (nothing switches until all pass)
- Mac: Kiln, run twice (JIT, then native via `KILN_TRACE=1`), and `dotnet run tests/site-tests.cs`: 33/33.
- Mutation parity: a script in `tmp/` makes ~12 breaks in a scratch copy of `site/`:
  - remove a linked css file;
  - break an img src;
  - drop `alt`, `width` or `height`;
  - add a dangling `#anchor`;
  - an absolute `/x.html` that's missing;
  - a link to a dir that has `index.html` (must pass);
  - delete one `ar/` page;
  - drop riwalqalb from the sitemap or llms.txt;
  - reorder an ar section id.

  Pass condition: both runners fail the same set of test names. Dedup Deno's failure list as before.
- Each check is shown to fail by breaking the C# and reverting with `git checkout --`.
- wp1: git bundle + scp. Run Deno (if present), `dotnet run` and Kiln there, since Windows is
  this repo's main platform. Path separators matter there: `ar\x.html` vs `ar/x.html` in names.
- Kiln repo: structure audit + laws check.

## Switch callers
- README: three `deno test -A tests/` references → `kiln tests/site-tests.cs` (fallback `dotnet run tests/site-tests.cs`).
- `site.test.ts` **stays** until Sy confirms removal (then a separate commit, same as ports 1–2).
- Branch `feat/site-tests-csharp` off ikhbat.org's `dev`, merge `--no-ff`, unpushed.
- `scripts/cleanup/site-tests-csharp.sh`: branch, `tmp/` mutation scratch, wp1 files.
- Kiln repo, branch `docs/port-ikhbat-site`: the migration row → `switched` with parity notes,
  plus a copy of this plan in `docs/plans/`.

## Out of scope
- Deleting `site.test.ts` (needs Sy's confirmation after parity).
- The hang timeout and the multiple-h1 check (separate decisions).
- `work/tasklist.md` T1 text (a historical record).
