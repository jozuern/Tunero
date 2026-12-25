# Neustart ausstehend
::: status Ok,Unknown,Unsupported
# Neustart nach Änderungen
:::

## Zusammenfassung
::: variant update
Windows Update wartet auf einen Neustart, um Updates fertig zu installieren. Starte neu, bevor du Einstellungen änderst oder Leistung misst.
:::
::: variant servicing
Windows wartet auf einen Neustart, um ein Feature oder eine Komponente fertig hinzuzufügen oder zu entfernen. Starte neu, bevor du Einstellungen änderst oder misst.
:::
::: variant default
::: status Ok
Windows wartet auf keinen Neustart.
:::
::: status Unknown,Info,Unsupported,Problem
Wir konnten nicht lesen, ob Windows auf einen Neustart wartet. Bist du unsicher, starte den PC einmal neu.
:::
:::

## Warum das wichtig ist
Updates und Features müssen oft Dateien ersetzen, die gerade in Benutzung sind. Windows holt das beim nächsten Neustart nach [1]. Bis dahin ist das Update nicht fertig: Die alten Dateien sind noch aktiv, und andere Installationen verweigern unter Umständen den Start [1]. Was du in diesem Zustand misst oder änderst, kann der Neustart wieder über den Haufen werfen. Vergleiche die Leistung deshalb erst danach.

## Wie wir es erkennen
Wir suchen nach den beiden Schlüsseln, die Windows setzt, solange es wartet: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` für Windows Update und `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending` für das Hinzufügen oder Entfernen von Windows-Features [2][3]. Ausstehende Dateiumbenennungen zählen wir nicht mit: Programme tragen sie oft ein, und sie brauchen keinen baldigen Neustart.

## So behebst du es
::: variant update
1. Speichere deine Arbeit und starte über Start > Ein/Aus > **Aktualisieren und neu starten** neu.
2. Starte danach den Scan erneut. Manche Updates brauchen einen zweiten Neustart [1].
:::
::: variant servicing
1. Speichere deine Arbeit und starte den PC neu.
2. Starte danach den Scan erneut. Erscheint der Hinweis nach zwei oder drei Neustarts noch immer, ist eine Installation hängen geblieben. Installiere dann die neuesten Updates oder das Feature noch einmal [1].
:::
::: variant default
Nichts zu tun.
:::

## So prüfst du die Behebung
Starte den Scan nach dem Neustart erneut. In beiden Zeilen des Ergebnisses in Tunero sollte dann „Nein“ stehen.

## Quellen
1. https://learn.microsoft.com/en-us/exchange/plan-and-deploy/deployment-ref/ms-exch-setupreadiness-pendingrebootwindowscomponents
2. https://learn.microsoft.com/en-us/intune/configmgr/core/clients/manage/manage-clients
3. https://learn.microsoft.com/en-us/intune/configmgr/core/servers/deploy/install/list-of-prerequisite-checks
