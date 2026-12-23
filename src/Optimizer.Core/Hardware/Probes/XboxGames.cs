namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// Games of the Xbox app: each folder of a library with "Content\MicrosoftGame.config", which Microsoft documents as the
/// place for the game's name and programs. Older titles under WindowsApps are not covered.
/// </summary>
internal static class XboxGames
{
    public static List<FoundGame> Read(IEnumerable<string> libraries)
    {
        var games = new List<FoundGame>();
        GameRules.Each(libraries.SelectMany(l => GameRules.Entries(l, "*", directories: true)), folder =>
        {
            var content = Path.Combine(folder, "Content");
            if (GameRules.Xml(Path.Combine(content, "MicrosoftGame.config")) is not { } config || GameRules.Folder(folder) is not var (path, real)) return;
            string? Attribute(System.Xml.Linq.XElement? e, string name) => e?.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;
            System.Xml.Linq.XElement? Child(System.Xml.Linq.XElement? e, string name) => e?.Elements().FirstOrDefault(c => c.Name.LocalName == name);
            var program = Child(config, "ExecutableList")?.Elements()
                .Where(e => e.Name.LocalName == "Executable" && !string.Equals(Attribute(e, "IsDevOnly"), "true", StringComparison.OrdinalIgnoreCase)
                            && Attribute(e, "TargetDeviceFamily") is null or "PC")
                .Select(e => Attribute(e, "Name")).FirstOrDefault(n => n is not null);
            var name = Attribute(Child(config, "ShellVisuals"), "DefaultDisplayName");
            // A name kept in the game's resources is not read; its folder has the name too.
            if (name?.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) == true) name = null;
            var game = new FoundGame(GameRules.Name(name, path), GameLaunchers.Xbox, path) { RealFolder = real, Entry = program, ProgramFolder = Path.Combine(path, "Content") };
            // The Minecraft Launcher from the Store is a program that loads the game into the user's folder.
            games.Add(game.Name.Equals(GameLaunchers.Minecraft, StringComparison.OrdinalIgnoreCase) ? MinecraftGame.In(path, real) : game);
        });
        return games;
    }
}

/// <summary>
/// Minecraft (Java Edition) by its launcher: the game itself is loaded into the user's own folder and runs in a Java
/// program shared with others, so the launcher only says that the game is on this PC.
/// </summary>
internal static class MinecraftGame
{
    public static List<FoundGame> Read(GamePlaces places)
    {
        // The launcher from minecraft.net installs here; the one from the Store is found among the Xbox games.
        var folder = GameRules.Folder(Path.Combine(places.ProgramFilesX86, "Minecraft Launcher"));
        return folder is var (path, real) && GameRules.ProgramIn(path, "MinecraftLauncher.exe") is not null ? [In(path, real)] : [];
    }

    public static FoundGame In(string folder, string? real) => new("Minecraft", GameLaunchers.Minecraft, folder) { RealFolder = real, FilesElsewhere = true };
}
