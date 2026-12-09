using Xunit;

namespace Kiln.Tests;

// Drives the real kiln apphost against the real SDK. Slow: each test pays for at least one build.
[Trait("Category", "Integration")]
public class RunIntegrationTests
{
    const string Hello = """
        #!/usr/bin/env kiln
        Console.WriteLine($"hello {string.Join(",", args)}");
        return 7;
        """;

    // Works on the JIT, but publish reports IL2057 for the unanalyzable Type.GetType argument.
    const string Reflective = """
        #!/usr/bin/env kiln
        var t = Type.GetType(args.Length > 0 ? args[0] : "System.Text.StringBuilder");
        Console.WriteLine(t!.Name);
        """;

    [Fact]
    public void SecondRunExecsNatively()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);

        var first = KilnProcess.Run(cache, script, "a", "-c", "foo", "--help");
        Assert.Equal((7, "hello a,-c,foo,--help\n"), (first.Code, first.Out));
        Assert.Contains("kiln: miss", first.Err);

        KilnProcess.WaitForState(cache, script, EntryState.Native);

        var second = KilnProcess.Run(cache, script, "a", "-c", "foo", "--help");
        Assert.Equal((7, "hello a,-c,foo,--help\n"), (second.Code, second.Out));
        Assert.Contains("kiln: native", second.Err);
    }

    [Fact]
    public void EditAfterNativeIsAMiss()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", script).Code);

        d.Write("hello.cs", Hello.Replace("hello", "bye"));
        var run = KilnProcess.Run(cache, script, "x");
        Assert.Equal("bye x\n", run.Out);
        Assert.Contains("kiln: miss", run.Err);
        KilnProcess.WaitForState(cache, script, EntryState.Native); // let the detached publisher finish before cleanup
    }

    [Fact]
    public void JitAfterBuildKeepsNative()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);
        Assert.Equal(0, KilnProcess.Run(cache, "build", script).Code);

        Assert.Equal("hello j\n", KilnProcess.Run(cache, "jit", script, "j").Out);
        Assert.Equal(EntryState.Native, Meta.TryRead(Entry.For(cache, script).MetaPath)!.State);
        Assert.Contains("kiln: native", KilnProcess.Run(cache, script).Err);
    }

    [Fact]
    public void LostNativeBinaryIsRepublished()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);
        KilnProcess.Run(cache, script);
        KilnProcess.WaitForState(cache, script, EntryState.Native);
        var entry = Entry.For(cache, script);
        Directory.Delete(entry.NativeDir, recursive: true);

        Assert.Contains("kiln: jit", KilnProcess.Run(cache, script).Err);
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (!File.Exists(entry.NativeBinary) && DateTime.UtcNow < deadline)
            Thread.Sleep(200);
        Assert.Contains("kiln: native", KilnProcess.Run(cache, script).Err);
    }

    [Fact]
    public void AssemblyNamePropertyStillGoesNative()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("asm.cs", Hello.Replace("kiln\n", "kiln\n#:property AssemblyName=renamed\n"));

        var first = KilnProcess.Run(cache, script, "a");
        Assert.Equal((7, "hello a\n"), (first.Code, first.Out));
        KilnProcess.WaitForState(cache, script, EntryState.Native);
        Assert.Contains("kiln: jit", KilnProcess.Run(cache, "jit", script).Err);
        Assert.Contains("kiln: native", KilnProcess.Run(cache, script).Err);
    }

    [Fact]
    public void AotUnsafeScriptStaysOnJit()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("refl.cs", Reflective);

        var build = KilnProcess.Run(cache, "build", script);
        Assert.Equal(1, build.Code);
        Assert.Contains("IL2057", build.Err);
        var entry = Entry.For(cache, script);
        Assert.Contains("IL2057", File.ReadAllText(entry.BuildLogPath));

        var first = KilnProcess.Run(cache, script);
        Assert.Equal((0, "StringBuilder\n"), (first.Code, first.Out));
        Assert.Contains("kiln: miss", first.Err);
        Assert.Equal(EntryState.JitOnly, Meta.TryRead(entry.MetaPath)!.State);

        var second = KilnProcess.Run(cache, script);
        Assert.Equal((0, "StringBuilder\n"), (second.Code, second.Out));
        Assert.Contains("kiln: jit", second.Err);
        Assert.False(Directory.Exists(entry.NativeDir));
    }

    // M0: parallel cold builds of one file crash the SDK about one run in five, so several rounds
    // are needed for an unlocked Kiln to fail reliably.
    [Fact]
    public async Task ParallelColdRunsAllSucceed()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        for (var round = 0; round < 4; round++)
        {
            var script = d.Write($"par{round}.cs", Hello);
            var runs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => KilnProcess.Run(cache, "jit", script, "p"))));
            foreach (var r in runs)
            {
                Assert.DoesNotContain("Unhandled exception", r.Err);
                Assert.Equal((7, "hello p\n"), (r.Code, r.Out));
            }
        }
    }

    [Fact]
    public void JitCommandDoesNotPublish()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);

        var run = KilnProcess.Run(cache, "jit", script, "j");
        Assert.Equal((7, "hello j\n"), (run.Code, run.Out));
        // A detached publisher would have created its lock well within this window.
        Thread.Sleep(TimeSpan.FromSeconds(3));
        var entry = Entry.For(cache, script);
        Assert.False(File.Exists(entry.PublishLockPath));
        Assert.Equal(EntryState.Publishing, Meta.TryRead(entry.MetaPath)!.State);
    }

    [Fact]
    public void FailedPublishBacksOffThenRetries()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);
        Assert.Equal(7, KilnProcess.Run(cache, "jit", script).Code);
        var entry = Entry.For(cache, script);

        new PublishFailures(1, DateTime.UtcNow.Ticks).Write(entry.PublishFailuresPath);
        Assert.Contains("kiln: jit", KilnProcess.Run(cache, script).Err);
        // A detached publisher would have created its lock well within this window.
        Thread.Sleep(TimeSpan.FromSeconds(3));
        Assert.False(File.Exists(entry.PublishLockPath));

        new PublishFailures(1, DateTime.UtcNow.AddMinutes(-1).Ticks).Write(entry.PublishFailuresPath);
        Assert.Contains("kiln: jit", KilnProcess.Run(cache, script).Err);
        KilnProcess.WaitForState(cache, script, EntryState.Native);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (File.Exists(entry.PublishFailuresPath) && DateTime.UtcNow < deadline)
            Thread.Sleep(100);
        Assert.False(File.Exists(entry.PublishFailuresPath), "a native publish kept the backoff");
    }

    [Fact]
    public void BuildIgnoresTheBackoff()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);
        var entry = Entry.For(cache, script);
        Directory.CreateDirectory(entry.Dir);
        new PublishFailures(5, DateTime.UtcNow.Ticks).Write(entry.PublishFailuresPath);

        Assert.Equal(0, KilnProcess.Run(cache, "build", script).Code);
        Assert.True(File.Exists(entry.NativeBinary));
        Assert.False(File.Exists(entry.PublishFailuresPath));
    }

    // NativeAOT names methods from metadata in the binary, so the trace survives without the symbols.
    [Fact]
    public void NativeDirHoldsNoDebugSymbols()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("boom.cs", """
            Console.WriteLine("hi");
            if (args.Length > 0)
                Inner.Boom();
            static class Inner
            {
                [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
                public static void Boom() => throw new InvalidOperationException("kaboom");
            }
            """);
        Assert.Equal(0, KilnProcess.Run(cache, "build", script).Code);
        var entry = Entry.For(cache, script);
        Assert.True(File.Exists(entry.NativeBinary));
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(entry.NativeDir),
            p => Path.GetExtension(p) is ".dSYM" or ".dbg" or ".pdb");

        var run = KilnProcess.Run(cache, script);
        Assert.Equal((0, "hi\n"), (run.Code, run.Out));
        Assert.Contains("kiln: native", run.Err);
        var crash = KilnProcess.Run(cache, script, "x");
        Assert.NotEqual(0, crash.Code);
        Assert.Contains("at Inner.Boom()", crash.Err);
    }

    // Kiln can't predict an apphost named by an MSBuild expression, so the run takes the
    // `dotnet run --no-build` fallback; the Web SDK would start it in the script's dir there.
    [Fact]
    public void FallbackRunKeepsTheCallersCwd()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("app/web.cs", """
            #:sdk Microsoft.NET.Sdk.Web
            #:property AssemblyName=$(MSBuildProjectName)x
            Console.WriteLine($"{Environment.CurrentDirectory} {string.Join(",", args)}");
            """);
        var caller = Path.Combine(d.Path, "caller 50%3B,x");
        Directory.CreateDirectory(caller);

        var r = KilnProcess.RunFileIn(caller, KilnProcess.Exe, cache, new Dictionary<string, string>(), "jit", script, "a", "-p:b");
        Assert.Equal((0, $"{caller} a,-p:b\n"), (r.Code, r.Out));
        Assert.Contains("kiln: miss", r.Err);
        Assert.False(File.Exists(Entry.For(cache, script).MetaPath), "took an exec path, not the fallback");
    }

    [Fact]
    public void WedgedBuildLockEndsInAMessageNotAHang()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("hello.cs", Hello);
        using var held = FileLock.TryAcquire(Entry.For(cache, script).BuildLockPath, "test");

        var r = KilnProcess.RunFile(KilnProcess.Exe, cache, new Dictionary<string, string> { ["KILN_LOCK_TIMEOUT"] = "3" }, "jit", script);
        Assert.Equal(1, r.Code);
        Assert.Contains($"kiln: waiting for another build of {script} (held by pid {Environment.ProcessId}", r.Err);
        Assert.Contains("kiln: gave up after 3s waiting for another build", r.Err);
        Assert.Equal("", r.Out);
    }

    // `dotnet run` hands the app DOTNET_ROOT_<ARCH> = the SDK's install root; an exec'd JIT apphost
    // needs the same, or an SDK outside the default location (dotnet-install.sh) fails with
    // "You must install .NET". DOTNET_ROOT is kept so the test's own kiln apphost starts.
    static readonly string RootVar = "DOTNET_ROOT_" + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant();

    const string PrintRoot = """
        #!/usr/bin/env kiln
        Console.WriteLine(Environment.GetEnvironmentVariable(args[0]));
        """;

    static string SdkRoot()
    {
        var dotnet = DotnetSdk.FindDotnet() ?? throw new InvalidOperationException("no dotnet on PATH");
        return Path.GetDirectoryName(new FileInfo(dotnet).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? dotnet)!;
    }

    [Fact]
    public void JitApphostGetsTheSdkRoot()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("root.cs", PrintRoot);
        var env = new Dictionary<string, string> { ["DOTNET_ROOT"] = SdkRoot(), [RootVar] = "" };

        var miss = KilnProcess.RunFile(KilnProcess.Exe, cache, env, "jit", script, RootVar);
        Assert.Contains("kiln: miss", miss.Err);
        Assert.Equal((0, $"{SdkRoot()}\n"), (miss.Code, miss.Out));
        var hit = KilnProcess.RunFile(KilnProcess.Exe, cache, env, "jit", script, RootVar);
        Assert.Contains("kiln: jit", hit.Err);
        Assert.Equal((0, $"{SdkRoot()}\n"), (hit.Code, hit.Out));
    }

    // Matches `dotnet run`, which keeps a preset DOTNET_ROOT_<ARCH>. The apphost skips a root that
    // does not exist and finds the runtime through DOTNET_ROOT.
    [Fact]
    public void JitApphostKeepsAPresetRoot()
    {
        using var d = new TestDir();
        var cache = Path.Combine(d.Path, "cache");
        var script = d.Write("root.cs", PrintRoot);
        var preset = Path.Combine(d.Path, "elsewhere");
        var env = new Dictionary<string, string> { ["DOTNET_ROOT"] = SdkRoot(), [RootVar] = preset };

        var miss = KilnProcess.RunFile(KilnProcess.Exe, cache, env, "jit", script, RootVar);
        Assert.Contains("kiln: miss", miss.Err);
        Assert.Equal((0, $"{preset}\n"), (miss.Code, miss.Out));
        var hit = KilnProcess.RunFile(KilnProcess.Exe, cache, env, "jit", script, RootVar);
        Assert.Contains("kiln: jit", hit.Err);
        Assert.Equal((0, $"{preset}\n"), (hit.Code, hit.Out));
    }
}
