using Xunit;

namespace Kiln.Tests;

public class CacheKeyTests
{
    [Fact]
    public void SameInputsGiveSameKey()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "Console.WriteLine(1);");
        Assert.Equal(CacheKey.Compute(s), CacheKey.Compute(s));
        Assert.Matches("^[0-9a-f]{32}$", CacheKey.Compute(s));
    }

    [Fact]
    public void ScriptBytesChangeKey()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "Console.WriteLine(1);");
        var before = CacheKey.Compute(s);
        d.Write("a.cs", "Console.WriteLine(2);");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void SameContentAtAnotherPathGivesAnotherKey()
    {
        using var d = new TestDir();
        var a = d.Write("a.cs", "Console.WriteLine(1);");
        var b = d.Write("b.cs", "Console.WriteLine(1);");
        Assert.NotEqual(CacheKey.Compute(a), CacheKey.Compute(b));
    }

    [Fact]
    public void IncludedFileChangesKey()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "#:include other.cs\nConsole.WriteLine(Other.X);");
        d.Write("other.cs", "static class Other { public const int X = 1; }");
        var before = CacheKey.Compute(s);
        d.Write("other.cs", "static class Other { public const int X = 2; }");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void NewGlobMatchChangesKey()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "#:include lib/*.cs\n");
        d.Write("lib/x.cs", "class X {}");
        var before = CacheKey.Compute(s);
        d.Write("lib/y.cs", "class Y {}");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void NonMatchingFileBesideGlobDoesNotChangeKey()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "#:include lib/*.cs\n");
        d.Write("lib/x.cs", "class X {}");
        var before = CacheKey.Compute(s);
        d.Write("lib/notes.txt", "hi");
        Assert.Equal(before, CacheKey.Compute(s));
    }

    [Fact]
    public void DeepGlobHashesTree()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "#:include lib/**/*.cs\n");
        d.Write("lib/x.cs", "class X {}");
        var before = CacheKey.Compute(s);
        d.Write("lib/sub/y.cs", "class Y {}");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void DirectoryBuildPropsInScriptDirChangesKey()
    {
        using var d = new TestDir();
        var s = d.Write("sub/deeper/a.cs", "Console.WriteLine(1);");
        var before = CacheKey.Compute(s);
        d.Write("sub/Directory.Build.props", "<Project />");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void ProjectFileChangesKeyButBinDoesNot()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "#:project proj/Lib.csproj\n");
        d.Write("proj/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        d.Write("proj/Class1.cs", "class C {}");
        var before = CacheKey.Compute(s);

        d.Write("proj/bin/Debug/out.dll", "x");
        d.Write("proj/obj/project.assets.json", "{}");
        Assert.Equal(before, CacheKey.Compute(s));

        d.Write("proj/Class2.cs", "class D {}");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void ToolingDirsInProjectDoNotChangeKey()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "#:project proj/Lib.csproj\n");
        d.Write("proj/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        var before = CacheKey.Compute(s);
        d.Write("proj/.vs/state.bin", "x");
        d.Write("proj/.idea/workspace.xml", "x");
        d.Write("proj/artifacts/bin/x.dll", "x");
        Assert.Equal(before, CacheKey.Compute(s));
    }

    [Fact]
    public void BuildPropsAboveProjectChangeKey()
    {
        using var d = new TestDir();
        var s = d.Write("scripts/a.cs", "#:project ../libs/proj/Lib.csproj\n");
        d.Write("libs/proj/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        var before = CacheKey.Compute(s);
        d.Write("libs/Directory.Build.props", "<Project />");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void EditorConfigChangesKey()
    {
        using var d = new TestDir();
        var s = d.Write("a.cs", "Console.WriteLine(1);");
        var before = CacheKey.Compute(s);
        d.Write(".editorconfig", "[*.cs]\ndotnet_diagnostic.IL2026.severity = none\n");
        Assert.NotEqual(before, CacheKey.Compute(s));
    }

    [Fact]
    public void DirectivesParseIncludeProjectAndProperty()
    {
        var script = "#!/usr/bin/env kiln\n#:package A@1.0\n#:include  lib/*.cs \r\n  #:project p/P.csproj\n#:includes nope\n#:property LangVersion=preview\nvar x = 1;\n"u8;
        Assert.Equal([("include", "lib/*.cs"), ("project", "p/P.csproj"), ("property", "LangVersion=preview")],
            CacheKey.Directives(script));
    }

    [Fact]
    public void DirectivesStopAtTheFirstLineOfCode()
    {
        var script = "#:property A=1\nConsole.WriteLine(1);\nvar s = \"\"\"\n#:property AssemblyName=fake\n\"\"\";\n"u8;
        Assert.Equal([("property", "A=1")], CacheKey.Directives(script));
        Assert.Null(CacheKey.AssemblyName(script));
    }

    [Fact]
    public void DirectivesMayFollowCommentsAndPreprocessorLines()
    {
        var script = "#!/usr/bin/env kiln\n// note\n/*\n header\n*/ /* x */\n#nullable enable\n\n/* a */ // b\n#:property AssemblyName=zed\nvar x = 1;\n"u8;
        Assert.Equal([("property", "AssemblyName=zed")], CacheKey.Directives(script));
    }

    [Fact]
    public void DirectivesAfterAByteOrderMarkCount()
    {
        Assert.Equal([("include", "lib/*.cs")], CacheKey.Directives("\uFEFF#:include lib/*.cs\nvar x = 1;\n"u8));
    }

    [Fact]
    public void CodeAfterACommentOnTheSameLineEndsDirectives()
    {
        var script = "/* a */ var x = 1;\n#:property AssemblyName=late\n"u8;
        Assert.Empty(CacheKey.Directives(script));
    }

    [Fact]
    public void AssemblyNameComesFromLastPropertyDirective()
    {
        Assert.Null(CacheKey.AssemblyName("#:property LangVersion=preview\n"u8));
        Assert.Equal("tool", CacheKey.AssemblyName("#:property AssemblyName=first\n#:property assemblyname= tool \n"u8));
    }
}
