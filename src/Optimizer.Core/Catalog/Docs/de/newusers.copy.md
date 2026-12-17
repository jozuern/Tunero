# Für neue Konten übernehmen

## Zusammenfassung
Schreibt die Tweaks, die du für dein Konto eingeschaltet hast, ins Standardprofil. Neu angelegte Konten starten dann mit denselben Einstellungen. Bestehende Konten bleiben unverändert.

## So funktioniert es
Windows nimmt das Standardprofil als Vorlage für jedes neue Konto [1]. Tunero lädt dessen Registry-Hive (C:\Users\Default\NTUSER.DAT) unter HKEY_USERS, so wie es auch Microsofts eigene Anleitung mit „Struktur laden“ zeigt [1][3], schreibt die Werte deiner Tweaks hinein und entlädt den Hive wieder. Übernommen werden nur Tweaks, die vollständig aus Registry-Werten deines Kontos bestehen. Ein Tweak, der zusätzlich Windows aufruft oder den ganzen PC ändert, käme nur halb an. Tunero sichert die ursprünglichen Werte, und Rückgängig auf der Seite Änderungen stellt sie wieder her.

## Warum es helfen kann
Nach einer Neuinstallation oder auf einem Familien-PC bekommt ein neues Konto dieselben Einstellungen für Explorer, Taskleiste und Datenschutz. Du musst nicht jeden Tweak in diesem Konto noch einmal einschalten.

## Belege
Einen Geschwindigkeitseffekt gibt es nicht, die Option spart nur Einrichtungsarbeit. In einem VM-Test startete ein neues lokales Konto mit den übernommenen Werten.

## Nachteile & Risiken
Microsoft nennt Sysprep mit CopyProfile als unterstützten Weg, das Standardprofil für Images vorzubereiten [2]. Einzelne Werte in den Hive zu schreiben ist der Schritt, den die CopyProfile-Seite von Hand zeigt [1]. Manche Einstellungen setzt Windows bei der ersten Anmeldung eines neuen Kontos zurück. Einstellungen mit einem Hash pro Benutzer (etwa Standard-Apps) gelten als ungültig und werden ebenfalls zurückgesetzt [1]. Machst du einen Tweak in deinem Konto später rückgängig, bleibt das Standardprofil davon unberührt. Mach dafür diese Änderung rückgängig.

## Wann du es nicht nutzen solltest
Auf einem PC, an dem nur du dich anmeldest, oder wenn neue Konten mit den Windows-Standards starten sollen. In einer Organisation verwaltet meist das Image oder eine Gruppenrichtlinie das Standardprofil.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/customize-the-default-user-profile-by-using-copyprofile
2. https://learn.microsoft.com/en-us/troubleshoot/windows-client/setup-upgrade-and-drivers/customize-default-local-user-profile
3. https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regloadkeyw
