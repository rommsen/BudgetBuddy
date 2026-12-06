---
id: budgeting-c4t7k
title: "Kategorienliste in BB: Gruppen und Kategorien als eigener Zustand, gefüllt aus YNAB, mit Schattenvergleich je Spiegel-Lauf"
status: backlog
type: feature
context: budgeting
created: 2026-12-06
completed:
depends_on: []
blocks: [budgeting-h5n8x, ledger-b3q6w, budgeting-w6s2a]
tags: [etappe-4, ohne-ynab, stammdaten, kategorien, schattenvergleich, server]
related_adrs: ["0111", "0106", "0088", "0083", "0110"]
related_research: []
prior_art: [budgeting-nyx75, budgeting-sn2sn, banking-import-sw1zc]
---

## Why
Etappe 4 Punkt 2 (ADR 0106, ADR 0111). Ab dem 2. Februar 2027 gibt es YNAB nicht mehr. Heute liegen Kategorien und
Gruppen in drei Kopien, keine ist vollständig: `ledger_categories` (ohne Gruppen-Id und Zustand),
`ynab_category_catalog_placements` (ohne Namen), `ynab_month_snapshot_categories` (je Monat). BB braucht eine Liste, die
allein trägt. Solange YNAB läuft, lässt sich prüfen, dass ihr nichts fehlt.

## What
- Zwei Tabellen in budgeting, Zustand nach ADR 0083, wiederholbar angelegt. Gruppen: Id, Name, Position, „in YNAB
  ausgeblendet“, „in YNAB gelöscht“. Kategorien: Id, Gruppen-Id, Name, Art (`Normal`, `ReadyToAssign`, `Uncategorized`,
  `OtherInternal`), Position, „in YNAB ausgeblendet“, „in YNAB gelöscht“. Die Ids sind YNABs Ids (ADR 0111 Punkt 2).
  „Deaktiviert“ und BBs eigene Reihenfolge bleiben in `budget_category_layout` und `budget_category_group_layout`; die
  Liste dupliziert sie nicht.
- Einmalige Befüllung beim Start aus dem, was BB schon hält (`ynab_month_snapshot_categories` des jüngsten Monats,
  `ynab_category_catalog_placements`, `ledger_categories` für Kategorien, die im Snapshot fehlen).
- Je Lauf des Kategorie-Spiegels (dort, wo heute `ledger_categories` und die Placements nachgezogen werden): Upsert in
  die Liste. Neue Ids kommen dazu; Name, Gruppe, Position, ausgeblendet und gelöscht werden nachgezogen. Keine Zeile
  wird gelöscht.
- Die Art kommt aus YNABs `internal` und dem Namen: „Inflow: Ready to Assign“ ist `ReadyToAssign`, „Uncategorized“ ist
  `Uncategorized`, jede andere interne `OtherInternal`.
- Schattenvergleich im selben Lauf, vor dem Upsert: YNABs Liste gegen BBs Liste. Klassen: fehlt in BB, fehlt in YNAB,
  Name weicht ab, Gruppe weicht ab, ausgeblendet weicht ab, Reihenfolge weicht ab. Zeilen in einer Tabelle (Muster
  `import_duplicate_comparisons`, ADR 0110) und eine Zeile im Server-Log mit den Zahlen je Klasse. Keine Anzeige.
- Ein Lesezugriff für die späteren Leser (budgeting-h5n8x, ledger-b3q6w): Gruppen mit ihren Kategorien in der
  Reihenfolge der Liste, dazu die Art. Er hat in dieser Task keinen Aufrufer außer Tests und dem Schattenvergleich.

Nicht in dieser Task: Kein Leser stellt um (budgeting-h5n8x, ledger-b3q6w). Kein Schreibweg ändert sich
(budgeting-w6s2a). Die Budget-Seite und die Kette lesen weiter Snapshot und Placements (Punkt 1 Stufe 2).

## Acceptance criteria
- [ ] GIVEN eine leere Datenbank, WHEN die Tabellen zweimal angelegt werden, THEN gibt es keinen Fehler und keinen
      doppelten Eintrag (In-Memory-SQLite).
- [ ] GIVEN ein Snapshot mit drei Gruppen, einer ausgeblendeten und den drei internen Kategorien sowie eine Kategorie,
      die nur in `ledger_categories` steht, WHEN die einmalige Befüllung läuft, THEN stehen alle Kategorien mit
      Gruppen-Id und Position in der Liste, die nur im Kassenbuch bekannte am Ende ihrer Gruppe oder ohne Gruppe, und
      ein zweiter Lauf ändert nichts.
- [ ] GIVEN YNABs Liste mit „Inflow: Ready to Assign“, „Uncategorized“ und „Deferred Income SubCategory“, WHEN der
      Upsert läuft, THEN tragen sie `ReadyToAssign`, `Uncategorized` und `OtherInternal`, alle anderen `Normal`, und
      `ReadyToAssign` und `Uncategorized` gibt es je genau einmal (reine Funktion, Domain-Test).
- [ ] GIVEN eine Kategorie, die in YNAB umbenannt, in eine andere Gruppe verschoben und ausgeblendet wurde, WHEN der
      Spiegel läuft, THEN trägt die Liste den neuen Namen, die neue Gruppe und das Merkmal.
- [ ] GIVEN eine Kategorie, die YNAB nicht mehr liefert, WHEN der Spiegel läuft, THEN bleibt ihre Zeile in der Liste.
- [ ] GIVEN BBs Liste und eine YNAB-Liste mit je einem Fall je Klasse (fehlt in BB, fehlt in YNAB, Name, Gruppe,
      ausgeblendet, Reihenfolge), WHEN verglichen wird, THEN entsteht je Fall genau eine Zeile mit der richtigen
      Klasse, und für gleiche Einträge keine (reine Funktion, erwartete Zeilen als Literale).
- [ ] GIVEN ein Spiegel-Lauf mit Abweichungen, THEN nennt eine Log-Zeile die Zahl je Klasse, ohne Token und ohne Betrag.
- [ ] GIVEN der Schattenvergleich wirft, WHEN der Spiegel läuft, THEN läuft der Upsert trotzdem, das Ergebnis des
      Spiegel-Laufs ist dasselbe wie ohne Vergleich, und das Log nennt den Typnamen (Handler-Test mit Fake-Port).
- [ ] GIVEN YNAB ist nicht erreichbar, WHEN der Spiegel läuft, THEN bleibt die Liste unverändert und es entsteht keine
      Vergleichszeile.
- [ ] `ledger_categories`, Placements und Snapshot werden weiter gefüllt wie heute; kein bestehender Test ändert sein
      erwartetes Ergebnis.
- [ ] README budgeting nennt die Liste, ihre Felder, die Art und den Schattenvergleich, und sagt ausdrücklich, dass
      bis budgeting-h5n8x kein Leser sie nutzt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Deploy-Ziel 22.12.2026, damit der Vergleich über den Jahreswechsel läuft.
- Echte Daten (Produktion, gelesen 2026-12-06, ohne Namen): 168 Kategorien in 12 Gruppen, 36 ausgeblendet, 3 intern,
  kein Name doppelt in einer Gruppe, `budget_category_layout` leer, eine deaktivierte Gruppe.
- Unkategorisierte Buchungen tragen im Kassenbuch keine Kategorie-Id, nie die Id von „Uncategorized“.
- Bestandsaufnahme mit Fundstellen: `Ledger/Persistence.fs` (`ledger_categories`, `upsertCategories`),
  `Ledger/CommandHandlers.fs` (`refreshCategories`), `Budgeting/Persistence.fs` (Snapshot, Placements, Layout).
- Gemeinsame Dateien mit ledger-a7k4t (Kontenwahl aus dem Kassenbuch): beide hängen am Spiegel-Lauf in
  `Ledger/CommandHandlers.fs`. Nicht in derselben Welle bauen, oder der Conductor prüft die Überschneidung vorher.
