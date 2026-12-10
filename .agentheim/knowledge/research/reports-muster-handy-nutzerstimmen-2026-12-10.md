---
topic: Muster für Reports Kategorie × Monat, Lösungen am Handy und Nutzerstimmen zu Reports in Finanz-Apps
date: 2026-12-10
requested_by: user
related_tasks: [budgeting-jjy6p]
---

# Research: Reports Kategorie × Monat, Handy, Nutzerstimmen

## Question

Teil B zur Seite „Reports“ (budgeting-jjy6p, Report „Ausgaben je Kategorie und Monat“ nach YNABs „Income v Expense“):

1. Welche Muster gibt es für eine Tabelle Kategorie × Monat (Ausreißer, Sparklines, Drilldown, Vergleich mit Vorjahr oder Budget, laufender Monat, Nullen, viele Spalten, Sortierung)?
2. Wie lösen Finanz-Apps und UX-Quellen solche Tabellen auf schmalen Bildschirmen?
3. Was loben oder vermissen Nutzer an Reports, welche Reports wünschen sie sich?
4. Konkrete Empfehlungen für BB, getrennt nach PC und Handy.

Der App-Überblick ist Teil A (anderer Bericht) und hier nur so weit enthalten, wie er für Muster nötig ist.

## Summary

- **Laufender Monat:** Mehrere Analyse-Werkzeuge blenden den unvollständigen Zeitraum aus, markieren ihn oder nehmen ihn aus Vergleichen heraus, weil er Prozentvergleiche und Heatmap-Skalen verzerrt [23][24][25]. Actual zählt angebrochene Perioden dagegen ausdrücklich in den Durchschnitt [7]. YNAB dokumentiert für „Income v Expense“ nicht, wie es den laufenden Monat behandelt [1]. Für BB spricht das für: laufenden Monat zeigen, sichtbar als laufend markieren, aus Durchschnitt und Einfärbung herausnehmen.
- **Ausreißer:** Das am besten belegte Muster aus der Praxis ist eine Einfärbung je Kategorie relativ zu den anderen Monaten derselben Kategorie, mit ungefärbtem Normalbereich (Tiller „Categories By Month“, Standard 25. bis 75. Perzentil) [15]. Die FT ordnet Abweichung von einem Bezugswert (etwa dem Durchschnitt) einer eigenen Kategorie zu [22]. Farbskalen sollen einfarbig und kontraststark sein, Rot-Grün ist zu vermeiden [32].
- **Drilldown je Zelle** ist bei YNAB Standard (Betrag anklicken, Buchungen sehen, von dort ins Register) [1][4]. Bei Actual haben Nutzer ihn für die Tabellenansicht ausdrücklich verlangt [8], bei Tiller plant der Autor der Vorlage einen Doppelklick in eine Zelle [15]. Er gehört in die Vorlage für alle späteren Reports.
- **Handy:** YNAB zeigt „Income v Expense“ auf dem Handy gar nicht, dort gibt es nur ein Balkendiagramm über sechs Monate ohne Filter [1][2]. Monarch hat Reports erst 2026 aufs Handy gebracht [9][10]. Die UX-Quellen widersprechen sich beim horizontalen Scrollen: NN/g hält es mit fester erster Spalte und sichtbarem Hinweis für akzeptabel [16], Hoober rät davon ab und empfiehlt weniger Spalten und Detailansicht je Zeile [19].
- **Nutzerstimmen:** Wiederkehrend ist die Klage, YNABs Reports seien dünn, auf dem Handy schwach, und die Toolkit-Erweiterung laufe nur am Desktop [28]. Der am häufigsten konkret gewünschte Wert ist der **Durchschnitt je Kategorie** (Lunch Money, Simplifi, Copilot; YNABs eigener Blog empfiehlt dafür den Export in eine Tabellenkalkulation) [5][11][33]. Das sind Stimmen, keine Erhebung.

## Findings

### 1. Muster für die Tabelle Kategorie × Monat

**Grundaufbau bei YNAB.** „Income v Expense“ listet Einnahmen nach Payee, Ausgaben nach Kategoriegruppe (aufklappbar bis zur Kategorie), Monate als Spalten, dazu Durchschnitt und Summe. Unter jeder Spalte steht eine Summe, ganz unten das Netto je Monat, positiv grün, negativ rot. Gruppen lassen sich einklappen, sodass nur noch Netto bleibt. Ein Filter oben links nimmt Kategorien heraus, etwa Überweisungen auf Tracking-Konten [1]. Ein Beitrag in YNABs Blog (2016) zeigt den Ablauf: den Durchschnitt einer Kategorie ansehen („The averages don't lie“) und daraus ein realistisches Budget ableiten [5]. Actual erzeugt dieselbe Tabelle über „Custom Reports“ im Modus „Time“ mit Aufteilung nach Kategorie oder Gruppe [7].

**Ausreißer hervorheben.**
- Tiller „Categories By Month“ (Community-Vorlage, 2023): Jede Zelle wird relativ zu den anderen sichtbaren Monaten derselben Kategorie gefärbt, nicht relativ zur ganzen Tabelle. Sechs feste Farbstufen statt Verlauf, der Normalbereich (Standard 25. bis 75. Perzentil) bleibt ungefärbt, die Grenzen sind einstellbar. Nutzer loben, dass sie Überraschungen und Trends finden und Zielbeträge für Kategorien ohne Budget ableiten können. Ein Nutzer wünschte sich eher eine Heatmap mit Information in jeder Zelle, den stufenlosen Verlauf brachte der Autor ins Spiel; er schreibt auch, er arbeite an einer Fassung, in der man per Doppelklick in eine Zelle gelangt [15]. Einzelquelle, aber mit Nutzerreaktionen.
- FT Visual Vocabulary: Die Kategorie „Deviation“ ist für Abweichungen über oder unter einem festen Bezugspunkt gedacht, ausdrücklich auch einem Durchschnitt. Heatmaps zeigen dort zeitliche Muster gut, aber „auf Kosten präziser Mengen“ [22]. Für eine Tabelle, in der die Zahl selbst wichtig bleibt, passt eine dezente Einfärbung neben der Zahl besser als eine reine Farbfläche (Ableitung aus [22], keine ausdrückliche Aussage der FT).
- Farbe: Regenbogen- und Rot-Grün-Skalen meiden, einfarbige oder eng verwandte Töne nehmen, Text auf farbigen Zellen braucht mindestens 4,5:1 Kontrast [32]. Farbe mit einem zweiten Hinweis zu koppeln (Fettdruck, Rahmen, Symbol) ist naheliegend, aber in den Quellen nicht ausdrücklich belegt.
- DoiT (2021) nennt einen konkreten Grund, den laufenden Zeitraum aus Heatmaps zu nehmen: Teilwerte verschieben die Farbskala [23].

**Sparklines und Mini-Balken je Zeile.** Tufte definiert Sparklines als „datenintensive, gestalterisch schlichte Grafiken in Wortgröße“, die überall stehen können, wo ein Wort oder eine Zahl steht, auch in Tabellen [21] (nur Suchauszug). In den untersuchten Finanz-Apps habe ich keine Sparkline je Kategorie in einer Kategorie × Monat-Tabelle gefunden. YNAB, Monarch und Lunch Money zeigen Verläufe als eigene Balkendiagramme [4][9][13]. PocketSmith zeichnet im Trends-Diagramm den Durchschnitt als gestrichelte Linie [14]. Für BB ist eine Sparkline also eine eigene Entscheidung ohne Vorbild in den Apps.

**Drilldown.** YNAB: Betrag anklicken zeigt die Buchungen, jede Buchung führt ins Register [1]; Spending Trends erlaubt Gruppe, Kategorie, Buchung, mit Seitenleiste, die die Summen mitführt [4]. Actual: In der Tabellenansicht fehlte der Drilldown zunächst, während er in allen Diagrammtypen schon ging; Nutzer haben ihn ausdrücklich verlangt [8]. PocketSmith: Klick auf eine Monatssumme zeigt die Buchungen [14]. NN/g rät, Details in einem nicht modalen Seitenpanel zu zeigen, damit die Tabelle sichtbar bleibt; Modale verdecken benachbarte Zeilen, die Nutzer als Bezug brauchen [18].

**Vergleich mit Vorjahr oder Budget.** PocketSmith stellt Budget (Prognose) und Ist in getrennten Spalten nebeneinander [14]. Tiller bietet getrennte Vorlagen für einen Vergleich zweier frei wählbarer Zeiträume und für Ist gegen Budget seit Jahresbeginn [15] (Herstellerangabe). Copilot zeigt laut einem Test Monat zu Monat und Jahr zu Jahr je Kategorie [33] (Einzelquelle). YNAB „Income v Expense“ hat weder Budget- noch Vorjahresspalte [1].

**Laufender, unvollständiger Monat.** Hier gibt es den deutlichsten Widerspruch:
- Ausblenden oder abschaltbar: Clerk zeigt den laufenden Zeitraum standardmäßig, mit Schalter „Show incomplete period“ zum Ausblenden [25] (nur Suchauszug). DoiT bietet „Exclude partial intervals“, weil der Vergleich eines vollen mit einem angebrochenen Monat keine Entscheidung trägt [23].
- Markieren: RevenueCat stellt unvollständige Perioden sichtbar anders dar und rät zur Skepsis beim Vergleich [24].
- Mitzählen: Actual zählt angebrochene Perioden und Perioden ohne Buchungen jeweils voll in den Durchschnitt [7]. Bei Actual gab es zudem einen Fehler, bei dem „letzte 3 Monate“ einen Monat zu viel enthielt [8].
- YNAB beschreibt für „Income v Expense“ nicht, wie der laufende Monat behandelt wird; nur für die Handy-Ansicht steht, dass sie Teildaten des laufenden Monats zeigt [1].
- Hochrechnen habe ich in keiner Finanz-App als Standard gefunden.

**Nullen und leere Monate.** Lunch Money hat 2025 einen Fehler behoben, bei dem der Durchschnitt über drei Monate Monate ohne Ausgaben übersprang (900 in einem Monat ergab 900 statt 300); Nutzer argumentierten, für die Planung sei der Durchschnitt über alle Monate nützlicher [12]. Actual zählt Perioden ohne Buchungen ebenfalls mit und hat eine Option „Show empty rows“ für Zeilen mit Wert 0 [7]. Zur Darstellung der Null in der Zelle (leer, gedämpft, Symbol) habe ich keine Quelle aus Finanz-Apps gefunden. Hoober empfiehlt allgemein, Wiederholungen zu entfernen und Einheiten in den Kopf zu ziehen [19].

**Viele Spalten.** NN/g: Kopfzeile und erste Spalte fixieren, wenn die Tabelle größer als der Bildschirm ist, ein leichter Schatten zeigt, dass sie über den Daten liegen; Spalten ausblenden und umordnen erleichtern, ausgeblendete Spalten anzeigen [18]. Bei Actual waren fehlende feste erste Spalte und feste Summenzeile beim Scrollen bekannte Mängel der Tabellenansicht, ebenso uneinheitlich ausgerichtete große Zahlen [8]. Smashing: Scroll-Container mit `overflow: auto`, Schatten oder angeschnittene Spalte als Hinweis, feste Kopfzeile; der Container braucht `tabindex="0"` und eine Beschriftung per `aria-labelledby` [20].

**Ausrichtung und Dichte.** Zahlen rechtsbündig, Text linksbündig, so lassen sich Größen in einer Spalte vergleichen [26][27] (Sekundärquellen, die Few zitieren; Fews Originalwortlaut nicht geprüft). Hoober empfiehlt für mobile Tabellen, mittlere Spalten zu zentrieren [19]; das widerspricht der Regel für Zahlen, Hoober spricht dort aber nicht speziell über Beträge. Hoober rät zu waagerechten Linien ohne senkrechte und ohne Zebrastreifen [19], NN/g nennt Zebrastreifen und Hover-Hervorhebung dagegen als Hilfe, um beim Vergleichen die Zeile zu halten [18].

**Sortierung.** NN/g: Sortieren nach einer Spalte soll leicht sein, die erste Spalte ein lesbarer Bezeichner [18]. Bei Actual wünschten Nutzer eine änderbare Reihenfolge der Kategorien [8]. YNAB hält die Budget-Reihenfolge nach Gruppen [1].

### 2. Reports am Handy

**Was die Apps tun.**
- YNAB: „Income v Expense“ gibt es auf dem Handy nicht. Die App zeigt unter „Reflect“ ein Balkendiagramm „Income vs. Spending“ über die letzten sechs Monate, ohne Filter oder Anpassung [1][2] (seit Februar 2026). Die Ausgabenaufschlüsselung auf dem Handy zeigt einen Monat mit Gesamtbetrag und eine nach Höhe sortierte Liste der Kategorien mit Prozentanteil [3]. YNAB löst die Tabelle am Handy also mit Diagramm plus Rangliste für einen Monat.
- Monarch: Reports waren bis mindestens Februar 2025 nur im Web [9]. Seit Juni 2026 gibt es Reports auf dem Handy; laut Beitrag sind die Reports aus dem Web jetzt alle auch am Handy erreichbar („Access every report, anywhere you go“), genannt werden Sankey-Ansicht, Ausgabenaufschlüsselung und Einnahmenübersicht [10]. Ob es eine Kategorie × Monat-Tabelle gibt und wie sie am Handy aussieht, sagt die Quelle nicht.
- Actual: In der Rückmeldung zu Custom Reports war die Kategorieauswahl auf kleinen Bildschirmen versteckt und nicht scrollbar [8]. Zu einer Handy-Tabelle fand ich nichts.
- YNAB Toolkit: nur Desktop, laut Nutzerstimmen [28].

Kein untersuchter Anbieter zeigt nach den gefundenen Quellen eine volle Kategorie × Monat-Tabelle auf dem Handy. Das ist ein Befund über die gefundenen Quellen, nicht über alle Apps.

**Was die UX-Quellen raten.**
- NN/g (Schade, 2017): So viele Spalten wie ohne Zoomen lesbar, bei Zahlen gehen mehr als bei Text. Kopfzeile und linke Spalte fixieren. Horizontales Scrollen ist allgemein schwach, für große Tabellen am Handy aber akzeptabel, wenn klar erkennbar ist, dass mehr kommt (Pfeile oder angeschnittene Spalte; Punkte werden übersehen). Querformat nur als letztes Mittel, weil es weniger Zeilen zeigt und Nutzer stört, die das Handy anders halten. Filter vor dem Ansehen und Ein- und Ausblenden von Zeilen und Spalten [16]. Das Video (Budiu, 2021) bestätigt: feste Kopfzeile, Auswahl einer Teilmenge der Daten [17].
- Hoober (UXmatters, 2020): kein horizontales Scrollen, keine Umwandlung jeder Zeile in eine Mini-Tabelle (Karten), weil der Tabellencharakter verloren geht. Mehr als etwa sechs Spalten überfordern unabhängig von der Bildschirmgröße. Stattdessen am Handy weniger Spalten oder zusammengefasste Werte zeigen, Details per Progressive Disclosure (Detailseite oder kleines Akkordeon), vertikal scrollen [19].
- Smashing (Bece, 2022): Für vergleichbare Daten horizontales Scrollen mit fester Kopfzeile und Scroll-Hinweis; Stapeln (Karten) nur für unabhängige Einträge, nicht zum Vergleichen; Akkordeon, wenn eine Hauptspalte reicht [20].

**Widerspruch:** NN/g und Smashing halten horizontales Scrollen bei Vergleichsdaten für vertretbar, Hoober lehnt es ab [16][19][20]. Einig sind sich alle drei: Karten je Zeile passen schlecht, wenn Werte verglichen werden sollen, und weniger Spalten auf dem Handy sind besser als alle Spalten verkleinert.

### 3. Nutzerstimmen

Alle Punkte hier sind Stimmen einzelner Nutzer oder kleiner Gruppen, keine repräsentative Erhebung. Reddit-Seiten selbst konnte ich nicht abrufen; die Reddit-Aussagen stammen aus Suchauszügen von Spiegelseiten [28].

- **YNAB-Reports gelten als dünn.** In r/ynab nennt ein Kommentar (2021) Reports eine häufige Klage, ein anderer sagt, die eingebauten Reports reichten ihm, er wünsche sich aber Verläufe je Kategorie und Payee [28]. Ein Thread von 2023 fragt, warum Reports ein Nachgedanke seien, und wünscht die Toolkit-Reports eingebaut, im Web und auf iOS [28]. Zur Umstellung auf „Reflect“ (Juli 2024) schreibt ein Nutzer, er sei frustriert, dass dies fehle; andere widersprechen, manche nennen Dritt-Apps wie Lumy als Ersatz [28]. Ein Testbericht nennt das begrenzte Reporting die Achillesferse von YNAB [6] (Datum unklar).
- **Handy:** Die Handy-Reports werden als besonders schwach beschrieben, das Toolkit hilft dort nicht, weil es nur am Desktop läuft [28].
- **Durchschnitt je Kategorie** ist der am häufigsten konkret genannte Wunsch: Lunch Money „Show Average Income and Expenses“ (21 Stimmen, 2023, mit Kommentar „Durchschnitte je Kategorie“ und einem Nutzer, der dafür eine eigene Tabelle mit Sechs-Monats-Durchschnitt baute) [11]; Feature-Wunsch „Average Spending per Category“ bei Copilot und ein Thread „Report of Current Monthly Spending Compared to Average Over Time“ bei Simplifi (beide nur als Titel gefunden) [33]. Ein YNAB-Blogbeitrag empfiehlt, „Income v Expense“ zu exportieren und in Sheets oder Excel auf Kategorie, Durchschnitt und Summe zu kürzen [5][28].
- **Kategorien ausblenden** für den echten Cashflow nennt ein Nutzer im YNAB-Blog als seinen Ablauf (nur Suchauszug, ⚠️ UNVERIFIED) [28]; YNAB bietet den Filter genau dafür an [1].
- **Spitzen durch Jahreszahlungen:** Ein r/MonarchMoney-Nutzer wünschte, Jahresabos zu verteilen, weil Einzelmonate in der Kategorieansicht sonst springen; eine Antwort verweist auf Rollover-Kategorien [34].
- **Wechsel zu Monarch oder Tiller wegen Reports:** nur schwach belegt. Ein Aggregator behauptet es ohne Belege [30]. Vergleichsartikel bestätigen den Unterschied allgemein (YNAB Basis-Reports, Monarch Sankey und eigene Reports) [31]. Tillers Wechselseiten sind Herstellerwerbung [35]. Ein Tiller-Forumsbeitrag wägt ab: YNAB zeige Überausgaben ungeschönt, Tiller sei schon eine Tabelle [35]. Einen direkten Thread „wegen Reports gewechselt“ habe ich nicht gefunden.
- **Gegenstimmen:** Manche YNAB-Nutzer interessieren sich wenig für Reports; ein Thread meint, mehr Reports würden vor allem laute Nutzer zufriedenstellen [28]. Ein Nutzer hält die Sankey-Ansicht des Toolkits für hübsch, aber nutzlos für Entscheidungen, und berichtet Rechenfehler [28].
- **Allgemein (Hacker News, 2024):** Gewünscht werden „sehr granulare Aufschlüsselungen“ und Finanzen „wie ein Unternehmen“ führen (GuV, Bilanz); mehrere Kommentatoren greifen dafür zur Tabellenkalkulation [29].

**Häufigste Wünsche in den gefundenen Stimmen,** grob nach Häufigkeit: Durchschnitt je Kategorie; Verlauf einer Kategorie über Monate; Reports auf dem Handy; Drilldown von der Zahl zu den Buchungen; Kategorien gezielt ausblenden; Vergleich mit Vorjahr oder Ziel. Die Reihenfolge ist eine Einschätzung aus wenigen Quellen.

### 4. Empfehlungen für BB

Ableitungen aus den Quellen, verträglich mit den Festlegungen der Task (Ausgaben positiv ohne Rot, Einnahmen nach Payee oben, Netto unten).

**PC**

1. **Laufenden Monat zeigen, als laufend markieren, aus Ø und Einfärbung herausnehmen.** Kopf etwa „Dez. (läuft)“, Zahlen gedämpft. Grund: Teilwerte verzerren Vergleich und Farbskala [23][24]. Ein Schalter „laufenden Monat einrechnen“ ist möglich [25], für Single-User vermutlich unnötig. Abweichung zu Actual [7] in der Task begründen.
2. **Ø über alle vollen Monate des Zeitraums, Nullmonate zählen mit** [7][12]. Der Kopf nennt, über wie viele Monate gemittelt wird.
3. **Ausreißer relativ zur eigenen Zeile:** Zelle nur einfärben, wenn sie deutlich über dem Ø der Kategorie liegt, Normalbereich ungefärbt, wenige feste Stufen eines Farbtons aus dem Token-Layer, kein Rot [15][22][32]. Kontrast der Zahl auf getönter Fläche im dunklen UI prüfen (4,5:1) [32]. Unterschreitungen nicht oder deutlich schwächer färben. Schwelle (Perzentil wie Tiller oder Prozent über Ø) ist Romans Entscheidung.
4. **Drilldown je Zelle** in ein nicht modales Seitenpanel mit den Buchungen der Kategorie im Monat, von dort ins Kassenbuch [1][4][18]. Als Baustein für spätere Reports auslegen.
5. **Feste erste Spalte und feste Kopfzeile,** Summenzeile und Netto beim Scrollen sichtbar, Schatten als Hinweis [8][18][20]. Scroll-Container per Tastatur erreichbar und beschriftet [20].
6. **Zahlen rechtsbündig, gleiche Nachkommastellen, Tabellenziffern** [8][26][27].
7. **Gruppen einklappbar wie bei YNAB,** Standard Budget-Reihenfolge; Sortierung nach Summe oder Ø als Option [1][18].
8. **Kategorien ausblenden** (Filter wie YNAB) für Sonderposten [1][28].
9. **Später:** Vorjahresspalte oder Budget gegen Ist [14][33]; Sparkline je Zeile nur auf Romans Wunsch, ohne Vorbild in den Apps [21].

**Handy (412 px)**

1. **Tabelle behalten, Spalten reduzieren:** feste Kategoriespalte plus zwei oder drei volle Monate und Ø, ältere Monate per horizontalem Scrollen mit angeschnittener Spalte als Hinweis [16][17]. Hoober würde auf Scrollen verzichten und nur zusammengefasste Werte zeigen [19]; beide Wege sind belegt, die Wahl ist Romans.
2. **Keine Karten je Kategorie** für den Monatsvergleich [16][19][20].
3. **Detail je Zeile per Tippen:** Kategorie antippen öffnet alle Monate dieser Kategorie (Liste oder Balken) mit Ø, von dort in die Buchungen [3][19].
4. **Kein Zwang zum Querformat** [16].
5. **Gruppen eingeklappt als Start,** damit Einnahmen, Gruppensummen und Netto auf einen Bildschirm passen [1][16].
6. Mit dem Handy-Report wäre BB weiter als YNAB, das diese Tabelle am Handy nicht anbietet [1][2]; Nutzerstimmen nennen genau diese Lücke [28].

## Sources

1. [YNAB Support: Income vs. Spending and Income v Expense](https://support.ynab.com/en_us/income-v-expense-Byu1BYWRq.md): Aufbau, Drilldown, Filter, Handy. Herstellerdoku, ohne Datum.
2. [YNAB: Check your income vs spending on mobile](https://www.ynab.com/whats-new/check-your-income-vs-spending-on-mobile): Sechs-Monats-Balken am Handy. 2026-02-18.
3. [YNAB: Spending Breakdown on mobile](https://www.ynab.com/whats-new/spending-breakdown-on-mobile): Monatsansicht mit Rangliste. 2024-07-22.
4. [YNAB Support: Spending Trends](https://support.ynab.com/en_us/spending-trends-H1inlhzAc.md): Balken je Gruppe, Drilldown bis zur Buchung. Ohne Datum.
5. [YNAB Blog: Reports in Real Life](https://www.ynab.com/blog/reports-in-real-life): Durchschnitt ansehen, Budget ableiten. 2016-10-25, alt. Die Export-Empfehlung stammt aus [YNAB Blog: The Ghost of Your Budget Past, Present, Future](https://www.ynab.com/blog/the-ghost-of-your-budget-past-present-future) (2019-12-23).
6. [Online Tech Tips: YNAB Toolkit Reports](https://www.online-tech-tips.com/software-reviews/ynab-toolkit-reports-what-you-should-know/): Toolkit, „Achillesferse“. Datum unklar, nur Suchauszug.
7. [Actual Budget Docs: Custom Reports](https://actualbudget.org/docs/reports/custom-reports): Modus Time, Ø mit Teilperioden, Show empty rows.
8. [Actual Budget GitHub Issue #1918](https://github.com/actualbudget/actual/issues/1918): Rückmeldungen zu Custom Reports. Geschlossen Juni 2024.
9. [Monarch Blog: Saved reports and more](https://www.monarch.com/blog/saved-reports-and-more): Reports nur im Web. 2025-02-26, Hersteller.
10. [Monarch Blog: June product update](https://www.monarch.com/blog/june-product-update): alle Reports auch am Handy. 2026-06-16, Hersteller.
11. [Lunch Money Feedback: Show Average Income and Expenses](https://feedback.lunchmoney.app/net-worth-stats-trends/p/show-average-income-and-expenses): 21 Stimmen. 2023-12-09.
12. [Lunch Money Feedback: Budget 3 Month Average Calculated Incorrectly](https://feedback.lunchmoney.app/bugs/p/budget-3-month-average-calculated-incorrectly): Nullmonate im Ø. 2024-06-02, behoben 2025-08-20.
13. [Lunch Money Support: Trends](https://support.lunchmoney.app/home/trends): Diagramme je Kategorie. Nur Suchauszug.
14. [PocketSmith: Trends page](https://learn.pocketsmith.com/article/613-using-the-trends-page) und [Cashflow Statement](https://learn.pocketsmith.com/article/1295-the-cashflow-statement): Ø-Linie, Budget- und Ist-Spalten, Klick auf Monatssumme. Nur Suchauszüge.
15. [Tiller Community: Categories By Month](https://community.tiller.com/t/categories-by-month/20973): Einfärbung relativ zur Kategorie, Nutzerreaktionen. 2023-11-22. Weitere Vorlagen: [Tiller: Free spreadsheets to analyze past money trends](https://tiller.com/free-spreadsheets-to-analyze-your-past-money-trends/) (2023-01-05, Hersteller).
16. [NN/g: Mobile Tables (Amy Schade)](https://www.nngroup.com/articles/mobile-tables/). 2017-09-17.
17. [NN/g Video: How to Fit Big Tables on Small Screens (Raluca Budiu)](https://www.nngroup.com/videos/big-tables-small-screens/). 2021-08-20.
18. [NN/g: Data Tables, Four Major User Tasks (Page Laubheimer)](https://www.nngroup.com/articles/data-tables/). 2022-04-03.
19. [UXmatters: Designing Mobile Tables (Steven Hoober)](https://www.uxmatters.com/mt/archives/2020/07/designing-mobile-tables.php). 2020-07.
20. [Smashing Magazine: Accessible Front-End Patterns for Responsive Tables, Part 1 (Adrian Bece)](https://smashingmagazine.com/2022/12/accessible-front-end-patterns-responsive-tables-part1). 2022-12-06.
21. [Edward Tufte: Sparkline theory and practice](https://www.edwardtufte.com/notebook/sparkline-theory-and-practice-edward-tufte/). Nur Suchauszug.
22. [Financial Times: Visual Vocabulary (chart-doctor)](https://github.com/Financial-Times/chart-doctor/blob/main/visual-vocabulary/README.md).
23. [DoiT Changelog: Exclude partial intervals](https://www.doit.com/changelog/exclude-partial-intervals-in-cloud-analytics-reports). 2021-11-19.
24. [RevenueCat Docs: Incomplete periods](https://www.revenuecat.com/docs/dashboard-and-metrics/charts/charts-feature-incomplete-periods).
25. [Clerk Changelog: Hide incomplete periods](https://clerk.com/changelog/2026-01-06-hide-incomplete-periods). 2026-01-06, nur Suchauszug.
26. [Towards Data Science: Five rules for designing tables](https://towardsdatascience.com/five-rules-for-designing-tables-a953a16e50f3/). Nur Suchauszug.
27. [Science Editor (Burke, 2021)](https://www.csescienceeditor.org/wp-content/uploads/2021/11/CSEv44n4-pp122-125.pdf). Nur Suchauszug.
28. Reddit r/ynab: [ql8ua3 (2021)](https://www.reddit.com/r/ynab/comments/ql8ua3/), [17sjygx (2023)](https://www.reddit.com/r/ynab/comments/17sjygx/), [1e5nq9w (2024)](https://www.reddit.com/r/ynab/comments/1e5nq9w/) sowie Suchauszüge zu YNAB-Blogbeiträgen. Nur über Suchauszüge von Spiegelseiten gelesen.
29. [Hacker News: Ask HN, Are Personal Finance Apps Falling Short?](https://news.ycombinator.com/item?id=40108404). 2024.
30. [discury.io: YNAB vs Monarch Money](https://discury.io/vs/ynab-vs-monarch-money). Unverifiziert.
31. [Rob Berger: YNAB vs Monarch Money](https://robberger.com/ynab-vs-monarch-money/). Nur Suchauszug.
32. [data.europa.eu: Accessible colours](https://data.europa.eu/apps/data-visualisation-guide/accessible-colours) und [Missouri: Data viz accessible color palette](https://at.mo.gov/wp-content/uploads/data-viz-accessible-color-palette.pdf). Nur Suchauszüge.
33. [Penny Hoarder: Copilot Money Review 2026](https://www.thepennyhoarder.com/budgeting/budgeting-copilot-money-review/) (Suchauszug); [Copilot: Average Spending per Category](https://copilot.canny.io/feature-requests/p/average-spending-per-category) (404); [Simplifi: Current Monthly Spending Compared to Average](https://community.simplifimoney.com/discussion/comment/2434) (nur Titel).
34. [r/MonarchMoney: Amortization of annual subscriptions](https://www.reddit.com/r/MonarchMoney/comments/1k5a9nx/). 2025-04-22, nur Suchauszug.
35. [Tiller: Tiller vs YNAB FAQ](https://tiller.com/tiller-vs-ynab-frequently-asked-questions-and-migration-tips/) (Herstellerwerbung) und [Tiller Community: My Tiller/YNAB Journey](https://community.tiller.com/t/my-tiller-ynab-journey-decision-time/33097) (Nutzerbeitrag, Suchauszug).

## Unverified claims

- Ein Leser des YNAB-Blogs blendet Kategorien für den echten Cashflow aus: nur aus einem Suchauszug, der Beitrag selbst zeigt keine Kommentare.

## Open questions

- **YNAB und der laufende Monat:** Ob „Income v Expense“ den laufenden Monat in den Ø einrechnet, steht nicht in der Doku [1]. Lässt sich in Romans YNAB direkt nachsehen.
- **Monarch-Tabelle am Handy:** Ob es die Cash-Flow-Tabelle nach Kategorie und Monat seit Juni 2026 auch am Handy gibt, sagen die Quellen nicht; die Hilfeseite lieferte 403.
- **Reddit direkt:** Reddit und die Spiegelseiten waren nicht abrufbar, die Häufigkeiten der Wünsche sind deshalb grob.
- **Sparklines in Finanz-Tabellen:** kein Beleg aus Finanz-Apps, weder dafür noch dagegen.
- **Darstellung der Null** in der Zelle: keine Quelle aus Finanz-Apps.
- **Material Design Data tables:** nicht abrufbar (404 bzw. leerer Inhalt).
- **Schwelle für Ausreißer** (Perzentil oder Prozent über Ø): Produktentscheidung für Roman.
