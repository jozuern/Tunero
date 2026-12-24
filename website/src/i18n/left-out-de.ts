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
    of: 'f5d8f6f091f6',
    text: 'Die Treibereinstellung hinter Ultra steht nicht in NVIDIAs öffentlicher Liste der Treibereinstellungen [1]. Dort gibt es nur die Grenze für vorgerenderte Bilder, die auch die Stufe „Ein“ setzt. Wähle Ultra in der NVIDIA-Systemsteuerung, oder schalte Reflex in Spielen ein, die es haben.',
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
    of: '882ee7d48bfc',
    text: 'Die Indizierung bremst sich selbst, wenn der PC beschäftigt ist, außer eine Richtlinie schaltet das ab [1]. Keine Messung zeigt einen Gewinn in Spielen, und die Suche im Startmenü und im Explorer wird langsamer. Auf der Seite Dienste & Aufgaben kannst du Windows Search trotzdem auf Manuell stellen, mit einer Warnung.',
  },
  resetBase: {
    of: '34a7f5099e61',
    text: 'Nach /ResetBase lassen sich installierte Updates nicht mehr deinstallieren [1]. Die Seite Bereinigen führt die Komponentenbereinigung ohne diese Option aus.',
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
    of: 'edfe56d61ff1',
    text: 'Schlüssel, die eine Deinstallation zurücklässt, belegen keinen messbaren Platz, und keine Messung zeigt, dass sie Windows bremsen. Eine falsche Vermutung löscht Schlüssel, die andere Programme mitnutzen, und macht diese kaputt. Die App bereinigt nur bekannte Dateikategorien. Autostart-Einträge schaltet sie ab. Mit „Eintrag löschen“ löscht sie einzelne davon, mit einer Sicherung, die Rückgängig wieder einspielt.',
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
    of: 'eaf28cb49c50',
    text: 'Windows hat keine Einstellung, die einem Programm bei jedem Start feste Prozessorkerne zuweist. Das geht nur für einen einzelnen Start, zum Beispiel mit `start /affinity` [1], oder während das Programm läuft. Dafür bräuchte es wieder ein Programm im Hintergrund.',
  },
  mediaRemoveParts: {
    of: 'fc785a1b6d45',
    text: 'Die Seite für Windows-Installationsmedien bot das ab Version 1.5.0 an, seit dem 17.12.2026 nicht mehr. In einem Test in einer virtuellen Maschine mit Microsofts Download von Build 26300 (Professional, alle Bestandteile ausgewählt; WordPad, XPS-Viewer und Recall waren in diesem Abbild nicht enthalten) blieb die Windows-Einrichtung von der fertigen ISO zweimal bei „Why did my PC restart?“ stehen: Sie konnte das Konto nicht anlegen („Failed to create the default account with hr=0x800706BA“). ISOs aus demselben Download ohne diese Option ließen sich mit derselben Antwortdatei installieren. Die ISO war nur 3 MB kleiner. Microsoft führt WordPad, Schrittaufzeichnung und Mathematikerkennung als vorinstallierte Bestandteile, die man aus Abbildern nicht entfernen soll, und empfiehlt, Texterkennung, Spracherkennung und Sprachausgabe für jede Sprache eines Abbilds vorzuinstallieren. Eine ISO, die mit dieser Option erstellt wurde, kann an derselben Stelle stehen bleiben. Auf einem installierten PC entfernst du solche Bestandteile einzeln unter Einstellungen > System > Optionale Features.',
  },
  mediaDeviceEncryptionOff: {
    of: 'f937387794e5',
    text: 'Die Seite für Windows-Installationsmedien bot das ab Version 1.5.0 an, seit dem 17.12.2026 nicht mehr. Die Option schrieb `PreventDeviceEncryption = 1` unter `Control\\BitLocker` in das Abbild, den Registry-Wert, mit dem man laut Microsoft die automatische Geräteverschlüsselung verhindert. In einem Test in einer virtuellen Maschine (Generation 2 mit virtuellem TPM und Secure Boot, Microsofts Download 26300.10251) war das Laufwerk danach trotzdem verschlüsselt, genau wie ohne die Option (`manage-bde -status`: Verschlüsselung läuft, XTS-AES 128, Schutz aus, keine Schlüsselschutzvorrichtungen), obwohl `SYSTEM\\ControlSet001\\Control\\BitLocker\\PreventDeviceEncryption = 1` im installierten System stand. Die gleichnamige Einstellung in Microsofts Antwortdatei gehört zu einer Komponente, die laut Microsoft nur für die Fertigung bei PC-Herstellern gedacht ist und nur für Windows 8 gilt. Microsofts Leitfaden erlaubt das Abschalten Herstellern, die eine eigene Verschlüsselung nutzen, und untersagt es in allen anderen Fällen, weil es gegen die Lizenzbedingungen von Windows 11 verstößt. Auf einem installierten PC schaltest du die Geräteverschlüsselung in den Einstellungen ab, und dort schaltet sie sich nicht von selbst wieder ein.',
  },
};
