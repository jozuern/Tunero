# Microsoft Edge: keine Textvorhersage und Rechtschreibprüfung aus der Cloud

## Zusammenfassung
Was du in Webformulare tippst, geht nicht mehr an Microsoft-Dienste. Die lokale Rechtschreibprüfung bleibt. Gilt nicht in Edge-Profilen mit privatem Microsoft-Konto.

## So funktioniert es
TextPredictionEnabled = 0 schaltet die Vorhersagen ab, die der Microsoft-Dienst Turing für lange Textfelder erzeugt [1]. MicrosoftEditorProofingEnabled = 0 überlässt die Rechtschreibprüfung lokalen Prüfern statt dem Dienst Microsoft Editor [2]. Laut Microsoft ignoriert Edge diese Richtlinien seit Version 116 in Profilen, die mit einem privaten Microsoft-Konto angemeldet sind [3]. Dort gilt weiter deine eigene Einstellung, auch wenn die App die Änderung als erledigt anzeigt.

## Warum es helfen kann
Text, den du in Webformularen schreibst, bleibt auf dem PC. Die Einstellung betrifft Datenschutz und Bedienung, Framerate und Latenz ändern sich nicht.

## Belege
Es sind Edge-Richtlinien, die Microsoft dokumentiert [1][2]. Laut Microsoft liefert die lokale Prüfung weniger ausführliche Ergebnisse [2].

## Nachteile & Risiken
Keine Wortvorhersagen mehr und einfachere Vorschläge bei der Rechtschreibung. Da es Richtlinien sind, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwinden die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du die Textvorhersage oder die Grammatikvorschläge von Edge nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/textpredictionenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/microsofteditorproofingenabled
3. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
