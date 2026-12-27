using Optimizer.Core.Catalog;
using Optimizer.Core.Media;

namespace Optimizer.Core.Tests;

public sealed class FirstSignInTests : IDisposable
{
    private readonly string _folder = TestFolders.Create("firstsignin");
    private string Exe => Path.Combine(_folder, "Tunero.exe");

    public void Dispose() => TestFolders.Delete(_folder);

    private void Write(string json) => File.WriteAllText(Path.Combine(_folder, FirstSignIn.FileName), json);

    private static string ProfileId => CatalogData.Current.Profiles.Default.Id;

    [Fact]
    public void RoundTrip()
    {
        var file = new FirstSignInFile(ProfileId, "de", "Dark");
        Write(FirstSignIn.Serialize(file));
        Assert.Equal(file, FirstSignIn.Read(Exe, _ => true, _folder));
    }

    [Fact]
    public void OtherFolderIsIgnored()
    {
        Write(FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System")));
        Assert.Null(FirstSignIn.Read(@"C:\Users\x\Downloads\Tunero.exe", _ => true, _folder));
        Assert.Null(FirstSignIn.Read(Exe, _ => true));
    }

    [Fact]
    public void FolderCheckIsCaseInsensitive()
    {
        var file = new FirstSignInFile(ProfileId, "en", "Light");
        Write(FirstSignIn.Serialize(file));
        Assert.Equal(file, FirstSignIn.Read(Exe.ToUpperInvariant(), _ => true, _folder));
    }

    [Fact]
    public void UserWritableFolderIsIgnored()
    {
        Write(FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System")));
        Assert.Null(FirstSignIn.Read(Exe, _ => false, _folder));
    }

    [Fact]
    public void MissingFileIsIgnored() => Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));

    [Fact]
    public void UnknownProfileIsIgnored()
    {
        Write(FirstSignIn.Serialize(new FirstSignInFile("turbo", "en", "System")));
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
    }

    [Fact]
    public void UnknownLanguageOrThemeIsIgnored()
    {
        Write(FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "fr", "System")));
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
        Write(FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "Purple")));
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
    }

    [Fact]
    public void AppsToInstallRoundTrip()
    {
        var file = new FirstSignInFile(ProfileId, "en", "System") { Apps = ["Valve.Steam", "EpicGames.EpicGamesLauncher"] };
        Write(FirstSignIn.Serialize(file));
        Assert.Equal(file, FirstSignIn.Read(Exe, _ => true, _folder));
        // Without apps the file stays as before: no "apps" field.
        Assert.DoesNotContain("apps", FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Contoso.NotInTheCatalog")]
    [InlineData("Valve.Steam", "Valve.Steam")]
    public void AppsThePageDoesNotOfferAreIgnored(params string[] apps)
    {
        // Unknown ids and an id twice: the whole file is refused.
        Write(FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System") { Apps = apps }));
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
    }

    [Fact]
    public void OwnChangesRoundTrip()
    {
        var file = new FirstSignInFile(ProfileId, "en", "System") { Changes = ["input.mouseAccelOff", "gpu.gameMode"] };
        Write(FirstSignIn.Serialize(file));
        Assert.Equal(file, FirstSignIn.Read(Exe, _ => true, _folder));
        Assert.DoesNotContain("changes", FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System")), StringComparison.Ordinal);
    }

    /// <summary>
    /// Nobody is asked at the first sign-in: a name that is no tweak, one twice, and a change that needs a confirmation of its
    /// own refuse the whole file.
    /// </summary>
    [Theory]
    [InlineData("contoso.notATweak")]
    [InlineData(@"C:\Users\Public\tool.exe")]
    [InlineData("input.mouseAccelOff", "input.mouseAccelOff")]
    [InlineData("input.mouseAccelOff", null)]
    // A number the change does not allow, one for a change without numbers, no number at all, and the same change twice.
    [InlineData("explorer.multiSelectMenu=5")]
    [InlineData("explorer.multiSelectMenu=-60")]
    [InlineData("explorer.multiSelectMenu=")]
    [InlineData("explorer.multiSelectMenu=60; calc")]
    [InlineData("input.mouseAccelOff=1")]
    [InlineData("explorer.multiSelectMenu=60", "explorer.multiSelectMenu=80")]
    [InlineData("explorer.multiSelectMenu", "explorer.multiSelectMenu=80")]
    public void ChangesTheMediaCannotCarryAreIgnored(params string?[] changes)
    {
        Write(FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System") { Changes = changes! }));
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
    }

    /// <summary>A number of the user's own goes along: without it the first sign-in set the recommended one.</summary>
    [Fact]
    public void AnOwnNumberRoundTrips()
    {
        var file = new FirstSignInFile(ProfileId, "en", "System") { Changes = [MediaChoices.EntryOf("explorer.multiSelectMenu", 60), MediaChoices.EntryOf("gpu.gameMode", null)] };
        Write(FirstSignIn.Serialize(file));
        var read = FirstSignIn.Read(Exe, _ => true, _folder);
        Assert.Equal(file, read);
        Assert.Equal([new("explorer.multiSelectMenu", 60), new("gpu.gameMode")], read!.Changes!.Select(MediaChoices.ChangeOf));
    }

    /// <summary>A changes file names a change with a number of its own only among the numbers: it was left out before.</summary>
    [Fact]
    public void AChangesFileGivesItsNumbers()
    {
        var file = new Backup.TransferFile(Backup.ChangeTransfer.FileKind, Backup.ChangeTransfer.CurrentFormat, "", "", default, ["gpu.gameMode"], [])
        {
            Values = new Dictionary<string, long> { ["explorer.multiSelectMenu"] = 60 }, Existing = ["input.mouseAccelOff"],
            ExistingValues = new Dictionary<string, long> { ["personalize.menuDelayShort"] = 100 },
        };
        Assert.Equal(["explorer.multiSelectMenu=60", "gpu.gameMode", "input.mouseAccelOff", "personalize.menuDelayShort=100"], MediaChoices.EntriesOf(file).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void OnlyChangesWithoutTheirOwnConfirmationAreCarried()
    {
        Assert.All(Tweaks.TweakCatalog.Current.Tweaks, t => Assert.Equal(!t.Hidden && t.IsBatchSafe, MediaChoices.CanCarry(t.Id)));
        var apart = Tweaks.TweakCatalog.Current.Tweaks.First(t => !t.IsBatchSafe).Id;
        Assert.False(FirstSignIn.ValidChanges([apart]));
        // "Set back to the Windows default" is no tweak of the catalog.
        Assert.False(MediaChoices.CanCarry(Tweaks.WindowsDefaults.IdFor("input.mouseAccelOff")));
    }

    [Fact]
    public void InvalidJsonIsIgnored()
    {
        Write("{ not json");
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
        Write("null");
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
    }

    [Fact]
    public void OversizedFileIsIgnored()
    {
        var json = FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System"));
        Write(json + new string(' ', 70000));
        Assert.Null(FirstSignIn.Read(Exe, _ => true, _folder));
    }

    [Fact]
    public void JunctionedExeFolderIsIgnored()
    {
        var real = TestFolders.Create("firstsignin-real");
        var link = Path.Combine(_folder, "link");
        try
        {
            File.WriteAllText(Path.Combine(real, FirstSignIn.FileName), FirstSignIn.Serialize(new FirstSignInFile(ProfileId, "en", "System")));
            TestFolders.Junction(link, real);
            Assert.Null(FirstSignIn.Read(Path.Combine(link, "Tunero.exe"), _ => true, link));
        }
        finally
        {
            TestFolders.Delete(real);
        }
    }
}
