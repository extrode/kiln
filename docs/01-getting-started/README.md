# Getting started

The short version: install the tool, run `kiln hello.cs`. [Your first script](first-script.md) does it step by step.

## Requirements

- .NET SDK 10. Kiln builds scripts with the `dotnet` on your `PATH`, so the SDK has to be installed even though the cached native binary does not need it.
- A script that is a .NET 10 file-based app.

## Install

```sh
dotnet tool install -g Extrode.Kiln
```

The package carries a NativeAOT `kiln` for osx, linux, linux-musl and win, on arm64 and x64. Any other platform gets a framework-dependent build.

Make sure the .NET tools directory is on your `PATH`; `dotnet tool install` prints the line to add if it is not.

## From source

```sh
dotnet publish src/Kiln -c Release -o ~/.local/share/kiln
ln -sfn ~/.local/share/kiln/kiln ~/.local/bin/kiln
```

with `~/.local/bin` on your `PATH`.
