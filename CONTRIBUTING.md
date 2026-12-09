# Contributing

Thanks for looking. Kiln is small and opinionated, so it helps to talk before you build something big: open an issue first.

## Set up

You need the .NET 10 SDK (`global.json` pins the feature band).

```sh
dotnet build Kiln.slnx
dotnet test --solution Kiln.slnx
```

The integration tests run real `dotnet build` and NativeAOT publishes of small scripts, so they take minutes. The unit tests take seconds.

## Rules that matter

- **Tests with every change.** A bug fix has a test that fails without the fix.
- **No Node, Bun or Deno** in anything Kiln ships or runs.
- **NativeAOT-safe code.** No reflection that the trimmer cannot see; the published `kiln` must build without AOT warnings.
- **No new package** without discussing it first.
- Branch off `dev`; `main` is for releases. Conventional commit prefixes (`feat:`, `fix:`, `docs:`).

The binding rules are in [docs/constitution.md](docs/constitution.md).

## Licensing

By contributing you agree your work is licensed under the project's license (ISL-P 1.2 with ISL-OE 1.2, see `LICENSE.md`).
