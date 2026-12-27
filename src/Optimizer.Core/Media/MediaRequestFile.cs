using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Optimizer.Core.Catalog;

namespace Optimizer.Core.Media;

/// <summary>A --build-media request skips Windows' setup questions with this local account, region and keyboard.</summary>
public sealed record MediaSetupChoice(string AccountName, string Region, string Keyboard);

/// <summary>
/// A request file field and why it cannot be used, in plain English for the developer who wrote it (--build-media is a
/// developer switch). The message is "field: reason".
/// </summary>
public sealed class MediaRequestFileException(string field, string reason) : FormatException($"{field}: {reason}")
{
    public string Field { get; } = field;

    /// <summary>The one entry of a list field that was refused (an app name), or null when the whole field is.</summary>
    public string? Item { get; init; }
}

/// <summary>A value <see cref="MediaRequestFile.ParseKeepingWhatFits"/> left out: the whole <paramref name="Field"/>, or one <paramref name="Item"/> of its list.</summary>
public sealed record MediaDroppedValue(string Field, string? Item = null);

/// <summary>
/// The request file of the developer switch --build-media (the VM tests): the install media page's choices as JSON, in
/// camelCase, every field given (null where allowed) except the optional appLanguage and theme, nothing else.
/// <see cref="Parse"/> checks each value as the page does
/// (it only offers what passes); <see cref="ToChoices"/> turns it into the page's <see cref="MediaChoices"/>, whose
/// <see cref="MediaChoices.ToRequest"/> is the page's own mapping.
/// <code>
/// { "source": "download" or "C:\\path\\Win11.iso", "language": "de-de" (download only), "edition": "Professional",
///   "removeApps": "consumer" or ["Microsoft.BingNews", ...], "skipSetup": { "accountName": "Anna", "region": "de-AT",
///   "keyboard": "0407:00000407" } or null, "profile": "gaming" or null, "allowUnsupported": false, "output": "C:\\out\\Win11.iso",
///   optional: "appLanguage": "en" or "de", "theme": "System", "Light" or "Dark" (absent or null: the app's),
///   "installApps": ["Mozilla.Firefox", ...] (app catalog ids, needs a profile), "removeUnreviewed": ["Contoso.App", ...],
///   "applyChanges": ["mouse.acceleration", ...] (ids of catalog tweaks that apply together, needs a profile),
///   "removeParts": absent, null or [] only (the option to remove optional Windows parts was removed on 2026-12-17: an
///   ISO built with it did not finish Windows setup in a test; a file with a part is refused),
///   "compression": "wim" (default, faster build) or "recovery" (install.esd, smaller ISO, longer build),
///   "preventDeviceEncryption": absent, null or false only (Keep device encryption off was removed on 2026-12-17: in a test
///   the drive was encrypted anyway; true is refused),
///   "noReservedStorage": false, "allowUnsupportedUpgrades": false (true writes the setting into install.wim; the last one
///   needs "allowUnsupported": true),
///   "imageIndex": 3 (own ISO only: the image's number in the ISO, for an ISO with several images of one edition;
///   absent or null: the page takes the first image of the edition, --build-media refuses an ISO with several of them),
///   "keepIsoScripts": false (own ISO only: true keeps the scripts the ISO adds to Windows, which a build else leaves out) }
/// </code>
/// </summary>
public sealed record MediaRequestFile(
    string Source,
    string? Language,
    string Edition,
    IReadOnlyList<string> RemoveApps,
    MediaSetupChoice? SkipSetup,
    string? Profile,
    bool AllowUnsupported,
    string Output,
    string? AppLanguage = null,
    string? Theme = null)
{
    /// <summary>App catalog ids the first sign-in installs (<see cref="MediaChoices.InstallApps"/>).</summary>
    public IReadOnlyList<string> InstallApps { get; init; } = [];

    /// <summary>Tweak ids, or "id=number", the first sign-in applies besides the profile's (<see cref="MediaChoices.ApplyChanges"/>).</summary>
    public IReadOnlyList<string> ApplyChanges { get; init; } = [];

    /// <summary>Package names outside the reviewed list (<see cref="MediaChoices.RemoveUnreviewed"/>).</summary>
    public IReadOnlyList<string> RemoveUnreviewed { get; init; } = [];

    /// <summary>How the install image is stored (<see cref="MediaChoices.Compression"/>); the file's "compression" is "wim" or "recovery".</summary>
    public MediaCompression Compression { get; init; } = MediaCompression.Wim;

    /// <summary>Expert: keep no space reserved for updates in the image (<see cref="MediaImageSettings.NoReservedStorage"/>).</summary>
    public bool NoReservedStorage { get; init; }

    /// <summary>Expert: PCs installed from the ISO accept later upgrades without the hardware checks (<see cref="MediaImageSettings.AllowUnsupportedUpgrades"/>); needs <see cref="AllowUnsupported"/>.</summary>
    public bool AllowUnsupportedUpgrades { get; init; }

    /// <summary>
    /// Own ISO only: the number of the chosen image in the ISO, counted from 1 (<see cref="MediaChoices.IsoIndex"/>). An ISO
    /// can hold several images of one edition, which <see cref="Edition"/> alone cannot tell apart. With null the page (Load
    /// choices) takes the first image of the edition, while --build-media finds the image by its edition and refuses an ISO
    /// with several of them. The build refuses an index whose image is another edition.
    /// </summary>
    public int? ImageIndex { get; init; }

    /// <summary>Own ISO only: the scripts it adds to Windows stay (<see cref="MediaRequest.KeepIsoScripts"/>).</summary>
    public bool KeepIsoScripts { get; init; }

    /// <summary>What <see cref="ParseKeepingWhatFits"/> could not use. Named to the user; the page keeps its own value for each.</summary>
    public IReadOnlyList<MediaDroppedValue> Dropped { get; init; } = [];

    /// <summary>Fields that hold a stand-in because their value was dropped (a dropped source takes its language along): apply none of them.</summary>
    public IReadOnlySet<string> StandIns { get; init; } = new HashSet<string>();

    public const string Download = "download";

    /// <summary>"consumer" in removeApps: the apps the page ticks when it opens.</summary>
    public const string DefaultApps = "consumer";

    /// <summary>The top-level fields of a request file (the page names one that is refused by its Media_Field_ label).</summary>
    public static IReadOnlyList<string> FieldNames => Fields;

    /// <summary>
    /// Fields of options that were removed: a file of an earlier version may still hold them. Only "none" is accepted
    /// (absent, null, [] or false); anything else is refused like a wrong value and named by its Media_Field_ label.
    /// </summary>
    public static IReadOnlyList<string> RemovedFieldNames => Removed;

    private static readonly string[] Fields = ["source", "language", "edition", "removeApps", "skipSetup", "profile", "allowUnsupported", "output", "appLanguage", "theme", "installApps", "removeUnreviewed", "compression", "noReservedStorage", "allowUnsupportedUpgrades", "imageIndex", "keepIsoScripts", "applyChanges"];
    private static readonly string[] Removed = ["removeParts", "preventDeviceEncryption"];
    private static readonly string[] AppLanguages = ["en", "de"];
    private static readonly string[] Themes = ["System", "Light", "Dark"];
    private static readonly string[] SetupFields = ["accountName", "region", "keyboard"];

    public bool IsDownload => Source == Download;

    /// <summary>
    /// Reads and checks a request file. <paramref name="keyboards"/> are the ones the page offers (Windows' list). Throws
    /// <see cref="MediaRequestFileException"/> naming the first field that is missing or wrong. Touches the file system
    /// (whether an own ISO exists, which may lie on a network share, and the output's folder): the window calls it off its
    /// thread.
    /// </summary>
    public static MediaRequestFile Parse(string json, IReadOnlyList<InputProfile> keyboards)
    {
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new MediaRequestFileException("request", "not valid JSON: " + ex.Message);
        }
        if (root.ValueKind != JsonValueKind.Object) throw new MediaRequestFileException("request", "must be a JSON object");
        Only(root, Fields, "", Removed);

        var source = Text(root, "source");
        var download = source == Download;
        string? language = null;
        if (download)
        {
            language = Text(root, "language");
        }
        else
        {
            if (!Path.IsPathFullyQualified(source) || !Same(Path.GetExtension(source), ".iso"))
                throw new MediaRequestFileException("source", $"must be \"{Download}\" or an absolute path to an .iso file");
            if (!File.Exists(source)) throw new MediaRequestFileException("source", $"{source} does not exist");
            if (root.TryGetProperty("language", out var given) && given.ValueKind != JsonValueKind.Null)
                throw new MediaRequestFileException("language", "only a download has a language; an own ISO's image brings its own");
        }

        var edition = Text(root, "edition");
        if (download && !MediaCatalog.OfferedEditions.Contains(edition))
            throw new MediaRequestFileException("edition", $"{edition} is not an edition the page offers ({string.Join(", ", MediaCatalog.OfferedEditions)})");
        var imageIndex = ImageIndexOf(root, download);

        var apps = Apps(Required(root, "removeApps", ""));
        var setup = Setup(Required(root, "skipSetup", ""), keyboards);

        var profileValue = Required(root, "profile", "");
        string? profile = null;
        if (profileValue.ValueKind != JsonValueKind.Null)
        {
            profile = Text(root, "profile");
            var profiles = CatalogData.Current.Profiles.Profiles;
            if (!profiles.Any(p => p.Id == profile))
                throw new MediaRequestFileException("profile", $"{profile} is not a profile ({string.Join(", ", profiles.Select(p => p.Id))}), or null for no Tunero copy");
        }

        var unsupported = Required(root, "allowUnsupported", "");
        if (unsupported.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new MediaRequestFileException("allowUnsupported", "must be true or false");

        var output = Text(root, "output");
        if (!Path.IsPathFullyQualified(output)) throw new MediaRequestFileException("output", "must be an absolute path");
        if (!Same(Path.GetExtension(output), ".iso")) throw new MediaRequestFileException("output", "must end in .iso");
        if (!MediaChoices.IsLocalOutput(output))
            throw new MediaRequestFileException("output", $@"{output} is not on a local fixed drive (no network share, \\?\ path or removable drive): the build works beside it");
        if (Path.GetDirectoryName(output) is not { } folder || !Directory.Exists(folder))
            throw new MediaRequestFileException("output", $"the folder of {output} does not exist");
        if (Directory.Exists(output)) throw new MediaRequestFileException("output", $"{output} is a folder");
        if (!download && Same(Path.GetFullPath(source), Path.GetFullPath(output)))
            throw new MediaRequestFileException("output", "is the source ISO itself");

        var install = Names(root, "installApps", id => MediaChoices.InstallableApps(CatalogData.Current.Apps).FirstOrDefault(a => a.Id == id)?.Id,
            "is not an app of the app catalog (apps.json)");
        if (install.Count > 0 && profile is null) throw new MediaRequestFileException("installApps", "needs a profile: the copied Tunero installs them at the first sign-in");
        var changes = Names(root, "applyChanges", change => MediaChoices.CanCarry(change) ? change : null, "is not a tweak of the catalog that applies without its own confirmation, or it does not take that number");
        if (changes.GroupBy(c => MediaChoices.ChangeOf(c)!.TweakId, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new MediaRequestFileException("applyChanges", $"{twice.Key} is in the list with two numbers");
        if (changes.Count > 0 && profile is null) throw new MediaRequestFileException("applyChanges", "needs a profile: the copied Tunero applies them at the first sign-in");
        var appx = CatalogData.Current.Appx;
        var unreviewed = Names(root, "removeUnreviewed",
            name => Debloat.DebloatService.IsSafeName(name) && !appx.Apps.Any(a => a.Matches(name)) && !appx.IsProtected(name) && !appx.IsUnreviewedExcluded(name) ? name : null,
            "is in the reviewed list, protected, a part of Windows or not a package name");

        RemovedOptions(root);

        var upgrades = OptionalBool(root, "allowUnsupportedUpgrades");
        if (upgrades && !unsupported.GetBoolean())
            throw new MediaRequestFileException("allowUnsupportedUpgrades", "needs allowUnsupported to be true");

        var keepScripts = OptionalBool(root, "keepIsoScripts");
        if (keepScripts && download) throw new MediaRequestFileException("keepIsoScripts", "only an own ISO can bring scripts; Microsoft's download has none");

        return new MediaRequestFile(source, language, edition, apps, setup, profile, unsupported.GetBoolean(), output,
            Optional(root, "appLanguage", AppLanguages), Optional(root, "theme", Themes))
        {
            InstallApps = install,
            RemoveUnreviewed = unreviewed,
            Compression = CompressionOf(root),
            NoReservedStorage = OptionalBool(root, "noReservedStorage"),
            AllowUnsupportedUpgrades = upgrades,
            ImageIndex = imageIndex,
            KeepIsoScripts = keepScripts,
            ApplyChanges = changes,
        };
    }

    /// <summary>
    /// Reads a file the user did not just write (the choices remembered from the last build): every value that no longer
    /// fits is left out and named in <see cref="Dropped"/> (an own ISO that is gone, a profile that was renamed, one app
    /// out of a list) and the rest is kept. Throws <see cref="MediaRequestFileException"/> only for text that is no JSON object.
    /// </summary>
    public static MediaRequestFile ParseKeepingWhatFits(string json, IReadOnlyList<InputProfile> keyboards)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(json) as JsonObject ?? throw new MediaRequestFileException("request", "must be a JSON object");
        }
        catch (JsonException ex)
        {
            throw new MediaRequestFileException("request", "not valid JSON: " + ex.Message);
        }
        var dropped = new List<MediaDroppedValue>();
        var standIns = new HashSet<string>(StringComparer.Ordinal);
        for (var round = 0; round < 64; round++)
        {
            try
            {
                return Parse(root.ToJsonString(), keyboards) with { Dropped = dropped, StandIns = standIns };
            }
            catch (MediaRequestFileException ex) when (ex.Field != "request")
            {
                var top = ex.Field.Split('.')[0];
                if (ex.Item is { } item && root[top] is JsonArray list)
                {
                    foreach (var entry in list.Where(n => n is JsonValue v && v.TryGetValue<string>(out var text) && Same(text, item)).ToList()) list.Remove(entry);
                    dropped.Add(new MediaDroppedValue(top, item));
                    continue;
                }
                // The whole value is wrong (or not a field at all): a stand-in that passes takes its place, and the page
                // applies none of it.
                var isDownload = root["source"] is JsonValue source && source.TryGetValue<string>(out var text0) && text0 == Download;
                switch (top)
                {
                    // The image index and the choice about its scripts belonged to the ISO that is gone: they go with it, without a name of their own.
                    case "source": root["source"] = Download; root["language"] = "en-us"; standIns.Add("language"); root.Remove("imageIndex"); root.Remove("keepIsoScripts"); break;
                    case "language" when !isDownload: root.Remove("language"); break;
                    case "language": root["language"] = "en-us"; break;
                    case "edition": root["edition"] = "Professional"; break;
                    case "removeApps": root["removeApps"] = new JsonArray(); break;
                    case "skipSetup" or "profile": root[top] = null; break;
                    case "allowUnsupported": root[top] = false; break;
                    case "output": root["output"] = Path.Combine(Path.GetTempPath(), "Tunero-stand-in.iso"); break;
                    default: root.Remove(top); break;
                }
                standIns.Add(top);
                if (!dropped.Contains(new MediaDroppedValue(top))) dropped.Add(new MediaDroppedValue(top));
            }
        }
        throw new MediaRequestFileException("request", "too many values that cannot be used");
    }

    /// <summary>
    /// The request file for the page's <paramref name="choices"/>, the inverse of <see cref="ToChoices"/>. A Tunero copy on
    /// the media gives the <paramref name="profile"/> and <paramref name="theme"/> (default: the copy's own). The app
    /// language is left out: a file read later builds in the language the app has then.
    /// </summary>
    public static MediaRequestFile FromChoices(MediaChoices choices, string? profile, string? theme)
    {
        var download = choices.Source.Download;
        return new MediaRequestFile(
            download is not null ? Download : choices.Source.IsoPath ?? throw new ArgumentException("The choices name no source.", nameof(choices)),
            download?.LanguageCode,
            choices.Edition,
            choices.RemoveApps.ToList(),
            choices.SkipSetup ? new MediaSetupChoice(choices.AccountName?.Trim() ?? "", choices.Region ?? "", choices.Keyboard ?? "") : null,
            choices.Tunero is { } copy ? profile ?? copy.Profile : null,
            choices.AllowUnsupported,
            choices.OutputIso,
            AppLanguage: null,
            Theme: choices.Tunero is { } themed ? theme ?? themed.Theme : null)
        {
            InstallApps = choices.InstallApps.ToList(),
            RemoveUnreviewed = choices.RemoveUnreviewed.ToList(),
            Compression = choices.Compression,
            NoReservedStorage = choices.Settings.NoReservedStorage,
            AllowUnsupportedUpgrades = choices.Settings.AllowUnsupportedUpgrades,
            ImageIndex = download is null ? choices.IsoIndex : null,
            KeepIsoScripts = download is null && choices.KeepIsoScripts,
            ApplyChanges = choices.ApplyChanges.ToList(),
        };
    }

    /// <summary>
    /// The request file for a build's request, as <see cref="FromChoices"/> gives it for the choices the request came from
    /// (<see cref="MediaChoices.ToRequest"/>): a work folder keeps it as choices.json (<see cref="MediaCheckpoint.ChoicesFileName"/>),
    /// so the page can apply the same choices before a resume. The region is the answer file's user locale, the keyboard its
    /// input locale; profile, theme and apps come from the first sign-in file.
    /// </summary>
    public static MediaRequestFile FromRequest(MediaRequest r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var download = r.Source.Download;
        var a = r.Answers;
        return new MediaRequestFile(
            download is not null ? Download : r.Source.IsoPath ?? throw new ArgumentException("The request names no source.", nameof(r)),
            download?.LanguageCode,
            r.Edition,
            r.RemoveApps.ToList(),
            a.SkipSetup ? new MediaSetupChoice(a.AccountName?.Trim() ?? "", a.UserLocale, a.InputLocale) : null,
            r.FirstSignIn?.Profile,
            a.AllowUnsupported,
            r.OutputIso,
            AppLanguage: null,
            Theme: r.FirstSignIn?.Theme)
        {
            InstallApps = r.FirstSignIn?.Apps?.ToList() ?? [],
            RemoveUnreviewed = r.RemoveUnreviewed.ToList(),
            Compression = r.Compression,
            NoReservedStorage = r.Settings.NoReservedStorage,
            AllowUnsupportedUpgrades = r.Settings.AllowUnsupportedUpgrades,
            ImageIndex = download is null ? r.IsoIndex : null,
            KeepIsoScripts = download is null && r.KeepIsoScripts,
            ApplyChanges = r.FirstSignIn?.Changes?.ToList() ?? [],
        };
    }

    /// <summary>The file as <see cref="Parse"/> reads it: camelCase, indented, every field it knows (null where allowed), "source" being "download" or the ISO's path.</summary>
    public string ToJson()
    {
        var root = new JsonObject
        {
            ["source"] = Source,
            ["language"] = Language,
            ["edition"] = Edition,
            ["removeApps"] = new JsonArray(RemoveApps.Select(a => (JsonNode?)a).ToArray()),
            ["skipSetup"] = SkipSetup is { } setup
                ? new JsonObject { ["accountName"] = setup.AccountName, ["region"] = setup.Region, ["keyboard"] = setup.Keyboard }
                : null,
            ["profile"] = Profile,
            ["allowUnsupported"] = AllowUnsupported,
            ["output"] = Output,
        };
        if (AppLanguage is not null) root["appLanguage"] = AppLanguage;
        if (Theme is not null) root["theme"] = Theme;
        root["installApps"] = new JsonArray(InstallApps.Select(a => (JsonNode?)a).ToArray());
        root["removeUnreviewed"] = new JsonArray(RemoveUnreviewed.Select(a => (JsonNode?)a).ToArray());
        root["compression"] = Compression == MediaCompression.Recovery ? RecoveryName : WimName;
        root["noReservedStorage"] = NoReservedStorage;
        root["allowUnsupportedUpgrades"] = AllowUnsupportedUpgrades;
        root["imageIndex"] = ImageIndex;
        root["keepIsoScripts"] = KeepIsoScripts;
        root["applyChanges"] = new JsonArray(ApplyChanges.Select(a => (JsonNode?)a).ToArray());
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>
    /// The page's choices for this request. <paramref name="catalog"/> is Microsoft's (a download picks its newest image for
    /// the language and edition, as the page does); <paramref name="tuneroExe"/> is the published exe, or null when this
    /// build is not one (the page then offers no profile either). Throws <see cref="MediaRequestFileException"/>.
    /// </summary>
    public MediaChoices ToChoices(IReadOnlyList<EsdFile>? catalog, string appLanguage, string? tuneroExe, string theme)
    {
        CheckTuneroCopy(tuneroExe);
        MediaSource source;
        var removeApps = RemoveApps;
        if (IsDownload)
        {
            var files = catalog ?? throw new ArgumentNullException(nameof(catalog), "A download needs the catalog.");
            if (MediaCatalog.Editions(files, Language!, MediaChoices.CatalogArchitecture) is not { Count: > 0 } editions)
                throw new MediaRequestFileException("language", $"Microsoft's catalog has no {MediaChoices.CatalogArchitecture} image in {Language}");
            var esd = MediaCatalog.Pick(files, Language!, MediaChoices.CatalogArchitecture, Edition)
                      ?? throw new MediaRequestFileException("edition", $"Microsoft's catalog has no {Edition} image in {Language} (it has {string.Join(", ", editions)})");
            source = new MediaSource(esd, null);
            // As on the page: of a measured image only the apps it holds (the build would skip the others anyway).
            if (MediaChoices.MeasuredApps(CatalogData.Current.MediaImages, esd) is { } measured)
                removeApps = MediaChoices.PageApps(CatalogData.Current.Appx, measured).Select(a => a.Name).Where(n => RemoveApps.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
        }
        else
        {
            source = new MediaSource(null, Source);
        }
        return new MediaChoices(source, Edition, IsDownload ? null : ImageIndex, null, AppLanguage ?? appLanguage, removeApps, SkipSetup is not null, SkipSetup?.AccountName,
            SkipSetup?.Region, SkipSetup?.Keyboard, AllowUnsupported, Profile is { } profile ? new TuneroCopy(tuneroExe!, profile, Theme ?? theme) : null, Output)
        {
            InstallApps = InstallApps,
            RemoveUnreviewed = RemoveUnreviewed,
            Compression = Compression,
            Settings = new MediaImageSettings(NoReservedStorage, AllowUnsupportedUpgrades),
            KeepIsoScripts = KeepIsoScripts,
            ApplyChanges = ApplyChanges,
        };
    }

    /// <summary>A profile needs the Tunero copy: <paramref name="tuneroExe"/> is the published exe, or null for any other build.</summary>
    public void CheckTuneroCopy(string? tuneroExe)
    {
        if (Profile is not null && tuneroExe is null)
            throw new MediaRequestFileException("profile", "the Tunero copy on the media needs the published single-file Tunero.exe; this is a development build (use null)");
    }

    private static IReadOnlyList<string> Apps(JsonElement value)
    {
        var offered = MediaChoices.OfferedApps(CatalogData.Current.Appx).ToList();
        if (value.ValueKind == JsonValueKind.String && value.GetString() == DefaultApps)
            return offered.Where(MediaChoices.ChosenByDefault).Select(a => a.Name).ToList();
        if (value.ValueKind != JsonValueKind.Array)
            throw new MediaRequestFileException("removeApps", $"must be \"{DefaultApps}\" (the page's default) or a list of app names ([] for none)");
        var names = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new MediaRequestFileException("removeApps", "every entry must be a string");
            var name = item.GetString()!;
            var app = offered.FirstOrDefault(a => Same(a.Name, name))
                      ?? throw new MediaRequestFileException("removeApps", $"{name} is not in the app list the page offers (appx.json, without protected apps)") { Item = name };
            if (!names.Contains(app.Name)) names.Add(app.Name);
        }
        return names;
    }

    private const string WimName = "wim";
    private const string RecoveryName = "recovery";

    /// <summary>The optional "compression": absent or null is "wim"; anything but "wim" or "recovery" (any case) is refused.</summary>
    private static MediaCompression CompressionOf(JsonElement obj)
    {
        if (!obj.TryGetProperty("compression", out var value) || value.ValueKind == JsonValueKind.Null) return MediaCompression.Wim;
        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
        if (Same(text, WimName)) return MediaCompression.Wim;
        if (Same(text, RecoveryName)) return MediaCompression.Recovery;
        throw new MediaRequestFileException("compression", $"must be \"{WimName}\" (faster build) or \"{RecoveryName}\" (smaller ISO), or null for \"{WimName}\"");
    }

    /// <summary>
    /// The fields of options removed on 2026-12-17 (<see cref="RemovedFieldNames"/>) in a file of an earlier version: absent,
    /// null, [] (removeParts) or false (preventDeviceEncryption) is accepted; anything else is refused as a whole field (the
    /// remembered choices leave it out and name it), since an ISO without the option would not be what the file asks for.
    /// </summary>
    private static void RemovedOptions(JsonElement obj)
    {
        if (obj.TryGetProperty("removeParts", out var parts) && parts.ValueKind != JsonValueKind.Null
            && !(parts.ValueKind == JsonValueKind.Array && parts.GetArrayLength() == 0))
            throw new MediaRequestFileException("removeParts",
                "the option to remove optional Windows parts was removed (an ISO built with it did not finish Windows setup in a test); use [] or leave the field out");
        if (obj.TryGetProperty("preventDeviceEncryption", out var encryption) && encryption.ValueKind is not (JsonValueKind.Null or JsonValueKind.False))
            throw new MediaRequestFileException("preventDeviceEncryption",
                "the option to keep device encryption off was removed (in a test the drive was encrypted anyway); use false or leave the field out");
    }

    /// <summary>The optional "imageIndex" of an own ISO: absent or null finds the image by the edition; a download has none.</summary>
    private static int? ImageIndexOf(JsonElement obj, bool download)
    {
        if (!obj.TryGetProperty("imageIndex", out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (download) throw new MediaRequestFileException("imageIndex", "only an own ISO has an image index; a download's image is found by the edition");
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var index) || index < 1)
            throw new MediaRequestFileException("imageIndex", "must be the image's number in the ISO, counted from 1 (or null to find the image by the edition)");
        return index;
    }

    /// <summary>An optional true or false: absent or null is false.</summary>
    private static bool OptionalBool(JsonElement obj, string field)
    {
        if (!obj.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null) return false;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new MediaRequestFileException(field, "must be true or false (or null for false)");
        return value.GetBoolean();
    }

    /// <summary>An optional list of names: absent or null gives none; <paramref name="check"/> returns the name to keep, or null to refuse it.</summary>
    private static IReadOnlyList<string> Names(JsonElement obj, string field, Func<string, string?> check, string refused)
    {
        if (!obj.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null) return [];
        if (value.ValueKind != JsonValueKind.Array) throw new MediaRequestFileException(field, "must be a list of strings ([] for none) or null");
        var names = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new MediaRequestFileException(field, "every entry must be a string");
            var name = item.GetString()!;
            var kept = check(name) ?? throw new MediaRequestFileException(field, $"{name} {refused}") { Item = name };
            if (!names.Contains(kept, StringComparer.OrdinalIgnoreCase)) names.Add(kept);
        }
        return names;
    }

    private static MediaSetupChoice? Setup(JsonElement value, IReadOnlyList<InputProfile> keyboards)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind != JsonValueKind.Object)
            throw new MediaRequestFileException("skipSetup", "must be an object with accountName, region and keyboard, or null to keep Windows' setup questions");
        Only(value, SetupFields, "skipSetup.");

        var account = Text(value, "accountName", "skipSetup.").Trim();
        if (AccountName.Problem(account) is { } problem)
            throw new MediaRequestFileException("skipSetup.accountName", problem switch
            {
                "Media_NameEmpty" => "is empty",
                "Media_NameTooLong" => "is longer than 20 characters",
                "Media_NameNotAscii" => "has a character outside printable ASCII (no umlauts or accents), which Windows Setup cannot create an account with",
                "Media_NameReserved" => $"{account} is reserved by Windows (an account or group name)",
                _ => $"{account} has a character Windows does not allow in a user name",
            });

        var regionName = Text(value, "region", "skipSetup.");
        var region = MediaLocales.IsLocaleName(regionName)
            ? MediaLocales.Regions().FirstOrDefault(c => Same(c.Name, regionName))
            : null;
        if (region is null)
            throw new MediaRequestFileException("skipSetup.region", $"{regionName} is not a region Windows knows (a specific culture like de-DE)");

        var keyboardCode = Text(value, "keyboard", "skipSetup.");
        if (!MediaLocales.IsInputLocale(keyboardCode) || keyboardCode.Contains(';'))
            throw new MediaRequestFileException("skipSetup.keyboard", $"{keyboardCode} is not an input profile like 0407:00000407");
        var keyboard = keyboards.FirstOrDefault(k => Same(k.Code, keyboardCode))
                       ?? throw new MediaRequestFileException("skipSetup.keyboard", $"{keyboardCode} is not a keyboard Windows sets up for any region");
        return new MediaSetupChoice(account, region.Name, keyboard.Code);
    }

    /// <summary>Refuses a field the request file does not have (a typo would otherwise be ignored); <paramref name="removed"/> are checked on their own.</summary>
    private static void Only(JsonElement obj, string[] fields, string prefix, string[]? removed = null)
    {
        foreach (var property in obj.EnumerateObject())
            if (!fields.Contains(property.Name, StringComparer.Ordinal) && removed?.Contains(property.Name, StringComparer.Ordinal) != true)
                throw new MediaRequestFileException(prefix + property.Name, $"not a field of the request file (fields: {string.Join(", ", fields)})");
    }

    /// <summary>An optional field: absent or null gives null, else one of <paramref name="allowed"/> (any case, returned as listed).</summary>
    private static string? Optional(JsonElement obj, string name, string[] allowed)
    {
        if (!obj.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind != JsonValueKind.String) throw new MediaRequestFileException(name, "must be a string or null");
        var text = value.GetString()!;
        return allowed.FirstOrDefault(a => Same(a, text))
               ?? throw new MediaRequestFileException(name, $"{text} is not {string.Join(", ", allowed[..^1])} or {allowed[^1]} (or null for the app's)");
    }

    private static JsonElement Required(JsonElement obj, string name, string prefix) =>
        obj.TryGetProperty(name, out var value) ? value : throw new MediaRequestFileException(prefix + name, "is missing");

    private static string Text(JsonElement obj, string name, string prefix = "")
    {
        var value = Required(obj, name, prefix);
        if (value.ValueKind != JsonValueKind.String) throw new MediaRequestFileException(prefix + name, "must be a string");
        var text = value.GetString()!;
        return text.Trim().Length == 0 && name != "accountName" ? throw new MediaRequestFileException(prefix + name, "is empty") : text;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
