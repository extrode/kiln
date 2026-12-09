# 002 — the tool stays `kiln`; `cskiln` where `kiln` is taken

Date: 2026-10-17 · Status: accepted (Sy)

## Decision
The product, command, shebang (`#!/usr/bin/env kiln`), namespace, cache dir and `KILN_*` env vars
keep the name `kiln`. Any registry where `kiln` is already taken uses `cskiln` instead. Today that
is NuGet: package ID `cskiln` (a `dotnet tool` package still installs the `kiln` command via
`ToolCommandName`).

## Checked 2026-10-17
- NuGet `Kiln` is taken (a .NET static site generator, v1.2.0); `Kiln.NET`, `Kiln.Core`,
  `Kiln.Abstractions`, `Proxeno.Kiln` also exist. `cskiln` is free.
- Homebrew formula `kiln`: free. No `kiln` command on the dev Mac's PATH.

## Rejected
- Renaming to `quench` / `anneal` (free everywhere checked): costs a rename of namespace, cache
  dir, env vars and docs for a clash that only affects package registries.
- `kiln` everywhere: unpublishable on NuGet.

## Consequences
- When packaging lands, set `<PackageId>cskiln</PackageId>` and `<ToolCommandName>kiln</ToolCommandName>`;
  re-check the target registry's name first.
- README install instructions must say "install `cskiln`, run `kiln`".
