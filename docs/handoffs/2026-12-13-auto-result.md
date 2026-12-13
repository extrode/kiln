# Auto session 2026-12-13 — result

Branch: `auto/2026-12-13-1`. The only other `auto/*` branch on origin is `auto/2026-12-11-1`. It took
the "Linux as root" item.

## Item picked

This is from the "Review d240db79..34e5d8d0" list in `work/todo.md` "Now-ish":

> `Runner.cs:77` retry catches only `DirectoryNotFoundException`; `clean` moving the entry dir
> between `AtomicFile.Write`'s temp write and `File.Move` throws `FileNotFoundException`, run exits 1.

I skipped the Now-ish items above it for these reasons:
- The `Win32Exception` test needs Windows.
- `release.yml` is under `.github`, which I must not change.
- The test timeouts, `HangTests`/createdump, branch pushes not triggering workflows, and the Linux
  zombie test all have no known cause.

This item has a clear acceptance test: a run survives the dir moving between the temp write and the rename.

## What changed

- `src/Kiln/AtomicFile.cs`:
  - New `WriteCreatingDir(path, bytes)`. It creates the parent dir and writes. If the write fails with
    `DirectoryNotFoundException` or `FileNotFoundException`, it recreates the dir and writes once more.
    Any other error still throws.
  - `Write` takes an optional `beforeRename` hook so tests can hit the race exactly.
- `src/Kiln/Meta.cs`: new `WriteCreatingDir(path)` that calls the helper above.
- `src/Kiln/Runner.cs`: the inline `CreateDirectory` + try/catch(`DirectoryNotFoundException`) retry
  is now `built.WriteCreatingDir(entry.MetaPath)`. The comment explaining the race moved to the helper.
- `tests/Kiln.Tests/AtomicFileTests.cs`, 4 new tests:
  - `WriteCreatingDirMakesTheDir`
  - `WriteCreatingDirSurvivesTheDirMovedBeforeTheRename`
  - `WriteCreatingDirSurvivesTheDirDeletedBeforeTheRename`
  - `WriteCreatingDirReportsOtherErrors`
- `work/todo.md`: removed the item.
- `docs/lessons/for-ai.md`: added a line saying that `File.Move` from a vanished dir throws
  `FileNotFoundException`.

No change to `.github`.

## Tests

Environment: cloud container, running as root. SDK 10.0.405 came from the Debian 12 debs and was
installed into `~/.dotnet`. Commands were run with `DOTNET_ROOT=~/.dotnet PATH=~/.dotnet:$PATH`.

**Break check.** I put the catch back to `DirectoryNotFoundException` only, then ran
`tests/Kiln.Tests/bin/Debug/net10.0/Kiln.Tests -class Kiln.Tests.AtomicFileTests`:

```
Kiln.Tests.AtomicFileTests.WriteCreatingDirSurvivesTheDirMovedBeforeTheRename [FAIL]
  System.IO.FileNotFoundException : Could not find file '.../entry/meta.946.tmp'.
Kiln.Tests.AtomicFileTests.WriteCreatingDirSurvivesTheDirDeletedBeforeTheRename [FAIL]
  System.IO.FileNotFoundException : Could not find file '.../entry/meta.946.tmp'.
Kiln.Tests  Total: 6, Errors: 0, Failed: 2, Skipped: 0
```

With the fix: `Kiln.Tests  Total: 6, Errors: 0, Failed: 0, Skipped: 0`.

**Full suite.** `dotnet test`, run twice with the same result:

```
failed Kiln.Tests.PublisherTests.LeftoverThatCannotBeDeletedDoesNotFailThePublish
failed Kiln.Tests.PublisherTests.CleanupThatCannotDeleteDoesNotThrow
skipped Kiln.Tests.HangTests.StacksNameWhatTheProcessWaitsOn
skipped Kiln.Tests.HangTests.NoCreatedumpOnWindows
  total: 122  failed: 2  succeeded: 118  skipped: 2
```

Both failures are the root-only read-only-dir tests (`DirectoryNotFoundException` in `finally`).
They fail at `0313928` without this change too. They are fixed on `auto/2026-12-11-1`, which is not
merged into `dev` yet.

I could not run `structure-audit.js` and `laws-check.js`, because `~/.claude/tools` and Deno are not
in this container. `docs/laws/` holds only its README.

## Open questions

- The fix is tested at the `AtomicFile` level, not through a real `kiln` run racing `clean`. A
  deterministic end-to-end race would need a hook inside `Runner`. Is the unit-level test enough?
- On Windows, `File.Move` from a moved dir may throw a different exception (possibly
  `DirectoryNotFoundException`, which is also caught). This is unmeasured; it needs a run on wp1.
- The work tasklist (`work/status/current.md`, M5 T1) was not touched: this is a backlog item, so
  there was nothing to tick or roll.
- Only `auto/2026-12-13-1` was pushed, as instructed. The session's harness branch
  `claude/auto-2026-12-13-1-rbd5u8` is at the same base commit and was left alone.
