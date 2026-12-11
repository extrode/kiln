# Auto session 2026-12-11 — result

Branch: `auto/2026-12-11-1`. No other `auto/*` branch on origin had taken an item.

## Item picked

The first `work/todo.md` "Now-ish" entry, which has a clear test: the suite should pass as root on Linux.

> Linux as root: `PublisherTests.CleanupThatCannotDeleteDoesNotThrow` fails (root ignores the dir
> mode, so the delete succeeds); `NativeExecTests.FailedExecLeavesSignalStateAsItWas` also failed
> there, likely the SA_RESTORER diff fixed 2026-12-09. Both failed before the clean-lock-gc change too (cloud container, SDK 10.0.405, 2026-12-09).

## What changed

- `tests/Kiln.Tests/PublisherTests.cs`: `CleanupThatCannotDeleteDoesNotThrow` and
  `LeftoverThatCannotBeDeletedDoesNotFailThePublish` now skip when `geteuid() == 0`. Both rely on a
  0500 dir that can't be deleted, but root deletes it anyway. When the delete succeeded, the `finally`
  then threw `DirectoryNotFoundException`. The second test had the same failure but was not in the todo.
- `ExecTests.FailedExecLeavesSignalStateAsItWas` passes here as root, so the SA_RESTORER fix from
  2026-12-09 covered it. No change was needed.
- `work/todo.md`: removed the item. Added this container's
  `LostNativeBinaryIsRepublished` timeout to the existing "2-minute waits under full-suite load" item.
- `docs/lessons/for-ai.md`: the root-container line now says how to skip.

No change to `src/`. No change to `.github`.

## Tests

Environment: cloud container running as root. SDK 10.0.405 came from the Debian 12 debs on
packages.microsoft.com and was installed into `~/.dotnet`. Commands were run with
`DOTNET_ROOT=~/.dotnet PATH=~/.dotnet:$PATH`.

Before the change, `dotnet test` at `0313928`:

```
failed Kiln.Tests.PublisherTests.LeftoverThatCannotBeDeletedDoesNotFailThePublish  (DirectoryNotFoundException in finally)
failed Kiln.Tests.PublisherTests.CleanupThatCannotDeleteDoesNotThrow  (DirectoryNotFoundException in finally)
failed Kiln.Tests.RunIntegrationTests.LostNativeBinaryIsRepublished (2m 10s)  "kiln: jit" / not found "kiln: native"
Test run summary: Failed!  total: 118 failed: 3 succeeded: 113 skipped: 2
```

When run on its own, `LostNativeBinaryIsRepublished` passed in 10 s:
`tests/Kiln.Tests/bin/Debug/net10.0/Kiln.Tests -method Kiln.Tests.RunIntegrationTests.LostNativeBinaryIsRepublished`
gave `Total: 1, Failed: 0`.

After the change, `dotnet test`:

```
skipped Kiln.Tests.PublisherTests.LeftoverThatCannotBeDeletedDoesNotFailThePublish — root can delete from a read-only dir
skipped Kiln.Tests.PublisherTests.CleanupThatCannotDeleteDoesNotThrow — root can delete from a read-only dir
skipped Kiln.Tests.HangTests.StacksNameWhatTheProcessWaitsOn — dotnet-stack not installed
skipped Kiln.Tests.HangTests.NoCreatedumpOnWindows — Windows only
Test run summary: Passed!  total: 118 failed: 0 succeeded: 114 skipped: 4  duration: 1m 30s
```

I could not run `structure-audit.js` and `laws-check.js` because `~/.claude/tools` and Deno are not in
this container. `docs/laws/` holds only its README, so there are no enacted laws to check.

## Open questions

- As root, these two tests now skip instead of testing anything. To cover the "can't delete" path as
  root we would need an undeletable dir that root can't remove (`chattr +i` needs `CAP_LINUX_IMMUTABLE`
  and a filesystem that supports it). Is the skip enough?
- `LostNativeBinaryIsRepublished` timing out under load is the same issue as the existing integration
  test timeout item, now also seen on Linux. It is still open.
- The session's harness branch `claude/auto-2026-12-11-1-blrnlh` was left untouched. Only
  `auto/2026-12-11-1` was pushed, as instructed.
