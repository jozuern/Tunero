using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

public interface ISearchIndex
{
    /// <summary>Best matches first, in the current UI language. Safe to call from any thread.</summary>
    IReadOnlyList<SearchResult> Search(string query, int max = 30);

    /// <summary>The same, and the closest there is when nothing matches every word.</summary>
    SearchAnswer Find(string query, int max = 30);
}

/// <summary>
/// The app's search (<see cref="SearchEngine"/>) with its content: the catalog, the pages with their tools and settings,
/// pages of Windows Settings, and the lists the pages load at run time (<see cref="UpdateRuntime"/>). The fixed part is
/// built for the UI language on the first search and again after a language switch.
/// </summary>
public sealed class SearchIndex(TweakCatalog tweaks, CatalogData catalog) : ISearchIndex
{
    private readonly SearchEngine _engine = new();
    private readonly Lock _buildGate = new();
    private string? _language;

    /// <summary>How often the fixed part was built (for the tests).</summary>
    internal int Built { get; private set; }

    /// <summary>
    /// Builds the fixed part for the UI language in the background, if it is not there: the filter of the Tweaks page searches
    /// on the window's thread, and its first key press would wait for it.
    /// </summary>
    internal Task PrepareAsync() => Task.Run(() => EnsureStatic(Loc.Instance.Language));

    public IReadOnlyList<SearchResult> Search(string query, int max = 30)
    {
        EnsureStatic(Loc.Instance.Language);
        return _engine.Search(query, max);
    }

    public SearchAnswer Find(string query, int max = 30)
    {
        EnsureStatic(Loc.Instance.Language);
        return _engine.Find(query, max);
    }

    /// <summary>The tweaks that match a text typed on the Tweaks page, by the same rules as the search of the whole app.</summary>
    public IReadOnlySet<string> TweakIds(string query) =>
        Search(query, int.MaxValue).Where(r => r.Kind == SearchKind.Tweak).Select(r => r.ItemId!).ToHashSet(StringComparer.Ordinal);

    /// <summary>Replaces the items of one kind after a page loaded them (services, tasks, startup entries, installed apps).</summary>
    /// <param name="items">Page key, item id (what the page selects), title and one line of description.</param>
    public void UpdateRuntime(SearchKind kind, IEnumerable<(string Page, string ItemId, string Title, string Snippet)> items) =>
        _engine.UpdateRuntime(kind, items.Select(i => new SearchItem(kind, i.Page, i.ItemId, i.Title, i.Snippet, [i.ItemId]) { Phrases = [] }).ToList());

    /// <summary>The games found on this PC: key of the row, name, a line about it, and the short names people use ("cs2").</summary>
    public void UpdateGames(IEnumerable<(string Key, string Name, string Line, IReadOnlyList<string> Names)> games) =>
        _engine.UpdateRuntime(SearchKind.Game, games.Select(g => new SearchItem(SearchKind.Game, "Games", g.Key, g.Name, g.Line, g.Names)).ToList());

    /// <summary>The profiles this PC offers, by id: a result shows where to choose one, it changes nothing.</summary>
    public void UpdateProfiles(IEnumerable<string> ids) =>
        _engine.UpdateRuntime(SearchKind.Setting, ids.Select(id => new SearchItem(SearchKind.Setting, "Overview", ProfileKey + id,
            $"{Loc.Instance["Profile_Label"]}: {Loc.Instance[ProfileKey + id]}", Loc.Instance[$"ProfileDesc_{id}"], ProfileWords.GetValueOrDefault(id) ?? [])).ToList());

    /// <summary>The start of a profile's string key; the rest is its id.</summary>
    internal const string ProfileKey = "Profile_";

    private static readonly Dictionary<string, string[]> ProfileWords = new()
    {
        ["battery"] = ["battery profile", "save battery", "akku sparen", "akkuprofil"],
        ["quiet"] = ["quiet", "cool", "leise", "kühl"],
        ["office"] = ["office", "work", "study", "büro", "arbeit", "uni", "homeoffice"],
        ["lowEnd"] = ["old pc", "old computer", "weak pc", "älterer pc", "alter pc", "alter rechner", "schwacher pc", "old laptop", "alter laptop"],
        ["gaming"] = ["gaming profile", "gaming profil"],
        ["laptopGaming"] = ["gaming laptop"],
    };

    private void EnsureStatic(string language)
    {
        if (Volatile.Read(ref _language) == language) return;
        lock (_buildGate)
        {
            if (_language == language) return;
            _engine.SetStatic(SearchEngine.CatalogItems(tweaks, catalog.NotIncluded, language).Select(i => WithPlainWords(i, language)).Concat(PageItems(catalog)).Concat(SymptomItems(catalog, language)).Concat(WindowsItems(catalog, language)).ToList());
            Built++;
            Volatile.Write(ref _language, language);
        }
    }

    /// <summary>
    /// A tweak or check is found by its everyday words too (<see cref="PlainTexts"/>): somebody types what a row says or what
    /// they want, not "telemetry". Only the title: the sentence below it names side effects, and "sound" would find the tweak
    /// that only mentions it.
    /// </summary>
    private static SearchItem WithPlainWords(SearchItem item, string language) =>
        item is { Kind: SearchKind.Tweak or SearchKind.Finding, ItemId: { } id } && PlainTexts.Of(id, language) is { Title: var title }
            ? item with { Keywords = [.. item.Keywords, title], Phrases = [.. item.Phrases ?? item.Keywords, title] }
            : item;

    /// <summary>
    /// Pages, tools and settings, named with the app's own texts. Keywords hold words people search for that the title does
    /// not contain, in both languages. The page is a <see cref="ViewModels.Page"/> name; an entry of kind Page has the name of a
    /// place or section (<see cref="Views.PlaceRegistry"/>) or a group of tweaks as its key. A test checks every key and page
    /// (a renamed key would otherwise drop its entry from the search without a sign).
    /// </summary>
    internal static readonly (SearchKind Kind, string Page, string TitleKey, string? HintKey, string[] Keywords)[] PageEntries =
        [
            // The places and their sections, by the names in the navigation. Words that a symptom answers ("pc slow", "disk full") stay with the symptom.
            (SearchKind.Page, "Overview", "Nav_Dashboard", "Search_OverviewHint", ["optimize", "scan", "scan again", "home", "readiness", "score", "recommended", "what is wrong with my pc", "optimieren", "scannen", "neu scannen", "startseite", "eignung", "empfohlen", "was stimmt nicht mit meinem pc"]),
            (SearchKind.Page, "Games", "Nav_Games", "Games_Hint", ["installed games", "my games", "steam", "epic games", "launcher", "installierte spiele", "meine spiele", "games", "game list", "steam games", "game settings", "spiele", "spieleliste", "spieleinstellungen"]),
            (SearchKind.Page, "Performance", "Place_Measure", "Perf_Hint", ["measure", "messen", "performance", "graphics settings", "leistung", "mehr leistung", "grafikeinstellungen"]),
            (SearchKind.Page, "Performance", "Section_Speed", "Perf_Hint", ["speed", "how fast is my pc", "geschwindigkeit", "wie schnell ist mein pc"]),
            (SearchKind.Page, "DriverDelays", "Delays_Title", "Delays_Hint", ["dpc", "isr", "dpc latency", "latencymon", "latency", "driver latency", "interrupts", "sound crackles", "audio crackling", "crackling sound", "audio dropouts", "micro stutter", "dpc latenz", "latenz", "treiberlatenz", "ton knackt", "knacken", "knackt", "sound knackt", "tonaussetzer", "audioaussetzer", "mikroruckler"]),
            (SearchKind.Page, "PowerPlan", "Section_PowerPlan", "PowerPlan_Hint", ["power plan settings", "edit power plan", "advanced power settings", "hidden power settings", "power options", "powercfg", "processor minimum state", "minimum processor state", "maximum processor state", "core parking", "processor boost", "usb selective suspend", "pci express link state", "link state power management", "aspm", "energieplan", "energiesparplan", "energieoptionen", "erweiterte energieeinstellungen", "verborgene energieeinstellungen", "minimaler leistungszustand", "minimaler leistungszustand des prozessors", "maximaler leistungszustand des prozessors", "kernparken", "prozessor boost", "selektives usb-energiesparen", "usb energiesparen", "pci express verbindungszustand", "verbindungszustand-energieverwaltung"]),
            (SearchKind.Page, "Setups", "Section_Setups", "Setups_Hint", ["setup", "setups", "preset", "presets", "profile", "profiles", "tweak list", "game mode setup", "switch setup", "voreinstellung", "voreinstellungen", "vorlage", "vorlagen", "profil", "profile wechseln", "setup wechseln"]),
            (SearchKind.Page, "Tweaks", "Nav_Tweaks", "Tweaks_Hint", ["tweaks", "all tweaks", "registry tweaks", "alle tweaks"]),
            (SearchKind.Page, "Startup", "Nav_Startup", "Startup_Hint", ["autostart", "autoruns", "startup programs", "run key", "boot faster", "hochfahren", "schneller starten", "programs start by themselves", "schneller hochfahren", "programme starten von selbst", "starts automatically", "startet automatisch"]),
            (SearchKind.Page, "Debloat", "Section_WindowsApps", "Debloat_Hint", ["bloatware", "preinstalled apps", "remove apps", "ads", "apps entfernen", "apps löschen", "vorinstalliert", "werbung", "debloat", "remove bloatware", "remove preinstalled apps", "copilot", "remove copilot", "disable copilot", "vorinstallierte apps entfernen", "bloatware entfernen", "copilot entfernen", "copilot deaktivieren"]),
            (SearchKind.Page, "Cleanup", "Section_Cleanup", "Cleanup_Hint", ["temp", "temp files", "junk", "disk cleanup", "clean up", "windows.old", "previous windows", "recycle bin", "temporär", "temporäre dateien", "datenträger bereinigen", "vorheriges windows", "aufräumen", "speicherplatz", "papierkorb", "müll", "löschen", "delete temp files", "junk files", "clean pc", "more space", "empty recycle bin", "browser cache", "clear cache", "shader cache", "ccleaner", "temporäre dateien löschen", "datenträgerbereinigung", "pc aufräumen", "platz machen", "speicherplatz freigeben", "papierkorb leeren", "cache leeren", "datenmüll", "old windows version", "alte windows-version"]),
            (SearchKind.Page, "Storage", "Section_Storage", "Storage_PageHint", ["disk space", "large files", "treemap", "windirstat", "wiztree", "hard drive", "what uses space", "folder size", "downloads", "videos", "photos", "speicherplatz", "große dateien", "was belegt platz", "ordnergröße", "platz", "fotos", "largest files", "biggest files", "what takes up space", "größte dateien", "was braucht platz"]),
            (SearchKind.Page, "Apps", "Section_GetApps", "Apps_Hint", ["install apps", "install programs", "download programs", "ninite", "winget", "apps installieren", "programme installieren", "programme herunterladen"]),
            (SearchKind.Page, "Health", "Place_ThisPc", "Health_Hint", ["health", "zustand", "pc health", "health check", "temperatures", "check hardware", "pc zustand", "temperaturen", "hardware prüfen"]),
            (SearchKind.Page, "Symptoms", "Place_Fix", "Section_SymptomsHint", ["tools", "repair", "repair pc", "fixes", "troubleshoot", "reparieren", "pc reparieren", "reparatur", "problembehandlung", "werkzeuge"]),
            (SearchKind.Page, "Services", "Section_Services", "Svc_Hint", ["services", "disable services", "services.msc", "background processes", "services at start", "dienste beim start", "dienste", "dienste deaktivieren", "hintergrundprozesse"]),
            (SearchKind.Page, "Services", "Section_Tasks", "Section_TasksHint", ["scheduled tasks", "task scheduler", "taskschd.msc", "tasks at sign-in", "aufgaben bei der anmeldung", "geplante aufgaben", "aufgabenplanung"]),
            (SearchKind.Page, "InstallMedia", "Nav_InstallMedia", "Media_Intro", ["iso", "usb stick", "bootable usb", "install media", "windows install media", "install medium", "installation media", "reinstall windows", "clean install", "media creation tool", "usb-stick", "installationsmedium", "windows neu installieren", "neuinstallation", "windows iso", "create windows usb", "windows stick", "bootable usb stick", "boot stick", "fresh install", "format pc", "rufus", "tiny11", "unattend", "autounattend", "local account", "without microsoft account", "unsupported pc", "bootstick", "bootfähiger usb stick", "windows neu aufsetzen", "pc neu aufsetzen", "formatieren", "lokales konto", "ohne microsoft konto", "nicht unterstützter pc"]),
            (SearchKind.Page, "Changes", "Nav_Changes", "Changes_Hint", ["changes", "history", "what changed", "änderungen", "verlauf", "was wurde geändert"]),
            (SearchKind.Page, "Hardware", "Section_Hardware", "Hw_Hint", ["system info", "system information", "specs", "pc specs", "hardware", "my hardware", "which graphics card", "what graphics card do i have", "which processor", "what cpu do i have", "how much ram", "ram", "mainboard", "motherboard", "windows version", "msinfo32", "cpu-z", "systeminfo", "systeminformationen", "pc daten", "welche grafikkarte", "welcher prozessor", "wie viel ram", "was ist eingebaut", "arbeitsspeicher", "hauptplatine", "how much memory do i have", "wie viel arbeitsspeicher habe ich"]),
            (SearchKind.Page, "Settings", "Nav_Settings", "Settings_Hint", ["settings", "options", "tunero settings", "einstellungen", "optionen"]),
            (SearchKind.Page, "Cleanup", "Place_Space", "Cleanup_Hint", ["free up space", "platz schaffen"]),
            (SearchKind.Page, "Debloat", "Place_Apps", "Debloat_PageHint", ["programs", "software", "programme"]),
            (SearchKind.Page, "Symptoms", "Section_Symptoms", "Section_SymptomsHint", ["problem", "problems", "help", "something does not work", "symptom", "symptoms", "probleme", "hilfe", "etwas geht nicht", "symptome"]),
            (SearchKind.Page, "Tools", "Section_Repairs", "Section_RepairsHint", ["repairs", "fixes and repair"]),
            (SearchKind.Page, "Tools", "Section_Network", "Section_NetworkHint", ["network", "internet", "netzwerk"]),
            (SearchKind.Page, "Tweaks", "Section_Tweaks", "Tweaks_Hint", ["windows settings", "windows-einstellungen"]),
            (SearchKind.Page, "Startup", "Section_StartPrograms", "Section_StartProgramsHint", []),
            (SearchKind.Page, "Startup", "Section_StartDrivers", "Section_StartDriversHint", []),
            (SearchKind.Page, "Startup", "Section_StartMore", "Section_StartMoreHint", ["browser helper objects", "winlogon", "appinit"]),
            (SearchKind.Page, "Startup", "Section_StartTimes", "Section_StartTimesHint", ["boot time", "how long does windows take to start", "startdauer", "wie lange braucht windows zum starten"]),
            (SearchKind.Page, "Games", "Section_GraphicsDriver", "Section_GraphicsDriverHint", []),
            (SearchKind.Page, "Health", "Health_Stability", "Health_Hint", []),
            (SearchKind.Page, "Health", "Section_Condition", "Health_Hint", []),
            // The groups of the Tweaks page.
            (SearchKind.Page, "Tweaks", "Tweaks_SectionPerformance", "Search_TweakGroupHint", ["power settings", "energieoptionen"]),
            (SearchKind.Page, "Tweaks", "Tweaks_SectionNetwork", "Search_TweakGroupHint", ["network", "network settings", "netzwerk", "netzwerkeinstellungen"]),
            (SearchKind.Page, "Tweaks", "Tweaks_SectionBackground", "Search_TweakGroupHint", ["notifications", "benachrichtigungen"]),
            (SearchKind.Page, "Tweaks", "Tweaks_SectionPrivacy", "Search_TweakGroupHint", ["privacy", "tracking", "stop tracking", "data collection", "spying", "spioniert", "datenschutz", "datensammlung", "überwachung", "ausspionieren", "privatsphäre", "privacy settings", "datenschutzeinstellungen"]),
            (SearchKind.Page, "Tweaks", "Tweaks_SectionSecurity", "Search_TweakGroupHint", ["security", "sicherheit"]),
            (SearchKind.Page, "Tweaks", "Tweaks_SectionDesktop", "Search_TweakGroupHint", ["taskbar", "explorer", "start menu", "desktop", "taskleiste", "startmenü", "aussehen"]),
            (SearchKind.Page, "Tweaks", "Tweaks_SectionBrowser", "Search_TweakGroupHint", ["browser", "chrome", "brave"]),
            (SearchKind.Page, "Tweaks", "Tweaks_SectionEdge", "Search_TweakGroupHint", ["edge settings", "edge einstellungen"]),
            (SearchKind.Tool, "Storage", "Storage_TabDuplicates", "Storage_DuplicatesHint", ["duplicates", "duplicate files", "same file twice", "duplikate", "doppelte dateien", "doppelt", "duplicate photos", "doppelte fotos"]),
            (SearchKind.Tool, "Storage", "Storage_TabGrown", "Storage_GrownSearchHint", ["what grew", "drive fills up", "getting full", "where did my space go", "compare", "wird immer voller", "wo ist mein platz hin", "vergleichen", "gewachsen"]),
            (SearchKind.Tool, "Tools", "Feat_Title", "Feat_Hint", ["optional features", "hyper-v", "wsl", "sandbox", ".net 3.5", "optionale features"]),
            (SearchKind.Tool, "Tools", "Prio_Title", "Prio_Hint", ["priority", "cpu priority", "process priority", "priorität", "process lasso"]),
            (SearchKind.Tool, "Tools", "PowerSleep_Title", "PowerSleep_Hint", ["sleep", "screen off", "screen timeout", "standby", "power button", "lid", "close lid", "powercfg", "energiesparmodus", "bildschirm ausschalten", "netzschalter", "deckel", "zuklappen", "ruhezustand"]),
            (SearchKind.Tool, "Tools", "Quick_Dns", "Quick_DnsHint", ["ipconfig flushdns", "dns cache", "website does not load", "seite lädt nicht", "internet repair", "internet reparieren"]),
            (SearchKind.Tool, "Tools", "Quick_Winsock", "Quick_WinsockHint", ["netsh winsock reset", "network repair", "netzwerk reparieren", "internet repair", "internet reparieren"]),
            (SearchKind.Tool, "Tools", "Quick_IpRenew", null, ["ipconfig renew", "ip address", "ip-adresse", "no internet", "internet", "no wifi", "wifi", "no connection", "internet connection", "internetverbindung", "kein internet", "kein wlan", "wlan", "keine verbindung"]),
            (SearchKind.Tool, "Tools", "Quick_TcpIpReset", null, ["netsh int ip reset", "network reset", "internet repair", "internet reparieren"]),
            (SearchKind.Tool, "Tools", "Quick_AudioRestart", "Quick_AudioRestartHint", ["sound", "no sound", "audio", "audiosrv", "kein ton", "ton weg", "lautsprecher", "kopfhörer", "sound gone", "headset", "speakers", "microphone", "ton", "mikrofon"]),
            (SearchKind.Tool, "Tools", "Quick_PrintRestart", "Quick_PrintRestartHint", ["printer", "print spooler", "spooler", "print queue", "print job stuck", "drucker", "druckerwarteschlange", "druckauftrag hängt", "drucker druckt nicht"]),
            (SearchKind.Tool, "Tools", "Quick_BluetoothRestart", "Quick_BluetoothRestartHint", ["bluetooth", "restart bluetooth", "headset", "controller", "bluetooth neu starten", "kopfhörer", "bluetooth not working", "bluetooth headset", "controller does not connect", "bluetooth geht nicht", "controller verbindet sich nicht"]),
            (SearchKind.Tool, "Tools", "Quick_SearchRestart", "Quick_SearchRestartHint", ["windows search", "search broken", "wsearch", "windows-suche", "suche hängt", "suche findet nichts", "windows search not working", "start menu search", "windows suche geht nicht"]),
            (SearchKind.Tool, "Tools", "Quick_GraphicsRestart", "Quick_GraphicsRestartHint", ["black screen", "display driver", "restart graphics driver", "schwarzer bildschirm", "grafiktreiber neu starten", "driver crash", "display driver stopped", "win ctrl shift b", "bild schwarz", "treiber abgestürzt"]),
            (SearchKind.Tool, "Tools", "Quick_TimeSync", "Quick_TimeSyncHint", ["clock", "time sync", "wrong time", "w32tm", "uhrzeit", "uhr falsch", "zeit synchronisieren", "clock wrong", "time", "uhrzeit falsch"]),
            (SearchKind.Tool, "Tools", "Quick_PerfCounters", "Quick_PerfCountersHint", ["lodctr", "performance counters", "task manager empty", "leistungsindikatoren", "leistungszähler", "task manager leer"]),
            (SearchKind.Tool, "Tools", "Quick_DiskScan", "Quick_DiskScanHint", ["chkdsk", "check disk", "file system errors", "festplatte prüfen", "laufwerk prüfen", "dateisystemfehler", "disk error", "datenträgerfehler"]),
            (SearchKind.Tool, "Tools", "Quick_RecoveryEnable", "Quick_RecoveryEnableHint", ["reagentc", "winre", "recovery environment", "startup repair", "wiederherstellungsumgebung", "starthilfe", "pc zurücksetzen", "reset this pc"]),
            (SearchKind.Tool, "Tools", "Quick_Explorer", "Quick_ExplorerHint", ["restart explorer", "taskbar frozen", "explorer neu starten", "taskbar freezes", "start menu not opening", "taskleiste hängt", "startmenü geht nicht"]),
            (SearchKind.Tool, "Tools", "Quick_IconCache", "Quick_IconCacheHint", ["icon cache", "iconcache.db", "blank icons", "symbolcache", "leere symbole"]),
            (SearchKind.Tool, "Tools", "Quick_DefenderUpdate", "Quick_DefenderUpdateHint", ["defender update", "virus definitions", "signature update", "virendefinitionen", "virenscanner", "virenschutz", "antivirus"]),
            (SearchKind.Tool, "Tools", "Quick_WingetSourceReset", "Quick_WingetSourceResetHint", ["winget repair", "winget source reset", "winget broken", "winget reparieren"]),
            (SearchKind.Tool, "Tools", "Quick_AdvancedStartup", "Quick_AdvancedStartupHint", ["safe mode", "abgesicherter modus", "advanced startup", "erweiterter start", "ddu", "startup repair", "starthilfe"]),
            (SearchKind.Tool, "Tools", "Quick_BiosRestart", "Quick_BiosRestartHint", ["bios", "uefi", "firmware", "bios settings", "bios einstellungen", "ins bios"]),
            (SearchKind.Tool, "Tools", "Repair_Title", "Repair_Hint", ["windows update broken", "update repair", "softwaredistribution", "catroot2", "windows update stuck", "windows update error", "update failed", "windows update hängt", "windows update fehler", "update schlägt fehl"]),
            (SearchKind.Tool, "Tools", "Health_SystemFiles", "Health_SystemFilesHint", ["sfc", "scannow", "dism", "restorehealth", "systemdateien", "repair windows", "windows reparieren", "corrupt files", "windows broken", "beschädigte dateien", "windows kaputt"]),
            // The pages of 1.x keep their old names as search words: Manual checks and Graphics & DNS.
            (SearchKind.Tool, "Overview", "Advisor_Title", "Advisor_Hint", ["manual checks", "advisor", "bios settings", "hardware checks", "manuelle prüfungen", "bios-einstellungen", "hardware prüfen"]),
            (SearchKind.Tool, "Games", "Games_Add", "Games_AddTip", ["add game", "missing game", "spiel fehlt", "eigenes spiel"]),
            (SearchKind.Tool, "Games", "Games_Facts", "Games_FactsHint", ["advanced shader delivery", "shader", "xbox mode", "full screen experience", "xbox-modus", "vollbild"]),
            (SearchKind.Tool, "Games", "Net_NvidiaGlobal", null, ["graphics & dns", "grafik & dns", "nvidia control panel", "graphics driver", "nvidia-systemsteuerung", "grafiktreiber", "nvidia systemsteuerung"]),
            (SearchKind.Tool, "Performance", "Throttle_Title", "Throttle_Hint", ["throttling", "thermal", "temperature", "drosselung", "temperatur", "overheating", "cpu too hot", "überhitzung"]),
            (SearchKind.Tool, "Performance", "Play_Title", "Play_Hint", ["stutter", "stuttering", "fps drops", "bottleneck", "cpu limit", "gpu limit", "low fps", "lag spikes", "frame time graph", "ruckler", "ruckelt", "spiel ruckelt", "fps einbrüche", "flaschenhals", "cpu-limit", "gpu-limit", "zu wenig fps"]),
            (SearchKind.Tool, "Performance", "Bench_Title", "Bench_Hint", ["fps", "frame time", "presentmon", "benchmark", "1% lows", "1 % low", "stutter", "spikes", "latency", "compare drivers", "ruckler", "latenz", "treiber vergleichen", "fps test", "fps counter", "measure fps", "fps messen", "fps anzeigen"]),
            (SearchKind.Tool, "Performance", "Slow_Title", "Slow_Hint", ["slow", "slow pc", "pc slow", "lagging", "freezes", "memory full", "disk 100", "what is using my pc", "langsam", "pc langsam", "ruckelt", "hängt", "arbeitsspeicher voll", "datenträger 100", "ausgelastet"]),
            (SearchKind.Tool, "Performance", "Throttle_OwnName", "Throttle_OwnHint", ["stress test", "load test", "cooling test", "cooler", "cpu hot", "new pc", "belastungstest", "lasttest", "kühler testen", "cpu heiß", "neuer pc"]),
            (SearchKind.Tool, "Health", "Health_Disks", null, ["smart", "ssd health", "hdd", "festplatte", "laufwerk", "check hard drive", "ssd wear", "festplatte prüfen", "ssd zustand", "ssd dying", "hard drive failing", "festplatte defekt", "festplatte kaputt"]),
            (SearchKind.Tool, "Health", "Health_Days", "Health_DaysMore", ["crash", "blue screen", "bluescreen", "bsod", "freeze", "event log", "reliability", "reliability monitor", "pc turns off", "absturz", "stürzt ab", "friert ein", "ereignisanzeige", "zuverlässigkeitsverlauf", "pc geht aus"]),
            (SearchKind.Tool, "Health", "Health_Protection", "Health_ProtectionHint", ["antivirus", "firewall", "defender", "uac", "bitlocker", "recovery key", "virenschutz", "benutzerkontensteuerung", "wiederherstellungsschlüssel", "geräteverschlüsselung"]),
            (SearchKind.Tool, "Health", "Health_Battery", "Health_BatteryMore", ["battery health", "battery life", "battery report", "standby", "hibernation", "wake up", "akkulaufzeit", "akkuzustand", "aufwachen", "aufklappen", "ruhezustand"]),
            (SearchKind.Tool, "Hardware", "Parts_Title", "Parts_Hint", ["xmp", "expo", "pcie", "new pc", "does everything run", "neuer pc", "läuft alles", "ram-takt"]),
            (SearchKind.Tool, "Performance", "Sensors_Live", "Sensors_Hint", ["temperature", "fan", "clock", "sensors", "temperatur", "lüfter", "pawnio", "cpu temperature", "gpu temperature", "overheating", "pc hot", "hot", "fan speed", "cpu temperatur", "gpu temperatur", "pc heiß", "heiß", "überhitzung", "lüfterdrehzahl", "how hot is my cpu", "wie warm ist meine cpu"]),
            (SearchKind.Tool, "Tools", "Net_Check", "Net_CheckHint", ["no internet", "internet not working", "connection lost", "network diagnostics", "wi-fi", "wifi", "router", "ping", "captive portal",
                "kein internet", "internet geht nicht", "keine verbindung", "netzwerkdiagnose", "wlan", "verbindung bricht ab", "problembehandlung netzwerk", "no internet connection", "keine internetverbindung"]),
            (SearchKind.Tool, "Tools", "Net_DnsServers", "Net_DnsHint", ["dns", "cloudflare", "1.1.1.1", "quad9", "google dns", "adguard", "graphics & dns", "grafik & dns", "ipv6", "change dns", "dns ändern"]),
            (SearchKind.Tool, "Tools", "Net_Benchmark", "Net_BenchmarkHint", ["dns speed", "dns test", "namebench"]),
            (SearchKind.Tool, "Games", "Access_Title", "Access_Hint", ["anti-cheat", "anti cheat", "anticheat", "vanguard", "faceit", "easy anti-cheat", "eac", "battleye", "schummelschutz", "spiel startet nicht", "game does not start"]),
            (SearchKind.Tool, "Games", "Trial_Title", "Trial_Hint", ["before after", "does it help", "compare fps", "fps test", "test a tweak", "faster or slower", "vorher nachher", "bringt das was", "hilft das", "fps vergleichen", "fps-test", "tweak testen"]),
            (SearchKind.Tool, "Games", "Games_Profile", "Games_ProfileHint", ["nvidia profile", "per game", "v-sync", "vsync", "frame limit", "pro spiel", "bildratenbegrenzung"]),
            (SearchKind.Tool, "Cleanup", "Cleanup_ComponentTitle", "Cleanup_ComponentHint", ["winsxs", "component store", "komponentenspeicher", "dism", "startcomponentcleanup", "old updates", "alte updates"]),
            (SearchKind.Tool, "Debloat", "Debloat_OneDriveTitle", null, ["onedrive", "uninstall onedrive", "remove onedrive", "onedrive entfernen"]),
            (SearchKind.Tool, "Debloat", "Debloat_EdgeTitle", "Debloat_EdgeText", ["edge", "microsoft edge", "uninstall edge", "edge entfernen", "edge deinstallieren", "browser"]),
            (SearchKind.Tool, "Debloat", "Programs_Title", "Programs_Hint", ["uninstall program", "programme deinstallieren", "installed apps", "bulk uninstall", "bulk crap uninstaller", "quiet uninstall", "leftovers", "delete program", "mehrere deinstallieren", "reste", "programme löschen", "programm entfernen", "programm löschen", "uninstall programs", "remove software", "software entfernen"]),
            (SearchKind.Tool, "Apps", "Apps_UpdateAll", null, ["winget upgrade", "update apps", "apps aktualisieren", "update all programs", "update software", "alle programme aktualisieren", "software aktualisieren"]),
            (SearchKind.Tool, "Apps", "Apps_UpgradesTitle", "Apps_UpgradesHint", ["winget pin", "do not update", "ignore update", "skip update", "hold version", "nicht aktualisieren", "update ignorieren", "version behalten"]),
            (SearchKind.Tool, "Apps", "Apps_SearchTitle", "Apps_SearchHint", ["winget search", "find app", "install any app", "app suchen", "winget suche"]),
            (SearchKind.Tool, "Apps", "Drv_Title", "Drv_Hint", ["driver update", "treiber", "chipset", "graphics driver", "grafiktreiber", "update drivers", "nvidia driver update", "amd driver update", "graphics driver update", "treiber aktualisieren", "nvidia treiber", "grafiktreiber aktualisieren", "nvidia treiber aktualisieren", "grafikkartentreiber", "treiberupdate"]),
            (SearchKind.Tool, "Apps", "Drv_CleanTitle", "Drv_CleanHint", ["ddu", "display driver uninstaller", "clean driver install"]),
            (SearchKind.Tool, "Startup", "Startup_SaveSnapshot", null, ["compare startup", "snapshot", "what changed"]),
            (SearchKind.Tool, "Changes", "Changes_RestorePoints", null, ["restore point", "system restore", "wiederherstellungspunkt", "systemwiederherstellung", "safe", "is it safe", "backup", "sicher", "ist das sicher", "sicherung", "restore points", "wiederherstellungspunkte"]),
            (SearchKind.Tool, "Changes", "Changes_Transfer", "Changes_TransferText", ["export", "import", "backup settings", "other pc", "anderer pc", "anderen pc"]),
            (SearchKind.Tool, "Changes", "PassOn_Title", "PassOn_Hint", ["sell pc", "sell my pc", "give away", "reset this pc", "factory reset", "wipe pc", "hand over", "pc verkaufen", "verkaufen", "verschenken", "weitergeben", "pc zurücksetzen", "werkseinstellungen"]),
            (SearchKind.Tool, "Changes", "Report_Card", "Report_CardText", ["share", "report", "forum", "print", "html", "markdown", "helper", "teilen", "bericht", "drucken", "helfer"]),
            (SearchKind.Tool, "Changes", "Changes_UndoAll", null, ["revert", "restore defaults", "undo everything", "undo", "zurücksetzen", "rückgängig", "wiederherstellen", "undo changes", "änderungen rückgängig machen"]),
            (SearchKind.Tool, "Changes", "Culprit_Title", "Culprit_Hint", ["not working", "broken", "stopped working", "problem after tweak", "find the cause", "geht nicht", "geht nicht mehr", "kaputt", "problem nach tweak", "ursache finden"]),
            (SearchKind.Tool, "Changes", "Past_Title", "Past_Hint", ["change history", "log", "what did tunero change", "export history", "protokoll", "was hat tunero geändert", "verlauf exportieren"]),
            (SearchKind.Setting, "Settings", "Settings_Language", null, ["deutsch", "english", "sprache", "change language", "sprache ändern"]),
            (SearchKind.Setting, "Settings", "Settings_Theme", null, ["dark mode", "light mode", "dunkel", "hell", "design"]),
            (SearchKind.Setting, "Settings", "Settings_TextSize", "Settings_TextSizeHint", ["text size", "font size", "bigger text", "scaling", "textgröße", "schriftgröße", "schrift größer", "skalierung", "text too small", "zoom", "schrift zu klein", "schrift", "lesbar"]),
            (SearchKind.Setting, "Settings", "Settings_View", "Settings_ViewHint", ["registry paths", "package names", "simple view", "full view", "advanced view", "show everything", "technical details", "registrierungspfade", "paketnamen", "einfache ansicht", "vollständige ansicht", "alles anzeigen", "technische details"]),
            (SearchKind.Setting, "Settings", "Settings_Reapply", null, ["reapply", "apply again", "after windows update", "scheduled task", "erneut anwenden", "nach windows-update", "geplante aufgabe", "windows resets settings", "nach windows update", "windows setzt einstellungen zurück"]),
            // Settings_Install has no entry: its card shows only on a copy that can still be installed.
            (SearchKind.Setting, "Settings", "StartMenu_Setting", "StartMenu_Hint", ["start menu", "shortcut", "verknüpfung", "startmenü"]),
            (SearchKind.Setting, "Settings", "Settings_Expert", "Settings_ExpertHint", ["advanced", "expert", "expert mode", "risky", "boot", "experte", "expertenmodus", "riskant"]),
            (SearchKind.Setting, "Settings", "History_Setting", "History_Hint", ["delete history", "scan history", "clear history", "last scan", "what changed", "verlauf löschen", "scanverlauf", "letzter scan", "was hat sich geändert"]),
            (SearchKind.Setting, "Settings", "Update_AtStart", "Update_Hint", ["update tunero", "update pcoptimizer", "new version", "neue version"]),
            (SearchKind.Setting, "Settings", "Settings_Report", "Settings_ReportHint", ["bug", "issue", "fehler melden", "log"]),
            (SearchKind.Setting, "Settings", "Settings_ProblemReport", "Settings_ProblemReportText", ["diagnostics", "support", "log file", "diagnose", "fehlerbericht", "protokolldatei"]),
            (SearchKind.Setting, "Settings", "Uninstall_Setting", "Uninstall_Hint", ["uninstall", "remove", "deinstallieren", "entfernen"]),
            (SearchKind.Setting, "Settings", "Settings_Keyboard", null, ["shortcuts", "keyboard shortcuts", "hotkeys", "screen reader", "narrator", "accessibility", "tastenkürzel", "tastenkombination", "bildschirmleser", "sprachausgabe", "barrierefreiheit"]),
            (SearchKind.Setting, "Settings", "About_Support", null, ["donate", "ko-fi", "support", "spenden", "unterstützen"]),
        ];

    /// <summary>The place and the section where a result of the search is; null when it is on no page.</summary>
    internal static (Views.PlaceInfo Place, Views.PlaceSection Section)? PlaceOf(string page, string? key, SearchKind kind = SearchKind.Page)
    {
        if (Views.PageRegistry.Named(page) is not { } at) return null;
        if (Views.PlaceRegistry.Section(key) is { } named && named.Page == at.Id) return Views.PlaceRegistry.At(named.Page, named.Tab);
        return Views.PlaceRegistry.At(at.Id, kind switch
        {
            SearchKind.Service or SearchKind.DebloatApp or SearchKind.AppInstall or SearchKind.Game => 0,
            SearchKind.ScheduledTask or SearchKind.InstalledProgram => 1,
            SearchKind.StartupEntry => null,
            _ => key is null ? null : at.Tabs?.TabOf(key),
        });
    }

    /// <summary>"Games stutter": opens its list on the page of the symptoms. The words on its tile find it too.</summary>
    private static IEnumerable<SearchItem> SymptomItems(CatalogData catalog, string language) =>
        catalog.Symptoms.Symptoms.Select(s => new SearchItem(SearchKind.Symptom, "Symptoms", s.Id, s.Title[language], s.Sentence[language], [.. s.Keywords, .. s.ExampleWords]));

    /// <summary>What Windows switches itself: opens its page of Windows Settings.</summary>
    private static IEnumerable<SearchItem> WindowsItems(CatalogData catalog, string language) =>
        catalog.WindowsSettings.Settings.Select(s => new SearchItem(SearchKind.WindowsSetting, "", s.Id, s.Title[language], s.Text[language], s.Keywords, s.Uri));

    /// <summary>The entries of <see cref="PageEntries"/> in the UI language; a text the resources lack is left out instead of showing its key.</summary>
    private static IEnumerable<SearchItem> PageItems(CatalogData catalog)
    {
        foreach (var (kind, page, titleKey, hintKey, keywords) in PageEntries)
        {
            var title = Loc.Instance[titleKey];
            if (title == titleKey) continue;
            var hint = hintKey is null ? "" : Loc.Instance[hintKey];
            // The title key names the card, so the page can open the tab it is on.
            var item = new SearchItem(kind, page, titleKey, title, hint == hintKey ? "" : hint, keywords);
            // A well-known game leads to the Games page also when it is not installed, or not found yet; the game itself comes first.
            yield return titleKey == "Nav_Games" ? item with { Keywords = [.. keywords, .. catalog.Games.Games.SelectMany(g => new[] { g.Id, g.Name })], Phrases = keywords } : item;
        }
    }
}
