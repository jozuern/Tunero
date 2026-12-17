# Ruhezustand im Ein/Aus-Menü

## Zusammenfassung
Zeigt den Ruhezustand im Ein/Aus-Menü von Start an, wenn der PC ihn unterstützt.

## So funktioniert es
Die Richtlinie ShowHibernateOption = 1 blendet den Ruhezustand im Ein/Aus-Menü ein, wenn die Hardware ihn unterstützt [1]. Ohne die Richtlinie stellst du das in den Energieoptionen der Systemsteuerung ein [1].

## Warum es helfen kann
Der Ruhezustand speichert offene Apps auf dem Datenträger und schaltet den PC ganz aus. Anders als im Energiesparmodus braucht er dann keinen Strom.

## Belege
Microsoft beschreibt die Richtlinie [1]. Kein Einfluss auf Framerate oder Latenz.

## Nachteile & Risiken
Die Auswahl in der Systemsteuerung ist dann gesperrt. Der Eintrag erscheint nur, wenn die Hardware den Ruhezustand unterstützt [1].

## Wann du es nicht nutzen solltest
Wenn du den Ruhezustand nie nutzt.

## Quellen
1. https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-windowsexplorer
