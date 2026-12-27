using Optimizer.App.Services;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Search;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.Tests;

/// <summary>
/// What people type and the first result they get, one line per query: the words of players, of helpers and of people
/// with an old PC, with typing errors, compounds, plurals and missing umlauts. A new keyword or entry that pushes one of
/// them down shows here. A complaint ("no sound") leads to its list on "What do you notice?", which has the repair and what
/// comes before it; the words for the repair itself ("restart sound") lead to its card.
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
        en | simple view | Settings_View
        en | show everything | Settings_View
        en | full view | Settings_View
        en | expert mode | Settings_Expert
        en | performance | Place_Measure
        en | remove apps | Section_WindowsApps
        en | fix a problem | Place_Fix
        en | free up space | Place_Space
        en | this pc | Place_ThisPc
        en | windows tweaks | Nav_Tweaks
        en | scheduled tasks | Section_Tasks
        de | einfache ansicht | Settings_View
        de | alles anzeigen | Settings_View
        de | expertenmodus | Settings_Expert
        de | leistung | Section_Speed
        de | platz schaffen | Place_Space
        de | problem lösen | Place_Fix
        de | dieser pc | Place_ThisPc
        de | windows anpassen | Nav_Tweaks
        de | geplante aufgaben | Section_Tasks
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
        en | no sound | noSound
        en | sound not working | noSound
        en | sound crackles | soundCrackles
        en | audio crackling | soundCrackles
        en | no internet | noInternet
        en | wifi not working | noInternet
        en | internet not working | noInternet
        en | restart sound | Quick_AudioRestart
        en | connection check | Net_Check
        en | restart explorer | Quick_Explorer
        en | repair windows update | Repair_Title
        en | print queue | printer
        en | what do you notice | Section_Symptoms
        en | will my games start | gameWontStart
        en | slow wifi | F25.wifiBand
        en | driver update | Drv_Title
        en | nvidia driver update | Drv_Title
        en | update my graphics driver | Drv_Title
        en | privacy | Tweaks_SectionPrivacy
        en | stop tracking | Tweaks_SectionPrivacy
        en | is windows spying on me | Tweaks_SectionPrivacy
        en | disable telemetry | privacy.telemetryOff
        en | system info | Section_Hardware
        en | what graphics card do i have | Section_Hardware
        en | how much memory do i have | Section_Hardware
        en | ram speed | A.xmp
        en | bitlocker | Health_Protection
        en | disk full | driveFull
        en | c drive is full | driveFull
        en | what takes up space | Section_Storage
        en | biggest files | Section_Storage
        en | delete temp files | Section_Cleanup
        en | clear recycle bin | Section_Cleanup
        en | duplicate files | Storage_TabDuplicates
        en | windows.old | Section_Cleanup
        en | battery life | batteryEmptiesFast
        en | battery drains fast | batteryEmptiesFast
        en | fan noise | loudOrHot
        en | pc too loud | loudOrHot
        en | fans are too loud | loudOrHot
        en | cpu temperature | Sensors_Live
        en | pc overheating | loudOrHot
        en | iso | Nav_InstallMedia
        en | reinstall windows | Nav_InstallMedia
        en | create windows usb | Nav_InstallMedia
        en | usb stick | Nav_InstallMedia
        en | my games | Nav_Games
        en | fortnite | Nav_Games
        en | undo | Changes_UndoAll
        en | undo everything | Changes_UndoAll
        en | is it safe | Changes_RestorePoints
        en | restore point | Changes_RestorePoints
        en | restore points | Changes_RestorePoints
        en | what did tunero change | Past_Title
        en | slow startup | slowStart
        en | boot time | slowStart
        en | computer takes forever to start | slowStart
        en | startup programs | Nav_Startup
        en | startup program | Nav_Startup
        en | remove bloatware | Section_WindowsApps
        en | uninstall programs | Programs_Title
        en | uninstall onedrive | Debloat_OneDriveTitle
        en | disable onedrive | background.oneDriveSyncOff
        en | disable copilot | Section_WindowsApps
        en | remove edge | Debloat_EdgeTitle
        en | popups | tooManyPrompts
        en | stop notifications | focus.toastsOff
        en | do not disturb | focus.toastsOff
        en | turn off ads | privacy.suggestionsOff
        en | black screen | crashes
        en | blue screen | crashes
        en | pc crashes | crashes
        en | bluetooth not working | bluetooth
        en | taskbar frozen | desktopStuck
        en | wrong clock | Quick_TimeSync
        en | text size | Settings_TextSize
        en | make text bigger | Settings_TextSize
        en | dark mode | personalize.darkMode
        en | update all apps | Apps_UpdateAll
        en | windows update stuck | updateFails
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
        en | performance | Place_Measure
        en | tweaks | Section_Tweaks
        en | services | Section_Services
        en | settings | Nav_Settings
        en | tools | Place_Fix
        en | health | Place_ThisPc
        en | changes | Nav_Changes
        en | manual checks | Advisor_Title
        en | graphics & dns | Net_DnsServers
        en | remove apps | Section_WindowsApps
        en | install & update | Section_GetApps
        en | services & tasks | Section_Services
        en | health | Place_ThisPc
        en | system info | Section_Hardware
        en | windows install media | Nav_InstallMedia
        en | tools | Place_Fix
        en | boost | lowFrameRate
        en | game booster | lowFrameRate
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
        en | blutooth | bluetooth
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
        de | manuelle prüfungen | Advisor_Title
        de | grafik & dns | Net_DnsServers
        de | apps entfernen | Section_WindowsApps
        de | installieren & aktualisieren | Section_GetApps
        de | dienste & aufgaben | Section_Tasks
        de | zustand | Place_ThisPc
        de | tools | Place_Fix
        de | mehr fps | lowFrameRate
        de | boost | lowFrameRate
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
        de | kein ton | noSound
        de | ton geht nicht | noSound
        de | ton knackt | soundCrackles
        de | kopfhörer kein ton | noSound
        de | kein internet | noInternet
        de | internet geht nicht | noInternet
        de | keine internetverbindung | Net_Check
        de | wlan geht nicht | noInternet
        de | ton neu starten | Quick_AudioRestart
        de | verbindung prüfen | Net_Check
        de | explorer neu starten | Quick_Explorer
        de | windows update reparieren | Repair_Title
        de | drucker druckt nicht | printer
        de | was stört dich | Section_Symptoms
        de | starten meine spiele | Access_Title
        de | wlan langsam | F25.wifiBand
        de | langsames wlan | F25.wifiBand
        de | treiber aktualisieren | Drv_Title
        de | grafiktreiber aktualisieren | Drv_Title
        de | nvidia treiber update | Drv_Title
        de | datenschutz | Tweaks_SectionPrivacy
        de | windows spioniert | Tweaks_SectionPrivacy
        de | telemetrie abschalten | privacy.telemetryOff
        de | werbung ausschalten | privacy.suggestionsOff
        de | systeminfo | Section_Hardware
        de | welche grafikkarte habe ich | Section_Hardware
        de | wie viel arbeitsspeicher habe ich | Section_Hardware
        de | bitlocker | Health_Protection
        de | speicherplatz freigeben | Section_Cleanup
        de | festplatte voll | driveFull
        de | laufwerk c ist voll | driveFull
        de | was belegt platz | Section_Storage
        de | größte dateien | Section_Storage
        de | temporäre dateien löschen | Section_Cleanup
        de | müll löschen | Section_Cleanup
        de | papierkorb leeren | Section_Cleanup
        de | doppelte dateien | Storage_TabDuplicates
        de | windows.old | Section_Cleanup
        de | akkulaufzeit | batteryEmptiesFast
        de | akku hält nicht lange | batteryEmptiesFast
        de | akku zu schnell leer | batteryEmptiesFast
        de | lüfter laut | loudOrHot
        de | pc ist zu laut | loudOrHot
        de | lüfter dreht ständig hoch | loudOrHot
        de | cpu temperatur | Sensors_Live
        de | pc wird heiß | loudOrHot
        de | installationsmedium | Nav_InstallMedia
        de | windows neu installieren | Nav_InstallMedia
        de | bootfähiger usb stick | Nav_InstallMedia
        de | meine spiele | Nav_Games
        de | rückgängig | Changes_UndoAll
        de | alles zurücksetzen | Changes_UndoAll
        de | was wurde geändert | Nav_Changes
        de | was hat tunero geändert | Past_Title
        de | ist das sicher | Changes_RestorePoints
        de | wiederherstellungspunkt | Changes_RestorePoints
        de | wiederherstellungspunkte | Changes_RestorePoints
        de | autostart | Nav_Startup
        de | pc startet langsam | slowStart
        de | windows braucht lange zum hochfahren | slowStart
        de | pc fährt langsam hoch | slowStart
        de | vorinstallierte apps entfernen | Section_WindowsApps
        de | programme deinstallieren | Programs_Title
        de | onedrive deaktivieren | background.oneDriveSyncOff
        de | onedrive entfernen | Debloat_OneDriveTitle
        de | copilot deaktivieren | Section_WindowsApps
        de | edge deinstallieren | Debloat_EdgeTitle
        de | popups | tooManyPrompts
        de | benachrichtigungen ausschalten | focus.toastsOff
        de | nicht stören | focus.toastsOff
        de | schwarzer bildschirm | crashes
        de | bluescreen | crashes
        de | pc stürzt ab | crashes
        de | bluetooth geht nicht | bluetooth
        de | taskleiste hängt | desktopStuck
        de | uhr geht falsch | Quick_TimeSync
        de | textgröße | Settings_TextSize
        de | schrift größer | Settings_TextSize
        de | text größer machen | Settings_TextSize
        de | dunkelmodus | personalize.darkMode
        de | alle programme aktualisieren | Apps_UpdateAll
        de | windows update hängt | updateFails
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
        de | leistung | Section_Speed
        de | dienste | Section_Services
        de | einstellungen | Nav_Settings
        de | zustand | Place_ThisPc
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
        de | blutooth | bluetooth
        de | mausbeschleungung | input.mouseAccelOff
        de | defender | not:securityOff
        de | bildschirm flackert | pictureFlickers
        de | spiele stürzen ab | crashes
        de | teams startet automatisch | Nav_Startup
        de | wie warm ist meine cpu | Sensors_Live
        de | hintergrundaufzeichnung | gpu.gameDvrOff
        de | kann ich alles rückgängig machen | Changes_UndoAll
        de | alter laptop | Profile_lowEnd
        de | trieber aktualisieren | Drv_Title
        de | autostrat | Nav_Startup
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
        en | hide files i opened last | privacy.recentFilesOff
        en | messages popping up | focus.toastsOff
        en | eye button password | security.passwordRevealOff
        en | daily picture lock screen | privacy.spotlightOff
        en | small numbers on taskbar | focus.taskbarBadgesOff
        en | colored lights | personalize.dynamicLightingOff
        en | wake up by itself at night | power.wakeTimersOff
        en | graphics card connected slower | A.pcieLink
        en | battery holds less | F30.batteryWear
        de | aufspringende meldungen | focus.toastsOff
        de | augenknopf kennwort | security.passwordRevealOff
        de | tägliches bild sperrbildschirm | privacy.spotlightOff
        de | kleine zahlen taskleiste | focus.taskbarBadgesOff
        de | bunte beleuchtung | personalize.dynamicLightingOff
        de | start knopf nach links | personalize.taskbarLeft
        de | ein scharfes bild bei der anmeldung | personalize.logonBlurOff
        de | grafikkarte langsamer angebunden | A.pcieLink
        de | wenig arbeitsspeicher | F13.lowRam
        en | driver delays | Delays_Title
        en | dpc | Delays_Title
        en | dpc latency | Delays_Title
        en | latencymon | Delays_Title
        en | audio dropouts | Delays_Title
        de | treiberverzögerungen | Delays_Title
        de | dpc latenz | Delays_Title
        de | latencymon | Delays_Title
        de | tonaussetzer | Delays_Title
        en | power plan | Section_PowerPlan
        en | power plan settings | Section_PowerPlan
        en | processor minimum state | Section_PowerPlan
        en | hidden power settings | Section_PowerPlan
        en | powercfg | Section_PowerPlan
        de | energieplan | Section_PowerPlan
        de | minimaler leistungszustand | Section_PowerPlan
        de | erweiterte energieeinstellungen | Section_PowerPlan
        de | bester energiesparplan | power.gamingPlan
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

    /// <summary>The everyday words a row can show (Data/plain.json), typed as they stand there, find the tweak or check.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void ThePlainTitleFindsItsTweakOrCheck(string language)
    {
        var index = Index(language);
        var ids = TweakCatalog.Current.Visible.Select(t => t.Id).Concat(DocLint.RequiredDocIds());
        var missed = ids.Where(id => index.Find(PlainTexts.Of(id, language)!.Title, 3) is not { Match: SearchMatch.Found, Results: var found } || found.All(r => r.ItemId != id)).ToList();
        Assert.Empty(missed);
    }

    /// <summary>Words that have a tweak or a check of their own, which may come first: the page with the whole matter is right behind it.</summary>
    [Theory]
    [InlineData("en", "sound crackles", "Delays_Title")]
    [InlineData("en", "latency", "Delays_Title")]
    [InlineData("de", "ton knackt", "Delays_Title")]
    [InlineData("de", "latenz", "Delays_Title")]
    [InlineData("en", "core parking", "Section_PowerPlan")]
    [InlineData("en", "usb selective suspend", "Section_PowerPlan")]
    [InlineData("en", "pci express link state", "Section_PowerPlan")]
    [InlineData("de", "energiesparplan", "Section_PowerPlan")]
    [InlineData("de", "kernparken", "Section_PowerPlan")]
    [InlineData("de", "usb energiesparen", "Section_PowerPlan")]
    [InlineData("de", "pci express verbindungszustand", "Section_PowerPlan")]
    public void ThePageIsAmongTheFirstResults(string language, string query, string expected)
    {
        var results = Index(language).Find(query, 20).Results;
        Assert.True(results.Take(5).Any(r => Key(r) == expected), $"\"{query}\" ({language}) gives {string.Join(", ", results.Take(8).Select(r => $"{Key(r)} {r.Score}").DefaultIfEmpty("nothing"))}, without {expected}");
    }

    [Theory]
    [MemberData(nameof(Lines))]
    public void TheFirstResultAnswers(string language, string query, string expected)
    {
        var results = Index(language).Find(query, 20).Results;
        var first = results.Count == 0 ? "nothing" : Key(results[0]);
        Assert.True(first == expected, $"\"{query}\" ({language}) gives {string.Join(", ", results.Take(4).Select(r => $"{Key(r)} {r.Score}").DefaultIfEmpty("nothing"))}, not {expected}");
    }
}
