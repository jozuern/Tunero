# Windows-Feature ein- oder ausschalten

## Zusammenfassung
Schaltet dieses optionale Windows-Feature mit DISM ein oder aus, genau wie „Windows-Features aktivieren oder deaktivieren“ in der Systemsteuerung. Braucht meist einen Neustart.

## So funktioniert es
Die App ruft DISM auf, um das Feature ein- oder auszuschalten [1]. Beim Ausschalten bleiben die Dateien erhalten, deshalb klappt das Wiedereinschalten meist offline. Mit DirectPlay wird auch das übergeordnete Feature `LegacyComponents` eingeschaltet. Rückgängig stellt bei jedem geänderten Feature den vorherigen Zustand wieder her. Hat eine Version vor 2.0 DirectPlay eingeschaltet, schaltet Rückgängig nur DirectPlay aus: Diese Version hat nicht festgehalten, dass `LegacyComponents` dabei mit eingeschaltet wurde.

## Warum es helfen kann
Jedes Feature, das du nicht nutzt (zum Beispiel SMB 1.0), ist eine Angriffsfläche weniger. Schaltest du Hypervisor-Features ab (Hyper-V, VM-Plattform, Windows-Sandbox), startet der Hypervisor nicht mehr, es sei denn, Speicherintegrität oder ein anderes Feature braucht ihn weiterhin.

## Belege
Die meisten Features haben keinen Einfluss auf Spiele. Ob der Hypervisor allein FPS kostet, ist umstritten: ComputerBase hat keinen Unterschied gemessen [3], Tom's Hardware im Schnitt 4 bis 5 % [4]. Die Speicherintegrität, die den Hypervisor braucht, kostet auf älteren Prozessoren mehr [2].

## Nachteile & Risiken
Programme, die das Feature brauchen, laufen nicht mehr (zum Beispiel WSL, virtuelle Maschinen, alte Spiele ohne DirectPlay).

## Wann du es nicht nutzen solltest
Wenn ein Programm, das du nutzt, das Feature braucht.

## Quellen
1. https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/enable-or-disable-windows-features-using-dism
2. https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity
3. https://www.computerbase.de/artikel/betriebssysteme/windows-11-ul-benchmarks-weist-auf-leistungsverlust-durch-vbs-hin.78126/
4. https://www.tomshardware.com/news/windows-11-gaming-benchmarks-performance-vbs-hvci-security
