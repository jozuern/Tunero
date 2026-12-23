# Windows darf den Netzwerkadapter nicht abschalten

## Zusammenfassung
Nimmt bei LAN-Adaptern den Haken bei „Computer kann das Gerät ausschalten, um Energie zu sparen“ heraus. Betrifft nur Schlafen und Aufwachen des PCs. Das Netzwerk kann ihn dann nicht mehr wecken.

## So funktioniert es
Die Registerkarte Energieverwaltung des Adapters im Geräte-Manager speichert Windows im Wert PnPCapabilities. Laut Microsoft legt die Option nur fest, was mit dem Adapter passiert, wenn der PC in den Energiesparmodus geht. Ist sie an, versetzt Windows den Adapter in einen Stromsparzustand und danach wieder zurück. Ist sie aus, hält Windows den Adapter an und startet ihn beim Aufwachen neu. Wegen Untätigkeit schaltet Windows den Adapter nie ab [1]. Der Wert 24 entfernt die Option und sorgt außerdem dafür, dass der Adapter den PC nicht mehr aufweckt [1]. Tunero schreibt ihn für physische Ethernet-Adapter und startet sie neu. Rückgängig machen stellt den vorherigen Zustand wieder her.

## Warum es helfen kann
Manche Treiber behaupten, Energiesparzustände zu unterstützen, kommen nach dem Aufwachen des PCs aber nicht sauber zurück. Ein Neustart des Adapters beim Aufwachen umgeht das Problem [1].

## Belege
Microsoft hat diesen Wert in einem Supportartikel für Treiber beschrieben, die ihr Verhalten im Energiesparmodus falsch melden. Den Artikel hat Microsoft inzwischen zurückgezogen, der Quellenlink zeigt seine letzte veröffentlichte Fassung im Dokumentations-Repository von Microsoft [1]. Er wurde für Windows 7 geschrieben und gilt nicht für neuere NetAdapterCx-Treiber [1]. Beim Spielen ändert sich nichts.

## Nachteile & Risiken
Wake-on-LAN und das Aufwecken des PCs über das Netzwerk funktionieren nicht mehr.

## Wann du es nicht nutzen solltest
Wenn deine Verbindung nach dem Energiesparmodus problemlos läuft oder du den PC über das Netzwerk aufweckst.

## Quellen
1. https://github.com/MicrosoftDocs/SupportArticles-docs/blob/63017aecf99ce46fc89302444a1b2f4537698ae4/support/windows-client/networking/power-management-on-network-adapter.md
