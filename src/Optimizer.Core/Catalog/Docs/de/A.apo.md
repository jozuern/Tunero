# Intel Application Optimization (APO)

## Zusammenfassung
::: status Info
Der {{cpu}} unterstützt Intel APO. Das verändert, wie unterstützte Spiele die Kerne nutzen. Nötig ist der Dynamic-Tuning-Treiber, die APO-App ist optional.
:::
::: status Ok,Unknown,Problem,Unsupported
Prüft, ob der Prozessor Intel Application Optimization unterstützt.
:::

## Warum das wichtig ist
Intel APO steuert in Echtzeit die Ressourcen und die Thread-Verteilung unterstützter Spiele. Dabei kann es einem Spiel weniger Kerne geben, als der Prozessor hat [1]. Intel führt eine Liste unterstützter Spiele und schreibt, dass APO deren Leistung verbessern kann. Es wirkt aber nur bei den Titeln auf dieser Liste [1]. Intel nennt geprüfte Prozessoren, zum Beispiel Core i5-14600K, i7-14700K, i9-14900K, die K-Modelle der Core Ultra 200S und einige mobile HX- und H-Modelle. Andere Prozessoren ab der 12. Generation unterstützt APO nur eingeschränkt [1]. APO läuft als Teil des Treibers für Intel Dynamic Tuning Technology (DTT), den der PC- oder Mainboard-Hersteller liefert [1].
::: variant dttFound
Wir haben Dienste gefunden, die zum Treiber von Intel Dynamic Tuning Technology passen. Die Dienstnamen stammen aus unserer eigenen Liste, die auf echter Hardware noch nicht bestätigt ist. Der Treiber ist also wahrscheinlich installiert, aber nicht sicher.
:::
::: variant dttNotFound
Wir haben die Dienste von Intel Dynamic Tuning Technology, nach denen wir suchen, nicht gefunden. Das heißt nicht, dass der Treiber fehlt: Vielleicht nutzt er einen Namen, den wir nicht kennen.
:::

## Wie wir es erkennen
Wir vergleichen den CPU-Namen mit der Liste geprüfter Modelle und suchen nach den Diensten von Dynamic Tuning. Ob APO gerade aktiv ist, lässt sich nicht zuverlässig auslesen.

## So behebst du es
::: ifnot laptop
1. Installiere den Treiber **Intel Dynamic Tuning Technology** von der Supportseite deines Mainboards ({{board}}). Er gehört zum jeweiligen Mainboard und kommt deshalb nicht direkt von Intel [1].
:::
::: if laptop
1. Installiere den Treiber **Intel Dynamic Tuning Technology** von der Supportseite oder aus der App des Laptop-Herstellers. Er gehört zum jeweiligen Gerät und kommt deshalb nicht direkt von Intel [1].
:::
2. **BitLocker:** Ist BitLocker oder die Geräteverschlüsselung aktiv, setze den Schutz vorher aus (Start > **BitLocker verwalten** > **Schutz anhalten**) oder halte den Wiederherstellungsschlüssel bereit. Oft liegt er in deinem Microsoft-Konto. Nach einem BIOS-Update oder einer Änderung am TPM oder an der Startkonfiguration kann Windows beim nächsten Start danach fragen [2][3].
3. Halte das BIOS aktuell und prüfe, ob Intel Dynamic Tuning Technology oder Intel Platform Innovation Framework (IPF) dort eingeschaltet ist. Bei den meisten Systemen ist IPF ab Werk an. Der Menüname unterscheidet sich je nach Mainboard [1].
4. Optional: Lade die App **Intel Application Optimization** aus dem Intel Download Center. Sie zeigt die unterstützten Spiele und schaltet APO pro Spiel ein oder aus [1].

## So prüfst du die Behebung
Die APO-App listet die unterstützten Spiele und zeigt, ob APO aktiv ist.

## Quellen
1. https://www.intel.com/content/www/us/en/support/articles/000095419/processors.html
2. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
3. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/operations-guide
