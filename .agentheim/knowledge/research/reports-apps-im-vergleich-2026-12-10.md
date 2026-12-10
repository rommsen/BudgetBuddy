---
topic: Reports in Finanz-Apps im Vergleich (Teil A), Vorlage für BBs Seite „Reports“
date: 2026-12-10
requested_by: user
related_tasks: [budgeting-jjy6p]
---

# Research: Reports in Finanz-Apps im Vergleich (Teil A)

## Question

BB bekommt eine Seite „Reports“, erster Report „Ausgaben je Kategorie und Monat“ nach YNABs „Income v Expense“
(entschieden: Kategorien als Zeilen nach Gruppe mit Zwischensumme, Monate als Spalten, Durchschnitt und Summe,
Einnahmen nach Payee oben, Netto unten, kein Kontofilter, Ausgaben positiv ohne Rot). Gefragt war:

1. Welche Reports bieten verbreitete Finanz-Apps, und wie sehen sie aus (Diagrammart, Tabelle, Spalten, Gruppierung)?
2. Wie bedient man sie: Zeitraum, Kategorien und Gruppen, Konten, gespeicherte Ansichten, Export, Drilldown?
3. Welche gemeinsamen Bausteine hat ein Reports-Bereich, und was davon taugt als Vorlage für weitere Reports in BB?
4. Konkrete Empfehlungen für BB mit Quelle.

Muster, Handy-Darstellung und Nutzerstimmen bearbeitet ein zweiter Bericht (Teil B).

## Summary

- **Die Kategorie×Monat-Tabelle ist selten.** Als fertigen Report haben sie YNAB (Income v Expense, nur Web) [1],
  PocketSmith (Cashflows, wird am 30.11.2026 abgeschaltet und durch Vergleichsperioden im Income & Expense Report
  ersetzt) [9], Actual (Custom Report, Modus „Time“, Anzeige „Table“) [5], Lunch Money (Query Tool, „Tabular Report“) [12]
  und GnuCash (Income Statement multicolumn, muss erst auf monatlich gestellt werden) [20]. Monarch, Copilot,
  Simplifi, Banktivity, Outbank und MoneyMoney zeigen Diagramme mit Aufschlüsselung, keine Monatsspalten
  [6] [7] [13] [14] [17] [18]. BBs Entscheidung folgt dem Muster von YNAB und PocketSmith.
- **Drilldown von der Zahl in die Buchungen ist Standard.** YNAB (Klick auf jeden Betrag, Buchung öffnet im
  Register) [1] [3], PocketSmith (Klick auf einen Monatswert) [9], Banktivity [14], Simplifi [7], Copilot [13],
  Outbank [17]. Für BB ist das die wichtigste Ergänzung zur heutigen Planung.
- **Zeitraum: Presets plus frei, gespeichert als relative Angabe.** YNAB: letzte 3, 6, 12 Monate, laufendes Jahr,
  Vorjahr, alle, eigener Bereich [3]. Actual unterscheidet „live“ (rollt mit) und „static“ [5], Simplifi und Monarch
  ebenso [7] [6]. Einen Vorjahresvergleich als eigene Funktion gibt es bei Simplifi (Early Access) [7], Copilot [13],
  Banktivity [14] und PocketSmith [11].
- **Wiederkehrende Bausteine:** Kopf mit Titel, Zeitraumwahl und Export rechts oben; Kategorie-Filter (Abwählen statt
  Auswählen); optional Diagramm über der Tabelle; Summen- und Durchschnittsspalten; Drilldown; CSV-Export der Ansicht;
  Übersichtsseite mit Kacheln (Actual, YNAB Reflect) [1] [2] [5] [15] [37].
- **Durchschnitt und laufender Monat brauchen eine klare Regel.** YNAB nimmt den laufenden Monat als Teilmonat mit [1] [3],
  Actual zählt Teilperioden einmal [5], Lunch Money lässt „alle Perioden“ oder „nur aktive Perioden“ wählen [12].
  Für BB festlegen und im Report sichtbar machen.
- **Speichern von Ansichten** ist bei Actual, Monarch, Simplifi, PocketSmith und Lunch Money vorhanden [5] [6] [7] [8] [12],
  bei YNAB nicht. Für den ersten BB-Report nicht nötig, als Vorlage reicht: Report-Zustand in der URL.

## Findings

### 1. Welche Reports gibt es, und wie sehen sie aus

**YNAB (Bereich „Reflect“, früher „Reports“)**
Reflect umfasst Net Worth (Web und Mobil), Spending Breakdown (Web und Mobil), Spending Trends (nur Web),
Income v Expense (nur Web), Income vs. Spending (nur Mobil) und Age of Money (Web und Mobil); Stand der Hilfeseite
2026-07-02 [2].

- *Income v Expense* (Web): Tabelle. Einnahmen nach Payee oben, Ausgaben nach Kategoriegruppe darunter, Gruppen
  aufklappbar bis zur Kategorie. Spalten: je Monat, dazu Durchschnitt und Summe. Summen am Fuß jeder Spalte, unten
  eine Zeile Netto-Einkommen, grün bei positiv, rot bei negativ. Beide Abschnitte lassen sich zuklappen, damit man
  nur das Netto sieht. Als Einnahme zählt nur, was auf „Ready to Assign“ gebucht ist; Erstattungen mit anderer
  Kategorie stehen unter Ausgaben (also verrechnet). Erfasst Cash- und Kreditkartenkonten; Tracking-Konten,
  Anfangssalden und Kreditkartenzahlungen nicht [1]. Ein Diagramm beschreibt die Hilfeseite nicht.
- *Income vs. Spending* (Mobil): sechs Monate als Balkenpaare Einnahmen/Ausgaben, ohne Filter, dazu eine von drei
  Textaussagen (Ausgaben innerhalb 5 % der Einnahmen, darunter, darüber) [1].
- *Spending Breakdown*: Rangliste der Kategorien nach Anteil an den Ausgaben, auf dem Web als Diagramm. Eigener
  Abschnitt „Positive Inflow Categories“ für Kategorien, bei denen Zuflüsse überwiegen (etwa Erstattungen).
  Versteckte Kategorien erscheinen in ihrer ursprünglichen Gruppe [3]. Umschalten zwischen Kategorie und Gruppe
  nennt eine YNAB-Produktmeldung [22]; die Hilfeseite erwähnt es nicht (Widerspruch oder Lücke).
- *Spending Trends* (Web): Balkendiagramm über die Zeit, je Segment eine Kategoriegruppe; Klick auf Gruppe fokussiert,
  Klick auf Kategorie zeigt die Buchungen. Rechte Seitenleiste mit Summen der sichtbaren Segmente, die sich mit jeder
  Ebene mitändert [4].
- Die alte „Spending Report“ (Torte) ist auf dem Web entfernt, Breakdown und Trends liefern dieselben Daten [3].
  Eine Neugestaltung von Net Worth und Spending Trends nennen die Release Notes; das Datum ist nicht eindeutig
  (die Seite trägt 2024-07-22, das kann zu einem anderen Eintrag gehören) [21].

**PocketSmith**
- *Cashflows* (Tabelle): Monate nebeneinander, Ist- und Prognosespalten gemischt (Symbol je Spalte). Oben ein
  Abschnitt „Summary“ mit Schlusssalden und Überschuss/Defizit, darunter Abschnitte Einnahme- und Ausgabekategorien
  mit Summe am Fuß. Klick auf einen Monatswert zeigt die Buchungen. Konten und Szenarien lassen sich ausschließen,
  Kategorien per Augen-Symbol ausblenden. CSV-Download. Wird nach dem 30.11.2026 entfernt, Ersatz sind
  Vergleichsperioden im Income & Expense Report [9].
- *Income & Expense Report*: fester Kopf mit Netto (geplant, Ist, Differenz), Spalten Budgeted, Actual, Difference;
  roter Strich links an überzogenen Kategorien [10]. Unterkategorien verschachtelt, per Symbol in die Elternkategorie
  „aufrollbar“; Transfer-Kategorien automatisch ausgeblendet; Lieblingsreports speicherbar seit 10.06.2025 (laut
  Suchergebnis aus der PocketSmith-Hilfe, Seite selbst lieferte 404, also Einzelquelle) [8]. Export XLSX oder CSV im
  Layout der Ansicht samt Vergleichsperioden, Drucken über den Browser [11].

**Actual Budget (Open Source)**
- *Reports-Dashboard*: anpassbare Kacheln, beliebig viele Dashboards. Eingebaut: Cash Flow, Net Worth (Trend oder
  gestapelt nach Konto), Spending Analysis (Vergleich laufender Monat mit Vormonat), Summary Card (Summe oder
  Monatsdurchschnitt), Calendar Card, Text-Widget; experimentell Budget Analysis, Balance Forecast, Sankey [15].
- *Custom Reports*: Anzeige als Tabelle, Balken, Linie, Fläche oder Donut. Typ Payment, Deposit oder Net. Modus
  „Total“ (eine Summe) oder „Time“ (je Monat). Aufteilung nach Kategorie, Gruppe, Payee, Konto oder Monat. Optionen:
  versteckte Kategorien zeigen, leere Zeilen zeigen, Off-Budget zeigen, Unkategorisiertes zeigen. Kategorien und
  ganze Gruppen ausschließbar, zusätzlicher Filter (etwa Payee). Legende, Summary, Labels ein/aus. Gespeicherte
  Reports erscheinen als Kacheln, Überschreiben, als neu speichern, zurücksetzen [5]. „Net“ funktioniert nur in
  Tabelle und Fläche voll [5]; ein GitHub-Issue meldet, dass bei Net in der Tabelle die Einnahmen fehlen (Nutzerbericht,
  Einzelquelle) [23]. Drilldown und Export beschreibt die Doku nicht [5].

**Lunch Money**
- *Query Tool / Analyze*: Tabelle („Tabular Report“ mit Summen und Durchschnitten, CSV-Download), Torte, Balken,
  Linie, gestapelte Balken, Sankey. Gruppierung nach Tag, Kategorie, Konto, Payee (Top 100), wiederkehrend, auch
  kombiniert. Granularität Tag, Woche, Monat, Jahr. Zeitraum per Preset oder frei. Mehrere Datensätze mit eigenen
  Filtern. Durchschnitt über alle oder nur aktive Perioden, Kategorien aus Summen ausschließbar. Abfragen speicherbar [12].
  Ein Feedback-Eintrag meldet einen falsch berechneten Durchschnitt im Query Tool (Nutzerbericht) [24].
- *Stats / Trends*: Listen und Diagramme, Period Picker mit Presets und freiem Bereich, monatliche Mail [25].
  Einen Vergleich mit Vorperioden wünschen sich Nutzer, gebaut ist er laut Feedback-Board nicht [26].

**Monarch Money** (Hilfeseiten lieferten 403, Angaben aus Suchergebnis-Auszügen und dem Produkt-Blog)
- Reports nur im Web. *Cash Flow* als Sankey oder „Trend Bars“, Zeitraum von täglich bis jährlich, Sankey gruppiert
  nach Kategorie, Gruppe oder beidem. Unterer Bereich wahlweise „Breakdown“ oder „Transactions“. Gespeicherte Ansichten
  behalten Diagrammart, Gruppierung, Filter, Zeitraum und unteren Bereich. Export der zugrunde liegenden Buchungen als
  CSV, kein Export der verdichteten Tabelle belegt [6] [27].
- Blog vom 26.02.2025: gespeicherte Reports, relative Zeiträume („This month“, „Last year“, „Last 2 quarters“),
  Filter nach Händler, Kategorie, Kontotyp, steuerlich absetzbar; Balken, Donut, Sankey (Herstellerquelle) [6].

**Quicken Simplifi**
- Reports: Spending, Income (je mit Summary), Income & Expense, Net Worth, Taxes, Savings, Monthly Summary. Diagramm
  als Torte oder Balken, einklappbar. Aufschlüsselung nach Kategorie, Konto, Tag oder Payee; Unterkategorien nur per
  Klick auf die Elternkategorie. Ansichten Summary und Transactions (Spalten wählbar). Dynamische Zeiträume („Last X full
  periods“, „Recent X periods“). „Compare“ mit Vorjahr, Vorperiode oder eigenem Bereich (Early Access). Speichern,
  „Undo Changes“, „Reset Report“; ungespeicherte Änderungen mit orangem Punkt. Drucken und Export (PDF, CSV) nur im Web.
  Anzeigeoptionen: Ausgaben negativ, Cents aus, Zeilenhöhe, Zebrastreifen [7].
- Eine Tabelle mit Monaten als Spalten fehlt; Nutzer wünschen sie im Forum („only showing as graphs + a tab showing
  transactions“) [28].

**Copilot Money** (iOS, Mac, iPad, Web)
- *Cash Flow*: drei Karten Income, Spending (gestapelte Balken je Kategorie), Net Income. Presets: Year-to-date,
  Month-to-date, Last 12 months, Last 3 months, Last 4 weeks. Gepunktete Linie für die Vorperiode, ausblendbar.
  Drilldown per Klick (Mac) bzw. Doppeltipp (iOS) in Kategorie und Buchungen. Zählt nur bis heute [13].
  Tabelle und Export nennt die Hilfeseite nicht.

**Banktivity** (Hilfe zu Version 9, älter)
- *Income & Expense*: Torte (Einnahmen außen, Ausgaben innen) oder Balken je Periode (Einnahmen über, Ausgaben unter der
  Achse, graue Linie Netto). Vergleichsperiode mit eigenen Pfeilen, als hellere Balken. Summentabelle mit aufklappbaren
  Unterkategorien, Farben wie im Diagramm, Sortierung per Spaltenkopf. Klick auf Segment oder Kategorie öffnet
  einen Category-Detail-Report (Balken, Tabelle, Top-5-Payees, Buchungen nach Konto, editierbar), Klick auf einen
  Balken den Report für diesen Zeitraum [14] (korrigiert nach dem Review).

**Firefly III** (Open Source)
- Sechs Reports: Default financial report, Audit, Expense/Revenue, Budget, Category, Tag. Auswahl über Asset-Konten,
  Zeitraum (1 Tag bis 20 Jahre, Kürzel wie `currentMonthStart`, `previousYearEnd`) und optional Budgets, Kategorien,
  Tags; alles steckt in der URL. Tabellen nach Name oder Betrag sortierbar, (i)-Knöpfe für Details. Monatsspalten und
  Export beschreibt die Doku nicht [16].

**GnuCash**
- Income Statement (multicolumn) liefert Monatsspalten, zeigt aber nur eine Spalte, bis man Zeitraum und Frequenz setzt
  (Mailingliste Juni 2026) [20]. Ein echter Monatsdurchschnitt ist damit schwer zu bekommen (Mailingliste 2018) [20].

**Tiller** (Tabellen-Vorlagen für Google Sheets/Excel)
- Yearly Budget zeigt jeden Monat und eine Jahressumme; Monthly Analysis hat unten eine Jahrestabelle mit Ist, Budget
  oder Rest je Typ, Gruppe und Kategorie [29]. Yearly Insights (Community-Vorlage): Jahr per Dropdown, Sortierung nach
  Summe oder alphabetisch, Top-Beschreibungen 5 bis 100, Kategorien mit „Hide from reports“ fallen raus [30].

**Goodbudget**
- Income vs. Spending (Monat für Monat, Gesamteinnahmen gegen Gesamtausgaben, ohne Transfers), Spending by Envelope,
  by Payee, by Month, Income by Source; die letzten vier auf dem Web nach Konto filterbar. Einen Report „Einnahmen und
  Ausgaben je Umschlag je Monat“ gibt es laut Forum nicht [31]. Quellen meist Blog und Forum, teils alt.

**Deutsche Apps**
- *MoneyMoney* (Mac): Balkendiagramm über den Umsätzen mit Tages- oder Monatsansicht, optional Torte (Artikel 2020) [18];
  Kategorieauswertung umschaltbar Monat, Quartal, Jahr seit Version 2.2.10 (Suchergebnis-Auszug, ifun.de) [19]. Je
  Kategorie lässt sich „In Diagrammen anzeigen“ abschalten, etwa für Umbuchungen [32]. Export betrifft Umsätze (CSV,
  Excel, Numbers, OFX, CAMT, MT940), nicht die Auswertung [18]. Eine offizielle Beschreibung der Auswertungen fand sich nicht.
- *Outbank*: Auswertungen mit Drilldown Bereich, Kategorie, Unterkategorie, Buchung; eigene Tags getrennt ausgewertet
  [17]. Hilfe-Artikel zu Umbuchungen ausschließen und Splitbuchungen existieren, Inhalte nicht abrufbar [33].
- *Finanzguru*: nur iOS/Android, Analysefunktionen ganz oder teilweise im Abo „Plus“; die Quellen widersprechen sich, was
  kostenlos ist. Keine offizielle Doku zu einem Monatsvergleich gefunden [34].

**Ohne verwertbare Belege:** EveryDollar, Toshl, Spendee (nur Aggregator-Seiten, Toshl nennt Monatsvergleiche und Filter
nach Kategorie, Tag, Ort im App-Store-Text) [35]; Maybe Finance (Projekt eingestellt, Fork „Sure“, keine Report-Doku
gefunden) [36].

### 2. Bedienung

**Zeitraum**
- Presets plus frei: YNAB Spending Breakdown (letzte 3, 6, 12 Monate, laufendes Jahr, Vorjahr, alle Daten, Custom mit
  „Apply“) [3]; Copilot (YTD, MTD, 12 Monate, 3 Monate, 4 Wochen) [13]; Lunch Money (Presets oder frei) [12] [25].
- Relative Zeiträume, die beim Öffnen neu rechnen: Actual „live“ gegen „static“ [5], Simplifi „Last X full periods“ und
  „Recent X periods“ [7], Monarch „Last 2 quarters“ [6].
- Blättern mit Pfeilen: Banktivity [14]; Wischen zwischen Monaten auf iOS bei YNAB [3].
- Der laufende Monat ist in YNABs Presets enthalten, auch unvollständig [3]; im mobilen Report als Teilmonat markiert [1].
  Copilot und PocketSmith-Cashflows trennen Ist bis heute und Zukunft [13] [9].

**Kategorien und Gruppen**
- YNAB: Kategorie-Dropdown oben links, um etwa Transfer-Kategorien zu Tracking-Konten abzuwählen [1] [4]; mobil mit Suche
  und „alle an/aus“ [3].
- Actual: einzelne Kategorien und ganze Gruppen ausschließen; Schalter für versteckte, leere und unkategorisierte [5].
- PocketSmith: Unterkategorien verschachteln und aufrollen, Kategorien ausblenden; Transfers automatisch aus [8] [9].
- Simplifi: keine Unterkategorie-Spalten, Drilldown über die Elternkategorie [7].

**Konten**: fast alle filtern nach Konto (YNAB [1], Actual [5], Simplifi [7], Monarch [6], PocketSmith [9], Firefly [16],
Goodbudget [31]). BB hat entschieden, keinen Kontofilter zu bauen; YNAB löst den Hauptzweck (Tracking-Transfers raus) über
den Kategorie-Filter [1], das passt zu BBs Entscheidung.

**Gespeicherte Ansichten**: Actual (Kacheln, überschreiben, als neu speichern, zurücksetzen) [5], Simplifi (Save, Undo,
Reset, Marker für ungespeichert) [7], Monarch (inklusive Diagrammart und unterem Bereich) [6] [27], PocketSmith (seit 06/2025)
[8], Lunch Money (gespeicherte Abfragen) [12]. YNAB hat keine [1] [2].

**Export und Druck**
- YNAB: „Export“ oben rechts, CSV; bei Währungen mit Dezimalkomma TSV. Income v Expense als eine Datei, Breakdown und Trends
  als zwei (eine mit den Buchungen). Export richtet sich nach den gesetzten Filtern [37].
- PocketSmith: XLSX/CSV im Layout der Ansicht, zusätzlich Buchungsliste; Drucken über den Browser, auch als PDF [11].
- Simplifi: PDF oder CSV, Drucken, nur Web [7]. Lunch Money: CSV der Tabelle [12]. Monarch: nur Buchungen als CSV [27].

**Drilldown**
- YNAB Income v Expense: Klick auf jeden Betrag zeigt die Buchungen, jede verlinkt ins Konto-Register zum Bearbeiten [1].
  Spending Trends: Gruppe, dann Kategorie, dann Buchungen, Seitenleiste zieht mit [4].
- PocketSmith: Klick auf Monatswert einer Kategorie [9]. Banktivity: eigener Detail-Report mit Top-Payees und editierbaren
  Buchungen [14]. Copilot, Outbank, Simplifi: Diagramm oder Kategorie antippen [13] [17] [7].

### 3. Gemeinsame Bausteine eines Reports-Bereichs

| Baustein | Belegt bei | Bemerkung |
|---|---|---|
| Übersicht mit Kacheln je Report | YNAB Reflect (Karten mobil) [2] [3], Actual Dashboard [15], Monarch gespeicherte Reports [6] | Kachel = Miniatur des Reports, Klick öffnet ihn [15] |
| Kopf: Titel links, Zeitraum und Export rechts | Banktivity [14], YNAB (Export oben rechts) [37], Simplifi (Drei-Punkte-Menü oben rechts) [7] | |
| Zeitraumwahl mit Presets, frei, relativ gespeichert | [3] [5] [6] [7] [13] | |
| Filter als Abwahl von Kategorien/Gruppen | [1] [3] [5] | Standard „alle“ |
| Diagramm über der Tabelle, einklappbar | Banktivity [14], Simplifi [7], Lunch Money [12] | YNAB Income v Expense ohne Diagramm [1] |
| Gruppen mit Zwischensumme, auf- und zuklappbar | YNAB [1], Banktivity [14], PocketSmith [8] | |
| Summen- und Durchschnittsspalten, Summenzeile, Netto | YNAB [1], PocketSmith [9] [10], Lunch Money [12] | |
| Drilldown Zahl → Buchungen → Bearbeiten | [1] [4] [9] [14] | |
| Export der Ansicht, Druck | [7] [11] [12] [37] | |
| Schalter für leere, versteckte, unkategorisierte Zeilen | Actual [5], YNAB (versteckte in Originalgruppe) [3] | |
| Sonderabschnitt für Ausnahmen | YNAB „Positive Inflow Categories“ [3], Copilot „Excluded Transactions“ [13] | |

Leere Zustände beschreibt keine der gelesenen Quellen konkret. Nur YNAB nennt Randfälle (Monat ohne Ausgaben zeigt keinen
Balken, negativer Einnahmemonat keinen Einnahmebalken) [1].

Als Vorlage für BB eignen sich: Kopf mit Zeitraumwahl und Export, Kategorie-Filter, Tabelle mit Gruppen und Summen, Drilldown
und Übersicht mit Kacheln. Die gespeicherten Ansichten und frei konfigurierbaren Reports (Actual, Lunch Money) sind für einen
Single-User mit wenigen festen Reports mehr als nötig.

### 4. Empfehlungen für BB

1. **Drilldown aus jeder Zelle.** Klick auf einen Betrag (Kategorie×Monat, Gruppensumme, Durchschnitt ausgenommen) öffnet die
   Buchungen dieser Kategorie in diesem Zeitraum, jede mit Sprung ins Kassenbuch zum Bearbeiten. Quelle: YNAB [1] [4],
   PocketSmith [9], Banktivity [14].
2. **Zeitraum-Presets wie YNAB, plus frei.** Letzte 3, 6, 12 Monate, laufendes Jahr, Vorjahr, alle, eigener Bereich [3].
   Den Preset als relative Angabe merken (etwa in der URL), nicht als festes Datum, damit „letzte 12 Monate“ mitrollt [5] [7].
3. **Laufenden Monat kennzeichnen und Durchschnitt festlegen.** Die Spalte des laufenden Monats als „laufend“ markieren
   (YNAB markiert den Teilmonat mobil [1]). Für den Durchschnitt eine Regel wählen und im Spaltenkopf oder Tooltip nennen:
   Actual zählt Teilperioden mit [5], Lunch Money bietet „alle“ oder „nur aktive Perioden“ [12], und es gibt dort einen
   Fehlerbericht zum Durchschnitt [24]. Naheliegend für BB: Durchschnitt über abgeschlossene Monate.
4. **Einnahme-Definition und Erstattungen ausdrücklich regeln.** YNAB zählt als Einnahme nur Buchungen auf „Ready to Assign“,
   Erstattungen verringern die Ausgaben der Kategorie [1]; überwiegt der Zufluss, erscheint die Kategorie bei Spending
   Breakdown in einem eigenen Abschnitt [3]. BB zeigt Ausgaben positiv: dann braucht eine Kategorie mit Netto-Zufluss eine
   sichtbare Darstellung (Vorzeichen oder eigener Abschnitt).
5. **Kategorie-Filter als Abwahl, ohne Kontofilter.** Ein Dropdown, in dem man Kategorien oder Gruppen abwählt; Standard alle.
   Deckt YNABs Fall „Transfers zu Tracking-Konten ausblenden“ ab [1] [4] und passt zu BBs Entscheidung gegen den Kontofilter.
   Versteckte Kategorien in ihrer Gruppe zeigen, wenn sie im Zeitraum Buchungen haben [3]; leere Zeilen standardmäßig aus [5].
6. **Gruppen aufklappbar, Abschnitte zuklappbar.** Gruppen mit Zwischensumme, zu- und aufklappbar; Einnahmen und Ausgaben als
   Ganzes zuklappbar, damit das Netto allein bleibt [1].
7. **Export als CSV für deutsche Tabellen, Druck über den Browser.** Export der Ansicht im gezeigten Layout [11] [37]. YNAB
   weicht bei Dezimalkomma auf TSV aus [37]; für BB Semikolon-CSV oder TSV mit Dezimalkomma, damit Excel und Numbers in
   Deutschland die Datei richtig öffnen. Druck per Druck-Stylesheet [11]. Kann nach dem ersten Wurf kommen.
8. **Reports-Übersicht als Kacheln, ein Report je Route.** Seite „Reports“ mit einer Kachel je Report (Titel, kurze Aussage,
   Miniatur), Klick öffnet den Report [15] [2]. So hängen spätere Reports (Vermögen, Trends) ohne Umbau an.
9. **Später, nicht im ersten Schritt:** Vergleich mit Vorjahr oder Vorperiode [7] [13] [14] [11]; Diagramm über der Tabelle,
   einklappbar [7] [14]; gespeicherte Ansichten [5] [6] [7]. Für einen Single-User genügt bis dahin die URL als gespeicherte Ansicht.

## Sources

1. [YNAB: Income vs. Spending and Income v Expense](https://support.ynab.com/en_us/income-v-expense-Byu1BYWRq.md): Aufbau, Einnahme-Definition, Drilldown. Datum nicht genannt.
2. [YNAB: Reflect in YNAB](https://support.ynab.com/en_us/reflect-in-ynab-B1GJsrWkj.md): Liste aller Reports, Web/Mobil. Stand 2026-07-02.
3. [YNAB: Spending Breakdown](https://support.ynab.com/en_us/spending-breakdown-H1H7YxmD0.md): Presets, Filter, Positive Inflow, Drilldown. Stand 2026-12-08.
4. [YNAB: Spending Trends](https://support.ynab.com/en_us/spending-trends-H1inlhzAc.md): gestapelte Balken, mehrstufiger Drilldown.
5. [Actual Budget: Custom Reports](https://actualbudget.org/docs/reports/custom-reports): Modi, Aufteilung, Optionen, Speichern.
6. [Monarch: Saved reports and more](https://www.monarch.com/saved-reports-and-more): Herstellerblog, 26.02.2025.
7. [Quicken Simplifi: Using reports](https://support.simplifi.quicken.com/en/articles/4592676-using-reports-in-quicken-simplifi): Reports, Compare, Speichern, Export.
8. [PocketSmith: The Income & Expense Statement](https://learn.pocketsmith.com/article/159-the-income-expense-statement): Nesting, Roll-up, gespeicherte Reports; nur als Suchauszug gelesen (Seite 404).
9. [PocketSmith: The Cashflow statement](https://learn.pocketsmith.com/article/1295-the-cashflow-statement): Monatsspalten, Drilldown, Abschaltung 30.11.2026.
10. [PocketSmith: Income & Expense report main areas](https://learn.pocketsmith.com/reports/6a6X8SseDBrzYELeJ73BE2/income--expense-report-main-areas/7EoDL98miknGYRZpqoSneT): Kopf, Spalten Budgeted/Actual/Difference.
11. [PocketSmith: Exporting and printing the Income & Expense report](https://learn.pocketsmith.com/article/1444-exporting-and-printing-the-income-expense-report): XLSX/CSV im Layout samt Vergleichsperioden, Druck.
12. [Lunch Money: Analyze / Query Tool](https://support.lunchmoney.app/finances/analyze): Tabelle, Gruppierung, Durchschnitt, Speichern, CSV.
13. [Copilot: Cash Flow tab overview](https://help.copilot.money/en/articles/9682232-cash-flow-tab-overview): Presets, Vorperiode, Drilldown.
14. [Banktivity 9: Income & Expense report](https://www.banktivity.com/content/help/v9/reports/income_expense.php): Diagramme, Vergleichsperiode, Detail-Report. Ältere Version.
15. [Actual Budget: Reports](https://actualbudget.org/docs/reports/): Dashboard, Kacheln, eingebaute Reports.
16. [Firefly III: How to read reports (Mirror)](https://firefly-iii-docs.pages.dev/how-to/firefly-iii/finances/reports): sechs Reports, Auswahl per URL. Offizielle Domain lieferte 403.
17. [mobiFlip: Outbank bekommt neue Auswertungen](https://www.mobiflip.de/?p=351505): Drilldown Kategorie bis Buchung (Suchauszug).
18. [appgefahren: MoneyMoney favorisierte Banking-App](https://www.appgefahren.de/moneymoney-ab-sofort-meine-favorisierte-banking-app-auf-dem-mac-272972.html): Diagramme, Export. 17.03.2020.
19. [ifun.de: MoneyMoney mit neuen Funktionen](https://www.ifun.de/moneymoney-mac-banking-app-mit-neuen-funktionen-163512): Monat/Quartal/Jahr (Suchauszug, Einzelquelle).
20. [GnuCash-Mailingliste: Multicolumn income expense statement by month](https://lists.gnucash.org/pipermail/gnucash-user/2026-June/120775.html): Juni 2026; dazu [Feedback 2018](https://lists.gnucash.org/pipermail/gnucash-user/2018-October/080292.html).
21. [YNAB Release Notes](https://youneedabudget.com/release-notes): Umbenennung zu Reflect, neues Aussehen Net Worth/Trends (Suchauszug, Datum unklar).
22. [YNAB What's New: Spending Breakdown on web](https://ynab.com/whats-new/spending-breakdown-reflecting-on-web): Umschalten Kategorie/Gruppe (Suchauszug).
23. [GitHub actualbudget/actual #1918](https://www.github.com/actualbudget/actual/issues/1918): Net-Tabelle ohne Einnahmen, Nutzerbericht.
24. [Lunch Money Feedback: Average calculated incorrectly](https://feedback.lunchmoney.app/query-tool/p/average-calculated-incorrectly-in-query-tool): Nutzerbericht.
25. [Lunch Money: Stats & Trends](https://lunchmoney.app/features/stats-trends/): Period Picker. Herstellerseite.
26. [Lunch Money Feedback: Comparisons to historical time frame](https://feedback.lunchmoney.app/query-tool/p/allow-comparisons-to-historical-time-frame): Wunsch, nicht gebaut.
27. [Monarch Help: Cash Flow](https://help.monarch.com/hc/en-us/articles/20504904768020-Cash-Flow) und [Using Reports](https://help.monarch.com/hc/en-us/articles/21846787088916-Using-Reports): nur Suchauszüge, Seiten lieferten 403.
28. [Simplifi Community: Show reports in summarized table format](https://community.simplifimoney.com/discussion/comment/31804): Nutzerwunsch Tabellenansicht.
29. [Tiller Community: Docs Monthly Analysis sheet](https://community.tiller.com/t/docs-monthly-analysis-sheet/1585): Suchauszug.
30. [Tiller Community: Docs Yearly Insights](https://community.tiller.com/t/docs-yearly-insights/371): Bedienelemente.
31. [Goodbudget Forum: Report income vs spend by envelope](https://forums.goodbudget.com/t/report-showing-income-vs-spend-by-envelope/3618) und [Goodbudget Blog 2016](https://goodbudget.com/blog/2016/11/reports-help-you-see-where-it-all-goes/): Suchauszüge, alt.
32. [MoneyMoney Hilfe](https://moneymoney.app/help/): Schalter „In Diagrammen anzeigen“.
33. [Outbank Helpdesk: Auswertung](https://help.outbankapp.com/de/auswertung): nur Artikeltitel.
34. [finanzwissen.de: Finanzguru Erfahrungen](https://finanzwissen.de/anbieter/finanzguru/erfahrungen/) und [test.de Haushaltsbuch-Apps](https://www.test.de/Haushaltsbuch-App-Test-5600647-5600651/): Suchauszüge, widersprüchlich.
35. [Toshl im App Store](https://apps.apple.com/us/app/id921590251): Herstellertext.
36. [maybe-finance/maybe-archive](https://github.com/maybe-finance/maybe-archive) und [we-promise/sure](https://github.com/we-promise/sure): Projektstatus.
37. [YNAB: How to Export Reflection Data](https://support.ynab.com/en_us/how-to-export-reflection-data-Bykou09.md): CSV/TSV, Dateien je Report.

## Open questions

- **Monarch**: Hilfeseiten lieferten 403. Ob es eine Tabelle mit Monatsspalten gibt und wie der Drilldown aussieht, ist nur aus
  Suchauszügen und Herstellerblog belegt.
- **PocketSmith**: Wie die Vergleichsperioden im Income & Expense Report die Cashflows-Tabelle ersetzen (Zahl der Perioden,
  Monatsspalten), war nicht belegbar.
- **YNAB**: Welche Zeitraum-Presets Income v Expense auf dem Web hat und ob es dort ein Diagramm gibt, sagt die Hilfeseite nicht;
  angenommen wurden die Presets aus Spending Breakdown [3].
- **Deutsche Apps** (MoneyMoney, Finanzguru, Outbank): keine offizielle Beschreibung der Auswertungen abrufbar; Angaben aus
  Presseartikeln und Suchauszügen.
- **EveryDollar, Toshl, Spendee, Maybe**: keine Primärquellen gefunden.
- **Leere Zustände**: in keiner Quelle beschrieben; Teil B (Muster) oder ein Blick in die Apps selbst.
