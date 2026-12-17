# Microsoft Edge: generative KI-Funktionen aus

## Zusammenfassung
Schaltet die KI-Verlaufssuche, die eingebauten KI-Schnittstellen für Websites und KI-Designs aus. Das lokale KI-Modell wird nicht mehr heruntergeladen, ein schon geladenes wird gelöscht.

## So funktioniert es
EdgeHistoryAISearchEnabled = 0 beschränkt die Verlaufssuche auf exakte Treffer [1]. BuiltInAIAPIsEnabled = 0 sperrt die Schnittstellen LanguageModel, Summarization, Writer und Rewriter für Websites [2]. AIGenThemesEnabled = 0 schaltet Designs aus, die mit DALL-E erzeugt werden [3]. GenAILocalFoundationalModelSettings = 1 verhindert den Download des KI-Grundmodells und löscht ein bereits geladenes Modell [4]. Die Modell-Richtlinie gilt auch für Profile mit Microsoft-Konto. Die anderen drei wendet Edge laut Microsoft seit Version 116 in solchen Profilen nicht an [5], dort gilt weiter deine eigene Einstellung.

## Warum es helfen kann
Websites können die eingebaute KI von Edge nicht auf deinem PC nutzen, und das lokale Modell belegt keinen Speicherplatz mehr.

## Belege
Es sind Edge-Richtlinien, die Microsoft dokumentiert [1][2][3][4]. Wie groß das lokale Modell ist, sagt Microsoft nicht. Framerate und Latenz ändern sich nicht.

## Nachteile & Risiken
Die Verlaufssuche findet nur noch exakte Wörter, und Seiten, die die eingebauten KI-Schnittstellen nutzen, bekommen eine Fehlermeldung. Da es Richtlinien sind, meldet sich Edge im Menü und in den Einstellungen als „von deiner Organisation verwaltet“, und der passende Schalter in den Edge-Einstellungen ist gesperrt. Mit Rückgängig verschwinden die Richtlinien wieder.

## Wann du es nicht nutzen solltest
Wenn du die KI-Verlaufssuche nutzt oder Seiten, die auf den KI-Schnittstellen von Edge aufbauen.

## Quellen
1. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/edgehistoryaisearchenabled
2. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/builtinaiapisenabled
3. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/aigenthemesenabled
4. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/genailocalfoundationalmodelsettings
5. https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies
