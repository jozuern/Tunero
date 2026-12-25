using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What people type and the first result they get, one line per query: the words of players, of helpers and of people
/// with an old PC, with typing errors, compounds, plurals and missing umlauts. A new keyword or entry that pushes one of
/// them down shows here.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class SearchQueryTests : IDisposable
{
    private readonly string _language = Loc.Instance.Language;

    public void Dispose() => Loc.Instance.SetLanguage(_language);

    /// <summary>
    /// Language, query, the id of the first result: a tweak, check or symptom, the title's string key of a page, tool or
    /// setting, "not:" and the id of a tweak left out, "win:" and the id of a Windows setting.
    /// </summary>
    private const string Queries = """
        en | pc slow | slowPc
        en | my computer is so slow | slowPc
        en | make pc faster | slowPc
        en | why is my laptop so laggy | slowPc
        en | fps boost | lowFrameRate
        en | more fps | lowFrameRate
        en | low fps | lowFrameRate
        en | stuttering | gamesStutter
        en | game stutters | gamesStutter
        en | games keep stuttering | gamesStutter
        en | 144hz | F1.refresh
        en | monitor only 60 hz | F1.refresh
        en | my screen is stuck at 60hz | F1.refresh
        en | input lag | inputDelay
        en | high ping | highPing
        en | no sound | Quick_AudioRestart
        en | sound not working | Quick_AudioRestart
        en | no internet | Net_Check
        en | wifi not working | Net_Check
        en | internet not working | Net_Check
        en | slow wifi | F25.wifiBand
        en | driver update | Drv_Title
        en | nvidia driver update | Drv_Title
        en | update my graphics driver | Drv_Title
        en | privacy | Tweaks_SectionPrivacy
        en | stop tracking | Tweaks_SectionPrivacy
        en | is windows spying on me | Tweaks_SectionPrivacy
        en | disable telemetry | privacy.telemetryOff
        en | system info | Nav_Hardware
        en | what graphics card do i have | Nav_Hardware
        en | how much memory do i have | Nav_Hardware
        en | ram speed | A.xmp
        en | bitlocker | Health_Protection
        en | free up space | driveFull
        en | disk full | driveFull
        en | c drive is full | driveFull
        en | what takes up space | Storage_PageTitle
        en | biggest files | Storage_PageTitle
        en | delete temp files | Cleanup_Title
        en | clear recycle bin | Cleanup_Title
        en | duplicate files | Storage_TabDuplicates
        en | windows.old | Cleanup_Title
        en | battery life | batteryEmptiesFast
        en | battery drains fast | batteryEmptiesFast
        en | fan noise | loudOrHot
        en | pc too loud | loudOrHot
        en | fans are too loud | loudOrHot
        en | cpu temperature | Sensors_Live
        en | pc overheating | loudOrHot
        en | iso | Media_Title
        en | reinstall windows | Media_Title
        en | create windows usb | Media_Title
        en | usb stick | Media_Title
        en | my games | Games_Title
        en | fortnite | Games_Title
        en | undo | Changes_UndoAll
        en | undo everything | Changes_UndoAll
        en | is it safe | Changes_RestorePoints
        en | restore point | Changes_RestorePoints
        en | restore points | Changes_RestorePoints
        en | what did tunero change | Past_Title
        en | slow startup | slowStart
        en | boot time | slowStart
        en | computer takes forever to start | slowStart
        en | startup programs | Startup_Title
        en | startup program | Startup_Title
        en | remove bloatware | Debloat_Title
        en | uninstall programs | Programs_Title
        en | uninstall onedrive | Debloat_OneDriveTitle
        en | disable onedrive | background.oneDriveSyncOff
        en | disable copilot | Debloat_Title
        en | remove edge | Debloat_EdgeTitle
        en | popups | tooManyPrompts
        en | stop notifications | focus.toastsOff
        en | do not disturb | focus.toastsOff
        en | turn off ads | privacy.suggestionsOff
        en | black screen | crashes
        en | blue screen | crashes
        en | pc crashes | crashes
        en | bluetooth not working | Quick_BluetoothRestart
        en | taskbar frozen | Quick_Explorer
        en | wrong clock | Quick_TimeSync
        en | text size | Settings_TextSize
        en | make text bigger | Settings_TextSize
        en | dark mode | personalize.darkMode
        en | update all apps | Apps_UpdateAll
        en | windows update stuck | Repair_Title
        en | right click menu | explorer.classicContextMenu
        en | turn off mouse acceleration | input.mouseAccelOff
        en | disable game bar | gpu.gameDvrOff
        en | turn off recall | background.aiOff
        en | best power plan | power.gamingPlan
        en | is my ssd dying | Health_Disks
        en | stress test | Throttle_OwnName
        en | cooling test | Throttle_OwnName
        en | what limits my game | Play_Title
        en | privacy settings | Tweaks_SectionPrivacy
        en | network settings | Tweaks_SectionNetwork
        en | sell my pc | PassOn_Title
        en | overview | Nav_Dashboard
        en | performance | Nav_Performance
        en | tweaks | Nav_Tweaks
        en | services | Nav_Services
        en | settings | Nav_Settings
        en | tools | Nav_Tools
        en | health | Nav_Health
        en | changes | Nav_Changes
        en | manual checks | Advisor_Title
        en | taskbar position | win:taskbarPosition
        en | copilot key | win:copilotKey
        en | night light | win:nightLight
        en | default browser | win:defaultApps
        en | uninstall update | win:updateHistory
        en | activate windows | win:activation
        en | sticky keys | input.accessibilityShortcutsOff
        en | factory reset | PassOn_Title
        en | gdid | not:gdid
        en | startup delay | not:startupDelay
        en | smart app control | not:smartAppControlOff
        en | disable uac | not:uacOff
        en | prefetch | not:prefetchOff
        en | hyper threading off | not:smtOff
        en | take ownership | not:takeOwnership
        en | undervolt | not:undervoltPresets
        en | registry cleaner | not:registryCleaning
        en | blutooth | Quick_BluetoothRestart
        en | telemtry | privacy.telemetryOff
        en | defender | not:securityOff
        en | defender exclusions | P.exclusions
        en | fast startup | power.fastStartupOff
        en | resizable bar | A.rebar
        en | superfetch | memory.sysmainOff
        en | games crash | crashes
        en | laptop fan always on | loudOrHot
        en | too many ads in start menu | privacy.suggestionsOff
        en | show file extensions | explorer.fileExtensions
        en | secure boot | G.access
        en | how hot is my cpu | Sensors_Live
        en | old laptop | Profile_lowEnd
        en | benchmrak | Bench_Title
        en | restroe point | Changes_RestorePoints
        de | pc langsam | slowPc
        de | computer ist sehr langsam | slowPc
        de | pc schneller machen | slowPc
        de | mein laptop hängt ständig | slowPc
        de | mehr fps | lowFrameRate
        de | fps erhöhen | lowFrameRate
        de | ruckeln | gamesStutter
        de | spiel ruckelt | gamesStutter
        de | mikroruckler | gamesStutter
        de | spiele stottern | gamesStutter
        de | bildwiederholfrequenz | F1.refresh
        de | 144 hz | F1.refresh
        de | monitor läuft nur mit 60 hz | F1.refresh
        de | eingabeverzögerung | inputDelay
        de | hoher ping | highPing
        de | kein ton | Quick_AudioRestart
        de | ton geht nicht | Quick_AudioRestart
        de | kopfhörer kein ton | Quick_AudioRestart
        de | kein internet | Net_Check
        de | internet geht nicht | Net_Check
        de | keine internetverbindung | Net_Check
        de | wlan geht nicht | Net_Check
        de | wlan langsam | F25.wifiBand
        de | langsames wlan | F25.wifiBand
        de | treiber aktualisieren | Drv_Title
        de | grafiktreiber aktualisieren | Drv_Title
        de | nvidia treiber update | Drv_Title
        de | datenschutz | Tweaks_SectionPrivacy
        de | windows spioniert | Tweaks_SectionPrivacy
        de | telemetrie abschalten | privacy.telemetryOff
        de | werbung ausschalten | privacy.suggestionsOff
        de | systeminfo | Nav_Hardware
        de | welche grafikkarte habe ich | Nav_Hardware
        de | wie viel arbeitsspeicher habe ich | Nav_Hardware
        de | bitlocker | Health_Protection
        de | speicherplatz freigeben | Cleanup_Title
        de | festplatte voll | driveFull
        de | laufwerk c ist voll | driveFull
        de | was belegt platz | Storage_PageTitle
        de | größte dateien | Storage_PageTitle
        de | temporäre dateien löschen | Cleanup_Title
        de | müll löschen | Cleanup_Title
        de | papierkorb leeren | Cleanup_Title
        de | doppelte dateien | Storage_TabDuplicates
        de | windows.old | Cleanup_Title
        de | akkulaufzeit | batteryEmptiesFast
        de | akku hält nicht lange | batteryEmptiesFast
        de | akku zu schnell leer | batteryEmptiesFast
        de | lüfter laut | loudOrHot
        de | pc ist zu laut | loudOrHot
        de | lüfter dreht ständig hoch | loudOrHot
        de | cpu temperatur | Sensors_Live
        de | pc wird heiß | loudOrHot
        de | installationsmedium | Media_Title
        de | windows neu installieren | Media_Title
        de | bootfähiger usb stick | Media_Title
        de | meine spiele | Games_Title
        de | rückgängig | Changes_UndoAll
        de | alles zurücksetzen | Changes_UndoAll
        de | was wurde geändert | Nav_Changes
        de | was hat tunero geändert | Past_Title
        de | ist das sicher | Changes_RestorePoints
        de | wiederherstellungspunkt | Changes_RestorePoints
        de | wiederherstellungspunkte | Changes_RestorePoints
        de | autostart | Startup_Title
        de | pc startet langsam | slowStart
        de | windows braucht lange zum hochfahren | slowStart
        de | pc fährt langsam hoch | slowStart
        de | vorinstallierte apps entfernen | Debloat_Title
        de | programme deinstallieren | Programs_Title
        de | onedrive deaktivieren | background.oneDriveSyncOff
        de | onedrive entfernen | Debloat_OneDriveTitle
        de | copilot deaktivieren | Debloat_Title
        de | edge deinstallieren | Debloat_EdgeTitle
        de | popups | tooManyPrompts
        de | benachrichtigungen ausschalten | focus.toastsOff
        de | nicht stören | focus.toastsOff
        de | schwarzer bildschirm | crashes
        de | bluescreen | crashes
        de | pc stürzt ab | crashes
        de | bluetooth geht nicht | Quick_BluetoothRestart
        de | taskleiste hängt | Quick_Explorer
        de | uhr geht falsch | Quick_TimeSync
        de | textgröße | Settings_TextSize
        de | schrift größer | Settings_TextSize
        de | text größer machen | Settings_TextSize
        de | dunkelmodus | personalize.darkMode
        de | alle programme aktualisieren | Apps_UpdateAll
        de | windows update hängt | Repair_Title
        de | rechtsklick menü | explorer.classicContextMenu
        de | mausbeschleunigung ausschalten | input.mouseAccelOff
        de | game bar deaktivieren | gpu.gameDvrOff
        de | recall ausschalten | background.aiOff
        de | höchstleistung aktivieren | power.gamingPlan
        de | festplatte defekt | Health_Disks
        de | kühler testen | Throttle_OwnName
        de | belastungstest | Throttle_OwnName
        de | was bremst mein spiel | Play_Title
        de | netzwerkeinstellungen | Tweaks_SectionNetwork
        de | pc verkaufen | PassOn_Title
        de | werkseinstellungen | PassOn_Title
        de | übersicht | Nav_Dashboard
        de | leistung | Nav_Performance
        de | dienste | Nav_Services
        de | einstellungen | Nav_Settings
        de | zustand | Nav_Health
        de | änderungen | Nav_Changes
        de | manuelle prüfungen | Advisor_Title
        de | taskleiste oben | win:taskbarPosition
        de | copilot taste | win:copilotKey
        de | blaulichtfilter | win:nightLight
        de | standardbrowser | win:defaultApps
        de | update deinstallieren | win:updateHistory
        de | windows aktivieren | win:activation
        de | einrastfunktion | input.accessibilityShortcutsOff
        de | gdid | not:gdid
        de | uac ausschalten | not:uacOff
        de | auslagerungsdatei aus | not:pageFileOff
        de | sperrbildschirm aus | not:lockScreenOff
        de | hosts datei telemetrie | not:hostsTelemetry
        de | blutooth | Quick_BluetoothRestart
        de | mausbeschleungung | input.mouseAccelOff
        de | defender | not:securityOff
        de | bildschirm flackert | gpu.mpoOff
        de | spiele stürzen ab | crashes
        de | teams startet automatisch | Startup_Title
        de | wie warm ist meine cpu | Sensors_Live
        de | hintergrundaufzeichnung | gpu.gameDvrOff
        de | kann ich alles rückgängig machen | Changes_UndoAll
        de | alter laptop | Profile_lowEnd
        de | trieber aktualisieren | Drv_Title
        de | autostrat | Startup_Title
        de | dublikate | Storage_TabDuplicates
        de | grafikkartentreiber | Drv_Title
        de | treiberupdate | Drv_Title
        de | hintergrundapps | background.backgroundAppsOff
        de | dunkel modus | personalize.darkMode
        de | festplatten voll | driveFull
        de | monitore hz | F1.refresh
        de | ubersicht | Nav_Dashboard
        de | uebersicht | Nav_Dashboard
        de | luefter laut | loudOrHot
        de | lufter laut | loudOrHot
        de | geraeteverschluesselung | security.deviceEncryptionPrevented
        """;

    public static TheoryData<string, string, string> Lines()
    {
        var lines = new TheoryData<string, string, string>();
        foreach (var line in Queries.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(" | ");
            lines.Add(parts[0], parts[1], parts[2]);
        }
        return lines;
    }

    private static readonly Dictionary<string, SearchIndex> Indexes = [];

    private static SearchIndex Index(string language)
    {
        Loc.Instance.SetLanguage(language);
        if (!Indexes.TryGetValue(language, out var index)) Indexes[language] = index = new SearchIndex(TweakCatalog.Current, CatalogData.Current);
        index.UpdateProfiles(CatalogData.Current.Profiles.Profiles.Where(p => !p.LaptopOnly).Select(p => p.Id));
        return index;
    }

    private static string Key(SearchResult r) => r.Kind switch
    {
        SearchKind.NotIncluded => $"not:{r.ItemId}",
        SearchKind.WindowsSetting => $"win:{r.ItemId}",
        _ => r.ItemId ?? r.Title,
    };

    [Theory]
    [MemberData(nameof(Lines))]
    public void TheFirstResultAnswers(string language, string query, string expected)
    {
        var results = Index(language).Find(query, 20).Results;
        var first = results.Count == 0 ? "nothing" : Key(results[0]);
        Assert.True(first == expected, $"\"{query}\" ({language}) gives {string.Join(", ", results.Take(4).Select(r => $"{Key(r)} {r.Score}").DefaultIfEmpty("nothing"))}, not {expected}");
    }
}
