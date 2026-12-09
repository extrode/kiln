# Troubleshooting

Start with `kiln why script.cs`. It says whether the script is native, still publishing, or stuck, and why.

## The script never becomes native

`kiln why` shows one of three things.

**IL warnings.** The script is not AOT-safe (reflection, dynamic code and the like). The warnings are listed. The script keeps running on the JIT; fix the code if you want it native, then run `kiln build script.cs` to check.

**A failed publish and a backoff.** After a failure, runs do not try again at once: 1 minute after the first, then doubling, up to a day. `kiln why` says when the next retry is. `kiln build script.cs` publishes now and prints the output, which is the quickest way to see the error. The last publish's log is `<key>/build.log` in the cache; see [Environment](environment.md).

**Nothing yet.** The first publish takes a few seconds after the first run. `kiln why` says `AOT publish in progress` while it runs.

Background problems that have no terminal to print to go to `publish-errors.log` in the cache directory.

## A publish is stopped

A publish that runs longer than `KILN_PUBLISH_TIMEOUT` seconds (600 by default) is stopped, and counts as a failure. `publish-errors.log` names the entry; its `hang-stacks.txt` or `hang.dmp` shows what it was waiting on. Raise the timeout for a script that really is slow to publish.

## "gave up after Ns waiting for ..."

Another kiln run holds the lock. The message names it (`held by pid ...`). Kiln waits `KILN_LOCK_TIMEOUT` seconds (600 by default) and then exits 1. If the holder is gone or stuck, stop it and run again. Raise `KILN_LOCK_TIMEOUT` to wait longer.

## The SDK, and global.json

Kiln builds with the `dotnet` first on `PATH`, and `dotnet` picks the SDK as usual, so a `global.json` that pins a version applies to scripts under it. If that version is not installed, the build fails and kiln prints the SDK's error. Install the pinned SDK or change the pin.

`global.json` is part of the cache key, so editing the pin makes a new entry. Installing or removing an SDK changes the SDK fingerprint, and entries built before are rebuilt on their next run.

If `dotnet` is not on `PATH`, a cached native binary still runs, but nothing else does: kiln prints `.NET SDK not found` and exits 127.

## Linux: "You must install .NET"

This message comes from a script's JIT build when the SDK is outside the default install location, for example after `dotnet-install.sh` into `~/.dotnet`. Kiln sets `DOTNET_ROOT_<ARCH>` (for example `DOTNET_ROOT_X64`) to the SDK's install root for the script, unless that variable is already set. If you still see the message, check that the `dotnet` first on `PATH` is the SDK you installed, or set `DOTNET_ROOT` yourself. The cached native binary does not need .NET installed.

## A stale or wrong entry

`kiln ls` shows every entry and its state. `kiln clean` removes them and the next run starts over. A cache you are unsure about can also just be deleted; see [Environment](environment.md) for where it is.
