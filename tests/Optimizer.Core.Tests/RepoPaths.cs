using System.IO;

namespace Optimizer.Core.Tests;

/// <summary>Source folders of the repository, found by walking up from the test output folder.</summary>
internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string App => Path.Combine(Root, "src", "Optimizer.App");

    /// <summary>A file as version 1.8.5 writes it, made with its own code (Fixtures/v1.8.5; what reads each: Optimizer.App.Tests' FilesOf185Tests).</summary>
    public static string Of185(string file) => Path.Combine(Root, "tests", "Optimizer.Core.Tests", "Fixtures", "v1.8.5", file);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "Optimizer.App"))) return dir.FullName;
        throw new DirectoryNotFoundException("Repository root (with src/Optimizer.App) not found above " + AppContext.BaseDirectory);
    }
}
