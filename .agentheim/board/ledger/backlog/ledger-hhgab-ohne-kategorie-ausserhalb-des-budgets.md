---
id: ledger-hhgab
title: "Konto außerhalb des Budgets: keine Kategorien im Picker, und eine Buchung ohne Kategorie erscheint nicht gelb als offener Fall"
status: backlog
type: bug
context: ledger
created: 2026-12-21
completed:
depends_on: [design-system-001-styleguide]
blocks: [ledger-k4d2r]
tags: [kassenbuch, depot, kategorie]
related_adrs: [0117, 0048, 0087, 0055, 0058]
related_research: []
prior_art: [ledger-nwd34, ledger-qj7tk, ledger-zhcmq, ledger-pkrwd]
---

## Why
Die erste Bewertung des Direkt-Depots (Konto außerhalb des Budgets) steht im Detail mit „ohne Kategorie“ in Gelb, wie
ein offener Fall. Roman fragte am 21.12. „Aber ohne Kategorie?“. Fachlich ist das richtig: Buchungen außerhalb des
Budgets haben keine Kategorie und zählen nicht ins Unkategorisierte (ADR 0117). Die Anzeige sagt aber etwas anderes, und
sie kommt jeden Monat mit jeder Bewertung wieder. Dazu bietet der Picker im Detail dort alle Kategorien an.

## What
Eine Buchung auf einem Konto außerhalb des Budgets hat keine Kategorie, und kein Weg bietet eine an.

- **Anzeige (Entscheidung Roman 2026-12-21):** An der Stelle der Kategorie steht „außerhalb des Budgets“, leise in
  `text-muted` wie der Platzhalter „ohne Payee“ (ledger-pkrwd), nie Gelb. Das gilt in der Handy-Zeile, der PC-Tabelle,
  im Kopf des Details und in der Zusammenfassung der Auswahl „Nach Kategorie“ (eigene Zeile „außerhalb des Budgets“,
  nicht unter „ohne Kategorie“, nicht gelb).
- **Statt des Pickers (Entscheidung Roman 2026-12-21):** Im Detail bleibt das Feld „Kategorie“ stehen und zeigt
  „außerhalb des Budgets“ als Text ohne Klick, ohne Chevron, ohne Fokusziel. Gleiches Layout wie im Budget.
- **Keine Kategorie anbieten:** Picker im Detail und im Durchgehen, Split-Editor (kein „Aufteilen“, die Aktion fehlt),
  „Regel anlegen“ aus der Buchung, Menüeintrag „Nach <Kategorie> filtern“, Stapel „Kategorie setzen“ (überspringt die
  Buchung), „Neue Buchung“ mit gewähltem Konto außerhalb (das Feld „Kategorie“ zeigt den Text wie im Detail, kein
  Picker; beim Wechsel auf ein solches Konto fällt eine gewählte Kategorie weg, wie heute der Übertrag in
  `Capture.withAccount`).
- **Server:** lehnt eine Kategorie auf einem Konto außerhalb ab, nach dem Muster von `transferAccountNotBudgetText`
  (`src/Server/Validation.fs`, ledger-zhcmq): `setEntryCategory` mit `Some`, `setEntrySplits` und
  `setEntrySplitsWithAmount` mit einer Zeile mit Kategorie, `addLedgerBooking` mit Kategorie-Ziel. `setEntryCategory`
  mit `None` bleibt erlaubt (räumt eine alte Kategorie ab). `setEntryCategoryBatch` überspringt solche Buchungen mit
  eigenem Grund (neuer Fall in `CategorySkipReason`, Fixtures im selben Schritt). Beim Import setzt eine Regel auf einem
  Konto außerhalb keine Kategorie (die Buchung kommt ohne Kategorie an). Ein Satz, etwa „Ein Konto außerhalb des
  Budgets hat keine Kategorien.“
- **Bestand:** Trägt eine alte Buchung auf einem Konto außerhalb schon eine Kategorie, zeigt die Oberfläche trotzdem
  „außerhalb des Budgets“; das Budget rechnet sie heute schon nicht mit (ADR 0117). Keine Migration.

Eine Skizze braucht es nicht: kein neues Element, nur ein anderer Text in einer vorhandenen Rolle mit vorhandenem
Token. Styleguide-Gate gilt.

## Acceptance criteria
- [ ] Eine reine Funktion im Client entscheidet aus Buchung und Budget-Achse des Kontos (`State.accountOnBudget`), ob
      an der Stelle der Kategorie „außerhalb des Budgets“ steht; `isWithoutCategory` ist für eine Buchung auf einem
      Konto außerhalb `false`. Unter .NET getestet, Regressionstest vor dem Fix rot.
- [ ] Handy-Zeile, PC-Tabelle und Kopf des Details zeigen bei einer Buchung auf einem Konto außerhalb „außerhalb des
      Budgets“ in `text-muted` (12px wie die Listenrolle), nie `Tokens.Colors.attention`; auch wenn die Buchung eine
      alte Kategorie trägt.
- [ ] Die Zusammenfassung „Nach Kategorie“ führt solche Buchungen in einer Zeile „außerhalb des Budgets“, ohne gelbe
      Markierung; „ohne Kategorie“ zählt sie nicht.
- [ ] Im Detail ist das Feld „Kategorie“ bei einem Konto außerhalb ein Text ohne Klick: kein Button, kein Chevron, kein
      Tab-Stopp; ein Browser-Test `[flow:...]` oder `[tastatur]` belegt, dass sich kein Picker öffnet.
- [ ] Im Durchgehen, im Split-Editor (Aktion „Aufteilen“ fehlt), bei „Regel anlegen“ und im Menüeintrag „Nach
      <Kategorie> filtern“ gibt es auf einem Konto außerhalb keine Kategorie zur Wahl.
- [ ] „Neue Buchung“ mit einem Konto außerhalb zeigt im Feld „Kategorie“ den Text statt des Pickers; wechselt das Konto
      von im Budget nach außerhalb, fällt eine gewählte Kategorie weg (reine Funktion in `Capture`, getestet).
- [ ] Der Server lehnt `setEntryCategory` mit Kategorie, `setEntrySplits`/`setEntrySplitsWithAmount` mit einer
      Kategorie-Zeile und `addLedgerBooking` mit Kategorie-Ziel auf einem Konto außerhalb mit einem konkreten Satz ab,
      ohne Ereignis; `setEntryCategory` mit `None` geht. Handler-Tests und Zeilen in der Endpoint-Negativtabelle.
- [ ] `setEntryCategoryBatch` überspringt Buchungen auf Konten außerhalb mit eigenem `CategorySkipReason`; Test.
      Fable.Remoting-Fixtures in `scripts/*.test.mjs` mitgezogen.
- [ ] Eine Regel beim Import setzt auf einem Konto außerhalb keine Kategorie; Test in der Pipeline.
- [ ] Auf Konten im Budget bleibt alles unverändert: „ohne Kategorie“ gelb, Picker, Split, Regel; bestehende Tests
      grün.
- [ ] README ledger: Bullet **Konto** (Budget-Achse) oder **Budget-Grenze** nennt die Regel und den Wortlaut.
- [ ] Sichtbar wie „ohne Payee“, ruhig und nicht als offener Fall lesbar. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Gefunden beim Glattziehen von ledger-tfcyr (21.12.2026, Screenshot der Bewertung des ING Depot am Handy).
Farbe laut ADR 0087 Punkt 3 (Gelb nur für offene Fälle). Präzedenz für Client und Server: Übertrag über die
Budget-Grenze (`entryOffersTransfer` in `src/Client/Components/Ledger/View.fs`, `checkTransferTargetInLedger` in
`src/Server/Validation.fs`). Stellen im Client: `categoryLabel`, `isWithoutCategory`, `categoryClassName`,
`categoryMenuLabel`, `summaryCategoryKey`, `capturePickerProps` in `View.fs`. Ob es in der Produktion schon
Buchungen außerhalb mit Kategorie gibt, liest der Conductor vor dem Deploy lesend nach; die Anzeige deckt den Fall ab.
