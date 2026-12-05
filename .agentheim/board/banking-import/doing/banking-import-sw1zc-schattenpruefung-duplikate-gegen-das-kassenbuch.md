---
id: banking-import-sw1zc
title: "Duplikatprüfung gegen das Kassenbuch läuft im Abruf im Schatten mit, Abweichungen zum YNAB-Urteil stehen in einer Tabelle"
status: doing
type: feature
context: banking-import
created: 2026-12-05
completed:
depends_on: []
blocks: [banking-import-rw1j5]
tags: [etappe-4, ohne-ynab, duplikate, kassenbuch, schattenpruefung, server]
related_adrs: ["0093", "0106", "0083", "0110"]
related_research: []
prior_art: [banking-import-d0fey, banking-import-qyasr, banking-import-pknvp]
---

## Why
Etappe 4 Punkt 3 (ADR 0106): Ab dem 2. Februar 2027 gibt es keine YNAB-Buchungen mehr für den Abgleich. Heute bucht ein
Abruf ohne sie nichts (ADR 0093 Punkt 8). Die Prüfung muss gegen das Kassenbuch laufen. Solange YNAB rechnet, lässt sie
sich gegen das heutige Urteil stellen. Dieser Vergleich ist die Grundlage für den Umstieg (banking-import-rw1j5, ADR 0110).

## What
- Reine Funktion `detectDuplicateInLedger` in `src/Server/DuplicateDetection.fs` mit denselben Stufen und derselben
  Rangfolge wie `detectDuplicate`, gegen Kandidaten aus dem Kassenbuch:
  - Reference im `Memo` (nur bei `ReferenceOf = Some`, also Comdirect),
  - `import_id` als Präfix über die `importid`-Verknüpfungen der Kandidaten (auch `:r<n>`),
  - Betrag exakt, Tag ±1 und Payee (einer enthält den anderen),
  - Übertrag (`TransferAccountId` oder `TransferEntryId` gesetzt) mit Betrag und Tag ±1, unabhängig vom Payee.
  Ergebnis: `DuplicateStatus` und die EntryId des Treffers.
- Kandidaten (Roman, 2026-12-05: alle, die im Kontostand zählen): Buchungen des Kassenbuch-Kontos des Ziels mit
  Datum ab heute − (`DaysToFetch` + 7), nicht gelöscht oder verworfen (`deleted_in_ynab = 0`), nicht zusammengelegt.
  Wartende, nicht mit YNAB verknüpfte und in BB erfasste zählen mit. Eine Abfrage je Ziel und Lauf, mit Parametern.
- In `bookFetched` (`src/Server/BankImport.fs`) nach `Resolve` und `planImport`: für `fresh` (dieselbe Menge, die
  `markDuplicates` sieht) beide Urteile vergleichen, über einen neuen Port in `ImportPorts`. Gebucht wird unverändert
  nach dem YNAB-Urteil. Liefert YNAB nichts, läuft kein Vergleich und der Abruf endet wie heute.
- Zustandstabelle `import_duplicate_comparisons` (ADR 0083: kein Geld, also Zustand), angelegt in
  `initializeDatabase`, wiederholbar. Je Umsatz, bei dem eine Seite nicht `NotDuplicate` sagt, eine Zeile: Sitzung,
  Bank, `import_id` des Umsatzes, Urteil YNAB, Urteil Kassenbuch, YNAB-Id und EntryId der Treffer, Klasse, Zeitpunkt.
  Kein Payee, kein Betrag, keine IBAN in der Tabelle.
- Klassen, aus vorhandenen Daten errechnet:
  - gleich: beide Urteile stimmen überein,
  - Spiegel zurück: der YNAB-Treffer ist im Kassenbuch nicht über `ynab` verknüpft (`entriesOfYnabTransactions` ist
    schon geladen),
  - nur im Kassenbuch: der Treffer im Kassenbuch ist nicht mit YNAB verknüpft (wartend, Push gescheitert, in BB erfasst),
  - Regel weicht ab: beide Seiten haben die Daten und urteilen verschieden.
- Log-Zeile je Ziel nur mit Zahlen: „Schattenprüfung <Comdirect|ING Girokonto|ING Extra-Konto>: <n> geprüft, <g> gleich,
  <a> abweichend (Spiegel zurück <x>, nur im Kassenbuch <y>, Regel <z>)“.
- Eine Ausnahme im Vergleich wird mit Typname geloggt und ändert weder Buchungen noch Zahlen noch Meldungen des Abrufs.

## Acceptance criteria
- [ ] GIVEN je ein Fall wie in `DuplicateDetectionTests` (Reference im Memo, `import_id` mit und ohne `:r1`, Tag −1, 0, +1
      und +2, Betrag gleich und um 0,01 verschieden, Payee in beide Richtungen enthalten, Payee fehlt, Übertrag mit
      fremdem Payee, Rangfolge Reference vor `import_id` vor unscharf), WHEN `detectDuplicateInLedger` urteilt, THEN ist
      das Urteil dasselbe wie das von `detectDuplicate` auf denselben Daten als YNAB-Buchung. Die erwarteten Urteile
      stehen als Literale im Test, nicht als Aufruf von `detectDuplicate` (Domain-Test, Doktrin Punkt 4 und 6).
- [ ] GIVEN eine ING-Quelle (`ReferenceOf = None`) und ein Kandidat mit `, Ref: <Schlüssel>` im Memo, WHEN geprüft, THEN
      kein sicheres Duplikat über das Memo.
- [ ] GIVEN ein Übertrag im Kassenbuch, bei dem nur `TransferEntryId` gesetzt ist, mit gleichem Betrag am Vortag, THEN
      unsicheres Duplikat, unabhängig vom Payee.
- [ ] GIVEN ein Kassenbuch-Konto mit einer verworfenen, einer zusammengelegten, einer wartenden, einer nicht verknüpften
      und einer Buchung vor dem Fenster, WHEN die Kandidaten gelesen werden, THEN sind es genau die wartende und die
      nicht verknüpfte (In-Memory-SQLite).
- [ ] GIVEN ein Abruf, bei dem YNAB ein unsicheres Duplikat meldet und das Kassenbuch den Treffer nicht kennt, WHEN
      `bookFetched` läuft, THEN sind Ereignisse, `FetchCounts` und Push dieselben wie ohne Vergleich, und eine Zeile
      der Klasse „Spiegel zurück“ steht in der Tabelle (Handler-Test, Ports als Funktionswerte).
- [ ] GIVEN eine wartende Buchung im Kassenbuch und ein neuer Umsatz mit gleichem Betrag, Tag und Payee, den YNAB nicht
      kennt, WHEN der Abruf läuft, THEN wird der Umsatz wie heute gepusht, und die Zeile trägt „nur im Kassenbuch“.
- [ ] GIVEN beide Seiten melden dasselbe sichere Duplikat, THEN trägt die Zeile „gleich“. Sagen beide „kein Duplikat“,
      entsteht keine Zeile.
- [ ] GIVEN der Vergleich wirft, WHEN der Abruf läuft, THEN sind Ergebnis und Zahlen dieselben wie ohne Vergleich, und
      das Log nennt den Typnamen.
- [ ] GIVEN YNAB liefert nichts, WHEN der Abruf läuft, THEN endet er wie heute mit „YNAB ist nicht erreichbar, es wurde
      nichts gebucht.“ und schreibt keine Vergleichszeile.
- [ ] GIVEN eine Datenbank mit der Tabelle, WHEN `initializeDatabase` erneut läuft, THEN kein Fehler, die Zeilen bleiben.
- [ ] Comdirect und beide ING-Konten laufen durch den Vergleich, je Quelle ein Handler-Test. Die Log-Zeile enthält nur
      Zahlen und den Namen des Ziels.
- [ ] Der Live-Anschluss jedes neuen Ports ist benannt und belegt (Verdrahtung in `Api.fs`, auch für den ING-Abruf),
      per Verhalten oder Strukturwächter mit Gegenbeweis (Test-Doktrin Punkt 3).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy und etwa drei Wochen Laufzeit: Der Conductor geht die Tabelle mit Roman durch und erklärt jede
      Zeile außer „gleich“. Das Ergebnis steht in den Notes und ist die Freigabe für banking-import-rw1j5. [human-eye]

## Notes
- Deploy-Ziel 22.12.2026, damit bis Mitte Januar etwa drei Wochen Vergleich laufen.
- Entschieden (Roman, 2026-12-05, ADR 0110): Kandidaten sind alle Buchungen, die im Kontostand zählen. Abweichungen
  stehen in Tabelle und Log, ohne Anzeige. Umstieg nach Durchsicht im Januar. Kein Spiegel-Lauf vor der Prüfung, weil
  auf den Importkonten nichts mehr direkt in der YNAB-App erfasst wird.
- Nichts Sichtbares in BB, deshalb kein Punkt für eine Sichtprüfung nach dem Bau.
- Bestandsaufnahme (Orchestrator, 2026-12-05): `bookFetched` in `src/Server/BankImport.fs` (um Zeile 344 bis 394) liest
  je Ziel `LoadYnabTransactions (DaysToFetch + 7)`. Stufe 0 (wiederholter Abruf über `knownImports`) läuft schon gegen
  das Kassenbuch und vor allem anderen. `DuplicateDetection.fs` hält die Stufen 1 bis 3. `changedAtIng`
  (`src/Server/Ing/IngImport.fs`) läuft schon gegen das Kassenbuch, bleibt unverändert und behält den Vorrang.
- Ungeprüft: ob YNABs Kontoabfrage gelöschte Buchungen mitliefert. Der Vergleich zeigt es als Abweichung.
- Überschneidung mit budgeting-j5v7a (Anker), falls beide parallel laufen: nur `src/Server/Api.fs` (anderer Block,
  Import-Verdrahtung) und eventuell `initializeDatabase`.
- Nicht Teil: der Umstieg, das Ende von ADR 0093 Punkt 8 und der Order-ID-Vorschlag (banking-import-rw1j5); Push und „noch nicht in
  YNAB“ (Etappe 4 Punkt 4); der Schalter „ohne YNAB“ (Punkt 7).
- README-Delta (CLAUDE.md, Abschnitt README-Deltas): neuer Begriff „Schattenprüfung“ mit dem Satz, dass weiter nach
  dem YNAB-Urteil gebucht wird und der Umstieg erst mit banking-import-rw1j5 kommt.
