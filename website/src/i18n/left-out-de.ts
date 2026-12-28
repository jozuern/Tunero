// The full reasons of docs/not-included.md in German, for the pages under /de/left-out/. The document is English only,
// so each text here names the English one it translates by a short digest: when the document changes, left-out.test.ts
// fails and names the entry, and until it is translated again German readers get the app's short German reason with
// the English text under it. An entry the document gains works the same way, without a failing test.
// [1] is the first source of the row, as in English.
export const leftOutGerman: Record<string, { of: string; text: string }> = {
  mmcss: {
    of: 'd0ea81c4599a',
    text: 'Microsoft dokumentiert GPU Priority als „noch nicht genutzt“ und SFIO Priority als „nicht genutzt“, und Priority gilt immer als 2, wenn Scheduling Category auf High steht. Von fünf Werten bewirken nur SystemResponsiveness und Scheduling Category etwas, und das nur bei Threads, die sich bei MMCSS anmelden. Keine Messung zeigt einen Gewinn in Spielen.',
  },
  win32PrioritySeparation: {
    of: '8ba95481c5b7',
    text: '0x26 ist genau der Wert, den Windows bei der Auswahl „Optimale Leistung für: Programme“ schreibt. Er bedeutet dasselbe wie der Standardwert 2 von Windows 11: kurze Zeitscheiben von variabler Länge, bei denen das Programm im Vordergrund im Verhältnis 3 zu 1 bevorzugt wird. Der Tweak ändert unter Windows 11 nichts.',
  },
  dynamicTick: {
    of: '7fea86d451c7',
    text: 'Laut Microsoft soll diese Startoption nur zum Debuggen genutzt werden. Keine verlässliche Messung zeigt einen Vorteil in Spielen, und der Tweak greift in die Startkonfiguration ein.',
  },
  globalTimerResolution: {
    of: 'c3572c255194',
    text: 'Microsoft dokumentiert diesen Registry-Wert nicht. Die Dokumentation von timeBeginPeriod beschreibt, dass der Timer seit Windows 10 2004 pro Prozess gilt, und warnt, dass eine höhere Auflösung Leistung kostet und das Energiesparen verschlechtert.',
  },
  mitigationsOff: {
    of: '2bdd732c6b92',
    text: 'Auf Prozessoren ab Skylake hat Microsoft Verlangsamungen im einstelligen Prozentbereich gemessen, die die meisten nicht bemerken, und Windows 11 unterstützt nur neuere Prozessoren. Der Wert schaltet außerdem weiteren Schutz vor Angriffen über die spekulative Ausführung ab. Das ist ein echter Sicherheitsverlust für einen Gewinn, den man nicht merkt.',
  },
  smartScreenOff: {
    of: 'befd225743db',
    text: 'Keine Wirkung auf Spiele. Der Tweak entfernt nur eine Prüfung heruntergeladener Programme.',
  },
  overlayTestMode: {
    of: 'c57d4e20a04f',
    text: 'Der Tweak hielt OverlayTestMode = 5 für ein kaputtes Überbleibsel. NVIDIA liefert in einem eigenen Supportartikel aber genau diesen Wert, um Multiplane Overlay unter Windows 11 abzuschalten. Ein Überbleibsel ist er also nicht. Der Tweak für Multiplane Overlay nutzt ihn jetzt selbst.',
  },
  fullscreenOptimizationsGlobal: {
    of: 'b5fc29a6a835',
    text: 'Microsoft dokumentiert die Werte GameDVR_FSE nicht. Nach Microsofts eigenen Messungen sind Vollbildoptimierungen für fast alle Nutzer genauso gut wie exklusives Vollbild oder besser. Dokumentiert ist das Abschalten pro Spiel: in den Eigenschaften der exe unter Kompatibilität > „Vollbildoptimierungen deaktivieren“.',
  },
  teredoOff: {
    of: 'a148715ac2ce',
    text: 'Teredo ist seit Windows 10 1803 von Haus aus abgeschaltet. Der Tweak ändert also meistens nichts, stand aber trotzdem als „nicht angewendet“ in der Liste. Andere Werte als 0 und 32 in DisabledComponents können Routing und Remotezugriff stören. Und die Xbox-App braucht für Party-Chat und Mehrspieler über Xbox Live weiterhin eine Teredo-Adresse: Ohne Teredo kann beides ausfallen.',
  },
  '8dot3Off': {
    of: 'b943ae6f6960',
    text: 'Außerhalb des Systemlaufwerks legt Windows von Haus aus schon keine Kurznamen an. Auf dem Systemlaufwerk behält Microsoft sie, weil manche Programme sie brauchen. Die Einstellung gilt nur für neue Dateien und wirkt nicht auf Spiele.',
  },
  handwritingSharingOff: {
    of: 'ba78ff13ff2f',
    text: 'Beide Werte gibt es im heutigen Windows nur innerhalb der Richtlinie „Internetkommunikation einschränken“. Einzeln dokumentiert Microsoft sie für Windows 11 nicht, ihre Wirkung ist also nicht bestätigt.',
  },
  wpbtOff: {
    of: 'd4f3f455deb5',
    text: 'In Microsofts Spezifikation zur WPBT kommt dieser Wert nicht vor, und auch sonst dokumentiert Microsoft ihn nirgends. Er ist harmlos und lässt sich vollständig rückgängig machen. Er kann deshalb als Vorschau-Tweak zurückkommen, als undokumentiert gekennzeichnet, sobald ein Test auf einem PC mit WPBT-Tabelle in der Firmware zeigt, dass Windows ihn beachtet. Er würde auch Diebstahlschutz-Programme aussperren, die manche Firmware auf diesem Weg installiert.',
  },
  spoolerManual: {
    of: 'c2399a8ed838',
    text: 'Die Druckwarteschlange hat keinen Startauslöser (geprüft mit `sc qtriggerinfo Spooler` unter Windows 11). Auf Manuell startet sie also nicht, wenn du druckst: Drucken funktioniert dann nicht mehr, auch nicht als PDF. Auf Spiele wirkt das nicht. Deaktivieren ist nur auf einem PC sinnvoll, der nie druckt, nicht einmal als PDF.',
  },
  coreParkingOff: {
    of: '4aa4f861e15d',
    text: 'Auf Desktop-PCs hält der Energiesparplan „Ausbalanciert“ am Netz ohnehin alle Kerne aktiv. Wo der Wert niedriger ist, hat ihn meist der Hersteller des Prozessors gesetzt, und Microsoft rät, vor einer Änderung dort nachzufragen. Auf Hybrid-Prozessoren erreicht die Einstellung die Leistungskerne nicht (dafür gibt es CPMINCORES1). Keine Messung zeigt einen Gewinn in Spielen.',
  },
  minProcessorState100: {
    of: '16de8966a7f8',
    text: 'Microsoft dokumentiert das nur für Server, die eine sehr niedrige Latenz oder einen festen Takt brauchen. Der Energiesparplan „Höchstleistung“, von dem der Gaming-Plan eine Kopie ist, steht am Netz schon auf 100 %, und auf Hybrid-Prozessoren erreicht die Einstellung die Leistungskerne nicht.',
  },
  nvidiaHidden: {
    of: '7b7d9427af94',
    text: 'Die App liest und schreibt nur Treibereinstellungen, die NVIDIA in NvApiDriverSettings.h dokumentiert. NVIDIA Profile Inspector nennt viele seiner Einstellungen selbst versteckt, experimentell oder undokumentiert, mit wechselnder Wirkung [1].',
  },
  nvidiaUltraLowLatency: {
    of: 'c0d9916dc4e3',
    text: 'Die Treibereinstellung hinter Ultra steht nicht in NVIDIAs öffentlicher Liste der Treibereinstellungen [1]. Dort gibt es nur die Grenze für vorgerenderte Bilder, die auch die Stufe „Ein“ setzt. Wähle Ultra in der NVIDIA App (bei älteren Treibern in der NVIDIA-Systemsteuerung), oder schalte Reflex in Spielen ein, die es haben.',
  },
  tcpNoDelay: {
    of: 'a91fa5211ad4',
    text: 'Microsoft dokumentiert TcpAckFrequency für den TCP/IP-Stack, TCPNoDelay aber nicht. Den Nagle-Algorithmus schalten Programme pro Verbindung selbst ab. Der Tweak für verzögerte Bestätigungen setzt deshalb nur TcpAckFrequency.',
  },
  securityOff: {
    of: '0c73508208e2',
    text: 'Sie schützen den PC, und dass Spiele ohne sie besser laufen, ist nirgends dokumentiert.',
  },
  ipv6Off: {
    of: '00c8539403cc',
    text: 'Microsoft rät davon ab, IPv6 abzuschalten oder von den Adaptern zu lösen, weil Teile von Windows dann ausfallen können, und empfiehlt, stattdessen IPv4 zu bevorzugen [1]. Die App bietet dafür „IPv4 vor IPv6 bevorzugen“.',
  },
  svchostSplit: {
    of: '2b416406d0f3',
    text: 'Seit Windows 10 1703 laufen Dienste auf PCs mit mehr als 3,5 GB RAM absichtlich in getrennten Prozessen, für mehr Stabilität und Sicherheit. Microsoft nennt die Ersparnis durch das Zusammenlegen „bescheiden“ und dokumentiert keinen Leistungsgewinn, wenn man die Trennung aufhebt. Der Wert selbst ist nicht dokumentiert [1].',
  },
  realtimePriority: {
    of: 'f71723c583b7',
    text: 'Microsoft warnt, dass ein Prozess mit Echtzeit-Priorität auch Threads von Windows verdrängt. Dann kann es passieren, dass Datenträgerpuffer nicht mehr geschrieben werden oder die Maus nicht mehr reagiert [1].',
  },
  searchIndexingOff: {
    of: '1cfef28a3131',
    text: 'Die Indizierung bremst sich selbst, wenn der PC beschäftigt ist, außer eine Richtlinie schaltet das ab [1]. Keine Messung zeigt einen Gewinn in Spielen, und die Suche im Startmenü und im Explorer wird langsamer. Unter Autostart > Dienste kannst du Windows Search trotzdem auf Manuell stellen, mit einer Warnung.',
  },
  resetBase: {
    of: '008dc368585c',
    text: 'Nach /ResetBase lassen sich installierte Updates nicht mehr deinstallieren [1]. „Bereinigen“ unter „Platz schaffen“ führt die Komponentenbereinigung ohne diese Option aus. Auch dabei löscht Windows ersetzte Versionen sofort, deshalb fragt Tunero vorher.',
  },
  standbyNetworkOff: {
    of: '44b26457241d',
    text: 'Seit Windows 10 2004 hält Windows das Netzwerk im Standby auf Akku ohnehin still, außer eine App oder Remotedesktop braucht es [1]. Der Tweak wiederholt den Standard und macht genau diese Fälle kaputt.',
  },
  idleDisable: {
    of: 'bbe8f95f029f',
    text: 'Ohne Leerlaufzustände dreht sich der Kernel in einer Schleife, statt einen unbeschäftigten Kern schlafen zu legen [1]. Jeder Kern verbraucht dann ständig Strom, und der PC wird wärmer und lauter. Keine Messung zeigt einen Gewinn in Spielen.',
  },
  faultTolerantHeapOff: {
    of: '8a0b482e5623',
    text: 'Der Fault Tolerant Heap greift bei Programmen ein, die wiederholt abgestürzt sind, damit sie nicht mehr abstürzen. Die allermeisten müssen daran nichts ändern [1]. Ihn abzuschalten bringt diese Abstürze zurück und macht nichts schneller.',
  },
  registryCleaning: {
    of: '266141f9602b',
    text: 'Schlüssel, die eine Deinstallation zurücklässt, belegen keinen messbaren Platz, und keine Messung zeigt, dass sie Windows bremsen. Eine falsche Vermutung löscht Schlüssel, die andere Programme mitnutzen, und macht diese kaputt. Die App sucht nicht nach Resten in der Registry. Sie löscht nur einzelne Einträge, die du auswählst, etwa einen Autostart-Eintrag oder den Listeneintrag eines Programms ohne Deinstallationsprogramm, mit einer Sicherung, die Rückgängig wieder einspielt.',
  },
  netshTcp: {
    of: 'f9496aee40ae',
    text: 'Sie ändern jede Verbindung des PCs, und keine Messung zeigt einen Gewinn in Spielen. Der Ping in Onlinespielen hängt vor allem vom Weg zum Server ab. Die App bietet stattdessen die dokumentierten Einstellungen pro Netzwerkadapter: verzögerte Bestätigungen und das Energiesparen des Adapters.',
  },
  paintAiValues: {
    of: '6dd2b5c56897',
    text: 'Für diese beiden Funktionen von Paint dokumentiert Microsoft keine Richtlinie. In einem Test in einer virtuellen Maschine mit Windows 11 Build 26300 und Paint 11.2605 blieben beide Schaltflächen trotz der Werte da, und das Entfernen des Hintergrunds funktionierte weiter. Image Creator verschwand dagegen mit der dokumentierten Richtlinie unter demselben Schlüssel.',
  },
  textImageGeneration: {
    of: 'ee01e7d15b93',
    text: 'Der Schalter in den Einstellungen schreibt Value = Deny in den ConsentStore-Schlüssel des Benutzers. Diesen Wert selbst zu schreiben schaltet ihn aber nicht um: In einem Test mit Windows 11 Build 26300 zeigten die Einstellungen ihn danach weiter als an, auch nach einer neuen Anmeldung. Windows merkt sich den Zustand also an einer anderen Stelle. Die Gruppenrichtlinienvorlage von Build 26300 (AppPrivacy.admx) enthält dafür die Richtlinie LetAppsAccessSystemAIModels. In Microsofts Referenz der Datenschutzrichtlinien fehlt sie [1], und kein Test hat bisher gezeigt, dass sie den Schalter umlegt. Deshalb setzt die App sie noch nicht. Schalte die Funktion unter Einstellungen > Datenschutz und Sicherheit > Text- und Bildgenerierung ab.',
  },
  edgeRewards: {
    of: '6659d5ea14c8',
    text: 'Edge zeigt Rewards nur in Profilen, die mit einem Microsoft-Konto angemeldet sind, und laut Microsoft gilt diese Richtlinie genau dort nicht [1]. Auf einem privaten PC würde sie also nichts ändern. Schalte Rewards in Edge unter Einstellungen > Profile ab.',
  },
  liveProcessRules: {
    of: 'de97e7800358',
    text: 'Solche Regeln überwachen jedes laufende Programm und greifen währenddessen ein. Dafür muss ständig ein Programm im Hintergrund laufen. Tunero läuft nur, wenn du es startest, und lässt nichts zurück. Es bietet stattdessen den Teil, den Windows selbst übernimmt: Startprioritäten pro Programm für CPU, Datenträger und RAM. Du legst sie einmal fest, und Windows wendet sie bei jedem Start des Programms an.',
  },
  affinity: {
    of: 'ce5634bb2264',
    text: 'Laut Microsoft können Threads mit fest zugewiesenen Prozessorkernen weniger Prozessorzeit bekommen, und meistens ist es besser, das System einen freien Prozessor wählen zu lassen [1]. Windows hat keine Einstellung, die einem Programm bei jedem Start feste Prozessorkerne zuweist. Das geht nur für einen einzelnen Start, zum Beispiel mit `start /affinity` [2], oder während das Programm läuft, und dafür bräuchte es ein Programm oder Skript im Hintergrund.',
  },
  startupDelay: {
    of: '044c317dfb50',
    text: 'Windows startet Autostart-Programme absichtlich verzögert: Microsoft schreibt, dass das System Programme aus dem Run-Schlüssel später ausführen kann [1], und Raymond Chen erklärt, dass ein Dutzend gleichzeitig startender Programme die Leute nicht einmal mehr ins Startmenü kommen ließ [2]. Die beiden Werte dokumentiert Microsoft nicht. Nutzer berichten von einigen Sekunden bis zwei Minuten weniger Wartezeit. Der Autor, der es ausprobiert hat, rät auf einem langsamen PC davon ab [3]. Auf der Seite Autostart schaltest du Programme ab, die du nicht sofort brauchst.',
  },
  shutdownTimeouts: {
    of: '58e5f5294db8',
    text: 'Die Werte verkürzen die Zeit, die Programme und Dienste zum Beenden bekommen. Ist die Frist für Dienste um, fährt der PC weiter herunter, ob ein Dienst fertig ist oder nicht [1]. Mit AutoEndTasks = 1 beendet Windows Programme von selbst, statt erst nachzufragen ([2], [3], beide für Windows 2000 geschrieben). Ungespeicherte Arbeit kann dabei verloren gehen. Seit Windows Vista zeigt Windows, welche Programme das Herunterfahren aufhalten, und du kannst fortfahren oder abbrechen [4].',
  },
  automaticMaintenanceOff: {
    of: 'e862ca7bd07d',
    text: 'Die Wartungsaufgaben laufen, wenn der PC nicht benutzt wird und am Netz hängt. Windows verschiebt sie, solange du am PC arbeitest, und hält laufende an, wenn du zurückkommst, außer bei Aufgaben, die als kritisch markiert sind. Sie halten Windows und Apps aktuell, prüfen die Sicherheit und suchen nach Schadsoftware [1].',
  },
  pagingExecutive: {
    of: '3e530720e5ec',
    text: 'Der Wert hält Treiber und Kernel im Arbeitsspeicher. Microsoft nennt das „nützlich beim Debuggen von Treibern“ [1]. Wir haben keine Messung gefunden, die einen Gewinn in Spielen zeigt.',
  },
  largeSystemCache: {
    of: '6ce743cb77c6',
    text: 'Eine Server-Einstellung aus der Zeit von Windows 2000 und 2003. Microsoft schreibt, dass ein größerer Dateicache den Arbeitsspeicher verkleinert, der Programmen und Diensten bleibt [1], und dass die Standardeinstellungen für den Speicher in den meisten Fällen optimal sind [2].',
  },
  prefetchOff: {
    of: '26125818e2fc',
    text: 'Prefetch lädt Daten, bevor sie gebraucht werden, damit Windows und Programme schneller starten. Microsofts Anleitung zum Abschalten gilt für eingebettete Systeme mit Schreibfilter [1]. Schon Windows 7 schaltete Prefetching auf schnellen SSDs von selbst ab, und Microsoft sah auf manchen Systemen deutliche Verlangsamungen, wenn es auf allen SSDs aus war [2]. Wir haben keine Messung gefunden, die einen Gewinn in Spielen zeigt. Für den verwandten Dienst SysMain gibt es einen eigenen Tweak, nur auf PCs, die ausschließlich SSDs haben.',
  },
  smtOff: {
    of: '8e601eec7a80',
    text: 'Eine BIOS-Einstellung, deren Wirkung von CPU und Spiel abhängt. TechPowerUp hat drei Ryzen-Prozessoren in 1080p ohne SMT gemessen: Der 9700X war im Schnitt 2,6 % schneller, der 7700X 0,7 % schneller und der 7800X3D minimal langsamer. Einzelne Spiele lagen zwischen 11 % langsamer und 7,2 % schneller, und Programme mit vielen Threads verlieren viel [1].',
  },
  uacOff: {
    of: 'd192e55f9618',
    text: 'Die Benutzerkontensteuerung verhindert, dass Programme sich unbemerkt Administratorrechte holen [1]. „Erhöhte Rechte ohne Eingabeaufforderung“ soll man laut Microsoft nur in besonders stark abgeschotteten Umgebungen verwenden, und ist der Administratorgenehmigungsmodus (EnableLUA) aus, meldet Windows-Sicherheit, dass die Sicherheit des Systems insgesamt verringert ist [2]. Den Regler findest du unter Systemsteuerung > System und Sicherheit > Einstellungen der Benutzerkontensteuerung ändern [3].',
  },
  executionPolicy: {
    of: 'cd8ed50e79a2',
    text: 'Sie legt fest, welche Skripte laufen dürfen, und hat mit Geschwindigkeit nichts zu tun. Microsoft schreibt, dass sie keine Sicherheitsgrenze ist, aber Nutzern hilft, einfache Regeln festzulegen, und sie davor bewahrt, aus Versehen dagegen zu verstoßen. Unter Windows ist RemoteSigned der Standard [1].',
  },
  autologon: {
    of: '080ff6a998d4',
    text: 'Wer Zugang zum PC hat, kommt an alles darauf, und bei der Methode über die Registry steht das Passwort im Klartext [1]. Das Sysinternals-Tool verschlüsselt es, aber ein Administrator kann es „leicht auslesen und entschlüsseln“ [2].',
  },
  takeOwnership: {
    of: '689d61b7375e',
    text: 'takeown macht einen Administrator zum Besitzer von Dateien, mit /r auch von allem unterhalb eines Ordners [1]. Bei Windows-Dateien arbeitet das gegen einen Schutz: Vollzugriff hat dort nur TrustedInstaller, und das verhindert, dass Programme und das Betriebssystem ausfallen [2].',
  },
  smartAppControlOff: {
    of: '85999c195653',
    text: 'Es blockiert Schadsoftware, potenziell unerwünschte Apps und unbekannten Code ohne Signatur [1]. Eine Ausnahme für ein einzelnes Programm gibt es nicht, aber du kannst es in Windows-Sicherheit ausschalten, und mit aktuellen Updates lässt es sich ohne Neuinstallation wieder einschalten [2]. Ältere Anleitungen, nach denen das nie wieder geht, sind überholt.',
  },
  hostsTelemetry: {
    of: '90a4256cbcd8',
    text: 'Laut Microsoft ist die hosts-Datei kein unterstützter Weg, um die Verbindungen von Windows zu steuern. Defender blockiert Einträge für bestimmte geschützte Domains und setzt die Datei auf den Standard zurück, wenn er sie findet [1]. Bei einem Skript, das zusätzlich Firewall-Regeln anlegt, ist mit Störungen bei Anmeldung, Store und Xbox zu rechnen [2]. Tunero bietet stattdessen den Tweak „Telemetrie auf Minimum“.',
  },
  modernStandbyOff: {
    of: '36259acfe551',
    text: 'Laut Microsoft wird der Wechsel des Energiemodells ohne eine vollständige Neuinstallation von Windows nicht unterstützt [1]. Manche Nutzer bekamen mit dem Wert den S3-Standby zurück, anderen blieb nur der Ruhezustand, und ein PC ohne S3 in der Firmware kann beim Einschlafen abstürzen [2].',
  },
  gdid: {
    of: 'b619c16e4be2',
    text: 'Windows hat keine Einstellung, um diese Nummer anzuzeigen, zurückzusetzen oder abzuschalten. Sie kommt von Microsofts Servern, ein lokales Konto verhinderte sie in einem Test nicht, und eine Neuinstallation erzeugt nur eine neue. Die Macher des Blockier-Skripts deGDID rechnen damit, dass es die Anmeldung mit dem Microsoft-Konto, im Store und bei Xbox sowie OneDrive und Smartphone-Link stört oder einschränkt [1]. Optionale Diagnosedaten abzuschalten ist einer der Schritte, die Windows Latest empfiehlt [2].',
  },
  xboxModeFps: {
    of: '68ccfd95899e',
    text: 'In einem Test von Linus Tech Tips lief Forza Horizon 5 mit und ohne Xbox-Modus im Schnitt mit 123 FPS, und andere Spiele zeigten dasselbe Bild. Windows belegte 4.493 statt 5.101 MB Arbeitsspeicher [1]. Der Modus ist für Controller gemacht, und du schaltest ihn unter Einstellungen > Spielen > Xbox-Modus ein [2].',
  },
  turnOffWindowsCopilot: {
    of: 'aaf16d718401',
    text: 'Microsoft führt die Richtlinie als veraltet und schreibt, dass sie nicht für das neue Copilot gedacht ist [1]. Auf der Seite Apps von Windows entfernst du die Copilot-App.',
  },
  viveTool: {
    of: 'b732c521081f',
    text: 'Das Tool arbeitet mit dem Mechanismus, über den Windows Funktionen in A/B-Tests ausprobiert [1]. Was hinter einer Nummer steckt, kann unfertig sein und sich mit einem Update ändern. Der unterstützte Weg ist der Schalter für die neuesten Updates, sobald sie verfügbar sind, unter Einstellungen > Windows Update [2].',
  },
  hpetBios: {
    of: '4b4506a9dbf5',
    text: 'Windows 8 und neuer nehmen für Zeitmessungen den Zeitstempelzähler des Prozessors, der sich schneller auslesen lässt als der HPET [1]. Die langsamere Plattformuhr kommt ins Spiel, wenn useplatformclock sie erzwingt, und diese Option ist laut Microsoft nur zum Debuggen da [2]. Der Scan findet dieses Überbleibsel und kann es entfernen.',
  },
  platformTick: {
    of: '6007c924aafe',
    text: 'Laut Microsoft sollen beide Optionen nur zum Debuggen genutzt werden [1]. Wir haben keine verlässliche Messung gefunden, die einen Gewinn in Spielen zeigt.',
  },
  processorCount: {
    of: 'f77d0686dc14',
    text: 'Mit der Option nutzt Windows nur die angegebene Zahl von Prozessoren [1]. Sie ist eine Obergrenze und kein Schalter, der Kerne einschaltet.',
  },
  undervoltPresets: {
    of: '92f93f3b5c3b',
    text: 'Jeder einzelne Chip verträgt andere Spannungen und Taktraten. Werte von einer fremden Karte funktionieren auf deiner vielleicht nicht, und geänderte Werte können Abstürze und Einfrieren verursachen [1]. Ein stabiler Wert braucht kleine Schritte und 30 bis 60 Minuten Test in einem Spiel [2].',
  },
  serviceLists: {
    of: '8a38be15a58a',
    text: 'In der Anleitung für Windows Server empfiehlt Microsoft, Dienste auf dem Standard zu lassen, wenn die Folgen des Abschaltens nicht vollständig geprüft sind [1]. Nach einem solchen Durchlauf schlugen Downloads im Store fehl, und Updates wurden zurückgenommen, weil Dienste abgeschaltet waren [2]. Unter Autostart > Dienste erklärt Tunero die Dienste einzeln.',
  },
  errorReportingSpeed: {
    of: '88b3a6d5907c',
    text: 'Windows erstellt diese Berichte bei Abstürzen, bei Programmen, die nicht mehr reagieren, und bei Kernelfehlern [1], nicht während du normal spielst. Tunero bietet „Windows-Fehlerberichterstattung aus“ als Einstellung für die Privatsphäre an, nicht als Tweak für mehr Tempo.',
  },
  mtuTtl: {
    of: 'f4fd78c4271e',
    text: 'Die Path-MTU-Erkennung findet die größte passende Paketgröße und ist standardmäßig an. Ist sie aus, nutzen Verbindungen außerhalb des lokalen Netzes nur 576 Byte. TTL begrenzt nur, über wie viele Router ein Paket laufen darf. Microsofts Liste dieser Werte ist für Windows XP geschrieben und warnt, dass unüberlegte Änderungen Leistung kosten können [1].',
  },
  qosReserve: {
    of: 'e7da9291b6d6',
    text: 'Der Wert ist eine Obergrenze, keine Reservierung. Reserviert kein Programm Bandbreite, steht sie vollständig zur Verfügung, und reservierte, aber ungenutzte auch [1]. Raymond Chen nennt das eine Placebo-Einstellung [2].',
  },
  texturePacks: {
    of: 'f6f763f17743',
    text: 'Mit einem positiven LOD-Bias nimmt die Grafikkarte von jeder Textur eine weniger detaillierte Fassung [1]. NVIDIAs öffentliche Liste nennt die Einstellung, sagt aber nicht, in welchen Spielen sie wirkt [2]. Eine Messung des Gewinns haben wir nicht gefunden. Stell stattdessen die Texturqualität im Spiel niedriger.',
  },
  stretchedResolution: {
    of: '489dd4b58739',
    text: 'Eine Geschmacksfrage, die du im Spiel und im Grafiktreiber entscheidest: Gegner wirken breiter, dafür wird das Sichtfeld kleiner, und sehr niedrige Auflösungen kosten Bildqualität [1].',
  },
  trimScripts: {
    of: 'e181e7ca912d',
    text: 'Windows optimiert Laufwerke standardmäßig einmal pro Woche [1] und wählt die Methode nach der Art des Laufwerks, bei SSDs mit TRIM ein erneutes TRIM [2]. Der Scan prüft, ob TRIM an ist.',
  },
  pageFileOff: {
    of: '94c4ea28ff51',
    text: 'Die Obergrenze für reservierten Speicher ist RAM plus alle Auslagerungsdateien. Erreichen Programme sie, kann der PC einfrieren, abstürzen oder fehlerhaft arbeiten [1]. Tunero bietet das Gegenteil an: „Auslagerungsdatei von Windows verwalten lassen“.',
  },
  ramCleaner: {
    of: 'f8c6c745c589',
    text: 'Microsoft zählt die Standbyliste zu dem Speicher, der sofort wiederverwendet werden kann [1]. Darin liegen Dateien aus dem Cache [2], die nach dem Leeren der Liste noch einmal vom Laufwerk gelesen werden müssen. Wir haben keine Messung gefunden, die einen Gewinn in Spielen zeigt.',
  },
  lockScreenOff: {
    of: 'c33f10c16ef7',
    text: 'Die Richtlinie wirkt ab Pro und überspringt nur den Sperrbildschirm, nachdem du den PC gesperrt hast. Die Anmeldung bleibt [1]. Das spart einen Klick.',
  },
  storeRemoved: {
    of: '431d882c399a',
    text: 'Das Deinstallieren wird nicht unterstützt und kann unbeabsichtigte Folgen haben. Zurück bekommst du den Store auf unterstütztem Weg nur, wenn du Windows zurücksetzt oder neu installierst [1].',
  },
  systemRestoreOff: {
    of: '4c91edf94674',
    text: 'Ein Wiederherstellungspunkt nimmt Änderungen an Treibern, Programmen und Einstellungen zurück, ohne persönliche Dateien anzutasten [1]. Wer ihn abschaltet, verliert diesen Rückweg.',
  },
  mediaRemoveParts: {
    of: 'ef0035848e1d',
    text: 'Die Seite für Windows-Installationsmedien bot das ab Version 1.5.0 an, seit dem 17.12.2026 nicht mehr. In einem Test in einer virtuellen Maschine mit Microsofts Download von Build 26300 (Professional, alle Bestandteile ausgewählt; WordPad, XPS-Viewer und Recall waren in diesem Abbild nicht enthalten) blieb die Windows-Einrichtung von der fertigen ISO zweimal bei „Why did my PC restart?“ stehen: Sie konnte das Konto nicht anlegen („Failed to create the default account with hr=0x800706BA“). ISOs aus demselben Download ohne diese Option ließen sich mit derselben Antwortdatei installieren. Die ISO war nur 3 MB kleiner. Microsoft führt WordPad, Schrittaufzeichnung und Mathematikerkennung als vorinstallierte Bestandteile, die man aus Abbildern nicht entfernen soll, und empfiehlt, Texterkennung, Spracherkennung und Sprachausgabe für jede Sprache eines Abbilds vorzuinstallieren. Eine ISO, die mit dieser Option erstellt wurde, kann an derselben Stelle stehen bleiben. Auf einem installierten PC entfernst du solche Bestandteile einzeln unter Einstellungen > System > Optionale Features.',
  },
  mediaDeviceEncryptionOff: {
    of: '7a2df7c8c81f',
    text: 'Die Seite für Windows-Installationsmedien bot das ab Version 1.5.0 an, seit dem 17.12.2026 nicht mehr. Die Option schrieb `PreventDeviceEncryption = 1` unter `Control\\BitLocker` in das Abbild, den Registry-Wert, mit dem man laut Microsoft die automatische Geräteverschlüsselung verhindert. In einem Test in einer virtuellen Maschine (Generation 2 mit virtuellem TPM und Secure Boot, Microsofts Download 26300.10251) war das Laufwerk danach trotzdem verschlüsselt, genau wie ohne die Option (`manage-bde -status`: Verschlüsselung läuft, XTS-AES 128, Schutz aus, keine Schlüsselschutzvorrichtungen), obwohl `SYSTEM\\ControlSet001\\Control\\BitLocker\\PreventDeviceEncryption = 1` im installierten System stand. Die gleichnamige Einstellung in Microsofts Antwortdatei gehört zu einer Komponente, die laut Microsoft nur für die Fertigung bei PC-Herstellern gedacht ist und nur für Windows 8 gilt. Microsofts Leitfaden erlaubt das Abschalten Herstellern, die eine eigene Verschlüsselung nutzen, und untersagt es in allen anderen Fällen, weil es gegen die Lizenzbedingungen von Windows 11 verstößt. Auf einem installierten PC schaltest du die Geräteverschlüsselung in den Einstellungen ab, und dort schaltet sie sich nicht von selbst wieder ein.',
  },
  startUserInfoHidden: {
    of: '1b3d6f118ea9',
    text: 'Microsoft führt diese Richtlinie nur für Windows Insider Preview auf [1]. In unserem Test unter Windows 11 Pro 26H2 (26300.10251) zeigte das Startmenü beides auch nach einem Neustart noch an, obwohl die Richtlinie für den PC und für den Benutzer gesetzt war. Windows 11 24H2 und 25H2 haben seit dem Update KB5120998 einen Schalter dafür, unter Einstellungen > Personalisierung > Start [2].',
  },
};
