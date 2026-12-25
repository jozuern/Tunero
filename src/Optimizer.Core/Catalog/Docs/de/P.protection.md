# Virenschutz, Firewall und Benutzerkontensteuerung

## Zusammenfassung
::: status Ok
Windows meldet kein Problem mit Virenschutz, Firewall und Benutzerkontensteuerung.
:::
::: status Unknown,Unsupported,Info
Windows hat nicht gesagt, wie dieser PC geschützt ist. Sieh in Windows-Sicherheit nach.
:::
::: status Problem
::: variant antivirus
Windows meldet, dass der Virenschutz aus, pausiert, abgelaufen oder veraltet ist.
:::
::: variant firewall
Windows meldet, dass die Firewall aus ist.
:::
::: variant uac
Windows meldet, dass die Benutzerkontensteuerung aus oder zu niedrig eingestellt ist.
:::
::: variant updates
Windows meldet, dass Updates nicht automatisch installiert werden.
:::
::: variant several
Windows meldet, dass mehr als ein Teil seines Schutzes Aufmerksamkeit braucht. Die Details nennen sie.
:::
::: variant default
Windows meldet, dass ein Teil seines Schutzes Aufmerksamkeit braucht.
:::
:::

## Warum das wichtig ist
Der Virenschutz prüft Dateien, bevor sie laufen, die Firewall wehrt Zugriffe von Fremden im Netzwerk ab, und die Benutzerkontensteuerung fragt nach, bevor ein Programm Administratorrechte bekommt, was Schadcode Grenzen setzt [2]. Auf einem frischen Windows ist alles davon an. Das ändert sich, wenn die Testversion eines Virenschutzprogramms abläuft oder wenn ein Tweak-Skript oder Schadsoftware etwas davon abschaltet.

## Wie wir es erkennen
Wir fragen das Windows-Sicherheitscenter, den Dienst hinter der App Windows-Sicherheit, einmal für jede Art von Schutz [1]. Er antwortet für das Programm, das die Aufgabe übernimmt, egal ob es von Microsoft ist. „Braucht Aufmerksamkeit“ ist sein Urteil, nicht unseres: Laut Microsoft kann der Computer dann gefährdet sein [3]. Läuft der Dienst nicht, ist die Antwort unbekannt und nie „aus“. Ein Virenschutzprogramm, das sich gerade aktualisiert, kann für ein paar Minuten gemeldet werden.

## So behebst du es
::: status Ok
Nichts zu tun.
:::
::: status Unknown,Unsupported,Info
Öffne Windows-Sicherheit über das Startmenü. Jeder Bereich sollte ein grünes Häkchen haben. Zeigt die App nichts an, sagt dir das Ergebnis „Was andere Tools hinterlassen haben“, ob ihr Dienst abgeschaltet wurde.
:::
::: status Problem
Scanne zuerst noch einmal, wenn dein Virenschutz gerade aktualisiert wurde oder der PC eben erst gestartet ist.
::: if antivirus
**Virenschutz:** Öffne Windows-Sicherheit > Viren- & Bedrohungsschutz. Dort steht, welches Programm zuständig ist und was fehlt. Ist eine Testversion abgelaufen, verlängere sie oder deinstalliere das Programm: Windows schaltet Microsoft Defender dann von selbst wieder ein [4]. Starte den PC nach dem Deinstallieren neu.
:::
::: if firewall
**Firewall:** Öffne Windows-Sicherheit > Firewall- & Netzwerkschutz und schalte sie für jedes Netzwerk ein. Ging ein Spiel oder Programm nicht, dann erlaube dort dieses eine, statt die Firewall abzuschalten.
:::
::: if uac
**Benutzerkontensteuerung:** Suche im Startmenü nach „Einstellungen der Benutzerkontensteuerung ändern“ und stelle den Regler auf die zweite Stufe von oben. Starte den PC neu, wenn sie aus war.
:::
::: if updates
**Updates:** Öffne Einstellungen > Windows Update. Oben steht, wenn eine Richtlinie die Updates verwaltet.
:::
Ist ein Schalter gesperrt oder geht er von selbst wieder aus, dann sieh nach, ob dieser Scan das Ergebnis „Was andere Tools hinterlassen haben“ zeigt. Ein Schalter, der immer wieder ausgeht, kann auch auf Schadsoftware hindeuten: Starte eine vollständige Überprüfung in Windows-Sicherheit.
:::

## So prüfst du die Behebung
Scanne noch einmal. In den Zeilen des Ergebnisses in Tunero sollte dann „OK“ stehen.

## Quellen
1. https://learn.microsoft.com/en-us/windows/win32/api/wscapi/nf-wscapi-wscgetsecurityproviderhealth
2. https://learn.microsoft.com/en-us/windows/security/application-security/application-control/user-account-control/
3. https://learn.microsoft.com/en-us/windows/win32/api/wscapi/ne-wscapi-wsc_security_provider_health
4. https://learn.microsoft.com/en-us/defender-endpoint/microsoft-defender-antivirus-compatibility
