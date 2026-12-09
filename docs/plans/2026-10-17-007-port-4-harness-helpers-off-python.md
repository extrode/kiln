# Port 4: harness helpers off Python

Sy, 2026-10-17: "if it's beneficial do it", answering whether to keep the one-off scripts in
offstage-windows, walledgarden and arabic-morphology-analyzer and start the harness port.

## Decisions
- The three one-offs are PowerShell or bash with no Deno or Python, so porting them gains nothing.
  Marked "kept, not ported" in `docs/migration.md` (Target `keep`).
- harness is a .NET repo whose only Python was two helpers, so porting both leaves it Python-free.

## Port
- `tests/FakeServer/fake.py` → `tests/FakeServer/fake.cs`: HttpListener on 127.0.0.1:8899; the
  payloads are the exact bytes `json.dumps` produced, kept as raw string literals.
- `docs/call_flash.py` → `docs/call-flash.cs`: HttpClient + Utf8JsonWriter (the repo's
  Directory.Build.props turns off reflection JSON). Mirrors Python's text-mode read (strict UTF-8,
  BOM kept, CRLF → LF), code-point counts, and exit 1 on any failure. `GLM_BASE_URL` overrides the
  host, as for the agent's glm provider.
- BCL only, no NuGet.

## Verification
See the two harness rows in `docs/migration.md`. Parity scripts lived in harness `tmp/port/` and
`tmp/wp1-port/`.

## Not done
- No live call to api.z.ai (it would spend Sy's key).
- Pre-existing, unrelated: `SessionStoreFacts.RejectsUnsafeSessionIds("a\\b")` fails on macOS
  before and after the port (143/144).
