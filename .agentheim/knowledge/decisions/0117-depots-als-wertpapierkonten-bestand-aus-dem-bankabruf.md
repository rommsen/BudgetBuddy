---
id: ADR-0117
title: Depots als Wertpapierkonten im Kassenbuch, Bestand aus dem Bankabruf, Bewertung einmal im Monat als Buchung
scope: global
status: accepted
date: 2026-12-18
supersedes: []
superseded_by: []
amends: [0016, 0102, 0103, 0114]
related_tasks: [ledger-d3p7v, banking-import-vypb5, banking-import-g8j9q, ledger-fb961, ledger-r1w23, budgeting-wbvzn, ledger-zjh7n, banking-import-h6qw5, banking-import-rrvwj, ledger-nwd34, ledger-tfcyr, ledger-qj7tk, ledger-xk67j, banking-import-krjey, ledger-eaab1, ledger-qg85z]
related_adrs: [0016, 0083, 0102, 0103, 0114]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18, ing-fints-anbindung-2026-11-06]
---
# ADR-0117: Depots als Wertpapierkonten im Kassenbuch, Bestand aus dem Bankabruf, Bewertung einmal im Monat als Buchung

## Context
- ADR 0016 sieht ein Wertpapierkonto mit Budget-Geld vor (Stückzahl von Hand, Kursquelle in zwei Formen) und sagt
  „Depots als Vermögen sind kein Konto im Kassenbuch“ (Seed `wealth`).
- Seit dem 14.12.2026 läuft BB ohne YNAB. Das Kassenbuch-Konto des ING-Extra-Kontos weicht vom Bankstand genau um
  Stückzahl × Einstandskurs des Geldmarkt-ETF ab, weil der Kauf nie als Abgang gebucht wurde (Befund 2026-12-18).
- Depot-Sonde 2026-12-18: HKWPD liefert ohne TAN je Position ISIN, WKN, Name, Stückzahl (auch Bruchstücke), Kurs,
  Kurszeitpunkt (nur im rohen MT535, `:98C::PRIC`), Positionswert und Einstandskurs. Keine Wertpapierart, keine
  Depotumsätze (HKWDU bietet die ING nicht an).
- Research: Budget-Werkzeuge führen ein Depot als Konto mit Saldo und buchen die Wertänderung als Abgleich;
  Depot-Werkzeuge führen Positionen und berechnen den Marktwert. Für Budget-Geld und Vermögen im selben Depot gibt es
  kein Vorbild. Die Consorsbank verlangt beim FinTS-Log-in eine TAN.
- Roman hat am 2026-12-18 entschieden: alle vier Zwecke (Budget-Geld stimmt, Vermögen auf einen Blick, Positionen mit
  Gewinn, Verlauf), Ertrag des Geldmarkt-ETF wie Zinsen, zwei Konten, Kurse nur beim Abruf, Consors erst nach einer
  Sonde und bis dahin nicht in BB, Junior-Depots nicht in BB, Käufe als Übertrag mit frei wählbarer Kategorie,
  Bewertung einmal im Monat, Bewertungsregel bei Käufen wie in Punkt 5.

## Decision
1. **Konto: Art × Budget-Achse × Verknüpfung.** Arten: Bankkonto, Bar, Wertpapierkonto. Neu und orthogonal die
   Budget-Achse: im Budget oder außerhalb. Die Art „Wertpapierkonto mit Budget-Geld“ fällt weg. Depots als Vermögen
   sind Wertpapierkonten außerhalb des Budgets im Kassenbuch. Der Seed `wealth` entfällt.
2. **Depot** ist Zustand (ADR 0083): Bank, Depotnummer (nur maskiert angezeigt), Name. Ein Depot speist ein oder
   mehrere Wertpapierkonten, jedes Wertpapierkonto gehört zu genau einem Depot. Die **Positionszuordnung** ISIN→Konto
   ist Zustand am Depot, jede ISIN mit Bestand gehört zu genau einem Konto. Je Depot gibt es genau ein
   **Auffangkonto** außerhalb des Budgets; eine unbekannte ISIN landet dort mit der Marke „neu“, so fließt Vermögen nie
   unbemerkt ins Budget. Umhängen einer ISIN mit Bestand schreibt einen Übertrag zwischen den Konten in Höhe des
   letzten Positionswerts.
3. **ING-Direkt-Depot:** zwei BB-eigene Konten, „Geldmarkt-ETF“ (im Budget) und „Direkt-Depot“ (außerhalb,
   Auffangkonto). Die Junior-Depots kommen nicht in BB.
4. **Bestand aus dem Abruf.** `banking-import` holt HKWPD über einen eigenen Sidecar-Endpunkt `POST /v1/holdings`, der
   das rohe MT535 zurückgibt; BB liest es in F# (Muster CAMT, ADR 0102 Punkt 3). Im Abruflauf (ADR 0103) laufen erst
   die ING-Konten, dann die ING-Depots, dann Comdirect; das Depot wird nur nach einer im selben Lauf belegt gelungenen
   Anmeldung gefragt, scheitert es, gelten die Konten. Übergabe an `ledger` per Befehl nach dem Muster Bankstand.
   `ledger` speichert je Depot und Tag (Europe/Berlin) einen **Depotbestand** (Zustand, der jüngste Lauf des Tages
   ersetzt den des Tages) und behält alle Tage für den Verlauf. Die Summe der Positionswerte je Konto wird der
   **Bankstand** des Kontos (Nachtrag zu ADR 0114: Depot-Konten bekommen einen Bankvergleich).
5. **Bewertungsbuchung** (`ValuationRecorded`, Herkunft Bewertung, Actor `DepotFetch`) ist ein Ereignis mit Buchung;
   der Kontostand bleibt die Summe der Buchungen.
   - **Takt:** einmal im Monat, beim ersten Depotbestand eines Kalendermonats, dessen Kurszeitpunkt im neuen Monat
     liegt, und beim Glattziehen. Datum ist der Tag des Kurszeitpunkts. Kein Eintrag bei 0 Cent. Dazwischen zeigt die
     Depot-Ansicht den aktuellen Kurs, der Kontostand den Stand der letzten Bewertung, der Bankvergleich die Lücke.
   - **Betrag:** Marktwert minus Kontostand, wenn die Stückzahl seit der letzten Bewertung gleich ist oder seither ein
     zugeordneter Übertrag in passender Richtung im Konto liegt (Kauf hinein, Verkauf hinaus). Sonst nur der
     Kurseffekt (Stück der letzten Bewertung × Kurswechsel) und am Konto der Hinweis „Kauf oder Verkauf nicht
     zugeordnet“. So wird ein Kauf nie als Kursgewinn gebucht.
   - Die Payload trägt Marktwert, Kontostand davor, Abruf und je Position ISIN, Stück, Kurs und Kurszeitpunkt.
   - Im Budget-Konto wirkt die Buchung wie Zinsen: Einnahme nach „Zu verteilen“, ein Rückgang nimmt daraus, auch ins
     Minus. Außerhalb des Budgets hat sie keine Budget-Wirkung.
6. **Kurse nur aus dem Bankabruf.** Keine externe Kursquelle. Fällt der Abruf aus, bleibt der letzte Kurs mit seinem
   Kurszeitpunkt stehen. `StückzahlPflegen` und die Kursquelle in zwei Formen aus ADR 0016 entfallen.
7. **Einstand und Gewinn/Verlust** kommen aus HKWPD (Einstandskurs der Bank). Gewinn/Verlust = Stück × (Kurs −
   Einstandskurs) wird nur angezeigt, nie gebucht.
8. **Käufe, Verkäufe, Sparpläne** sind Überträge zwischen Extra-Konto und Depot-Konto. Ein BB-eigenes Konto wird
   Übertragsziel (Zielschlüssel ist die Kassenbuch-Konto-Id). Ein Übertrag aus dem Budget in ein Konto außerhalb ist
   im Budget eine Ausgabe mit frei wählbarer Kategorie; ein Übertrag von außerhalb ins Budget ist eine Einnahme nach
   „Zu verteilen“. Erkennt BB die Buchung nicht, ordnet Roman sie zu wie heute einen Übertrag.
9. **Glattziehen** ohne Neuaufsetzen und ohne gelöschte Ereignisse: ein Übertrag vom Extra-Konto ins Konto
   „Geldmarkt-ETF“ in Höhe des Einstands aus dem ersten Depotbestand, datiert auf den ersten Abruf; das Direkt-Depot
   beginnt mit einer Anfangsbuchung in Höhe seines Einstands ohne Budget-Wirkung; danach die erste Bewertung.
10. **Mehrere Banken:** Das Modell (Depot mit Bank) trägt sie. Für die Consorsbank wird nichts gebaut, bevor die Sonde
    zeigt, ob HKWPD angeboten wird und wie oft eine TAN nötig ist; bis dahin steht Consors nicht in BB. Eine zweite
    Bank im Sidecar kommt per Schlüssel, nie per URL, mit eigenem Egress-Host, dazu ein eigenes ADR.
11. ADR 0016, Nachtrag 2026-12-06 („BbOwned bekommt bis 2. Februar 2027 keine Instanz“) ist aufgehoben. Die Regel „ein
    BB-eigenes Konto wird nie gepusht“ bleibt.

## Consequences
### Positive
- Das Extra-Konto zeigt wieder den Bankstand, der Geldmarkt-ETF zählt mit Marktwert ins Budget.
- Vermögen und Verlauf entstehen ohne externen Dienst und ohne Kosten.
- Der Kontostand bleibt die Summe der Buchungen, auch für Depots.
- Zwölf Bewertungen im Jahr je Konto statt täglicher Cent-Buchungen in „Zu verteilen“.

### Negative
- Der Kontostand eines Depot-Kontos hängt bis zu einem Monat hinter dem Kurs, der Bankvergleich zeigt die Lücke.
- Neue Regel am Übertrag (Budget-Wirkung über die Budget-Achse).
- Je Lauf eine Anfrage mehr bei der ING; der MT535-Leser ist eigener Code.
- Bei einem nicht zugeordneten Kauf zeigt das Konto bis zur Zuordnung einen Hinweis.

### Neutral
- Die Wertpapierart führt BB nicht. Budget oder Vermögen entscheidet die Zuordnung je ISIN.

## Alternatives considered
- Eigener Context `wealth`: keine eigene Sprache, gleiche Quelle, gleicher Takt.
- Ein Konto je Depot mit gemischtem Budget-Anteil: bricht „ein Konto ist im Budget oder nicht“.
- Bestandswert minus Kontostand ohne Prüfung: bucht Käufe als Kursgewinn.
- Nur der Kurseffekt: Spread, Gebühren und realisierter Gewinn blieben als dauernde Abweichung stehen.
- Bewertung höchstens täglich: bis zu 250 Buchungen im Jahr je Konto, „Zu verteilen“ bewegt sich fast täglich.
- Externe Kursquelle (EODHD 19,99 € im Monat): Roman will sie nicht.
- Neuaufsetzen des Extra-Kontos: unnötig, die Abweichung ist erklärt.

## References
- Task `ledger-d3p7v` (Depots in BB modellieren), Bau-Tasks in `related_tasks`.
- `research/depots-neben-budget-2026-12-18.md`, `research/consors-depot-und-kursquellen-2026-12-18.md`.
- Nachträge im selben Zug (umgesetzt mit `ledger-d3p7v`): ADR 0016 (Punkt 1, 6, 11), ADR 0102 Punkt 2 (Endpunkt
  `/v1/holdings`), ADR 0103 (Reihenfolge Konten, Depots, Comdirect), ADR 0114 Punkt 1 (Depot-Konten mit Bankstand).

## Nachtrag 2026-12-19 (ADR 0118)
Punkt 8: der Zielschlüssel eines Übertrags ist die Kassenbuch-Konto-Id (ADR 0118); ein Übertrag auf ein BB-eigenes Konto geht nur ohne YNAB-Ziel. Ob ein Übertrag aus dem Budget in ein Konto außerhalb eine Kategorie bekommt und wie, ist offen (Roman 2026-12-19: später entscheiden, vermerkt in ledger-zjh7n).

## Nachtrag 2026-12-19, ein Konto je Budget-Papier (Roman)
Ersetzt Punkt 3 und schärft Punkt 2.

1. **Ein Konto je Budget-Papier.** Ein Wertpapierkonto im Budget hält genau eine ISIN. Budget-Geld in einem Papier ist
   damit ein eigenes Konto mit eigenem Stand, wie ein Tagesgeld. Das Auffangkonto außerhalb des Budgets hält beliebig
   viele ISIN (unverändert). „Geldmarkt-ETF“ ist das erste Budget-Konto des ING-Direkt-Depots, nicht das einzige.
2. **Neues Papier.** Eine unbekannte ISIN landet wie bisher im Auffangkonto mit der Marke „neu“. Roman ordnet sie ein:
   „Vermögen“ lässt sie im Auffangkonto und nimmt die Marke weg; „Neues Budget-Konto“ legt ein Wertpapierkonto im
   Budget für diese ISIN an (Name von Roman, vorbelegt mit dem Namen des Papiers) und hängt sie dorthin um. Umhängen
   mit Bestand schreibt wie in Punkt 2 einen Übertrag in Höhe des letzten Positionswerts; aus dem Auffangkonto ins
   Budget ist er eine Einnahme nach „Zu verteilen“ (budgeting-wbvzn).
3. **Zurück ins Vermögen.** Eine ISIN aus einem Budget-Konto kann zurück ins Auffangkonto (Übertrag wie oben, im Budget
   eine Ausgabe). Das Budget-Konto bleibt danach ohne Position bestehen und lässt sich schließen wie jedes Konto.
4. **Unverändert:** ein Konto ist im Budget oder außerhalb (Punkt 1), Zuordnung je ISIN (Punkt 2), Bewertung je Konto
   (Punkt 5), Glattziehen (Punkt 9).

Verworfen: ein Budget-Konto je Depot mit mehreren ISIN (Name passt nicht mehr, sobald ein zweites Papier dazukommt; der
Wert je Papier wäre nur in der Positionsliste zu sehen) und die Wahl „vorhandenes Budget-Konto oder neues“ im Dialog
(längerer Dialog für einen seltenen Fall).

## Nachtrag 2026-12-20, kein Übertrag über die Budget-Grenze (Roman)
Ersetzt Punkt 8, den Nachtrag vom 19.12. zu Punkt 8 und im Nachtrag „ein Konto je Budget-Papier“ die Sätze zum Umhängen
mit Bestand und Punkt 3 („Zurück ins Vermögen“). Grund: Umhängen einer Position mit Bestand ist ein seltener Fall, der
einen Übertrag über die Budget-Grenze mit eigener Kategorie-Frage braucht. So einfach wie möglich (Roman).

1. **Budget-Papier:** Geld zwischen einem Budget-Konto (Giro, Extra-Konto) und dem Konto eines Budget-Papiers
   (etwa „Geldmarkt-ETF“) ist ein normaler Übertrag zwischen zwei Budget-Konten, im Budget neutral (seit ledger-fb961).
2. **Kauf ins Vermögen** (Direkt-Depot, außerhalb des Budgets) ist auf dem Budget-Konto eine normale Ausgabe mit
   Kategorie (bei Roman „Depot“), ohne Übertrag. **Verkauf** ist dort eine normale Einnahme.
3. Ein Konto außerhalb des Budgets bekommt keinen Übertrag. Die Sperre „kein Übertrag über die Budget-Grenze“
   (`Validation.checkTransferTargetInLedger`, dc371651) bleibt dauerhaft. Die Budget-Regel aus budgeting-wbvzn bleibt im
   Code, greift aber nur, wenn ein gespiegeltes Konto außerhalb des Budgets einen Übertrag trägt.
4. **Neues Papier:** eine unbekannte ISIN kommt ins Auffangkonto mit der Marke „neu“. „Vermögen“ nimmt die Marke weg.
   „Neues Konto“ legt ein Wertpapierkonto im Budget für die ISIN an und ordnet sie ihm zu, ohne Buchung. Den Stand
   bekommt das Konto aus dem Kauf (Übertrag vom Budget-Konto, den Roman setzt) und aus der Bewertung. Ein Papier, das
   schon eingeordnet ist, wechselt das Konto nicht (kein Umhängen).
5. **Bewertung außerhalb des Budgets** (Ergänzung zu Punkt 5): Weil Käufe und Verkäufe dort nie als Übertrag ankommen,
   ist der Betrag immer Marktwert minus Kontostand, ohne Hinweis „Kauf oder Verkauf nicht zugeordnet“. Budget-Wirkung
   hat die Buchung dort weiter nicht. Im Budget-Konto gilt Punkt 5 unverändert.

## Nachtrag 2026-12-21, Bewertung geschärft (Roman, ledger-nwd34)
Schärft Punkt 5 und ersetzt in Punkt 9 die Anfangsbuchung des Direkt-Depots.

1. **Basis der Stückzahl:** „seit der letzten Bewertung“ in Punkt 5 heißt seit der letzten Bewertung mit vollem
   Ausgleich. Eine Bewertung, die nur den Kurseffekt gebucht hat, ist nie Basis; der Kurseffekt rechnet mit der
   Stückzahl der Basis. Sonst würde ein nicht zugeordneter Kauf im Folgemonat doch als Kursgewinn gebucht. Ein
   Übertrag zählt, wenn er nach der Basis-Bewertung gesetzt wurde (Ereignisreihenfolge, nicht Buchungsdatum).
2. **Takt:** ein Kalendermonat gilt erst als bewertet, wenn eine Bewertungsbuchung geschrieben ist. Ergibt ein Bestand
   0 Cent, rechnet der nächste Bestand im selben Monat neu. Damit entsteht die Bewertung „beim Glattziehen“ ohne
   eigenen Auslöser, und die erste Bewertung eines Kontos kommt mit dem ersten Bestand, in dem es gezählte Papiere hat.
3. **Papiere mit der Marke „neu“** zählen in der Bewertung nicht mit (weder Marktwert noch Stückzahl), bis Roman sie
   einordnet. So wird ein Budget-Papier nie erst im Auffangkonto bewertet und nach dem Einordnen wieder abgebucht. Der
   Bankstand zählt sie weiter (Bankvergleich zeigt die Lücke).
4. **Direkt-Depot:** die erste Bewertung des Auffangkontos bucht den ganzen Marktwert der eingeordneten Papiere, ohne
   Budget-Wirkung. Die Anfangsbuchung in Höhe des Einstands aus Punkt 9 entfällt. Ein Übertrag vom Extra-Konto ins
   Direkt-Depot ist nicht nötig: Käufe dorthin stehen als Ausgaben mit Kategorie auf dem Extra-Konto (Nachtrag
   2026-12-20), die Abweichung des Extra-Kontos ist allein der Einstand des Geldmarkt-ETF.
5. **Ändern:** eine Bewertungsbuchung behandeln die Befehle wie eine importierte Buchung: Betrag, Datum und Konto fest,
   Memo und Kategorie änderbar, löschbar. Eine gelöschte Bewertung zählt weder für den Takt noch als Basis.

## Nachtrag 2026-12-22, Übertrag ohne Stücke im Bestand (Roman, umgesetzt mit ledger-eaab1)
Ergänzt Punkt 5. Steht im Budget-Konto seit der Basis ein Übertrag, zu dem im Bestand noch keine Stücke dazugekommen (Kauf)
oder weggefallen (Verkauf) sind, bucht BB nur den Kurseffekt. Sonst ginge der Kaufbetrag als Verlust nach „Zu verteilen“, und
nach dem Eintreffen des Papiers holte ihn keine Bewertung zurück. Eine Bewertung mit Kurseffekt ist nie Basis (Nachtrag
2026-12-21 Punkt 1), deshalb gleicht die nächste volle Bewertung aus. Bei Überträgen in beide Richtungen bleibt es beim vollen
Ausgleich. Einen eigenen Hinweis am Konto gibt es nicht.

Verworfen: die Bewertung auslassen, bis die Stücke da sind (kommt das Papier nie, bliebe das Konto ohne Bewertung).

## Nachtrag 2026-12-31 (ADR 0126, zu Punkt 10)
Die Sonde ist gelaufen (`banking-import-krjey`): Consors liefert HKWPD, eine TAN beim ersten Login. Consors kommt als zweite Depot-Bank, ganz außerhalb
des Budgets.
