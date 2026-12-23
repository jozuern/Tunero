# Paint: Cocreator, generatives Füllen und Image Creator aus

## Zusammenfassung
Schaltet die generativen KI-Funktionen Cocreator, generatives Füllen und Image Creator in Windows Paint aus. Pro, Enterprise und Education.

## So funktioniert es
Drei Windows-Richtlinien unter SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint: Setzt du DisableCocreator, DisableGenerativeFill und DisableImageCreator auf 1, sind diese Funktionen in Paint nicht mehr verfügbar [1]. Laut Microsoft gelten sie für Pro, Enterprise und Education [1].

## Warum es helfen kann
Paint bietet Cocreator, generatives Füllen und Image Creator nicht mehr an. Über diese Funktionen geht also nichts, was du zeichnest oder tippst, an einen KI-Dienst.

## Belege
Von Microsoft beschriebene Windows-Richtlinien [1]. Für das generative Radieren und das Entfernen des Hintergrunds gibt es keine dokumentierte Richtlinie, beides bleibt also erhalten. Die Werte, die manche Tools dafür setzen (DisableGenerativeErase, DisableRemoveBackground), bewirkten in einem VM-Test mit Paint 11.2605 nichts, während Image Creator mit diesem Tweak verschwand. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Cocreator, generatives Füllen und Image Creator verschwinden. Das generative Radieren und das Entfernen des Hintergrunds bleiben.

## Wann du es nicht nutzen solltest
Wenn du Bilder mit den KI-Funktionen von Paint erstellst.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-windowsai
