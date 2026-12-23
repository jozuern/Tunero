# Windows-Feature ein- oder ausschalten

## Zusammenfassung
Schaltet dieses optionale Windows-Feature mit DISM ein oder aus, genau wie „Windows-Features aktivieren oder deaktivieren“ in der Systemsteuerung. Braucht meist einen Neustart.

## So funktioniert es
Die App ruft DISM auf, um das Feature ein- oder auszuschalten [1]. Beim Ausschalten bleiben die Dateien erhalten, deshalb klappt das Wiedereinschalten meist offline. Mit DirectPlay wird auch das übergeordnete Feature `LegacyComponents` eingeschaltet. Rückgängig stellt bei jedem geänderten Feature den vorherigen Zustand wieder her.

## Warum es helfen kann
Jedes Feature, das du nicht nutzt (zum Beispiel SMB 1.0), ist eine Angriffsfläche weniger. Schaltest du Hypervisor-Features ab (Hyper-V, Plattform für virtuelle Computer, Sandbox), startet der Hypervisor nicht mehr, es sei denn, Speicherintegrität oder ein anderes Feature braucht ihn weiterhin.

## Belege
Die meisten Features haben keinen Einfluss auf Spiele. Bei den Hypervisor-Features kann es je nach Prozessor und Speicherintegrität einen geben.

## Nachteile & Risiken
Programme, die das Feature brauchen, laufen nicht mehr (zum Beispiel WSL, virtuelle Maschinen, alte Spiele ohne DirectPlay).

## Wann du es nicht nutzen solltest
Wenn ein Programm, das du nutzt, das Feature braucht.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/enable-or-disable-windows-features-using-dism
