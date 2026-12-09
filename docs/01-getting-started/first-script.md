# Your first script

About five minutes. You end with a script that starts as a native binary on its second run.

## 1. Write a script

Create `hello.cs`:

```csharp
#!/usr/bin/env kiln
#:property AssemblyName=hello

Console.WriteLine($"hello, {(args.Length > 0 ? args[0] : "world")}");
```

The lines that start with `#:` are .NET's file-based app directives. They have to come before the first line of code. `#!/usr/bin/env kiln` is the shebang line; the SDK ignores it.

## 2. Run it

```sh
kiln hello.cs kiln
```

This first run builds the script, so it takes as long as `dotnet run` does. Kiln has also started a NativeAOT publish in the background. Run again in a few seconds:

```sh
KILN_TRACE=1 kiln hello.cs kiln
```

Once the publish has finished, kiln prints `kiln: native` on stderr before the script's output. If it prints `kiln: jit`, the publish is still running.

## 3. Use the shebang

```sh
chmod +x hello.cs
./hello.cs kiln
```

This needs `kiln` on your `PATH`. On Windows run `kiln hello.cs` instead.

## 4. Ask why

```sh
kiln why hello.cs
kiln which hello.cs
```

`why` says whether the script is native, still publishing, or stuck on the JIT and why. `which` prints the native binary's path, and exits 1 if there is none yet.

## 5. Look at the cache and clean it

```sh
kiln ls
kiln clean --older-than 30d
```

`ls` lists one line per cache entry. `clean` removes every entry that is not in use, so the next run of each script builds again. With `--older-than 30d` it removes only entries not used for 30 days. `ls` marks entries `stale` when the script is gone or has changed.

## Next

[How it works](../00-overview/how-it-works.md) explains the cache. [Commands](../03-reference/commands.md) lists every subcommand.
