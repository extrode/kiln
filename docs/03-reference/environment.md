# Environment

## Variables

| Variable | Default | What it does |
|---|---|---|
| `KILN_CACHE_DIR` | the platform cache dir, below | Where kiln keeps its cache. An empty value counts as unset. |
| `KILN_LOCK_TIMEOUT` | `600` | Seconds a run waits on a lock before it gives up and exits 1. `0` gives up at once. A value that is not a whole number uses the default. |
| `KILN_PUBLISH_TIMEOUT` | `600` | Seconds a background or `kiln build` publish may take before it is stopped. A value that is not a positive whole number uses the default. |
| `KILN_TRACE` | unset | Set to `1` to print `kiln: native`, `kiln: jit` or `kiln: miss` on stderr for each run. |

Kiln also reads `PATH` to find `dotnet`, and `DOTNET_ROOT` to find the SDK when `dotnet` does not lead to one. On Linux it reads `XDG_CACHE_HOME`, on Windows `LOCALAPPDATA`.

## Cache location

If `KILN_CACHE_DIR` is not set:

| Platform | Location |
|---|---|
| macOS | `~/Library/Caches/kiln` |
| Linux | `$XDG_CACHE_HOME/kiln`, else `~/.cache/kiln` |
| Windows | `%LOCALAPPDATA%\kiln` |

## Layout

```
<cache>/
  <key>/                 one per script content; a 32-character hex key
    meta                 state (native, jit-only, publishing), SDK fingerprint, script path
    build.log            output of the last publish
    publish.lock         held while a publisher works on this entry
    publish-failures     failure count and time of the last failure, for the backoff
    native/              the published binary
    hang-stacks.txt      only after a stopped publish, see below
    hang.dmp             only after a stopped publish, see below
  locks/                 build locks, one per script path; and .gc.lock
  publish-errors.log     background publish problems, one line each
```

Lock files have a `.owner` file beside them, which is how a waiting run names the holder.

`publish-errors.log` is appended to when a background publisher cannot start, throws, or is stopped on timeout. Each line has a UTC time, the script's path and the message.

When a publish is stopped on timeout, kiln tries to capture what it was waiting on. If `dotnet-stack` is on `PATH` or in `~/.dotnet/tools`, the managed stacks go to `hang-stacks.txt` in the entry. Otherwise, on Linux and macOS, kiln tries `createdump` and writes `hang.dmp`, which opens with `dotnet-dump analyze`. The line in `build.log` and `publish-errors.log` says which file was written, or that none was.

Everything in the cache is safe to delete: `kiln clean` does it for you, and the next run rebuilds.
