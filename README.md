# kiln

<img src="https://raw.githubusercontent.com/extrode/kiln/main/docs/assets/kiln-mark-320.png" alt="Kiln" width="160">

Launcher over .NET 10 file-based apps: scripts run JIT on first use, get NativeAOT-published in
the background, and exec natively from a content-addressed cache afterwards.

## Install

```
dotnet tool install -g Extrode.Kiln
```

The package installs the NativeAOT `kiln` for osx, linux, linux-musl and win (arm64 and x64), and a
framework-dependent build elsewhere. It needs the .NET 10 SDK on `PATH` to build scripts.

## Try it

```
cat > hello.cs <<'EOF'
#!/usr/bin/env kiln
Console.WriteLine("hello");
EOF
kiln hello.cs        # first run: JIT, native publish starts in the background
kiln hello.cs        # later runs: the native binary
kiln why hello.cs    # which one, and why
```

## Documentation

- [Overview](docs/00-overview/README.md)
- [How it works](docs/00-overview/how-it-works.md)
- [Getting started](docs/01-getting-started/README.md)
- [Your first script](docs/01-getting-started/first-script.md)
- [Commands](docs/03-reference/commands.md)
- [Environment](docs/03-reference/environment.md)
- [Troubleshooting](docs/03-reference/troubleshooting.md)

## Build from source

```
dotnet build
dotnet test                          # Microsoft.Testing.Platform (global.json)
dotnet publish src/Kiln -c Release -o ~/.local/share/kiln
ln -sfn ~/.local/share/kiln/kiln ~/.local/bin/kiln     # ~/.local/bin on PATH
```

## Layout

| Path | What |
|---|---|
| `src/Kiln/` | The launcher (NativeAOT) |
| `tests/Kiln.Tests/` | Cache keying, invalidation, locking, fallback, exec behavior |
| `work/` | Current work: tasklist, status window, backlog, milestones |
| `docs/` | User guide and reference, plus handoffs, architecture notes, decisions, lessons |
| `scripts/` | Operational scripts. `scripts/cleanup/` is written but never run |

## License

Islamic Software License - Permissive (ISL-P) 1.2 with the Output Exception (ISL-OE) 1.2: see
[LICENSE.md](https://github.com/extrode/kiln/blob/main/LICENSE.md) and
[NOTICE.md](https://github.com/extrode/kiln/blob/main/NOTICE.md). Source-available, not OSI-approved.

Agent instructions are in `AGENTS.md`. `CLAUDE.md` is a one-line shim that imports it.

## Status

Preview. The latest release is `0.2.0`; the command line and the cache layout can still change.
Contributions: [CONTRIBUTING.md](CONTRIBUTING.md). Security reports: [SECURITY.md](SECURITY.md).
