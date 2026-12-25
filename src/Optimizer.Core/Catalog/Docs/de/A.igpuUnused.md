# Integrierte Grafik aktiv, aber ungenutzt
::: status Ok,Unknown,Unsupported
# Integrierte Grafik
:::

## Zusammenfassung
Die Grafik im Prozessor ist an, aber kein Monitor nutzt sie. Das kostet keine FPS. Lass es so.

## Warum das wichtig ist
Steckt eine Grafikkarte im PC und hängt kein Bildschirm an der integrierten Grafik, hat diese nichts zu tun. Nützlich bleibt sie für Hardware-Videokodierung (zum Beispiel Intel Quick Sync in OBS oder in Videoschnittprogrammen) und für zusätzliche Monitoranschlüsse.

## Wie wir es erkennen
Wir prüfen, ob eine integrierte und eine dedizierte GPU aktiv sind und kein Bildschirm an der integrierten hängt.

## So behebst du es
::: status Ok,Info
Nichts zu tun. Nutzt ein Spiel oder Programm einmal den falschen Grafikchip, brauchst du dafür kein BIOS: Öffne **Einstellungen > System > Bildschirm > Grafik**, wähle es unter **Benutzerdefinierte Optionen für Apps**, dann **Optionen**, **Hohe Leistung** und **Speichern** [1].
:::

## So prüfst du die Behebung
Nichts zu prüfen.

## Quellen
1. https://support.microsoft.com/de-de/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11
