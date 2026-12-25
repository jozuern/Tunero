// What each check looks at and why that matters, in one or two sentences: the description of its page for search engines,
// its row in the list and its hit in the search. The summary of the app's page cannot be that: it states a result, with
// the values of one PC in it. Nothing here says more than the page itself ("Why it matters", "How we detected it").
// explain.test.ts fails for a check without a text, and for a text without a check.
export const checkAbout: Record<string, [en: string, de: string]> = {
  'A.amdAdrenalin': [
    'Which settings of AMD Software matter in games, from FreeSync to Anti-Lag. Tunero cannot read them, so the page goes through them one by one.',
    'Welche Einstellungen der AMD Software in Spielen wichtig sind, von FreeSync bis Anti-Lag. Tunero kann sie nicht auslesen, deshalb geht die Seite sie einzeln durch.',
  ],
  'A.amdFtpm': [
    "Looks for a BIOS older than AMD's fix for the firmware TPM on AM4 boards. With such a BIOS the whole system can freeze for short moments.",
    'Prüft auf AM4-Mainboards, ob dem BIOS AMDs Korrektur für das Firmware-TPM fehlt. Dann kann das ganze System immer wieder kurz stehen bleiben.',
  ],
  'A.apo': [
    "Checks whether an Intel processor supports APO and whether the driver for it is there. APO can speed up the games on Intel's list.",
    'Prüft, ob ein Intel-Prozessor APO unterstützt und ob der Treiber dafür da ist. APO kann die Spiele auf Intels Liste schneller machen.',
  ],
  'A.arrowlake': [
    "Reads which microcode the BIOS of a Core Ultra 200S loads. Older versions miss Intel's later fixes for the performance in games.",
    'Liest, welchen Microcode das BIOS bei einem Core Ultra 200S lädt. Älteren Versionen fehlen Intels spätere Korrekturen für die Leistung in Spielen.',
  ],
  'A.biosAge': [
    'Reads the date of the BIOS. An old BIOS is not a fault, but updates bring fixes for stability, compatibility and security.',
    'Liest das Datum des BIOS. Ein altes BIOS ist kein Fehler, aber Updates bringen Korrekturen für Stabilität, Kompatibilität und Sicherheit.',
  ],
  'A.driverPolicy': [
    "Looks in Windows' log for drivers it blocks or is going to block. A device or program that needs one of them stops working without saying why.",
    'Sucht im Protokoll nach Treibern, die Windows blockiert oder bald blockieren wird. Geräte und Programme, die einen davon brauchen, funktionieren dann nicht mehr, ohne zu sagen, warum.',
  ],
  'A.dualChannel': [
    'Checks whether the memory modules use both channels. In only one the memory has half the bandwidth, and games that depend on it run slower.',
    'Prüft, ob die RAM-Module beide Kanäle nutzen. Mit nur einem Kanal hat der RAM die halbe Bandbreite, und Spiele, die davon abhängen, laufen langsamer.',
  ],
  'A.gpuResets': [
    'Counts how often Windows had to reset the graphics card in the last 30 days. You notice it as a flicker, a black screen or a program that closes.',
    'Zählt, wie oft Windows die Grafikkarte in den letzten 30 Tagen zurücksetzen musste. Du merkst es an Flackern, einem schwarzen Bild oder Programmen, die sich plötzlich schließen.',
  ],
  'A.hardwareErrors': [
    'Reads the errors of processor, memory and PCI Express that Windows logged in the last 30 days. Heat, overclocking or a failing part can be behind them.',
    'Liest die Fehler von CPU, RAM und PCI Express, die Windows in den letzten 30 Tagen protokolliert hat. Dahinter können Hitze, Übertaktung oder ein defektes Teil stecken.',
  ],
  'A.igpuUnused': [
    "Notes when the processor's own graphics are on but no monitor uses them. That costs no frame rate, and they are useful for encoding video.",
    'Meldet, wenn die Grafik im Prozessor an ist, aber kein Monitor sie nutzt. FPS kostet das nicht, und beim Kodieren von Videos ist sie nützlich.',
  ],
  'A.knownFaults': [
    'Compares the graphics driver and the BIOS with a list of faults their makers confirmed and fixed. Only another version helps against those.',
    'Vergleicht Grafiktreiber und BIOS mit einer Liste von Fehlern, die der Hersteller bestätigt und behoben hat. Dagegen hilft nur eine andere Version.',
  ],
  'A.mixedRam': [
    'Compares the part numbers and sizes of the memory modules. Modules from different kits may not run stably at their XMP or EXPO speed.',
    'Vergleicht Teilenummern und Größen der RAM-Module. Module aus verschiedenen Kits laufen mit XMP oder EXPO womöglich nicht stabil.',
  ],
  'A.pcieLink': [
    'Looks at how many PCIe lanes the graphics card runs with, and at which generation. Too few cost frame rate, and often it only sits in the wrong slot.',
    'Sieht nach, mit wie vielen PCIe-Lanes und welcher Generation die Grafikkarte läuft. Zu wenige Lanes kosten FPS, und oft steckt die Karte nur im falschen Slot.',
  ],
  'A.problemDevices': [
    'Asks Device Manager for devices without a working driver. After a new installation that is often the network, Bluetooth or the sound.',
    'Fragt den Geräte-Manager nach Geräten ohne funktionierenden Treiber. Nach einer Neuinstallation sind das oft Netzwerk, Bluetooth oder Sound.',
  ],
  'A.raptorlake': [
    "Reads which microcode the BIOS loads on 13th and 14th gen Core desktop processors. Older versions lack Intel's fix for high voltages that can make these processors unstable.",
    'Liest, welchen Microcode das BIOS bei Core-Desktop-CPUs der 13. und 14. Generation lädt. Älteren Versionen fehlt Intels Korrektur für zu hohe Spannungen, die den PC instabil machen können.',
  ],
  'A.rebar': [
    'Checks whether the processor can reach all of the video memory at once. Without that, Intel Arc cards lose the most, AMD cards less and NVIDIA cards little.',
    'Prüft, ob die CPU den ganzen Grafikspeicher auf einmal ansprechen kann. Sonst verlieren Karten von Intel am meisten Leistung, die von AMD weniger und die von NVIDIA wenig.',
  ],
  'A.restartPending': [
    'Looks for updates and Windows features that wait for a restart. Until then the old files are in use, and a speed test says little.',
    'Sucht nach Updates und Windows-Features, die auf einen Neustart warten. Bis dahin nutzt Windows noch die alten Dateien, und ein Leistungstest sagt wenig aus.',
  ],
  'A.ryzenMemory': [
    'Compares the memory speed with the range that suits a Ryzen processor. Above it the memory controller can drop to half its speed, below it games can run slower.',
    'Vergleicht den RAM-Takt mit dem Bereich, der zu einem Ryzen passt. Darüber kann der Speichercontroller auf halben Takt umschalten, darunter laufen Spiele womöglich langsamer.',
  ],
  'A.ssdFirmware': [
    'Compares the firmware of each drive with versions whose fault the maker confirmed. Such a fault can slow down a healthy drive, crash Windows or lose data.',
    'Vergleicht die Firmware der Laufwerke mit Versionen, deren Fehler der Hersteller bestätigt hat. So ein Fehler kann ein gesundes Laufwerk bremsen, Windows abstürzen lassen oder Daten kosten.',
  ],
  'A.storageErrors': [
    'Reads the drive errors Windows logged in the last 30 days, from bad sectors to drives that answered late. After a bad sector it is time for a backup.',
    'Liest die Laufwerksfehler, die Windows in den letzten 30 Tagen protokolliert hat, von defekten Sektoren bis zu verspäteten Antworten. Nach einem defekten Sektor ist ein Backup fällig.',
  ],
  'A.systemHdd': [
    'Checks whether Windows runs from a hard disk. Starting, updating and loading then take much longer than from an SSD, and games can stutter.',
    'Prüft, ob Windows auf einer Festplatte liegt. Starten, Aktualisieren und Laden dauern dann viel länger als mit einer SSD, und Spiele können ruckeln.',
  ],
  'A.unexpectedRestarts': [
    'Counts how often the PC went off without shutting down in the last 30 days, and tells blue screens from power cuts where Windows knows the difference.',
    'Zählt, wie oft der PC in den letzten 30 Tagen ausging, ohne herunterzufahren, und trennt Bluescreens von Stromausfällen, soweit Windows den Unterschied kennt.',
  ],
  'A.usableMemory': [
    'Compares the installed memory with what Windows can use. When much is missing, a module may not be recognized or a limit is set in Windows.',
    'Vergleicht den eingebauten RAM mit dem, den Windows nutzen kann. Fehlt viel davon, wird vielleicht ein Modul nicht erkannt, oder in Windows ist eine Grenze gesetzt.',
  ],
  'A.usbSpeed': [
    'Finds devices that can do USB 3 but run at USB 2 speed. For an external drive or a capture card, another port or cable can make a big difference.',
    'Findet Geräte, die USB 3 können, aber nur mit USB 2 laufen. Bei einem externen Laufwerk oder einer Capture-Karte kann ein anderer Anschluss oder ein anderes Kabel viel ausmachen.',
  ],
  'A.videoMemory': [
    "Looks at the size of the video memory and the card's link to the PC. When a game needs more than the card has, a slow link makes the stutter worse.",
    'Sieht sich den Grafikspeicher und die Anbindung der Karte an. Braucht ein Spiel mehr, als die Karte hat, macht eine langsame Anbindung die Ruckler schlimmer.',
  ],
  'A.virtualization': [
    'Checks whether hardware virtualization is on in the BIOS. Memory integrity, which some anti-cheats ask for, does not run without it.',
    'Prüft, ob die Hardware-Virtualisierung im BIOS an ist. Ohne sie läuft die Speicherintegrität nicht, die manche Anti-Cheats verlangen.',
  ],
  'A.xmp': [
    'Compares the speed the memory runs at with the speed it was sold for. Without XMP or EXPO in the BIOS it stays below that, which can cost frame rate.',
    'Prüft, ob der RAM mit der Geschwindigkeit läuft, die der Hersteller angibt. Ohne XMP oder EXPO im BIOS ist er langsamer, und das kann FPS kosten.',
  ],
  'F1.refresh': [
    'Checks whether each monitor runs at the highest refresh rate Windows offers for it. If not, you never see a part of the frames the PC renders.',
    'Prüft, ob jeder Monitor mit der höchsten Refresh-Rate läuft, die Windows für ihn anbietet. Sonst bekommst du einen Teil der Bilder, die der PC berechnet, nie zu sehen.',
  ],
  'F10.x3d': [
    'Checks what a Ryzen X3D with two chiplets needs so that games run on the one with the large cache: power plan, Game Mode, Game Bar and chipset driver.',
    'Prüft, was ein Ryzen X3D mit zwei Chiplets braucht, damit Spiele auf dem Chiplet mit dem großen Cache laufen: Energiesparplan, Spielmodus, Game Bar und Chipsatztreiber.',
  ],
  'F11.backgroundCpu': [
    'Measures which programs use a lot of processor time in the background. A game does not get that time, which shows as stutter.',
    'Misst, welche Programme im Hintergrund viel CPU-Zeit brauchen. Im Spiel fehlt diese Zeit, und das merkst du an Rucklern.',
  ],
  'F12.gamesOnHdd': [
    'Finds games on a hard disk, where they load slowly and can stutter while they stream data, and OBS recordings on an SMR disk, which gets slower during long writes.',
    'Findet Spiele auf einer Festplatte, wo sie langsam laden und beim Nachladen ruckeln können, und OBS-Aufnahmen auf einer SMR-Festplatte, die bei langem Schreiben langsamer wird.',
  ],
  'F13.lowRam': [
    'Checks whether the PC has more than 8 GB of memory. If not, Windows often has to move data to the disk while you play, and games stutter.',
    'Prüft, ob der PC mehr als 8 GB RAM hat. Wenn nicht, muss Windows beim Spielen oft Daten auf das Laufwerk auslagern, und es ruckelt.',
  ],
  'F14.overlays': [
    'Lists the running programs that draw over games or record them. One of them costs little, several at once can cause stutter or crashes.',
    'Zeigt laufende Programme, die im Spiel etwas einblenden oder es aufnehmen. Eins davon kostet wenig, mehrere zugleich können Ruckler oder Abstürze verursachen.',
  ],
  'F15.amdChipset': [
    "Checks whether AMD's chipset package is installed. For Ryzen processors with 3D V-Cache on one of two dies it brings the driver that keeps games there.",
    'Prüft, ob AMDs Chipsatz-Paket installiert ist. Für Ryzen-CPUs mit 3D V-Cache auf nur einem von zwei Dies bringt es den Treiber mit, der Spiele dort hält.',
  ],
  'F15.gpuDriverAge': [
    'Reads the date of the graphics driver. After more than half a year, fixes and optimizations for newer games are missing.',
    'Liest das Datum des Grafiktreibers. Nach mehr als einem halben Jahr fehlen ihm Korrekturen und Optimierungen für neuere Spiele.',
  ],
  'F16.startupPrograms': [
    'Counts the programs from other vendors that start with Windows. Each one takes memory, and some keep working in the background.',
    'Zählt die Programme anderer Hersteller, die mit Windows starten. Jedes braucht RAM, und manche arbeiten im Hintergrund weiter.',
  ],
  'F17.lowDiskSpace': [
    'Checks whether at least 10 % of each drive is free. On a full one Windows updates can fail, and games have no room for patches and shader caches.',
    'Prüft, ob auf jedem Laufwerk mindestens 10 % frei sind. Auf einem vollen können Windows-Updates scheitern, und Spielen fehlt der Platz für Patches und Shader-Caches.',
  ],
  'F18.trim': [
    'Checks whether TRIM is on. Without it an SSD does not learn which data was deleted, and writing can get slower over time.',
    'Prüft, ob TRIM an ist. Ohne TRIM erfährt eine SSD nicht, welche Daten gelöscht wurden, und schreibt mit der Zeit womöglich langsamer.',
  ],
  'F19.energySaver': [
    'Notes when Energy Saver stays on while the PC is plugged in. It locks the power mode, dims the screen and turns off transparency.',
    'Meldet, wenn der Energiesparmodus an ist, obwohl der PC am Netz hängt. Er sperrt den Energiemodus, dimmt den Bildschirm und schaltet Transparenz ab.',
  ],
  'F2.edidRefresh': [
    'Compares the refresh rates Windows offers with what the monitor says it can do. Where they differ, a cable, a port or a monitor setting can be in the way.',
    'Vergleicht die Refresh-Raten, die Windows anbietet, mit dem, was der Monitor laut eigenen Angaben kann. Weicht das ab, kann es am Kabel, am Anschluss oder an einer Monitoreinstellung liegen.',
  ],
  'F20.vrr': [
    'With an NVIDIA card, checks for each monitor with variable refresh whether G-SYNC is on. With it, games look smoother when the frame rate goes up and down.',
    'Prüft bei NVIDIA-Karten für jeden Monitor mit variabler Refresh-Rate, ob G-SYNC an ist. Damit sehen Spiele flüssiger aus, wenn die Framerate schwankt.',
  ],
  'F21.leftovers': [
    'Looks for settings that tweak tools and scripts left behind, from turned off updates to values without any effect, and names the Windows default of each.',
    'Sucht nach Einstellungen, die Tweak-Tools und Skripte hinterlassen haben, von abgeschalteten Updates bis zu Werten ohne Wirkung, und nennt zu jeder den Windows-Standard.',
  ],
  'F22.secureBootCerts': [
    'Checks whether the firmware has the Secure Boot certificates from 2023. The old ones expired in 2026, and new protection for the start of the PC needs the new ones.',
    'Prüft, ob die Firmware die Secure-Boot-Zertifikate von 2023 hat. Die alten sind 2026 abgelaufen, und neuen Schutz für den Start des PCs gibt es nur mit den neuen.',
  ],
  'F23.throttling': [
    'Shows whether the processor or the graphics card slowed down in the last test under load. Heat and power limits can cost frame rate after a few minutes of play.',
    'Zeigt, ob die CPU oder die Grafikkarte im letzten Test unter Last gebremst wurde. Hitze und Leistungslimits können nach ein paar Minuten im Spiel FPS kosten.',
  ],
  'F24.ethernetSpeed': [
    'Compares the speed of the wired connection with what the network adapter can do. A bad cable or a fixed setting can hold it at 100 Mbit/s.',
    'Vergleicht das Tempo der Kabelverbindung mit dem, was der Netzwerkadapter kann. Ein schlechtes Kabel oder eine feste Einstellung kann sie auf 100 Mbit/s begrenzen.',
  ],
  'F25.wifiBand': [
    'Checks whether the PC uses 2.4 GHz although the same network is there on 5 or 6 GHz. In games the crowded band can mean ping spikes and packet loss.',
    'Prüft, ob der PC mit 2,4 GHz funkt, obwohl es dasselbe WLAN auch mit 5 oder 6 GHz gibt. Auf dem vollen Band drohen in Spielen Ping-Spitzen und Paketverlust.',
  ],
  'F26.nvmeLink': [
    'Checks whether each NVMe SSD gets the PCIe lanes and the generation it supports. With less, installing and loading take longer; the frame rate stays the same.',
    'Prüft, ob jede NVMe-SSD die PCIe-Lanes und die Generation bekommt, die sie unterstützt. Mit weniger dauern Installieren und Laden länger, die FPS bleiben gleich.',
  ],
  'F27.laptopPanel': [
    "Checks which graphics chip drives the laptop's own screen. If it is the integrated one, every frame takes a detour that costs frame rate.",
    'Prüft, welcher Grafikchip den eingebauten Bildschirm des Laptops ansteuert. Ist es der integrierte, nimmt jedes Bild einen Umweg, und der kostet FPS.',
  ],
  'F28.diskHealth': [
    'Reads what each drive reports about itself: errors, wear and temperature. One that reports a problem can fail without another warning.',
    'Liest, was jedes Laufwerk über sich selbst meldet: Fehler, Verschleiß und Temperatur. Eins, das Probleme meldet, kann ohne weitere Warnung ausfallen.',
  ],
  'F29.onBattery': [
    'Notes when a laptop runs on battery. The graphics card and the processor then get much less power, and games run far slower.',
    'Meldet, wenn ein Laptop im Akkubetrieb läuft. Grafikkarte und Prozessor bekommen dann viel weniger Energie, und Spiele laufen deutlich langsamer.',
  ],
  'F3.monitorOnIgpu': [
    'Finds monitors that are plugged into the motherboard instead of the graphics card. Each frame then takes a detour, which costs frame rate and adds delay.',
    'Findet Monitore, die am Mainboard stecken statt an der Grafikkarte. Jedes Bild nimmt dann einen Umweg, und der kostet FPS und erhöht die Verzögerung.',
  ],
  'F30.batteryWear': [
    'Compares what a full charge holds today with the original capacity of the battery. Below 80 % it counts as being at the end of its life.',
    'Vergleicht, was der volle Akku heute fasst, mit seiner ursprünglichen Kapazität. Unter 80 % gilt das Ende seiner Lebensdauer als erreicht.',
  ],
  'F31.memoryIntegrity': [
    'Shows whether memory integrity is on. It protects the core of Windows and can cost a few percent in games that are limited by the processor.',
    'Zeigt, ob die Speicherintegrität an ist. Sie schützt den Kern von Windows und kann in Spielen, bei denen die CPU bremst, ein paar Prozent FPS kosten.',
  ],
  'F32.dlssModel': [
    'Checks which DLSS model the NVIDIA driver forces on games. On RTX 20 and 30 cards the models of DLSS 4.5 cost clearly more frame rate than model K.',
    'Prüft, welches DLSS-Modell der NVIDIA-Treiber den Spielen vorgibt. Auf RTX-20- und RTX-30-Karten kosten die Modelle von DLSS 4.5 deutlich mehr FPS als Modell K.',
  ],
  'F4.gpuPreference': [
    'Finds games that Windows is not told to run on the graphics card. On a laptop such a game can end up on the integrated graphics and run much slower.',
    'Findet Spiele, für die in Windows keine Grafikkarte vorgegeben ist. Auf einem Laptop kann so ein Spiel auf der integrierten Grafik landen und viel langsamer laufen.',
  ],
  'F5.basicDisplay': [
    "Checks whether the graphics card runs with its maker's driver. With Microsoft's basic one, games run at a fraction of the speed or do not start.",
    'Prüft, ob die Grafikkarte mit dem Treiber ihres Herstellers läuft. Mit dem einfachen von Microsoft laufen Spiele nur mit einem Bruchteil der FPS oder starten gar nicht.',
  ],
  'F6.turbo': [
    'Checks whether the power plan lets the processor use its turbo clock. If it does not, games that are limited by the processor lose frame rate.',
    'Prüft, ob die CPU im aktiven Energiesparplan ihren Turbotakt nutzen darf. Wenn nicht, verlieren Spiele, bei denen die CPU bremst, FPS.',
  ],
  'F7.nvidiaGlobal': [
    'Reads the global settings of the NVIDIA driver. A forgotten frame rate limit or a power mode forced to minimum slows down every game.',
    'Liest die globalen Einstellungen des NVIDIA-Treibers. Ein vergessenes FPS-Limit oder ein auf Minimum gestellter Energieverwaltungsmodus bremst jedes Spiel.',
  ],
  'F8.powerMode': [
    "Checks whether the power mode is set to best power efficiency while the PC is plugged in. That can lower the processor's clock in games.",
    'Prüft, ob der Energiemodus auf „Beste Energieeffizienz“ steht, obwohl der PC am Netz hängt. Das kann den CPU-Takt in Spielen senken.',
  ],
  'F9.powerSaver': [
    'Checks whether a desktop PC uses the Power saver plan. It holds the processor back, which can cost frame rate and makes programs respond more slowly.',
    'Prüft, ob ein Desktop-PC den Energiesparplan „Energiesparmodus“ nutzt. Er bremst die CPU. Das kann FPS kosten und lässt Programme träger reagieren.',
  ],
  'G.access': [
    'Checks what anti-cheats ask for before their games start: Secure Boot, TPM 2.0, memory integrity and more. If something is missing, the game does not start.',
    'Prüft, was Anti-Cheats verlangen, bevor ihre Spiele starten: Secure Boot, TPM 2.0, Speicherintegrität und mehr. Fehlt etwas davon, startet das Spiel nicht.',
  ],
  'P.autostart': [
    'Looks at the places programs can start from besides the ordinary ones in Task Manager. Few programs need them, and malware likes them.',
    'Sieht an den Autostart-Stellen nach, die der Task-Manager nicht zeigt. Nur wenige Programme brauchen sie, und Schadsoftware nutzt sie gern.',
  ],
  'P.exclusions': [
    "Compares the exclusions of Microsoft Defender with Microsoft's list of those nobody should set. Defender does not look at anything that is excluded.",
    'Prüft, ob in Microsoft Defender Ausschlüsse gesetzt sind, von denen Microsoft abrät. Was ausgeschlossen ist, sieht sich Defender nicht an.',
  ],
  'P.protection': [
    'Asks Windows whether virus protection, firewall and User Account Control are on. An expired trial, a tweak script or malware can turn them off.',
    'Fragt Windows, ob Virenschutz, Firewall und Benutzerkontensteuerung an sind. Eine abgelaufene Testversion, ein Tweak-Skript oder Schadsoftware kann sie abschalten.',
  ],
  'P.remoteTools': [
    'Looks for programs that let someone else see and control the PC. Families and IT support use them, and so do callers who pretend to be from Microsoft.',
    'Sucht nach Programmen, mit denen jemand anderes den PC sehen und steuern kann. Familien und der IT-Support nutzen sie, falsche Microsoft-Anrufer aber auch.',
  ],
  'P.rescue': [
    'Checks whether the recovery environment and System Protection are on. Without them only a USB stick helps when Windows does not start.',
    'Prüft, ob die Wiederherstellungsumgebung und der Computerschutz an sind. Ohne sie hilft nur ein USB-Stick, wenn Windows nicht startet.',
  ],
  'P.updates': [
    'Checks when Windows last installed a security update. Each month Microsoft closes holes that everybody can then read about.',
    'Prüft, wann Windows zuletzt ein Sicherheitsupdate installiert hat. Jeden Monat schließt Microsoft Lücken, über die dann jeder nachlesen kann.',
  ],
};
