# Port 5: jauntyq build_sqlserver_seed off Python

Sy, 2026-10-17, picking the next port: "jauntyq build_sqlserver_seed (Recommended)".

## Port
- `samples/Extrode.JauntyQ.Northwind.Tests/db/build_sqlserver_seed.py` →
  `build-sqlserver-seed.cs` beside it. Same arguments, output path, stdout and exit codes.
- The Python 3.12 rules the original leaned on are spelled out in a `Py` class: `str.isspace` for
  `\s` and `strip()`, `isalnum` for `\w`, IGNORECASE's ı/İ/ſ folding, `splitlines` separators,
  universal-newline and `errors="replace"` reads, ordered JSON dicts with duplicate keys, truthiness,
  and `str()` of JSON scalars.
- Regexes are `[GeneratedRegex]` with constant patterns (constitution).
- The test project's csproj gets `<Compile Remove="db\**\*.cs" />`, since the script sits inside it.
- BCL only, no NuGet.

## Intended difference
- A list or dict where the original `str()`s a value into DDL (`nvarchar(['a', 1])`) makes the C#
  exit 1 instead of writing invalid SQL.

## Verification
- `tmp/port/parity.py` in jauntyq: swaps variants of the canonical file and the schema snapshot in,
  runs both, compares exit code, stdout and the written file, restores with `git checkout`.
  53 hand-made cases plus a seeded fuzz. Numbers in the `docs/migration.md` row.
- Each break of the C# (go casing, ı/İ/ſ folding, `\w`, ` ` line split, truthiness, `\x1f`
  as space) turned its case into a difference; reverted with `git checkout --`.

## Found on the way
- Kiln exec bug: on macOS a native script crashed with exit 139 whenever its GC suspended a second
  thread. `execv` keeps the SA_SIGINFO bit of handlers it resets, and the script's runtime called
  the resulting null SIGUSR1 handler. Fixed in `src/Kiln/Native.cs` (merge 03dbde9), with a
  regression test that failed before the fix.
- The committed `schema.sqlserver.sql` is older than the snapshot's indexes. Not regenerated here.
