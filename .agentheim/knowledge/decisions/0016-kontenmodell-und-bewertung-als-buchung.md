---
id: 0016
title: Kontenmodell (Art x Verknüpfung), Bewertung als Buchung, Bar/Quick-Add und ETF-Konto in v1
scope: ledger
status: accepted
date: 2026-09-06
supersedes: []
superseded_by: []
related_tasks: [ledger-zm0zx, ledger-g6x1m]
related_research: []
---

# ADR 0016: Kontenmodell, Bewertung als Buchung, Bar/Quick-Add und ETF-Konto in v1

## Context
Das Kassenbuch soll alle Konten zeigen: Comdirect, Bar, ING-Konten (alle über den YNAB-
Spiegel) und das Wertpapierkonto mit Budget-Geld (Geldmarkt-ETF, ING-Depot), das YNAB
nicht automatisch bewerten kann (ADR 0012). Zwei offene Fragen aus der Vision waren zu
klären: ob Bar und Quick-Add ein Konto oder zwei sind, und wie der ETF in v1 geführt wird.
Depots als Vermögen sind kein Konto im Kassenbuch (künftiger Context `wealth`).

Für die zweite Frage wurde geprüft, was YNAB bei einer Saldo-Anpassung (Reconciliation
Balance Adjustment) auf einem Budget-Konto tatsächlich tut. YNAB-Support bestätigt: die
Anpassung fließt sowohl in den Kontostand als auch in Ready to Assign
(https://support.ynab.com/en_us/balance-adjustments-a-guide-rko4OwILs,
https://support.ynab.com/en_us/reconciling-accounts-a-guide-BJFE3fHys). Das ändert die
Entscheidung gegenüber dem ursprünglichen Architekten-Entwurf: ein manuelles YNAB-Konto
reicht für v1, ein BB-eigenes Konto ist nicht nötig.

## Decision
### Bar- und Quick-Add-Konto: eins
Es gibt genau ein Konto "Bar" im Kassenbuch. Quick Add ist kein Konto, sondern eine
**Herkunft** an der Buchung (Eingabeweg). In YNAB existiert dafür ein Konto Bargeld, auf
das `ynab_quickadd_account_id` (ADR 0004) zeigt. Die Vision-Zeile "heute in YNAB zwei
Konten" war ein Irrtum aus dem Brainstorm und wird korrigiert.

### ETF in v1: manuelles YNAB-Konto, kein BB-eigenes Konto
Roman legt in YNAB ein manuelles On-Budget-Konto "Geldmarkt-ETF" mit dem heutigen Wert
an (kein Bankanbindung nötig) und gleicht einmal im Monat auf Stückzahl mal Kurs ab. YNAB
erzeugt daraus eine Reconciliation Balance Adjustment, die Kontostand **und** Ready to
Assign anpasst (verifiziert, Quellen oben). Damit ist das Budget-Loch aus ADR 0012 ab dem
Folgemonat geschlossen, ohne Code und ohne BB-eigenes Konto, und YNABs Ready to Assign
(die Zahl, mit der Roman bis nach v2 budgetiert) bleibt richtig. Der ursprüngliche
Architekten-Entwurf (BB-eigenes ETF-Konto ab v1) hätte diese Zahl bis nach v2 falsch
gelassen, sein eigener "Negative"-Punkt.

Konsequenz: der ETF ist im Kassenbuch ein **gespiegeltes Konto wie jedes andere**, keine
Sonderbehandlung beim Spiegel-Import.

### Kontenmodell: Art x Verknüpfung
**Konto** trägt eine **Art** (Bankkonto | Bar | Wertpapierkonto mit Budget-Geld) und eine
**Verknüpfung** (YNAB-gespiegelt mit YnabAccountId | BB-eigen). Beide Achsen sind
orthogonal und bleiben Teil des Modells, auch wenn "BB-eigen" in v1 keine Instanz hat
(die einzige heute absehbare BB-eigene Kandidatin, der ETF, ist gespiegelt, siehe oben).
Ein **Wertpapierkonto** hält Papier (ISIN, Name) und Stückzahl; der Kontostand ist die
Summe seiner Buchungen, wie bei jedem Konto.

### Bewertung als spätere BB-geführte Fähigkeit
Bewertung (Stückzahl mal Kurs) ist in v1 **nicht** Sache von BB: der Abgleich läuft in
YNAB von Hand, wie oben beschrieben. Nach dem Muster aus ADR 0012 (Fähigkeiten wandern
einzeln von YNAB-geführt zu BB-geführt) ist eine spätere, BB-geführte Bewertung
**vorgesehen, nicht v1**: BB rechnet Stückzahl mal Kurs, schreibt dafür eine Buchung der
Art "Bewertungsänderung" ins Kassenbuch (Betrag = neuer Wert minus alter Wert, Herkunft:
Bewertung, mit Kurs, Datum, Quelle) analog zur Historie-Entscheidung aus ADR 0013
(ledger-fsz0a: `ValuationRecorded` als Ereignis im Kassenbuch), und pusht die Anpassung
nach YNAB. Damit bleibt die Regel "Kontostand = Summe der Buchungen" auch für Bewertung
gültig, ohne Sonderrechnung an der Anzeige.

Voraussetzung dieser späteren Fähigkeit ist eine **Kursquelle**: eine Schnittstelle mit
zwei Implementierungen, Eingabe von Hand (ein Feld pro Monat) und automatischer Abruf
(Kandidaten wie kostenfreie Kurs-APIs per ISIN sind zu verifizieren, Scraping ist
ausgeschlossen; fällt der Abruf aus, bleibt der letzte Kurs stehen und wird als veraltet
markiert). Die konkrete Quelle ist Gegenstand eines Folge-Spikes (Research), nicht dieser
Entscheidung.

Solange Bewertung nicht BB-geführt ist, ist Kurs-Eingabe von Hand **in YNAB** (Abgleich)
der v1-Boden.

### BB-eigene Konten allgemein
Ein BB-eigenes Konto wird nie nach YNAB gepusht; seine Buchungen tragen keine ImportId.
Diese Regel bleibt für den Fall bestehen, dass künftig eine BB-eigene Kontoinstanz entsteht.

## Consequences
### Positive
- Das ETF-Loch schließt sich in v1 ohne Code und ohne externe Abhängigkeit; YNABs Ready
  to Assign bleibt korrekt, solange Budgetieren in YNAB stattfindet.
- Ein Konto pro physischem/logischem Ort (Bar) statt zwei; die Herkunft Quick Add bleibt
  an der Buchung sichtbar, ohne ein zusätzliches Konto zu erzeugen.
- Das Kontomodell (Art x Verknüpfung) trägt eine spätere BB-geführte Bewertung, ohne dass
  v1 dafür etwas bauen muss.

### Negative
- Solange Bewertung YNAB-geführt bleibt, ist sie manuell: Roman muss den Abgleich einmal
  im Monat selbst anstoßen, sonst drift der Kontostand.
- Die spätere BB-geführte Bewertung hängt an einer Kursquelle, die noch nicht existiert;
  bis dahin bleibt ein Aufsatz offen.

### Neutral
- "BB-eigen" ist modelliert, hat aber in v1 keine Instanz. Das ändert sich erst, wenn eine
  Fähigkeit ein Konto braucht, das YNAB nicht abbilden kann.

## Alternatives considered
- **Bar und Quick-Add als zwei Konten**: abgelehnt, Quick Add ist ein Eingabeweg, kein
  Ort, an dem Geld liegt; zwei Konten für einen Ort hätten Bar-Bestand künstlich gespalten.
- **ETF als Tracking-Konto in YNAB und nur Anzeige in BB**: abgelehnt, Tracking-Konten
  zählen nicht ins Budget; das Loch bliebe.
- **Bewertung als berechneter Wert ohne Buchung**: abgelehnt, bricht die Regel "Kontostand
  = Summe der Buchungen" und die Historie.
- **Automatische Kursquelle als v1-Pflicht**: abgelehnt, keine Quelle ist ohne Prüfung
  robust; in v1 läuft der Abgleich ohnehin in YNAB, nicht in BB.
- **BB-eigenes ETF-Konto ab v1 (Architekten-Entwurf)**: abgelehnt, ein BB-eigenes Konto
  wird nie nach YNAB gepusht, also hätte YNABs Ready to Assign das ETF-Vermögen bis nach
  v2 (Budgetieren in BB) weiter falsch angezeigt, obwohl ein manuelles YNAB-Konto dasselbe
  Ziel (Budget-Loch schließen) ohne diesen Nachteil und ohne Code erreicht.

## References
- ADR 0012 (`0012-budgetbuddy-leads-ynab-projects.md`)
- ADR 0004 (`0004-manual-entries-no-importid-own-account.md`)
- ADR 0013 (ledger-fsz0a, Historie-Technik, `ValuationRecorded`)
- YNAB Support: https://support.ynab.com/en_us/balance-adjustments-a-guide-rko4OwILs
- YNAB Support: https://support.ynab.com/en_us/reconciling-accounts-a-guide-BJFE3fHys
- Task `ledger-zm0zx`

## Nachtrag 2026-12-06, Kontenwahl aus dem Kassenbuch (ADR 0111 Punkt 11)
Die Kontenwahl (Übertragsziele, Neue Buchung, ING-Kontenauswahl) liest `ledger_accounts` statt YNAB, der Spiegel schreibt die `transfer_payee_id` mit (ledger-a7k4t). `BbOwned` bekommt bis zum 2. Februar 2027 keine Instanz: neue Konten legt Roman in YNAB an, auch das ETF-Konto, der Spiegel bringt sie. Anlegen, Schließen (nur bei Saldo 0) und Wiedereröffnen eines Kontos in BB kommen nach Etappe 4 Punkt 4. Die Regel „ein BB-eigenes Konto wird nie gepusht“ bleibt.

### Nach dem Bau (ledger-a7k4t)

In der Kontenwahl gibt es keine Tracking-Konten: jedes gespiegelte Konto gilt dort als Budget-Konto (ADR 0107 Nachtrag Punkt 2), die Kontenwahl liest die On-Budget-Eigenschaft nicht mehr aus YNAB. Die Befehle zum Aufteilen und zum Betrag eines Übertrags prüfen sie weiter live (`IsTrackingAccount`). Ein BB-eigenes Konto steht nicht in der Kontenwahl, weil es keine YNAB-Konto-Id hat. Die Reihenfolge der Kontenwahl ist die von YNABs Kontenliste beim letzten Spiegel-Lauf (`ledger_accounts.ynab_position`); ein Konto, das dort fehlt, steht dahinter nach Name. Fehlt einem offenen Ziel die gespeicherte Übertrags-Payee, holt BB sie beim Setzen und Erfassen eines Übertrags einmal aus YNABs Payee-Liste. Jeder Spiegel-Lauf vergleicht YNABs Kontenliste mit `ledger_accounts` im Schatten (fehlt in BB, fehlt in YNAB, Name, geschlossen; Tabelle `ledger_account_comparisons`, eine Log-Zeile), ohne Anzeige.

## Nachtrag 2026-12-07 (ledger-g6x1m)
Ein Übertrag ist im Kassenbuch ein Paar gleichrangiger Buchungen in zwei Konten (ADR 0113). Die Gegenbuchung eines in BB
gesetzten Übertrags legt BB selbst im Kassenbuch-Konto des Ziels an (`TransferCounterpartAddedInBb`); das Ziel löst BB über
`ledger_accounts` auf (Konto mit `YnabMirrored` auf das Ziel). Ziel wechseln verschiebt die andere Seite in das Kassenbuch-Konto
des neuen Ziels (`TransferCounterpartMovedInBb`); eine Buchung wechselt damit erstmals durch eine Entscheidung in BB das Konto,
bisher nur durch eine Beobachtung aus YNAB. Ein BB-eigenes Konto ist weiter kein Übertragsziel.

## Nachtrag 2026-12-18 (ADR 0117, ledger-d3p7v)
ADR 0117 ersetzt Teile dieser Entscheidung:
- Kontenmodell: Arten Bankkonto, Bar, Wertpapierkonto; die Art „Wertpapierkonto mit Budget-Geld“ fällt weg. Neu und
  orthogonal die Budget-Achse (im Budget oder außerhalb, gebaut mit ledger-r1w23). Der Satz „Depots als Vermögen sind
  kein Konto im Kassenbuch“ gilt nicht mehr: Depots sind Wertpapierkonten außerhalb des Budgets, der Seed `wealth`
  entfällt.
- Bewertung: weiter als Buchung (`ValuationRecorded`), aber einmal im Monat aus dem Depotbestand des ING-Abrufs
  (HKWPD). Die Kursquelle in zwei Formen (Eingabe von Hand, Abruf per API) und das Pflegen der Stückzahl von Hand
  entfallen.
- Der Nachtrag vom 2026-12-06 („BbOwned bekommt bis 2. Februar 2027 keine Instanz“) ist aufgehoben. Die Regel „ein
  BB-eigenes Konto wird nie gepusht“ bleibt.
