using Optimizer.Core.Catalog;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Services;

public interface ISearchIndex
{
    /// <summary>Best matches first, in the current UI language. Safe to call from any thread.</summary>
    IReadOnlyList<SearchResult> Search(string query, int max = 30);
}

/// <summary>
/// The app's search (<see cref="SearchEngine"/>) with its content: the catalog, the tools and settings the pages offer,
/// and the lists the pages load at run time (<see cref="UpdateRuntime"/>). The fixed part is built for the UI language
/// on the first search and again after a language switch.
/// </summary>
public sealed class SearchIndex(TweakCatalog tweaks, CatalogData catalog) : ISearchIndex
{
    private readonly SearchEngine _engine = new();
    private readonly Lock _buildGate = new();
    private string? _language;

    public IReadOnlyList<SearchResult> Search(string query, int max = 30)
    {
        EnsureStatic(Loc.Instance.Language);
        return _engine.Search(query, max);
    }

    /// <summary>Replaces the items of one kind after a page loaded them (services, tasks, startup entries, installed apps).</summary>
    /// <param name="items">Page key, item id (what the page selects), title and one line of description.</param>
    public void UpdateRuntime(SearchKind kind, IEnumerable<(string Page, string ItemId, string Title, string Snippet)> items) =>
        _engine.UpdateRuntime(kind, items.Select(i => new SearchItem(kind, i.Page, i.ItemId, i.Title, i.Snippet, [i.ItemId])).ToList());

    private void EnsureStatic(string language)
    {
        if (Volatile.Read(ref _language) == language) return;
        lock (_buildGate)
        {
            if (_language == language) return;
            _engine.SetStatic(SearchEngine.CatalogItems(tweaks, catalog.NotIncluded, language).Concat(PageItems()).Concat(SymptomItems(catalog, language)).ToList());
            Volatile.Write(ref _language, language);
        }
    }

    /// <summary>
    /// Tools and settings, named with the page's own texts. Keywords hold words people search for that the title does
    /// not contain, in both languages. The page is a <see cref="ViewModels.Page"/> name. A test checks every key and page
    /// (a renamed key would otherwise drop its entry from the search without a sign).
    /// </summary>
    internal static readonly (SearchKind Kind, string Page, string TitleKey, string? HintKey, string[] Keywords)[] PageEntries =
        [
            (SearchKind.Tool, "Storage", "Storage_PageTitle", "Storage_PageHint", ["disk space", "large files", "treemap", "windirstat", "wiztree", "disk full", "drive full", "hard drive", "what uses space", "folder size", "free up space", "downloads", "videos", "photos", "speicherplatz", "große dateien", "festplatte", "festplatte voll", "laufwerk voll", "was belegt platz", "ordnergröße", "platz", "platz schaffen", "fotos"]),
            // Its own entry, so the hit opens the tab with Find duplicates and not the folder view.
            (SearchKind.Tool, "Storage", "Storage_TabDuplicates", "Storage_DuplicatesHint", ["duplicates", "duplicate files", "same file twice", "duplikate", "doppelte dateien", "doppelt"]),
            (SearchKind.Tool, "Storage", "Storage_TabGrown", "Storage_GrownSearchHint", ["what grew", "drive fills up", "getting full", "where did my space go", "compare", "wird immer voller", "wo ist mein platz hin", "vergleichen", "gewachsen"]),
            (SearchKind.Tool, "Tools", "Feat_Title", "Feat_Hint", ["optional features", "hyper-v", "wsl", "sandbox", ".net 3.5", "optionale features"]),
            (SearchKind.Tool, "Tools", "Prio_Title", "Prio_Hint", ["priority", "cpu priority", "process priority", "priorität", "process lasso"]),
            (SearchKind.Tool, "Tools", "PowerSleep_Title", "PowerSleep_Hint", ["sleep", "screen off", "screen timeout", "standby", "power button", "lid", "close lid", "powercfg", "energiesparmodus", "bildschirm ausschalten", "netzschalter", "deckel", "zuklappen", "ruhezustand"]),
            (SearchKind.Tool, "Tools", "Quick_Dns", "Quick_DnsHint", ["ipconfig flushdns", "dns cache"]),
            (SearchKind.Tool, "Tools", "Quick_Winsock", "Quick_WinsockHint", ["netsh winsock reset", "network repair", "netzwerk reparieren"]),
            (SearchKind.Tool, "Tools", "Quick_IpRenew", null, ["ipconfig renew", "ip address", "ip-adresse"]),
            (SearchKind.Tool, "Tools", "Quick_TcpIpReset", null, ["netsh int ip reset", "network reset"]),
            (SearchKind.Tool, "Tools", "Quick_AudioRestart", "Quick_AudioRestartHint", ["sound", "no sound", "audio", "audiosrv", "kein ton", "ton weg", "lautsprecher", "kopfhörer"]),
            (SearchKind.Tool, "Tools", "Quick_BluetoothRestart", "Quick_BluetoothRestartHint", ["bluetooth", "restart bluetooth", "headset", "controller", "bluetooth neu starten", "kopfhörer"]),
            (SearchKind.Tool, "Tools", "Quick_SearchRestart", "Quick_SearchRestartHint", ["windows search", "search broken", "wsearch", "windows-suche", "suche hängt", "suche findet nichts"]),
            (SearchKind.Tool, "Tools", "Quick_GraphicsRestart", "Quick_GraphicsRestartHint", ["black screen", "display driver", "restart graphics driver", "schwarzer bildschirm", "grafiktreiber neu starten"]),
            (SearchKind.Tool, "Tools", "Quick_TimeSync", "Quick_TimeSyncHint", ["clock", "time sync", "wrong time", "w32tm", "uhrzeit", "uhr falsch", "zeit synchronisieren"]),
            (SearchKind.Tool, "Tools", "Quick_PerfCounters", "Quick_PerfCountersHint", ["lodctr", "performance counters", "task manager empty", "leistungsindikatoren", "leistungszähler"]),
            (SearchKind.Tool, "Tools", "Quick_DiskScan", "Quick_DiskScanHint", ["chkdsk", "check disk", "file system errors", "festplatte prüfen", "laufwerk prüfen", "dateisystemfehler"]),
            (SearchKind.Tool, "Tools", "Quick_RecoveryEnable", "Quick_RecoveryEnableHint", ["reagentc", "winre", "recovery environment", "startup repair", "wiederherstellungsumgebung", "starthilfe", "pc zurücksetzen"]),
            (SearchKind.Tool, "Tools", "Quick_Explorer", "Quick_ExplorerHint", ["restart explorer", "taskbar frozen", "explorer neu starten"]),
            (SearchKind.Tool, "Tools", "Quick_IconCache", "Quick_IconCacheHint", ["icon cache", "iconcache.db", "blank icons", "symbolcache", "leere symbole"]),
            (SearchKind.Tool, "Tools", "Quick_DefenderUpdate", "Quick_DefenderUpdateHint", ["defender update", "virus definitions", "signature update", "virendefinitionen", "virenscanner", "virenschutz", "antivirus"]),
            (SearchKind.Tool, "Tools", "Quick_WingetSourceReset", "Quick_WingetSourceResetHint", ["winget repair", "winget source reset", "winget broken", "winget reparieren"]),
            (SearchKind.Tool, "Tools", "Quick_AdvancedStartup", "Quick_AdvancedStartupHint", ["safe mode", "abgesicherter modus", "advanced startup", "erweiterter start", "ddu"]),
            (SearchKind.Tool, "Tools", "Quick_BiosRestart", "Quick_BiosRestartHint", ["bios", "uefi", "firmware", "bios settings", "bios einstellungen", "ins bios"]),
            (SearchKind.Tool, "Tools", "Repair_Title", "Repair_Hint", ["windows update broken", "update repair", "softwaredistribution", "catroot2"]),
            (SearchKind.Tool, "Tools", "Health_SystemFiles", "Health_SystemFilesHint", ["sfc", "scannow", "dism", "restorehealth", "systemdateien", "repair windows", "windows reparieren"]),
            (SearchKind.Tool, "InstallMedia", "Media_Title", "Media_Intro", ["iso", "usb stick", "bootable usb", "install media", "installation media", "reinstall windows", "clean install", "media creation tool", "usb-stick", "installationsmedium", "windows neu installieren", "neuinstallation"]),
            // The pages of 1.x keep their old names as search words: Manual checks and Graphics & DNS.
            (SearchKind.Tool, "Overview", "Advisor_Title", "Advisor_Hint", ["manual checks", "advisor", "bios settings", "hardware checks", "manuelle prüfungen", "bios-einstellungen", "hardware prüfen"]),
            (SearchKind.Tool, "Games", "Games_Title", "Games_Hint", ["installed games", "my games", "steam", "epic games", "launcher", "installierte spiele", "meine spiele"]),
            (SearchKind.Tool, "Games", "Games_Add", "Games_AddTip", ["add game", "missing game", "spiel fehlt", "eigenes spiel"]),
            (SearchKind.Tool, "Games", "Games_Facts", "Games_FactsHint", ["advanced shader delivery", "shader", "xbox mode", "full screen experience", "xbox-modus", "vollbild"]),
            (SearchKind.Tool, "Games", "Net_NvidiaGlobal", null, ["graphics & dns", "grafik & dns", "nvidia control panel", "graphics driver", "nvidia-systemsteuerung", "grafiktreiber"]),
            (SearchKind.Tool, "Performance", "Throttle_Title", "Throttle_Hint", ["throttling", "thermal", "temperature", "drosselung", "temperatur"]),
            (SearchKind.Tool, "Performance", "Play_Title", "Play_Hint", ["stutter", "stuttering", "fps drops", "bottleneck", "cpu limit", "gpu limit", "low fps", "lag spikes", "frame time graph", "ruckler", "ruckelt", "spiel ruckelt", "fps einbrüche", "flaschenhals", "cpu-limit", "gpu-limit", "zu wenig fps"]),
            (SearchKind.Tool, "Performance", "Bench_Title", "Bench_Hint", ["fps", "frame time", "presentmon", "benchmark", "1% lows", "1 % low", "stutter", "spikes", "latency", "compare drivers", "ruckler", "latenz", "treiber vergleichen"]),
            (SearchKind.Tool, "Performance", "Slow_Title", "Slow_Hint", ["slow", "slow pc", "pc slow", "lagging", "freezes", "memory full", "disk 100", "what is using my pc", "langsam", "pc langsam", "ruckelt", "hängt", "arbeitsspeicher voll", "datenträger 100", "ausgelastet"]),
            (SearchKind.Tool, "Performance", "Throttle_LoadOwn", "Throttle_OwnHint", ["stress test", "load test", "cooling test", "cooler", "cpu hot", "new pc", "belastungstest", "lasttest", "kühler testen", "cpu heiß", "neuer pc"]),
            (SearchKind.Tool, "Health", "Health_Disks", null, ["smart", "ssd health", "hdd", "festplatte", "laufwerk"]),
            (SearchKind.Tool, "Health", "Health_Days", "Health_DaysMore", ["crash", "blue screen", "bluescreen", "bsod", "freeze", "event log", "reliability", "reliability monitor", "pc turns off", "absturz", "stürzt ab", "friert ein", "ereignisanzeige", "zuverlässigkeitsverlauf", "pc geht aus"]),
            (SearchKind.Tool, "Health", "Health_Protection", "Health_ProtectionHint", ["antivirus", "firewall", "defender", "uac", "bitlocker", "recovery key", "virenschutz", "benutzerkontensteuerung", "wiederherstellungsschlüssel", "geräteverschlüsselung"]),
            (SearchKind.Tool, "Health", "Health_Battery", "Health_BatteryMore", ["battery health", "battery life", "battery report", "standby", "hibernation", "wake up", "akkulaufzeit", "akkuzustand", "aufwachen", "aufklappen", "ruhezustand"]),
            (SearchKind.Tool, "Hardware", "Parts_Title", "Parts_Hint", ["xmp", "expo", "pcie", "refresh rate", "new pc", "does everything run", "neuer pc", "läuft alles", "ram-takt"]),
            (SearchKind.Tool, "Performance", "Sensors_Live", "Sensors_Hint", ["temperature", "fan", "clock", "sensors", "temperatur", "lüfter", "pawnio"]),
            (SearchKind.Tool, "Tools", "Net_Check", "Net_CheckHint", ["no internet", "internet not working", "connection lost", "network diagnostics", "wi-fi", "wifi", "router", "ping", "captive portal",
                "kein internet", "internet geht nicht", "keine verbindung", "netzwerkdiagnose", "wlan", "verbindung bricht ab", "problembehandlung netzwerk"]),
            (SearchKind.Tool, "Tools", "Net_DnsServers", "Net_DnsHint", ["dns", "cloudflare", "1.1.1.1", "quad9", "google dns", "adguard", "graphics & dns", "grafik & dns", "ipv6"]),
            (SearchKind.Tool, "Tools", "Net_Benchmark", "Net_BenchmarkHint", ["dns speed", "dns test", "namebench"]),
            (SearchKind.Tool, "Games", "Games_Profile", "Games_ProfileHint", ["nvidia profile", "per game", "v-sync", "vsync", "frame limit", "pro spiel", "bildratenbegrenzung"]),
            (SearchKind.Tool, "Cleanup", "Cleanup_Title", "Cleanup_Hint", ["temp", "temp files", "junk", "disk cleanup", "clean up", "windows.old", "previous windows", "old windows", "free up space", "disk full", "recycle bin", "temporär", "temporäre dateien", "datenträger bereinigen", "vorheriges windows", "altes windows", "aufräumen", "platz schaffen", "speicherplatz", "festplatte voll", "papierkorb", "müll", "löschen"]),
            (SearchKind.Tool, "Cleanup", "Cleanup_ComponentTitle", "Cleanup_ComponentHint", ["winsxs", "component store", "komponentenspeicher", "dism", "startcomponentcleanup"]),
            (SearchKind.Tool, "Debloat", "Debloat_Title", "Debloat_Hint", ["bloatware", "preinstalled apps", "remove apps", "ads", "apps entfernen", "apps löschen", "vorinstalliert", "werbung"]),
            (SearchKind.Tool, "Debloat", "Debloat_OneDriveTitle", null, ["onedrive", "uninstall onedrive"]),
            (SearchKind.Tool, "Debloat", "Debloat_EdgeTitle", "Debloat_EdgeText", ["edge", "microsoft edge", "uninstall edge", "edge entfernen", "edge deinstallieren", "browser"]),
            (SearchKind.Tool, "Debloat", "Programs_Title", "Programs_Hint", ["uninstall program", "programme deinstallieren", "installed apps", "bulk uninstall", "bulk crap uninstaller", "quiet uninstall", "leftovers", "delete program", "mehrere deinstallieren", "reste", "programme löschen", "programm entfernen", "programm löschen"]),
            (SearchKind.Tool, "Apps", "Apps_UpdateAll", null, ["winget upgrade", "update apps", "apps aktualisieren"]),
            (SearchKind.Tool, "Apps", "Apps_UpgradesTitle", "Apps_UpgradesHint", ["winget pin", "do not update", "ignore update", "skip update", "hold version", "nicht aktualisieren", "update ignorieren", "version behalten"]),
            (SearchKind.Tool, "Apps", "Apps_SearchTitle", "Apps_SearchHint", ["winget search", "find app", "install any app", "app suchen", "winget suche"]),
            (SearchKind.Tool, "Apps", "Drv_Title", "Drv_Hint", ["driver update", "treiber", "chipset", "graphics driver", "grafiktreiber"]),
            (SearchKind.Tool, "Apps", "Drv_CleanTitle", "Drv_CleanHint", ["ddu", "display driver uninstaller", "clean driver install"]),
            (SearchKind.Tool, "Startup", "Startup_Title", "Startup_Hint", ["autostart", "autoruns", "startup programs", "run key", "slow startup", "slow boot", "boot faster", "langsam", "langsamer start", "hochfahren", "startet langsam", "schneller starten"]),
            (SearchKind.Tool, "Startup", "Startup_SaveSnapshot", null, ["compare startup", "snapshot", "what changed"]),
            (SearchKind.Tool, "Changes", "Changes_RestorePoints", null, ["restore point", "system restore", "wiederherstellungspunkt", "systemwiederherstellung"]),
            (SearchKind.Tool, "Changes", "Changes_Transfer", "Changes_TransferText", ["export", "import", "backup settings", "other pc", "anderer pc", "anderen pc"]),
            (SearchKind.Tool, "Changes", "PassOn_Title", "PassOn_Hint", ["sell pc", "sell my pc", "give away", "reset this pc", "factory reset", "wipe pc", "hand over", "pc verkaufen", "verkaufen", "verschenken", "weitergeben", "pc zurücksetzen", "werkseinstellungen"]),
            (SearchKind.Tool, "Changes", "Report_Card", "Report_CardText", ["share", "report", "forum", "print", "html", "markdown", "helper", "teilen", "bericht", "drucken", "helfer"]),
            (SearchKind.Tool, "Changes", "Changes_UndoAll", null, ["revert", "restore defaults", "undo everything", "undo", "zurücksetzen", "rückgängig", "wiederherstellen"]),
            (SearchKind.Tool, "Changes", "Culprit_Title", "Culprit_Hint", ["not working", "broken", "stopped working", "problem after tweak", "find the cause", "geht nicht", "geht nicht mehr", "kaputt", "problem nach tweak", "ursache finden"]),
            (SearchKind.Tool, "Changes", "Past_Title", "Past_Hint", ["change history", "log", "what did tunero change", "export history", "protokoll", "was hat tunero geändert", "verlauf exportieren"]),
            (SearchKind.Setting, "Settings", "Settings_Language", null, ["deutsch", "english", "sprache"]),
            (SearchKind.Setting, "Settings", "Settings_Theme", null, ["dark mode", "light mode", "dunkel", "hell", "design"]),
            (SearchKind.Setting, "Settings", "Settings_TextSize", "Settings_TextSizeHint", ["text size", "font size", "bigger text", "scaling", "textgröße", "schriftgröße", "schrift größer", "skalierung"]),
            (SearchKind.Setting, "Settings", "Settings_Technical", "Settings_TechnicalHint", ["registry paths", "package names", "simple view", "registrierungspfade", "paketnamen", "einfache ansicht"]),
            (SearchKind.Setting, "Settings", "Settings_Reapply", null, ["reapply", "apply again", "after windows update", "scheduled task", "erneut anwenden", "nach windows-update", "geplante aufgabe"]),
            // Settings_Install has no entry: its card shows only on a copy that can still be installed.
            (SearchKind.Setting, "Settings", "StartMenu_Setting", "StartMenu_Hint", ["start menu", "shortcut", "verknüpfung", "startmenü"]),
            (SearchKind.Setting, "Settings", "Settings_Expert", "Settings_ExpertHint", ["advanced", "expert", "boot", "experte"]),
            (SearchKind.Setting, "Settings", "History_Setting", "History_Hint", ["delete history", "scan history", "clear history", "last scan", "what changed", "verlauf löschen", "scanverlauf", "letzter scan", "was hat sich geändert"]),
            (SearchKind.Setting, "Settings", "Update_AtStart", "Update_Hint", ["update tunero", "update pcoptimizer", "new version", "neue version"]),
            (SearchKind.Setting, "Settings", "Settings_Report", "Settings_ReportHint", ["bug", "issue", "fehler melden", "log"]),
            (SearchKind.Setting, "Settings", "Settings_ProblemReport", "Settings_ProblemReportText", ["diagnostics", "support", "log file", "diagnose", "fehlerbericht", "protokolldatei"]),
            (SearchKind.Setting, "Settings", "Uninstall_Setting", "Uninstall_Hint", ["uninstall", "remove", "deinstallieren", "entfernen"]),
            (SearchKind.Setting, "Settings", "About_Support", null, ["donate", "ko-fi", "support", "spenden", "unterstützen"]),
        ];

    /// <summary>"Games stutter": opens the Overview with what has to do with it.</summary>
    private static IEnumerable<SearchItem> SymptomItems(CatalogData catalog, string language) =>
        catalog.Symptoms.Symptoms.Select(s => new SearchItem(SearchKind.Symptom, "Overview", s.Id, s.Title[language], s.Sentence[language], s.Keywords));

    /// <summary>The entries of <see cref="PageEntries"/> in the UI language; a text the resources lack is left out instead of showing its key.</summary>
    private static IEnumerable<SearchItem> PageItems()
    {
        foreach (var (kind, page, titleKey, hintKey, keywords) in PageEntries)
        {
            var title = Loc.Instance[titleKey];
            if (title == titleKey) continue;
            var hint = hintKey is null ? "" : Loc.Instance[hintKey];
            // The title key names the card, so the page can open the tab it is on.
            yield return new SearchItem(kind, page, titleKey, title, hint == hintKey ? "" : hint, keywords);
        }
    }
}
