# Kiln

Fast starts for .NET 10 file-based apps.

A file-based app is a single `.cs` file you run with `dotnet run script.cs`. It starts slowly, because the SDK checks and runs a build every time. Kiln runs the script the same way the first time, publishes it as a NativeAOT binary in the background, and from then on starts that binary directly.

You write `kiln script.cs` or put `#!/usr/bin/env kiln` on the first line. Nothing in the script changes.

## Where to go

- New here? [Getting started](../01-getting-started/README.md) installs kiln and runs a script.
- Want to see it work? [Your first script](../01-getting-started/first-script.md) takes about five minutes.
- Curious what happens behind the prompt? [How it works](how-it-works.md).
- Looking for a flag or a variable? [Commands](../03-reference/commands.md) and [Environment](../03-reference/environment.md).
- Something broke? [Troubleshooting](../03-reference/troubleshooting.md).

## Status

Preview quality. The latest release is `0.2.0` on nuget.org as `Extrode.Kiln`. The command line and the cache layout can still change.
