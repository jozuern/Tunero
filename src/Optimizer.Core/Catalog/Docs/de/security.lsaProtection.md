# LSA-Schutz an

## Zusammenfassung
Die lokale Sicherheitsautorität (LSA) verwaltet Anmeldedaten und läuft als geschützter Prozess, damit andere Programme ihren Speicher nicht lesen können. Wirkt nach einem Neustart.

## So funktioniert es
Mit RunAsPPL = 2 starten Windows 11 22H2 und neuer LSASS als geschützten Prozess, ohne eine UEFI-Variable zu setzen. Du kannst die Einstellung also wieder abschalten [1]. Im geschützten Modus lädt LSA nur von Microsoft signierte Erweiterungen. Smartcard-Treiber und andere LSA-Erweiterungen müssen Microsofts Signaturregeln erfüllen [1]. Ein Neustart ist nötig [1]. RunAsPPL = 1 schaltet den Schutz ebenfalls ein, mit einer UEFI-Variable [1]: Ein so eingerichteter PC ist schon geschützt, deshalb steht der Schalter auf an, und Tunero lässt den Wert stehen.

## Warum es helfen kann
Tools, die Kennwörter und Anmeldedaten aus dem LSA-Speicher stehlen, werden blockiert.

## Belege
Microsoft beschreibt die Einstellung [1] und einen Überwachungsmodus, der Erweiterungen findet, die nicht mehr laden würden [1]. Framerate und Latenz ändern sich nicht.

## Nachteile & Risiken
Nicht signierte LSA-Erweiterungen, etwa manche Smartcard-, Kennwortfilter- oder VPN-Komponenten, laden nicht mehr. Rückgängig und ein Neustart schalten den Schutz wieder aus.

## Wann du es nicht nutzen solltest
Wenn du Smartcard-Leser, Kennwortfilter oder andere Sicherheitssoftware nutzt, die in LSA lädt und nicht von Microsoft signiert ist.

## Quellen
1. https://learn.microsoft.com/en-us/windows-server/security/credentials-protection-and-management/configuring-additional-lsa-protection
