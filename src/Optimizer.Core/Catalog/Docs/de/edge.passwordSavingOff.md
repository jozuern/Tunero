# Microsoft Edge: keine Kennwörter speichern

## Zusammenfassung
Edge bietet nicht mehr an, Kennwörter zu speichern. Bereits gespeicherte Kennwörter bleiben nutzbar. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
Mit der Richtlinie PasswordManagerEnabled = 0 kannst du in Edge keine neuen Kennwörter speichern oder hinzufügen. Gespeicherte bleiben nutzbar [1]. Laut Microsoft ignoriert Edge diese Richtlinie seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [2]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Sinnvoll, wenn du Kennwörter in einem eigenen Kennwort-Manager verwaltest und Edge nicht ständig danach fragen soll.

## Belege
Es ist eine Edge-Richtlinie, die Microsoft dokumentiert [1]. Die Einstellung betrifft Datenschutz und Komfort, Framerate und Latenz ändern sich nicht.

## Nachteile & Risiken
Neue Kennwörter landen nicht in Edge, du brauchst also einen anderen Kennwort-Manager. Da es eine Richtlinie ist, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwindet die Richtlinie wieder.

## Wann du es nicht nutzen solltest
Wenn Edge dein Kennwort-Manager ist.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/passwordmanagerenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
