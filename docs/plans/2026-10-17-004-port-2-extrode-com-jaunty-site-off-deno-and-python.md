# Port 2: extrode.com/jaunty-site off Deno and Python

## Context
Sy: "start with the simplest project and go from there; test everything so nothing breaks."
Port 1 (extrode.com/extrode.com) is done. Next by size in `docs/migration.md` is
`~/Developer/extrode.com/jaunty-site`, with 3 scripts (322 lines) and no CI or tests:

| Script | Lines | Job | Callers |
|---|---|---|---|
| `scripts/serve.js` (Deno) | 63 | dev server on :8812 for the repo root, built-in index page | README |
| `scripts/check-variant.py` | 208 | checks the page structure + copy fidelity of `variants/<v>/index.html` against `shared/copy.md` | README, `shared/art-direction.md` |
| `scripts/inject-generated-code.py` | 51 | HTML-escapes the generated mapper into `index.template.html` → `index.html` | README |

Baseline (measured): all 6 variants pass `check-variant.py` (exit 0), and re-running the inject
script on the 4 template variants leaves `git status` clean.

Same flow as port 1: capture the current behavior → port → prove parity → switch callers →
originals stay until Sy confirms. Work happens in jaunty-site on branch `feat/csharp-tooling`
off its `dev`, merged `--no-ff`, unpushed. That repo has no AGENTS.md/work/; I won't scaffold it.

## Port
1. **`scripts/serve.cs`**: Web SDK + `RunWorkingDirectory` header, as in extrode.com's `serve.cs`.
   It keeps serve.js's behavior as-is, quirks included:
   - fixed port 8812, all interfaces;
   - `/` → the built-in INDEX page;
   - a trailing `/` appends `index.html`;
   - any `..` after decoding → 400 `no`;
   - read failure (missing file, a directory) → 404 `not found: <path>`;
   - extension = the text after the last `.` (same 7-entry map, else octet-stream);
   - text bodies get `text/plain;charset=UTF-8`, as Deno sends.

   Root is the repo, found from the script's own path via `[CallerFilePath]`, which
   matches `import.meta.url`. I'll check that it holds under JIT, native and `dotnet run`. If it
   doesn't, fall back to walking up from the cwd to a dir with `variants/` + `shared/copy.md`.
2. **`scripts/inject-generated-code.cs`**: a 1:1 port.
   - Decode with BOM strip, CRLF→LF, require exactly 1 placeholder, escape `& < >`, trim trailing `\n`, write UTF-8 without BOM.
   - Same stdout line, same usage and error text, exit 1 on error.
3. **`scripts/check-variant.cs`**, plus shared code pulled in with `#:include` (Kiln already hashes includes into its cache key):
   - `scripts/lib/html-parser.cs`: a port of the parts of CPython 3.12.13 `html/parser.py` this script
     reaches. That covers the tolerant start/end-tag and attribute regexes, script/style raw text,
     comments, declarations and processing instructions, character references in data and
     attributes, lowercased names, and valueless attributes. Plus `html.unescape` with
     its no-semicolon prefix rule and its table of invalid code points.
   - `scripts/lib/html-entities.cs`: the 2231-entry HTML5 entity table, generated once from
     Python's `html.entities.html5`. Its header says how it was produced. .NET's `WebUtility.HtmlDecode`
     only knows HTML4 entities and needs the `;`, so it would diverge.
   - Python string semantics kept exactly:
     - `len` and `[:110]` count code points, not UTF-16 units;
     - `\s` and `strip()` use Python's whitespace set, written out as an explicit class, since .NET `\s` differs on `\x1c`–`\x1f`;
     - the byte count is UTF-8;
     - `re.I` behaves as in Python.
   - Bugs are ported as they are, not fixed. The `no h1` check can never fire; that goes in a one-line `work/todo.md`
     entry in the kiln repo, flagged for Sy, not fixed.
   - No `#:package`, so no NuGet.

## Verify (nothing switches until all pass)
- **inject:**
  - C# on the 4 template variants → `git status` clean; stdout matches Python's.
  - Edge fixtures in `tmp/`: CRLF template, BOM, 0 and 2 placeholders, missing template, no args. Compare
    stdout, stderr, exit code and output bytes with Python's.
- **check-variant:**
  - All 6 variants: identical stdout and exit code.
  - A mutation corpus (~40, at least one per branch): drop h1, duplicate id, leftover
    placeholder, external script/link/img, dangling aria-controls, missing local file, each banned
    domain (with and without a github.com prefix), JauntyQ, open source (with and without the
    qualifier), a reworded copy sentence, a reworded `<title>`.
  - Parser edge cases: `&check;`, `&amp` with no `;`, `&#x80;`, `<` inside `<script>`, comments, uppercase
    tags, unquoted and valueless attributes, `<br>` mid-sentence, astral characters, `\x1c`
    whitespace. Every mutation must give identical stdout and exit code.
  - A differential fuzzer: ~2000 pages spliced from the real pages plus edge tokens, run through both, all outputs identical.
  - Each check is shown to fail by breaking the C#, then reverting with `git checkout --`.
- **serve:** run serve.js (:8812) and serve.cs (:8813, the port patched only in the scratch copy)
  on the same tree, then a curl matrix compares status, content type and body sha256:
  - `/`, each variant `/`, every file type, `LICENSE`;
  - a directory without its trailing slash, `/missing`;
  - `..` as `%2e%2e` and `..%2f`, a malformed `%`;
  - a query string, `%20`.
  - Any difference has to be justified in writing or fixed.
- **Windows (wp1):** git bundle + scp. The same three parity runs use Python/Deno on wp1 if present;
  otherwise the C# output is compared with the Mac's, with paths normalized.
- **Kiln:** first run JIT, then native (`KILN_TRACE=1`); `kiln why` on all 3; editing
  `lib/html-parser.cs` invalidates the cache; `dotnet run` works without Kiln.
- Structure audit + laws check in the kiln repo.

## Switch callers
- README: the run / check / inject commands become `kiln scripts/<x>.cs`, with `dotnet run` as the fallback.
- `shared/art-direction.md`: the reference to check-variant points at the `.cs` file.
- `serve.js` and both `.py` files **stay**. Removal is a commit after Sy confirms.
- `scripts/cleanup/csharp-tooling.sh` in jaunty-site covers the branch and the wp1 scratch.
- Kiln repo, on branch `docs/port-jaunty-site`:
  - `docs/migration.md` rows → `switched` with parity notes;
  - lessons;
  - the todo line;
  - a copy of the plan.

## Out of scope
- `kiln` on PATH; deleting the originals; scaffolding jaunty-site.
- Next port: the next smallest repo in the inventory, same flow.
