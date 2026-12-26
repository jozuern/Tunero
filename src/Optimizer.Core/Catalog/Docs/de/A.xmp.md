# RAM unter Nenngeschwindigkeit (XMP / EXPO)
::: status Ok,Unknown,Unsupported
# RAM-Geschwindigkeit (XMP / EXPO)
:::

## Zusammenfassung
::: status Problem
Dein RAM ist für {{rated}} MT/s ausgelegt, läuft aber nur mit {{configured}} MT/s. Schaltest du {{profileName}} im BIOS ein, erreicht er meist seine Nenngeschwindigkeit.
:::
::: status Ok
Dein RAM läuft mit seiner Nenngeschwindigkeit von {{rated}} MT/s. Du musst nichts ändern.
:::
::: status Info
::: variant fourDimms
Vier DDR5-Module laufen mit {{configured}} MT/s, unter den {{rated}} MT/s des Kits. AMD gibt für vier Module bei Ryzen DDR5-3600 an, das ist also zu erwarten.
:::
::: variant fourDimmsIntel
Vier DDR5-Module laufen mit {{configured}} MT/s, unter den {{rated}} MT/s des Kits. Intel gibt für vier Module bei diesem Prozessor {{fourDimmMts}} MT/s oder weniger an, das ist also zu erwarten.
:::
::: variant laptop
Dein RAM ist für {{rated}} MT/s ausgelegt, läuft aber mit {{configured}} MT/s. Bei den meisten Laptops ist der Speichertakt fest vorgegeben, eine Einstellung dafür gibt es dann nicht.
:::
::: variant intelMaybe
Dein Speicher ist für {{rated}} MT/s ausgelegt, läuft aber mit {{configured}} MT/s, der Vorgabe von Intel für deine CPU. Manche Boards wie deins können mit XMP mehr, andere bieten es nicht an.
:::
::: variant intelLocked
Dein RAM läuft mit {{configured}} MT/s, dem Wert, den Intel für deinen Prozessor angibt. Mainboards, deren Chipsatz keine Speicherübertaktung kann, etwa B460 und H470, können ihn mit XMP nicht erhöhen.
:::
::: variant standardModules
Dein RAM ist für {{rated}} MT/s ausgelegt und läuft mit {{configured}} MT/s. Das sind Standardmodule ohne schnelles Profil: Der Prozessor oder die Zahl der Module setzt die Grenze.
:::
::: variant maybeStandard
Dein RAM ist für {{rated}} MT/s ausgelegt, läuft aber mit {{configured}} MT/s. Vielleicht ist ein Standardmodul ohne schnelles Profil dabei. Bietet das BIOS XMP oder EXPO an, geht eventuell mehr.
:::
::: variant baseSpeed
Dein RAM läuft mit {{configured}} MT/s, einer Standardgeschwindigkeit. Dieses Modell kennen wir nicht. Steht auf Aufkleber oder Packung mehr, schalte im BIOS XMP oder EXPO ein.
:::
:::
::: status Unknown,Unsupported
::: if configured
::: variant laptop
Dein RAM läuft mit {{configured}} MT/s. Dieses Modell kennen wir nicht, daher ist offen, ob es schneller ginge. Bei den meisten Laptops ist der Speichertakt fest vorgegeben.
:::
::: variant default
Dein RAM läuft mit {{configured}} MT/s. Dieses Modell kennen wir nicht. Sieh auf dem Aufkleber des Moduls nach: Eine höhere Zahl dort heißt meist, dass das schnelle Profil aus ist.
:::
:::
::: ifnot configured
Wir konnten deinen RAM nicht mit seiner Nenngeschwindigkeit vergleichen. Vergleiche „Geschwindigkeit“ im Task-Manager unter Leistung > Arbeitsspeicher mit der Zahl auf dem Modul.
:::
:::

## Warum das wichtig ist
Speichermodule starten zunächst mit einer sicheren Standardgeschwindigkeit (JEDEC) [1]. Die höhere Geschwindigkeit, die auf der Verpackung steht, ist als Profil gespeichert (Intel XMP, AMD EXPO) und muss im BIOS eingeschaltet werden [1][2]. ASUS-Mainboards zeigen **DOCP**, wenn das Kit das Profil des jeweils anderen Herstellers trägt, zum Beispiel ein XMP-Kit auf einem AMD-Mainboard [3]. Intel und AMD bezeichnen diese Profile als Speicherübertaktung. Laut Intel kann eine Änderung von Takt oder Spannung die Garantie gefährden und die Stabilität verringern [1][2]. Ohne Profil läuft der Speicher langsamer als angegeben, und Spiele, die von Speicherbandbreite und -latenz abhängen, verlieren FPS. TechSpot hat 13 Spiele mit DDR5 in Grundgeschwindigkeit und mit Profil gemessen: im Schnitt 12 % mehr mit einem Ryzen 7 7700X und 11 % mit einem Core i7-12700K, in Hogwarts Legacy bis zu 17 % und 20 % mit 29 % und 31 % besseren 1-%-Lows. Mit einem Ryzen 7 7800X3D, dessen großer Cache die Speichergeschwindigkeit verdeckt, und mit einem Core i7-14700K waren es nur 4 % [18].
::: variant laptop
Die meisten Laptops bieten kein XMP an. Bei ihnen legt der Hersteller die Speichergeschwindigkeit fest.
:::
::: variant fourDimms
Mit vier DDR5-Modulen gibt AMD für Ryzen 7000 und 9000 DDR5-3600 an [4][5]. Eine niedrigere Geschwindigkeit als auf dem Kit ist also zu erwarten und keine vergessene Einstellung.
:::
::: variant fourDimmsIntel
Mit zwei DDR5-Modulen pro Kanal (vier Modulen) geben Intels Datenblätter bei Core-Prozessoren der 13. und 14. Generation 4000 MT/s für Single-Rank- und 3600 MT/s für Dual-Rank-Module an [16], bei Core Ultra 200S 4800 und 4400 MT/s [17]. Eine niedrigere Geschwindigkeit als auf dem Kit ist also zu erwarten. XMP würde die Module über Intels Spezifikation betreiben.
:::
::: variant intelLocked,intelMaybe
Für Intel-Core-Prozessoren der 8. bis 10. Generation führt Intel Chipsätze wie B360, H370, B460 und H470 ohne Unterstützung für Speicherübertaktung, Z370, Z390 und Z490 dagegen mit, ebenso Z590, B560 und H570, die auch Prozessoren der 10. Generation unterstützen [9][10][11][12][13][19][20][21][22][23][24][25]. Auf so einem Mainboard läuft der Speicher mit der Geschwindigkeit, die für den Prozessor angegeben ist, zum Beispiel DDR4-2666 bei einem Core i5-9400F und DDR4-2933 bei einem Core i7-10700 [14][15], egal was das XMP-Profil des Kits sagt. Tunero hat dein Mainboard ({{board}}) nicht als Z370-, Z390-, Z490-, Z590-, B560- oder H570-Modell erkannt.
:::

::: variant standardModules
Standardmodule starten von selbst mit ihrer vollen Geschwindigkeit, soweit Prozessor und Mainboard sie zulassen. Prozessoren sind nur bis zu einer bestimmten Speichergeschwindigkeit ausgelegt, und mit vier Modulen sinkt sie. Es gibt kein Profil zum Einschalten, und nichts ist defekt.
:::
::: variant maybeStandard
Manche Module haben kein Profil: Sie starten von selbst mit ihrer vollen Geschwindigkeit, soweit Prozessor und Mainboard sie zulassen. Der Name von mindestens einem deiner Module passt zu so einem Standardmodul oder zu einem Kit, dessen Profil nicht schneller ist. Sind alle von dieser Art, gibt es nichts einzuschalten, und nichts ist defekt.
:::

## Wie wir es erkennen
Wir lesen jedes Speichermodul aus Windows (WMI) aus: die Teilenummer und die Geschwindigkeit, mit der es gerade läuft (`ConfiguredClockSpeed`). Die Nenngeschwindigkeit ermitteln wir aus der Teilenummer, anhand der Katalogtabellen für Corsair, G.Skill, Kingston, Crucial, TeamGroup, Patriot, ADATA, Lexar, KLEVV, PNY, Silicon Power, V-Color und Apacer. `Win32_PhysicalMemory.Speed` nutzen wir dafür nicht, denn es meldet meist nur die Standardgeschwindigkeit. Unbekannte Teilenummern ergeben „Unbekannt“. Läuft so ein Modul genau mit einer Standardgeschwindigkeit (DDR4-2133, 2400 oder 2666, DDR5-4800, 5200 oder 5600), bekommst du einen Hinweis, denn auf so eine Geschwindigkeit fällt ein Kit zurück, solange sein Profil aus ist. Vergleiche in beiden Fällen selbst die Geschwindigkeit auf dem Etikett des Kits mit der aktuellen. Die Teilenummer zeigt Tunero beim Ergebnis an. Passt der Name eines Moduls sowohl zu einem Standardmodul als auch zu einem Kit mit Profil oder steckt ein Standardmodul neben einem Kit, bekommst du einen Hinweis statt eines Problems. Laufen vier DDR5-Module an einem Ryzen unterhalb der Kit-Angabe, zeigen wir wegen AMDs Spezifikation einen Hinweis statt eines Problems. Dasselbe gilt für einen Intel Core der 13. oder 14. Generation und einen Core Ultra 200S, für die Intel mit vier Modulen eine niedrigere Geschwindigkeit angibt. Ebenso zeigen wir einen Hinweis, wenn der Speicher mit der Geschwindigkeit läuft, die Intel für den Prozessor angibt, und der Prozessor ein Intel-Desktop-Modell der 8. bis 10. Generation ist, dessen Mainboard-Name keinen Z370-, Z390-, Z490-, Z590-, B560- oder H570-Chipsatz zeigt (Fertig-PCs melden oft nur eine Teilenummer, ASUS ROG Maximus X bis XIII zählen als Z-Mainboards). Dabei zählt der Chipsatz und nicht das einzelne Mainboard: Ein B560- oder H570-Mainboard bietet mit einem Prozessor der 10. Generation vielleicht trotzdem kein XMP an. Dann gibt es nichts zu ändern.

## So behebst du es
::: variant fourDimms,fourDimmsIntel
Nichts zu tun. Für die volle Geschwindigkeit des Kits bräuchtest du zwei statt vier Module.
:::
::: variant intelLocked
Auf einem Mainboard, dessen Chipsatz keine Speicherübertaktung kann, musst du nichts tun. Hat dein Mainboard doch einen Z370-, Z390-, Z490-, Z590-, B560- oder H570-Chipsatz, suche im BIOS auf der Übertaktungs- oder „Tweaker“-Seite nach **XMP**, wähle das erste Profil und speichere. Ein schnelleres Kit lohnt sich nur mit so einem Mainboard.
:::
::: variant standardModules
Nichts zu tun. Nur ein Prozessor, der für schnelleren Speicher ausgelegt ist, oder zwei statt vier Module würden diese Module auf volle Geschwindigkeit bringen.
:::
::: status Ok
Nichts zu tun.
:::
::: status Problem,Info,Unknown
::: variant baseSpeed
Such auf dem Aufkleber eines Moduls, der Packung oder in deiner Bestellung nach einer Zahl wie 6000 oder „PC5-48000“ (das ist 6000 mal 8). Ist sie nicht höher als {{configured}}, musst du nichts tun. Sonst:
:::
::: variant default,laptop,intelMaybe,maybeStandard,baseSpeed
::: status Unknown
Nur wenn auf dem Modul eine höhere Zahl steht als die Geschwindigkeit, mit der der RAM läuft:
:::
::: include recoveryKey 7 8
1. Starte ins BIOS neu: **Einstellungen > System > Wiederherstellung > Erweiterter Start > Jetzt neu starten**, dann **Problembehandlung > Erweiterte Optionen > UEFI-Firmwareeinstellungen** (je nach Version „UEFI-Einstellungen“) [6].
::: if biosRestart
   **Ins BIOS neu starten** auf der Seite **Problem lösen** in Tunero bringt dich direkt dorthin.
:::
::: if biosKey
   Bei diesem PC kommst du auch hinein, wenn du beim Start **{{biosKey}}** drückst.
:::
::: ifnot biosKey
   Bei vielen PCs kommst du auch hinein, wenn du beim Start **Entf** oder **F2** drückst.
:::
::: variant laptop
1. Suche eine Einstellung für das Speicherprofil (**XMP** oder **EXPO**). Die meisten Laptops haben keine, dann gibt es nichts zu ändern.
:::
::: variant default,intelMaybe,maybeStandard,baseSpeed
::: if menuPath
1. Auf deinem {{board}}: **{{menuPath}}**.
::: if menuUnverified
   Dieser Pfad ist noch nicht mit dem Handbuch deines Mainboards abgeglichen. Menünamen unterscheiden sich je nach Board und BIOS-Version. Passt der Pfad nicht, suche die Einstellung über ihren Namen.
:::
:::
::: ifnot menuPath
1. Suche die Einstellung für das Speicherprofil: **XMP**, **EXPO**, **DOCP** oder **A-XMP**, meist auf der Übertaktungs- oder „Tweaker“-Seite.
:::
:::
::: variant maybeStandard
   Bietet das BIOS keine solche Einstellung oder kein Profil, gibt es nichts zu ändern.
:::
::: variant intelMaybe
   Bietet das Board mit deinem Prozessor der 10. Generation keine solche Einstellung, gibt es nichts zu ändern.
:::
1. Wähle das erste Profil, speichere und beende (meist **F10**).
1. Stürzt der PC mit dem Profil ab, aktualisiere zuerst das BIOS oder probiere das zweite Profil. Bleibt er instabil, schalte das Profil wieder aus. Ein stabiler PC mit Standardtakt ist besser als ein schneller, der abstürzt.

::: include noStart 26 27
:::
:::

## So prüfst du die Behebung
Starte den Scan erneut. Die aktuelle Geschwindigkeit sollte der Nenngeschwindigkeit entsprechen. Im Task-Manager unter Leistung > Arbeitsspeicher > **Geschwindigkeit** steht derselbe Wert.

## Quellen
1. https://www.intel.com/content/www/us/en/gaming/extreme-memory-profile-xmp.html
2. https://www.amd.com/de/products/processors/technologies/expo.html
3. https://www.asus.com/de/support/faq/1042256/
4. https://www.amd.com/de/products/processors/desktops/ryzen/7000-series/amd-ryzen-7-7800x3d.html
5. https://www.amd.com/de/products/processors/desktops/ryzen/9000-series/amd-ryzen-7-9800x3d.html
6. https://support.microsoft.com/de-de/windows/experience/enable-virtualization-on-windows
7. https://learn.microsoft.com/de-de/windows/security/operating-system-security/data-protection/bitlocker/recovery-overview
8. https://support.microsoft.com/de-de/windows/security/encryption/find-your-bitlocker-recovery-key
9. https://www.intel.com/content/www/us/en/products/sku/133332/intel-b360-chipset/specifications.html
10. https://www.intel.com/content/www/us/en/products/sku/133284/intel-h370-chipset/specifications.html
11. https://www.intel.com/content/www/us/en/products/sku/201841/intel-b460-chipset/specifications.html
12. https://www.intel.com/content/www/us/en/products/sku/201835/intel-h470-chipset/specifications.html
13. https://www.intel.com/content/www/us/en/products/sku/201834/intel-z490-chipset/specifications.html
14. https://www.intel.com/content/www/us/en/products/sku/190883/intel-core-i59400f-processor-9m-cache-up-to-4-10-ghz/specifications.html
15. https://www.intel.com/content/www/us/en/products/sku/199316/intel-core-i710700-processor-16m-cache-up-to-4-80-ghz/specifications.html
16. https://edc.intel.com/content/www/us/en/design/products/platforms/details/raptor-lake-s/13th-generation-core-processors-datasheet-volume-1-of-2/005/processor-sku-support-matrix/
17. https://edc.intel.com/content/www/us/en/design/products/platforms/details/arrow-lake-s/core-ultra-200s-series-processors-datasheet-volume-1-of-2/processor-sku-support-matrix/
18. https://www.techspot.com/review/2866-ddr5-ram-stock-vs-xmp-expo/
19. https://www.intel.com/content/www/us/en/products/sku/196612/intel-z590-chipset/specifications.html
20. https://www.intel.com/content/www/us/en/products/sku/196612/intel-z590-chipset/compatible.html
21. https://www.intel.com/content/www/us/en/products/sku/125903/intel-z370-chipset/specifications.html
22. https://www.intel.com/content/www/us/en/products/sku/133293/intel-z390-chipset/specifications.html
23. https://www.intel.com/content/www/us/en/products/sku/196645/intel-b560-chipset/specifications.html
24. https://www.intel.com/content/www/us/en/products/sku/196645/intel-b560-chipset/compatible.html
25. https://www.intel.com/content/www/us/en/products/sku/196613/intel-h570-chipset/specifications.html
26. https://www.asus.com/support/faq/1014276/
27. https://www.asus.com/support/faq/1040820/
