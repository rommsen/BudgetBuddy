---
id: 0106
title: YNAB endet am 2. Februar 2027; Etappe 4 „Ohne YNAB“ mit Termin, Umfang und Regel für die Reihenfolge
scope: global
status: accepted
date: 2026-12-04
supersedes: []
superseded_by: []
related_tasks: [ledger-nb4tv, ynab-sync-c7aag]
related_adrs: [0012, 0016, 0021, 0063, 0084, 0086, 0088, 0091, 0093, 0101]
related_research: []
---

# ADR 0106: YNAB endet am 2. Februar 2027, Etappe 4 „Ohne YNAB“

## Context
Roman hat das YNAB-Abo am 2026-12-04 gekündigt. Die Kontoseite bei YNAB nennt den 2. Februar 2027 als ersten Tag
ohne Zugang, letzter Tag ist der 1. Februar. Bis dahin lässt sich das Abo dort wieder aufnehmen.

Bisher hatte das Abschalten kein Datum: ADR 0012 Punkt 5 nannte es eine Option, ADR 0063 Punkt 4 eine Richtung, die
Vision führte „YNAB abschalten an einem Datum“ als Non-Goal. ADR 0086 Punkt 1 ließ YNAB als Spiegel und Ort für
Reports stehen.

Die Bestandsaufnahme vom selben Tag zeigt, was heute ohne YNAB nicht läuft:

- Vortrag und Zu verteilen kommen aus dem YNAB-Stand (ADR 0101 Punkt 3 und 4). Jeder Budget-Befehl liest zuerst den
  Monat aus YNAB und endet ohne ihn mit einem Fehler (ADR 0084 Punkt 3). Ein neuer Monat beginnt mit einer Übernahme
  aus YNAB.
- Kategorien, Gruppen und Payees kommen aus YNAB (ADR 0088 Punkt 1). Jedes Konto ist YNAB-gespiegelt, ein BB-eigenes
  gibt es nicht (ADR 0016).
- Ein Abruf bucht nichts, wenn das Lesen der YNAB-Buchungen scheitert (ADR 0093 Punkt 8).
- Die Schreibwege pushen nach dem Kassenbuch zu YNAB (ADR 0021). Das Verwerfen einer Erfassung geht zuerst zu YNAB
  (ADR 0091). Die Gegenbuchung eines Übertrags legt YNAB an. Bob liest die Kategorien aus YNAB.
- Abgleich, ETF-Bewertung und Reports laufen in YNAB.

Ob die YNAB-API nach dem Ende noch antwortet, ist nicht geprüft. Geplant wird so, als scheitere ab dem 2. Februar
jeder Aufruf.

## Decision
1. **Termin (Roman).** Ab dem 2. Februar 2027 läuft BB ohne YNAB. Das ändert ADR 0012 Punkt 5, ADR 0063 Punkt 4 und
   den zweiten Satz von ADR 0086 Punkt 1 und streicht das Non-Goal „YNAB abschalten an einem Datum“ der Vision.
2. **Etappe 4 · Ohne YNAB** steht im Fahrplan mit sieben Punkten:
   1. Vortrag und Zu verteilen selbst rechnen, parallel zu YNAB und mit sichtbarer Abweichung.
   2. Stammdaten in BB führen: Kategorien, Gruppen, Payees, Konten.
   3. Import ohne YNAB-Abgleich, Duplikatprüfung allein gegen das Kassenbuch.
   4. Schreibwege ohne YNAB, samt Übertrag mit eigener Gegenbuchung und Bob.
   5. Abgleich und ETF, im Umfang von Punkt 4 dieser Entscheidung.
   6. Ein Report.
   7. Abschalten: Schalter „ohne YNAB“, Probelauf, Export, Rückbau.
3. **Regel für die Reihenfolge (Vorschlag des Conductors, Roman bestätigt je Punkt beim Verfeinern).** Was YNAB als
   Vergleich braucht, kommt zuerst, solange YNAB rechnet. Was YNAB nur abschaltet, kommt zuletzt. Punkt 1 steht
   deshalb vorn und muss vor dem 31.12.2026 laufen: Ein Vortrag zeigt sich erst am Monatswechsel, und bis zum Termin
   gibt es den 1. Januar mit einem Monat zum Nachbessern und den 1. Februar mit einem Tag. Die Duplikatprüfung aus
   Punkt 3 kann im Schatten mitlaufen und melden, wo YNAB anders urteilt.
4. **Umfang bis zum Termin (Roman).**
   - **Reports:** genau einer, „Ausgaben je Kategorie und Monat“. Gewählte Kategorien als Zeilen, Monate als Spalten,
     Summe je Kategorie, Summe je Monat, Gesamtsumme; Zeitraum letzte 3, 6 oder 12 Monate, letztes Jahr oder frei.
     Die Aufteilung der Ausgaben als Anteile kommt erst, wenn sie fehlt. Vermögen über die Zeit gehört zur
     Depot-Vermögenssicht.
   - **Abgleich:** kein eigener Schritt in BB. Der Vergleich von Kontostand und Bankstand reicht.
   - **ETF:** Die Bewertung braucht Roman bis zum Termin nicht. Das ETF-Konto bleibt ein Konto im Kassenbuch.
   - **Kreditkarten und geplante Buchungen:** gibt es in Romans YNAB nicht, BB baut dafür nichts.
5. **Rückweg und Abschluss.** Bis zum 1. Februar bleibt die Wiederaufnahme des Abos der Rückweg. Der Probelauf mit
   dem Schalter „ohne YNAB“ liegt deshalb im Januar. Am 1. Februar, nach dem Monatswechsel, beobachtet BB den Februar
   ein letztes Mal, der Spiegel läuft ein letztes Mal voll, und Roman exportiert aus YNAB.
6. **Zeilen statt Tickets** gilt weiter (ADR 0086 Punkt 6): Verfeinert wird nur der nächste Punkt der Etappe.

## Consequences
### Positive
- Der Termin ordnet die Arbeit. Bis zum 2. Februar zählt, was YNAB ersetzt.
- Ohne Kreditkartenkonto braucht die eigene Rechnung keine Kreditkarten-Regeln. ADR 0101 nannte sie als einen Grund,
  Vortrag und Zu verteilen noch nicht selbst zu rechnen.
- Nach dem Termin entfallen Spiegel, Echo, Rückschreibung, die Hinweise „noch nicht in YNAB“ und der Context
  `ynab-sync`. `ynab-sync-c7aag` (YNABs Payee-Zuordnung überschreibt Importe) erledigt sich.

### Negative
- Die Parallelrechnung hat wenig Zeit: ein Monatswechsel mit Zeit zum Nachbessern.
- Nach dem Termin gibt es keinen Vergleichswert mehr. Eine Abweichung lässt sich dann nur noch aus BBs eigener
  Historie erklären.
- Budget-Stufe 3 und der Rest von Etappe 3 konkurrieren bis zum Termin mit Etappe 4 um Zeit.

### Neutral
- Die ETF-Bewertung (`ledger-nb4tv`) bleibt hinter dem Termin.
- Die Sätze der Vision, die YNAB als Spiegel, Fallback oder Ort für Reports nennen, gelten bis zum Termin.

## Alternatives considered
- **Das Abo wieder aufnehmen, bis BB alles führt.** Bleibt bis zum 1. Februar als Rückweg, ist aber nicht der Plan.
- **Erst abschalten, dann Lücken schließen.** Verworfen: Ohne YNAB lässt sich die eigene Rechnung von Vortrag und Zu
  verteilen nicht prüfen, und der Import bucht nichts.
- **Mit den Stammdaten beginnen.** Verworfen: Sie brauchen YNAB nicht als Vergleich und können nach Punkt 1 kommen.

## Nachtrag 2026-12-19 (ADR 0119)
Punkt 5 entfällt bis auf den Rückweg, den es seit dem Schalter „Ohne YNAB weiter“ (2026-12-14) nicht mehr gibt: kein Beobachten am 1. Februar, kein letzter voller Spiegel-Lauf, kein Export aus YNAB (Roman braucht die Notizen nicht). YNAB wird aus dem Code entfernt (ADR 0119).
