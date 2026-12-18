---
id: ADR-0114
title: Bankstand beim Abruf holen und im Kassenbuch mit dem von der Bank bestätigten Saldo vergleichen
scope: ledger
status: accepted
date: 2026-12-09
related_tasks: [banking-import-xg30v, banking-import-hgnck, ledger-bvw57, ledger-j7ke3]
related_adrs: ["0106", "0083", "0050", "0032", "0102", "0103"]
---

# ADR-0114: Bankstand beim Abruf und Vergleich im Kassenbuch

## Context
Etappe 4 Punkt 5. ADR 0106 Punkt 4: Einen eigenen Abgleich-Schritt baut BB nicht, der Vergleich von Kontostand und
Bankstand reicht. Bestandsaufnahme 2026-12-09: BB holt bei keiner Bank einen Saldo. Comdirect liest nur Umsätze
(`ComdirectClient.getTransactionsPage`), der ING-Sidecar nur CAMT-Auszüge (`bank.py`, `statements`). Die ING bietet HKSAL
laut UPD an. `Reconciled` setzt nur YNAB; in BB sperrt es Verwerfen, Löschen, Aufteilen und Betrag ändern.

Comdirect- und ING-Importe kommen in BB als `Uncleared` herein (`Events.fs`, „Immer `Uncleared` beim Schreiben“). Erst
Romans „Geprüft“ setzt `cleared` (ADR 0050, `reviewMarkTarget`). In BB heißt `cleared` also „von Roman durchgesehen“, in
YNAB heißt es „von der Bank bestätigt“.

## Decision (Roman, 2026-12-09)
1. **Bankstand nur beim Abruf.** Comdirect (Girokonto) und ING (Importkonten, Girokonto und Tagesgeld) liefern beim Abruf
   ihren Saldo mit. Konten ohne Schnittstelle (Tagesgeld Consors, Depot, Kreditkarte, Bar) bekommen keinen Bankstand und
   keinen Vergleich. Keine Eingabe von Hand.
2. **Bankstand ist Zustand** (ADR 0083): eine Beobachtung, keine Geldbewegung. Je Kassenbuch-Konto gilt der zuletzt
   beobachtete Stand mit dem Zeitpunkt des Abrufs. Banking-import übergibt ihn per Befehl ans Kassenbuch, wie eine Buchung.
   Scheitert der Saldoabruf, scheitert der Abruf nicht; der alte Stand bleibt mit seinem Zeitpunkt stehen.
3. **Verglichen wird der von der Bank bestätigte Saldo.** Er umfasst jede zählende Buchung des Kontos, die aus einem
   Bankimport stammt (Verknüpfung `comdirect`, `ing` oder `importid`) oder `Cleared`/`Reconciled` ist. Der Rest heißt
   „noch nicht bei der Bank“. Bestätigt plus noch nicht bei der Bank ergibt den Kontostand. Die Differenz ist Bankstand
   minus bestätigter Saldo.
4. **`Reconciled` bleibt.** Die vier Sperren gelten weiter für den Altbestand. Ohne YNAB wird keine Buchung neu
   abgeglichen; BB baut keinen Abgleich-Schritt und setzt `Reconciled` nie.
5. **Ort:** Kassenbuch bei gewähltem Konto im Kopf, am PC zusätzlich an der Kontozeile der Seitenleiste. Form nach einer
   Skizze, die Roman freigibt.

## Consequences
### Positive
- Eine Differenz bedeutet: Die Bank hat etwas anderes als BB. Ungeprüfte Importe erzeugen keine.
- Keine Eingabe, kein neuer Arbeitsschritt; der Vergleich steht nach jedem Abruf.
### Negative
- Konten ohne Schnittstelle haben keinen Vergleich. Consors-Tagesgeld und Depot prüft Roman weiter im Online-Banking.
- Eine in BB erfasste Buchung, die die Bank schon gebucht hat, aber deren Import BB als Duplikat zusammenlegt, zählt erst
  nach dem Zusammenlegen als bestätigt. Bis dahin steht sie unter „noch nicht bei der Bank“.
- Der Kreditkarten-Saldo käme laut Research (`comdirect-kreditkarten-transaktionen-2026-08-04`) eventuell über
  `reports/participants/user/v1/allbalances`; ungeprüft, nicht Teil dieser Entscheidung.

## Nachtrag (ledger-bvw57, 2026-12-09)
Beim Bau von Punkt 3 hat sich gezeigt, dass eine Verknüpfung `importid` nicht nur an Bankimporten steht: Jede in BB
erfasste Barbuchung trägt `BB:<EntryId>`, dazu jede gespiegelte YNAB-Buchung mit `import_id` und die Ersatz-`import_id`s
(`Ledger.Domain.linksFrom`). Bestätigt ist deshalb nur eine Buchung mit Verknüpfung `comdirect` oder `ing` oder mit
`Cleared`/`Reconciled`; eine `importid` allein zählt nicht. Comdirect- und ING-Importe tragen immer ihre eigene
Verknüpfung. Folge: Eine alte Bankbuchung, die vor dem BB-Import nur über YNAB kam, zählt als bestätigt, wenn sie in YNAB
`Cleared` oder `Reconciled` ist. Die Task erlaubte diese Einengung ausdrücklich; Roman sieht sie in der Prüfliste.

## Nachtrag 2026-12-18 (ADR 0117): Depot-Konten mit Bankstand (zu Punkt 1)
Für Wertpapierkonten ist der Bankstand die Summe der Positionswerte des jüngsten Depotbestands, der auf das Konto
entfällt. Damit zeigt der Bankvergleich auch Depot-Konten; zwischen zwei monatlichen Bewertungen zeigt er die Lücke
zum Kurswert. Gebaut wird das mit banking-import-rrvwj.
