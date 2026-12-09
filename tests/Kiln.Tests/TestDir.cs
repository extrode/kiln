namespace Kiln.Tests;

// Fixture dir under the repo's tmp/, so scripts build like real ones on disk. Deleted on dispose.
public sealed class TestDir : IDisposable
{
    public string Path { get; }

    public TestDir()
    {
        var dir = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(dir, "Kiln.slnx")))
            dir = System.IO.Path.GetDirectoryName(dir) ?? throw new InvalidOperationException("repo root not found");
        Path = System.IO.Path.Combine(dir, "tmp", "tests", Guid.NewGuid().ToString("n")[..12]);
        Directory.CreateDirectory(Path);
        // Stops MSBuild walking up into the repo's own Directory.Build.props (TreatWarningsAsErrors).
        File.WriteAllText(System.IO.Path.Combine(Path, "Directory.Build.props"), "<Project />");
    }

    public string Write(string relative, string content)
    {
        var full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
    }
}
