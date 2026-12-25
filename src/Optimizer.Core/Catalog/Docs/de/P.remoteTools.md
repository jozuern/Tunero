# Fernzugriff

## Zusammenfassung
::: status Ok
Keines der bekannten Programme gefunden, mit denen sich dieser PC von woanders steuern lässt.
:::
::: status Unknown,Unsupported
Tunero konnte nicht nach Programmen suchen, die diesen PC von woanders steuern.
:::
::: status Problem,Info
Mit diesem Programm kann jemand diesen PC sehen und steuern. Das ist in Ordnung, wenn du es selbst eingerichtet hast oder weißt, wer es war und wozu.
:::

## Warum das wichtig ist
Solche Programme sind nützlich: Familien helfen sich damit, der IT-Support arbeitet damit, und manche erreichen so ihren eigenen PC. Keines davon ist Schadsoftware.

Anrufer, die sich als Microsoft ausgeben, nutzen dieselben Programme. Sie überreden Leute, eines zu installieren, und haben dann den PC in der Hand. Microsoft ruft nicht unaufgefordert an, um technische Hilfe anzubieten oder nach persönlichen oder finanziellen Daten zu fragen [1].

## Wie wir es erkennen
Wir vergleichen die Dienste, die Programme bei der Anmeldung, die laufenden und die installierten Programme mit einer Liste bekannter Fernzugriffsprogramme und prüfen, wer die Datei signiert hat. Die Liste ist nicht vollständig, und die Remotehilfe, die zu Windows gehört, steht nicht darauf: Sie braucht für jede Sitzung einen neuen Code.
::: if unconfirmed
Hier passt nur der Dateiname. Die Signatur des Herstellers fehlt, es kann also auch ein anderes Programm mit demselben Namen oder eine veränderte Kopie sein.
:::

## So behebst du es
::: status Ok,Unknown,Unsupported
Nichts zu tun.
:::
::: status Problem,Info
**Du kennst das Programm:** Behalte es und wähle in Tunero **Dieses Ergebnis ignorieren**. Achte darauf, dass es ein eigenes, starkes Passwort hat oder nur läuft, wenn du es brauchst.

**Du weißt nicht, woher es kommt:** Frag zuerst die Leute, die diesen PC benutzen oder sich um ihn kümmern.

**Ein Anrufer hat dich dazu gebracht:**
1. Trenne den PC vom Internet.
2. Entferne das Programm: Seite **Apps entfernen**, „Installierte Programme“. Ein Programm, das nur heruntergeladen wurde, steht nicht in der Liste: Beende es und lösche die Datei.
3. Starte eine vollständige Überprüfung mit Windows-Sicherheit [1].
4. Ändere die Passwörter, die du während des Anrufs eingetippt hast oder die offen waren [1]. Nimm dafür ein anderes Gerät und fang mit E-Mail und Bank an.
5. Ruf deine Bank an, wenn du etwas bezahlt hast oder sie auf dem Bildschirm offen war.
6. Überlege, den PC zurückzusetzen: Microsoft rät dazu, wenn ein Betrüger Zugriff hatte [1].
:::

## So prüfst du die Behebung
Starte den PC neu und scanne noch einmal. Das Programm sollte nicht mehr aufgeführt sein.

## Quellen
1. https://support.microsoft.com/en-us/windows/protect-yourself-from-tech-support-scams-2ebf91bd-f94c-2a8a-e541-f5c800d18435
