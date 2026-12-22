---
id: ledger-hhgab
title: "Konto außerhalb des Budgets: keine Kategorien im Picker, und eine Buchung ohne Kategorie erscheint nicht gelb als offener Fall"
status: done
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

## Verifier note (iteration 1)
VERDICT: FAIL (Gate VERIFY: PASS, dotnet 6759, node 542; Sweeps 63/63)

REASONS:
- **Zusammenfassung der Auswahl ist nicht gedämpft.** `## What` verlangt „außerhalb des Budgets“ leise in `text-muted`, auch
  in „Nach Kategorie“. `src/Client/DesignSystem/MultiSelect.fs:451` kennt nur `Missing` (attention) oder `textPrimary`; die
  Zeile steht hell wie eine echte Kategorie. Das OUTCOME nennt es nicht, der Test prüft die Farbe nicht.
- **README-Satz stimmt nicht** (NEU-Text zu „Konto“): 12 px gilt nur für Handy-Zeile und PC-Tabelle. Detail 14 px,
  Durchgehen und „Neue Buchung“ 16 px am Handy und 14 px ab `md`, „Neueste Buchungen“ und Zusammenfassung 13 px.
- **Größe im Detail** (14 px statt 12 px aus Kriterium 2) ist im OUTCOME nicht als Abweichung genannt.

SUGGESTED_FIX: Der Zeile in der Zusammenfassung einen gedämpften Ton geben (Ton statt nur `Missing: bool` in `SummaryLine`
und `SelectionCategoryLine`), Test vor dem Fix rot, neues `pc-auswahl.png`. Im NEU-Text die 12 px auf Handy-Zeile und
PC-Tabelle beschränken, die 14 px im Detail als Abweichung mit Grund nennen. Danach `check:readme-delta` und volles Gate.
ITERATION_HINT: likely-fixable

Conductor: Die 14 px im Detail bleiben. „Gleiches Layout wie im Budget“ geht vor, die 12 px meinen die Listenrolle.

## Outcome

Eine Buchung auf einem Konto außerhalb des Budgets zeigt in BB keine Kategorie mehr und bietet keine zur Wahl an.
`./verify.sh` endet mit `VERIFY: PASS` (6759 .NET-Tests, 542 Tests in `test:scripts`). Die Sweeps habe ich nicht laufen lassen.

**Client.** `entryOutsideBudget` (`src/Client/Components/Ledger/Types.fs`) entscheidet aus der Buchung und
`accountOnBudget`; `accountOnBudget` ist dafür von `State.fs` nach `Types.fs` umgezogen. Handy-Zeile, PC-Tabelle, Detail,
Durchgehen, „Neue Buchung“, „Nach Kategorie“ der Auswahl und „Neueste Buchungen“ der Übersicht zeigen „außerhalb des
Budgets“ in `text-muted`: Handy-Zeile und PC-Tabelle 12 px, „Nach Kategorie“ und „Neueste Buchungen“ 13 px, Detail
14 px, Durchgehen und „Neue Buchung“ 16 px am Handy und 14 px ab 768 px. „Nach Kategorie“ gibt es nur im Panel am PC, der
Name der Zeile steht dort im Ton `MultiSelect.SummaryTone` (Iteration 2, auch auf `/styleguide` und im Styleguide §7.7).
Auf der Duplikat-Karte steht der Text in der Zeile der vorhandenen Buchung, in deren Farbe `text-secondary`.
Im Detail ist das Feld nur Text; „Aufteilen“, „Regel anlegen“ und „alle zeigen“ an der Kategorie fehlen. `update` schickt auf keinem dieser Wege eine Kategorie. In „Neue Buchung“ räumt
`Capture.withAccount` ein gewähltes Ziel ab. Zuletzt-Chip und Payee setzen dort keine Kategorie.

**Server.** „Ein Konto außerhalb des Budgets hat keine Kategorien.“ (`Validation.categoryAccountNotBudgetText`) bei
`setEntryCategory` mit Kategorie, `setEntrySplits`, `setEntrySplitsWithAmount` und `addLedgerBooking`, jeweils ohne
Ereignis. `None` räumt eine alte Kategorie ab. `setEntryCategoryBatch` überspringt mit `SkipOutsideBudget`.
`pushBankImports` lässt dort die Kategorisierungs-Ereignisse weg.

**Rot vor dem Fix.** Die Tests entstanden nach dem Code. Der Nachweis ist eine Gegenprobe: die Prüfungen in Client und
Server stillgelegt, dann waren 21 Tests rot, mit dem Fix alle grün. Darunter alle sieben Fälle der Ansicht in
`LedgerOutsideBudgetTests` (der Bug selbst: „Liste und Tabelle zeigen „außerhalb des Budgets“ in text-muted, nie Gelb“),
die Handler-Tests, vier Zeilen der Endpoint-Negativtabelle und der Import-Test in `BankImportTests`. Der Test zu Bobs Konto
und der Browser-Test `[tastatur]` in `scripts/ledger-outside-budget.test.mjs` waren nicht Teil der Gegenprobe. Die
Farbe in „Nach Kategorie“ (Iteration 2): der Test „die Zusammenfassung führt sie in einer Zeile in text-muted“ ist mit
stillgelegter Zuordnung des Tons rot, mit ihr grün. Der Browser-Test prüft im selben Lauf das Gegenstück im Budget (Tab
hält im Feld, Klick öffnet den Picker).

**Bilder** in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-hhgab-shots/`: `handy-liste.png`,
`handy-detail.png`, `handy-durchgehen.png`, `handy-neue-buchung.png` (412 px), `pc-liste.png`, `pc-detail.png`,
`pc-auswahl.png` (1440 px). Daten erfunden.

### Abweichung von Kriterium 2
Im Detail steht „außerhalb des Budgets“ in 14 px, nicht in 12 px. Grund: das Feld behält dasselbe Layout wie im Budget,
dort sind Kategorie und Payee 14 px. Die 12 px meinen die Listenrolle und gelten in Handy-Zeile und PC-Tabelle.

### Entscheidungen
- **Übertrag und Aufteilung außerhalb:** vorher „Übertrag → Konto“ bzw. „Aufgeteilt“ mit Zeilen, jetzt auch „außerhalb des
  Budgets“, ohne die Karte der Split-Zeilen. Grund: das Kriterium gilt für jede Buchung auf so einem Konto, die Zeilen
  nennen Kategorien. Payee und Historie zeigen den Übertrag und die Aufteilung weiter. Die Kategorie-Zeile bietet dort auch
  das Aufheben eines alten Übertrags nicht mehr an.
- **Durchgehen:** „Passt, weiter“ ist frei. Vorher stand dort „Erst Kategorie wählen“, die Buchung wäre nie prüfbar gewesen.
- **Knopfzeile im Detail:** ohne „Aufteilen“ steht Lena über die ganze Breite.
- **Betrag einer alten Aufteilung außerhalb:** gesperrt mit „Aufgeteilt und außerhalb des Budgets, der Betrag lässt sich
  nicht ändern“. Grund: der Weg führt durch den Split-Editor mit Kategorien.
- **Neuer DS-Baustein `Input.staticField`:** das Auswahlfeld ohne Knopf und Pfeil für „Neue Buchung“ und Durchgehen, im
  Styleguide und auf `/styleguide` ergänzt.
- **Stapel mit „Ohne Kategorie“ als Ziel:** überspringt solche Buchungen auch.
- **Ergebnis des Abrufs:** Buchungen auf einem Konto außerhalb zählen als neu, aber weder als kategorisiert noch als
  „ohne Kategorie“.
- **Bob:** steht das Quick-Add-Konto außerhalb, lehnt die Vorschau ab, weil Bobs Buchung immer eine Kategorie trägt. Seine
  Grenzen sind unverändert.

### Weitere Schreibwege
- Import und Bob: heute kein Fall, wählbar sind nur gespiegelte Konten, laut README alle im Budget. Trotzdem abgedeckt.
- Übertrag aufheben mit Kategorie: läuft über `setEntryCategory`, also abgedeckt.
- Rückgängig einer Kategorie oder Aufteilung: außerhalb entsteht keine Änderung mehr, die es zurücknähme. Schickt ein alter
  Client es doch, steht der Satz des Servers in der Fehlermeldung.
- Verbindung zweier Überträge lösen gibt der anderen Seite ihre alte Kategorie zurück: trifft kein Konto außerhalb, weil
  kein Übertrag über die Grenze geht.
- Gelöschte Buchung wiederherstellen: holt den alten Stand zurück, auch eine alte Kategorie. Die Anzeige deckt das ab.
- Bewertung: trägt außerhalb schon heute keine Kategorie.

`CategorySkipReason` kommt in keiner Fixture in `scripts/*.test.mjs` vor, dort war nichts nachzuziehen. Der Flow-Test
`uebertrag-bb-konto` ist an das Textfeld angepasst.

### README
Weiteres Delta für banking-import:
`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-hhgab.delta-banking-import.iter-2.json` (Exit 0).
Ledger: `check:readme-delta` mit `--hand` endet mit Exit 0, 24 Paare. Die großen Bullets stehen als Handänderungen, damit
dieser Block lesbar bleibt.

„Ganz nachlesen“ ist mit diesem Delta leer. Aus einem Lauf mit allen Bullets als Delta nachgelesen: *BuchungÜbernehmen*,
*KategorieÄndern*, *SplitSetzen*, *BuchungErfassen* nachgezogen; *KontoBewerten*, *BetragSetzen*, *BuchungÜbernehmen
(Bank-Import)*, *DepotEinrichten*, `ValuationRecorded` passt; `EntryHeldAsPossibleDuplicate`,
`EntryDetailsChangeObservedInYnab`, `EntryImportedFromIng` passt (die Änderung berührt ihre Felder nicht).

- ALT: Kontostand und Bankvergleich rechnen für beide Seiten der Achse gleich.
  NEU: **Keine Kategorien außerhalb** (ledger-hhgab): eine Buchung auf einem Konto außerhalb des Budgets hat keine Kategorie, an ihr und in „Neue Buchung“ gibt es keine zur Wahl. An der Stelle der Kategorie steht „außerhalb des Budgets“ (`outsideBudgetText`), nie Gelb, in `text-muted`: in Handy-Zeile und PC-Tabelle 12 px, in der **Zusammenfassung der Auswahl** und in „Neueste Buchungen“ der Übersicht 13 px, im Detail 14 px, im **Durchgehen** und in „Neue Buchung“ 16 px am Handy und 14 px ab 768 px (auf der Duplikat-Karte in der Zeile der vorhandenen Buchung 12 px in deren Farbe `text-secondary`), auch bei einer alten Kategorie, einer Aufteilung oder einem Übertrag; entschieden von `Components.Ledger.Types.entryOutsideBudget` aus der Buchung und `accountOnBudget` (solange die Kontenliste nicht geladen ist, zählt jedes Konto als im Budget). Der Server lehnt eine Kategorie dort mit „Ein Konto außerhalb des Budgets hat keine Kategorien.“ ab (`Validation.categoryAccountNotBudgetText`, *KategorieÄndern*, *SplitSetzen*, *BuchungErfassen*), „Kategorie setzen“ für eine Auswahl überspringt die Buchung (*KategorieFürAuswahlSetzen*), und ein Import setzt dort keine (**Import-Kandidat**, heute kein Fall). Kontostand und Bankvergleich rechnen für beide Seiten der Achse gleich.
- ALT: Memo und Kategorie ändern sich, löschen geht.
  NEU: das Memo ändert sich, im Budget-Konto auch die Kategorie (außerhalb hat sie keine, **Konto**, ledger-hhgab), löschen geht.
- ALT: Eine Split-Buchung mit teilweiser Lücke ist bewusst kein Treffer.
  NEU: Eine Split-Buchung mit teilweiser Lücke ist bewusst kein Treffer. Filter und Anzahl sehen die Budget-Achse nicht: eine Buchung ohne Ziel auf einem Konto außerhalb des Budgets ist ein Treffer, ihre Zeile zeigt „außerhalb des Budgets“ (ledger-hhgab).
- ALT: „alle zeigen“ setzt den Kategorie-Filter), bei einem Split die Split-Zeilen in einer Karte darunter,
  NEU: „alle zeigen“ setzt den Kategorie-Filter; auf einem Konto außerhalb des Budgets nur der gedämpfte Text „außerhalb des Budgets“ ohne Klick, Pfeil und „alle zeigen“, `detailCategoryText`, ledger-hhgab), bei einem Split im Budget die Split-Zeilen in einer Karte darunter,
- ALT: neuer Tab, ohne Treffer keine Zeile, die Liste zeigt nie einen Link) und „Regel anlegen“.
  NEU: neuer Tab, ohne Treffer keine Zeile, die Liste zeigt nie einen Link) und „Regel anlegen“ (nur im Budget).
- ALT: gesperrte Knöpfe nennen ihren Grund darunter. Feld Split
  NEU: gesperrte Knöpfe nennen ihren Grund darunter. Auf einem Konto außerhalb des Budgets fehlt der linke Knopf, Lena steht über die ganze Breite (ledger-hhgab). Feld Split
- ALT: Ein Übertrag zwischen Budget-Konten ist seit ledger-qvjvs änderbar:
  NEU: Auf einem Konto außerhalb des Budgets gibt es weder Pfeil noch Picker, das Feld ist nur Text (`categoryChangeable`, ledger-hhgab). Ein Übertrag zwischen Budget-Konten ist seit ledger-qvjvs änderbar:
- ALT: kein Konto gilt als Tracking-Konto.
  NEU: kein Konto gilt als Tracking-Konto. Eine Zeile mit Kategorie auf einem Konto außerhalb des Budgets lehnen sie ohne Ereignis ab („Ein Konto außerhalb des Budgets hat keine Kategorien.“, ledger-hhgab).
- ALT: öffnet denselben Editor (`OpenSplitEditor`).
  NEU: öffnet denselben Editor (`OpenSplitEditor`). Auf einem Konto außerhalb des Budgets fehlt der Knopf, und der Editor öffnet nicht (ledger-hhgab).
- ALT: (Konto ist immer das Quick-Add-Konto, ADR 0004)
  NEU: (Konto ist immer das Quick-Add-Konto, ADR 0004; stünde es außerhalb des Budgets, lehnte die Vorschau mit 422 `no_quick_add_account` und `botAccountOutsideBudgetText` ab, weil Bobs Buchung immer eine Kategorie trägt, `botTargetOf`, ledger-hhgab; heute wählbar sind nur gespiegelte Konten, alle im Budget)
- ALT: steht das gewählte Konto außerhalb des Budgets, fehlt dieser Abschnitt samt Ladehinweis, und ein schon gewähltes Übertragsziel fällt beim Wechsel auf ein solches Konto weg, von Hand wie beim spät vorbelegten Konto, eine Kategorie bleibt (`Capture.withAccount`, ledger-zhcmq))
  NEU: steht das gewählte Konto außerhalb des Budgets, zeigt das Feld den gedämpften Text „außerhalb des Budgets“ ohne Auswahl (`Input.staticField`, ledger-hhgab), und ein schon gewähltes Ziel, Kategorie oder Übertrag, fällt beim Wechsel auf ein solches Konto weg, von Hand, beim spät vorbelegten Konto und beim Zuletzt-Chip (`Capture.withAccount`))
- ALT: hat Roman kein Ziel gewählt, holt
  NEU: hat Roman kein Ziel gewählt, holt im Budget
- ALT: (dort geht nur eine Buchung ohne Ziel oder mit Kategorie)
  NEU: (dort geht nur eine Buchung ohne Ziel, eine Kategorie lehnt er mit „Ein Konto außerhalb des Budgets hat keine Kategorien.“ ab, ledger-hhgab)
- ALT: im Client `amountLockFor` zusätzlich mit der Sperre der Split-Zeilen)
  NEU: im Client `amountLockFor` zusätzlich mit der Sperre der Split-Zeilen und bei einer aufgeteilten Buchung auf einem Konto außerhalb des Budgets mit „Aufgeteilt und außerhalb des Budgets, der Betrag lässt sich nicht ändern“, ledger-hhgab)
- ALT: ein Tipp darauf tut dasselbe wie der Link „Aufteilen“), darunter
  NEU: ein Tipp darauf tut dasselbe wie der Link „Aufteilen“; auf einem Konto außerhalb des Budgets der gedämpfte Text „außerhalb des Budgets“ ohne Klick, dort fehlen auch der Link „Aufteilen“, die Vorschläge und „Regel anlegen“, K und A tun nichts, und „Passt, weiter“ ist frei, ledger-hhgab), darunter
- ALT: `reviewHasTarget`: Kategorie, Übertrag oder Aufteilung;
  NEU: `reviewHasTarget`: Kategorie, Übertrag, Aufteilung oder ein Konto außerhalb des Budgets;
- ALT: am Handy im Bild bleibt; ohne Payee keiner)
  NEU: am Handy im Bild bleibt; ohne Payee und auf einem Konto außerhalb des Budgets keiner, `ruleSeedIn`, ledger-hhgab)
- ALT: „ohne Kategorie“ in Gelb, von der
  NEU: „ohne Kategorie“ in Gelb, Buchungen auf Konten außerhalb des Budgets zusammen in einer Zeile „außerhalb des Budgets“ in `text-muted` (`MultiSelect.SummaryTone`), ledger-hhgab, von der
- ALT: Ergebnis `ImportPushResult` (nur noch die Ausgänge, ohne Sende-Ergebnis).
  NEU: Ergebnis `ImportPushResult` (die Ausgänge und `OutsideBudget`, ohne Sende-Ergebnis). Steht das Konto außerhalb des Budgets, entfallen die Review-Schritte: weder Regel noch Bestellnummer setzt eine Kategorie, der Payee der Regel bleibt an der Entstehung (ledger-hhgab; heute kein Fall, wählbar sind nur gespiegelte Konten, alle im Budget).
- ALT: Split-Buchung, unbekannte Kategorie-Id. Ziel gleich Ist
  NEU: Split-Buchung, unbekannte Kategorie-Id, eine Kategorie auf einem Konto außerhalb des Budgets (`categoryAccountNotBudgetText`, ledger-hhgab; `None` räumt dort eine alte ab). Ziel gleich Ist
- ALT: Ändern oder Aufheben mit fremder `import_id`. Ziel gleich Ist: `CategoryUnchanged`.
  NEU: Ändern oder Aufheben mit fremder `import_id`, eine Zeile mit Kategorie auf einem Konto außerhalb des Budgets (`categoryAccountNotBudgetText`, ledger-hhgab; eine Übertragszeile dort nennt zuerst ihren eigenen Grund). Ziel gleich Ist: `CategoryUnchanged`.
- ALT: Übertrag ohne Kategorie, `CategorySkipReason`), wartende
  NEU: Übertrag ohne Kategorie, `CategorySkipReason`), jede andere Buchung auf einem Konto außerhalb des Budgets (`SkipOutsideBudget`, auch bei ohne Kategorie als Ziel, ledger-hhgab), wartende
- ALT: Konto und Übertrags-Ziel löst `Validation.resolveLedgerBookingAccounts` auf.
  NEU: Konto und Übertrags-Ziel löst `Validation.resolveLedgerBookingAccounts` auf und lehnt eine Kategorie auf einem Konto außerhalb des Budgets ab (ledger-hhgab).
- ALT: gewinnen die Splits). Existiert schon eine Buchung mit derselben ImportId,
  NEU: gewinnen die Splits). Auf einem Konto außerhalb des Budgets entfallen die Kategorisierungs-Ereignisse (ledger-hhgab, **Import-Kandidat**, heute kein Fall). Existiert schon eine Buchung mit derselben ImportId,

### Für die Kann-Sammlung ledger
- Der Chip „Ohne Kategorie“ und seine Anzahl zählen Buchungen auf Konten außerhalb des Budgets weiter mit
  (`withoutCategoryClause` in `Ledger/Persistence.fs`, `rowMatchesFilters` im Client). In der Gesamtsicht sollte die Liste
  mit ledger-k4d2r stimmen, die Anzahl (`countWithoutCategoryEntries`) nennt die Task nicht; am einzelnen Depot-Konto
  bleibt beides.
- Der Kommentar zu `getBudgetAccounts` in `src/Shared/Api.fs` sagt „`OnBudget` wahr“, der Wert kommt aus der Budget-Achse.
