# How it works

## The first run

`kiln script.cs` has no cache entry for the script, so it runs `dotnet build` on it and starts the result (the SDK's apphost) in place of itself. This is the same speed as `dotnet run`. On Linux and macOS kiln replaces its own process with the script, so the pid, signals, exit status and terminal are the script's. On Windows it starts the script and waits for it.

Before it starts the script, kiln launches a publisher in the background. The publisher runs `dotnet publish -c Release` with NativeAOT on the script, at below-normal priority, detached from your terminal: Ctrl-C and closing the terminal do not stop it, and it does not hold your pipes open.

## Later runs

When the publish finishes, the entry holds a native binary. The next `kiln script.cs` finds it and starts it directly, with no SDK work at all. Runs while the publish is still going keep using the JIT build.

Set `KILN_TRACE=1` to see which path a run took: `kiln: native`, `kiln: jit` or `kiln: miss` (a build was needed).

## The cache

The cache is content-addressed. The key for a script is a hash of:

- the script's full path and its bytes;
- the `#:include`, `#:project` and `#:property` directives, and the content of the files an include or project names;
- the build files the SDK reads on the way up from the script's directory: `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, `global.json`, `NuGet.config` and `.editorconfig`;
- the runtime identifier of the machine, and kiln's own key format.

Each key is a directory in the cache with the native binary, the build log and a small `meta` file. [Environment](../03-reference/environment.md) lists the layout and where the cache lives.

### What invalidates an entry

Edit any of the above and the key changes: the next run builds and publishes again under a new key. The old entry stays until `kiln clean` removes it. Moving the script also changes the key, because the path is part of it.

A different .NET SDK also invalidates an entry. Kiln records a fingerprint of the installed SDK versions in `meta`; if the fingerprint no longer matches, the entry is rebuilt. If no SDK is installed, kiln trusts what it already built.

`kiln why script.cs` says which of these applies.

## Fallback

NativeAOT publishes can succeed with trim or AOT warnings (`warning IL...`) and then produce a binary that fails at run time. Kiln treats those warnings as "this script is not AOT-safe": it marks the entry jit-only and the script keeps running on the JIT build. `kiln why script.cs` prints the warnings.

Any other publish failure (offline restore, full disk) says nothing about the script. Kiln keeps the JIT build, records the failure, and retries after a backoff: 1 minute after the first failure, doubling with each further one, capped at a day. A success clears the count. `kiln build` ignores the backoff.

## Locking

Kiln uses lock files so that concurrent runs do not corrupt an entry:

- a publish lock per entry, so only one publisher works on a script at a time;
- a build lock per script path, because the SDK's own build directory is keyed by path.

A run that has to wait on a lock says who holds it after 2 seconds, and gives up after `KILN_LOCK_TIMEOUT` seconds. A publish that runs longer than `KILN_PUBLISH_TIMEOUT` seconds is stopped. Both default to 600.
