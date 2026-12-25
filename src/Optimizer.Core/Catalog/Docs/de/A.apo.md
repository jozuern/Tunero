# Intel Application Optimization (APO)

## Zusammenfassung
::: variant dttFound
::: status Ok
Der {{cpu}} unterstützt Intel APO, und der Treiber dafür ist wahrscheinlich installiert. APO kann Spiele von Intels Liste schneller machen. Du musst nichts tun.
:::
:::
::: variant dttNotFound
Der {{cpu}} unterstützt Intel APO, das Spiele von Intels Liste schneller machen kann. Den nötigen Treiber haben wir nicht gefunden. Es gibt ihn beim Hersteller von Mainboard oder Laptop.
:::
::: variant default
Wir konnten nicht prüfen, ob dieser Prozessor Intel APO unterstützt.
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
::: variant dttFound
Nichts zu tun. Willst du die unterstützten Spiele sehen oder APO pro Spiel schalten, installiere die App **Intel Application Optimization** aus dem Intel Download Center [1].
:::
::: variant dttNotFound
1. Sieh zuerst in Intels Liste der unterstützten Spiele nach [1]. Spielst du keines davon, bist du hier fertig.
::: ifnot laptop
2. Installiere den Treiber **Intel Dynamic Tuning Technology** von der Supportseite deines Mainboards ({{board}}). Er gehört zum jeweiligen Mainboard und kommt deshalb nicht direkt von Intel [1].
:::
::: if laptop
2. Installiere den Treiber **Intel Dynamic Tuning Technology** von der Supportseite oder aus dem Programm des Laptop-Herstellers. Er gehört zum jeweiligen Gerät und kommt deshalb nicht direkt von Intel [1].
::: include supportPage
::: include laptopApp
:::
3. Wirkt APO danach nicht, prüfe, ob Intel Dynamic Tuning Technology oder Intel Platform Innovation Framework (IPF) im BIOS eingeschaltet ist. Bei den meisten Systemen ist IPF ab Werk an [1].
4. Optional: Die App **Intel Application Optimization** aus dem Intel Download Center zeigt die unterstützten Spiele und schaltet APO pro Spiel ein oder aus [1].
:::

## So prüfst du die Behebung
Die APO-App listet die unterstützten Spiele und zeigt, ob APO aktiv ist.

## Quellen
1. https://www.intel.com/content/www/us/en/support/articles/000095419/processors.html
