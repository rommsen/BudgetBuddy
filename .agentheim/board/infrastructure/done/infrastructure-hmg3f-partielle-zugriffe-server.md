---
id: infrastructure-hmg3f
title: Partielle Zugriffe im Server durch Pattern Matching ersetzen, wo der Guard nicht am Zugriff steht
status: done
type: chore
context: infrastructure
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: []
related_adrs: []
related_research: []
prior_art: []
---

## Why
Eine Bestandsaufnahme (`/agentheim:inquire`, 2026-12-19) hat im Server partielle Zugriffe gefunden (`Option.get`,
`.Value` auf einer Option, `List.find`, `List.head`), bei denen der Schutz vor der Exception woanders steht als der
Zugriff oder nur als Zusage, die der Typ nicht ausdrückt. Heute wirft keine Stelle im Alltag. Ändert jemand den Guard,
merkt der Compiler es nicht, und der Fehler kommt erst zur Laufzeit.

Stellen nach `List.groupBy`, nach einem `| [] ->`-Zweig oder hinter einem direkten Guard sind bewusst nicht Teil dieser
Task.

## What
Drei Stellen, Code der BCs ledger, banking-import und budgeting. Zeilennummern Stand 2026-12-19, maßgeblich ist die
genannte Funktion.

1. **Split-Push nach dem Schreiben** (`src/Server/Ledger/CommandHandlers.fs`, `changeSplits`, um Zeile 4919–4924):
   `let! updated = Ledger.Persistence.loadEntry entryId` und danach `(Option.get updated)` als Argument von
   `pushSplitState`. Neu: `match updated with`, bei `Some` der Push wie bisher, bei `None` das Ergebnis
   `CategoryNotSent` (Entscheidung Roman, 2026-12-19): Die Änderung ist zu dem Zeitpunkt schon gespeichert, also bleibt
   sie in BB stehen, es gibt keinen Push und keine Exception. Ein `Error` wäre falsch, weil er eine nicht gespeicherte
   Änderung meldet.
2. **ING-Importkonten** (`src/Server/Validation.fs`, `validateIngImportAccounts`, Ok-Zweig um Zeile 145–150):
   `accountErrors` prüft, dass die IBAN in `known` steht, die YNAB-Konto-Id parsbar ist und der Stichtag da ist; der
   Ok-Zweig holt dieselben Werte danach per `List.find`, `(ynabGuid choice).Value` und `choice.StartDate.Value` noch
   einmal. Neu: je Wahl ein Durchgang, der entweder die Fehler dieser Wahl oder das fertige `IngImportAccount` liefert;
   am Ende `Ok` mit allen Konten oder `Error` mit allen Fehlern (zuerst `countErrors`, dann die Fehler je Wahl in der
   bisherigen Reihenfolge). Meldetexte bleiben wortgleich.
3. **ApplicationId einer Budget-Entscheidung** (`src/Server/Budgeting/CommandHandlers.fs` um Zeile 1061 und 1162):
   `(List.head movements).ApplicationId`. Die `ApplicationId` jeder Bewegung ist die `EventId` des einen
   Entscheidungsereignisses (`movementsOf` in `src/Server/Budgeting/Persistence.fs`). Neu: `recordDecisionOn` (und
   damit `recordDecisionWith`/`recordDecision`) liefert im Fall `Recorded` die `ApplicationId` neben den Bewegungen
   (Record oder Tupel, Name nach BC-Sprache), die Aufrufer nehmen sie von dort. Damit entfällt `List.head`, und eine
   Entscheidung ohne Bewegungen wirft nicht mehr. Der `failwith` bei `Recorded []` in `recordDecisionOn` bleibt
   (Zusage des Event Store, nicht Thema dieser Task).

## Acceptance criteria
- [ ] Stelle 1: kein `Option.get` mehr in `src/Server/Ledger/CommandHandlers.fs`; bei `None` nach dem Nachladen liefert
      `changeSplits` `Ok` mit `WriteBack = CategoryNotSent` und ruft `pushSplitState` nicht auf.
- [ ] Stelle 1: Regressionstest für den Fall „Buchung beim Nachladen nicht da“, der vor dem Umbau mit der Exception rot
      ist. Ist der Fall über die öffentlichen Einstiege nicht herstellbar, wird das Nachladen als Funktionsparameter
      hereingegeben (wie die übrigen Ports der Datei); der Weg steht im OUTCOME.
- [ ] Stelle 2: in `validateIngImportAccounts` kein `List.find` und kein `.Value` auf einer Option mehr; die Tests in
      `src/Tests/IngSettingsTests.fs` und `src/Tests/SettingsIngCardTests.fs` laufen ohne inhaltliche Änderung grün.
- [ ] Stelle 2: ein Test mit zwei fehlerhaften Wahlen und zu vielen Konten belegt, dass alle Meldungen in der
      bisherigen Reihenfolge kommen (falls es ihn nicht schon gibt).
- [ ] Stelle 3: kein `List.head movements` mehr in `src/Server/Budgeting/CommandHandlers.fs`; die `ApplicationId`
      kommt aus dem Ergebnis von `recordDecisionWith`. Vorhandene Budget-Tests grün.
- [ ] Die READMEs von ledger, banking-import und budgeting sind gegen den Diff geprüft; das OUTCOME nennt je BC
      „passt“ oder liefert ein Delta (CLAUDE.md, README-Deltas, fremde BCs).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Nicht im Umfang: `src/Server/SyncSessionManager.fs:33` wirft per `failwith`, wenn beim Status-Update keine Sitzung
läuft (Port `SetStatus` in `src/Server/Api.fs:903`). Gehört als Zeile in die Kann-Sammlung infrastructure, falls es
jemand angehen will.

`failwith`/`invalidOp` bei unbekannten DB-Strings, unlesbaren Ereignissen und verletzten Invarianten in `apply` bleiben
(`.claude/rules/query-safety.md`).

Die neue Rule aus infrastructure-gc8t7 (`.claude/rules/partielle-zugriffe.md`) beschreibt dieselbe Abgrenzung; die
beiden Tasks hängen nicht voneinander ab.

## Outcome

Drei partielle Zugriffe im Server sind durch Pattern Matching ersetzt. Von außen ändert sich nichts, außer dass der Split-Befehl im Fall „Buchung fehlt beim Nachladen“ jetzt `Ok` liefert und nicht mehr wirft.

1. **Split-Push nach dem Schreiben** (`src/Server/Ledger/CommandHandlers.fs`): Der gemeinsame Ablauf heißt jetzt `changeSplitsWith` (`internal`) und bekommt das Nachladen als ersten Parameter `reloadEntry: EntryId -> Async<Entry option>`. Die Produktion schließt `Ledger.Persistence.loadEntry` an, einzige Stelle ist `let private changeSplits = changeSplitsWith Ledger.Persistence.loadEntry`. Über `changeSplits` laufen `setEntrySplits` und `setEntrySplitsWithAmount`, beide bleiben in den vorhandenen Split-Tests gedeckt. Weg zum Regressionstest: Über die öffentlichen Einstiege lässt sich der Fall nicht herstellen (unter der Schreib-Sperre ist die Buchung nach `appendAndApply` immer da), deshalb kommt das Nachladen als Parameter herein. Bei `None` gilt `CategoryNotSent`: kein `pushSplitState`, keine Exception, die gespeicherte Änderung bleibt stehen. In der Datei steht kein `Option.get` mehr.
   Test: `src/Tests/LedgerSplitWriteTests.fs`, „Buchung beim Nachladen nach dem Schreiben nicht da: CategoryNotSent, kein Push“. Rot vor dem Umbau: mit dem neuen Parameter und noch mit `Option.get` endete der Test mit Status errored (Exception aus `Option.get`), danach grün.
2. **ING-Importkonten** (`src/Server/Validation.fs`, `validateIngImportAccounts`): `checkChoice` prüft jede Wahl einmal und liefert entweder ihre Fehler oder das fertige `IngImportAccount`. Konto aus der Liste, YNAB-Guid und Stichtag kommen dabei aus demselben Match wie die Prüfung. Am Ende kommt `Ok` mit allen Konten oder `Error` mit `countErrors` vorn und danach den Fehlern je Wahl in der bisherigen Reihenfolge. Die Meldetexte sind wortgleich. `List.find`, `(ynabGuid choice).Value` und `choice.StartDate.Value` sind weg. `IngSettingsTests.fs` und `SettingsIngCardTests.fs` sind unverändert grün. Neuer Test in `src/Tests/IngSettingsTests.fs`: „Zu viele Konten und zwei fehlerhafte Wahlen werden in fester Reihenfolge gemeldet“ (Höchstzahl, dann zwei Meldungen zu Konto 1, dann Konto 2, das fehlerfreie dritte Konto trägt nichts bei). Der Test hält das bisherige Verhalten fest und war deshalb auch vor dem Umbau grün.
3. **ApplicationId einer Budget-Entscheidung** (`src/Server/Budgeting/Persistence.fs`, `src/Server/Budgeting/CommandHandlers.fs`): Neuer Record `RecordedDecision = { ApplicationId: Guid; Movements: Movement list }`. `recordDecisionOn`, `recordDecisionWith` und `recordDecision` liefern `Recorded<RecordedDecision>`, die `ApplicationId` ist die `event_id` des Entscheidungsereignisses. Die beiden Aufrufer in `CommandHandlers.fs` (Targets anwenden, Verschieben/Zuweisen) nehmen `decision.ApplicationId` und `decision.Movements`. `List.head movements` ist weg. Der `failwith` bei `Recorded []` bleibt. Die Tests, die das Ergebnis als Zeilenliste nutzen, lesen jetzt `|> _.Movements` (`BudgetEventsFixture.fs`, `BudgetLeadTests.fs`, `YnabFrameSnapshotTests.fs`, `BudgetEventMigrationTests.fs`), inhaltlich ist keiner geändert.

READMEs gegen den Diff geprüft:
- ledger: passt. Die README beschreibt den Split-Schreibweg nicht auf der Ebene des Nachladens, `changeSplits` als gemeinsamer Ablauf steht weiter richtig drin.
- banking-import: passt. Die Prüfung der ING-Importkonten meldet dieselben Texte in derselben Reihenfolge.
- budgeting: passt. `recordDecision` und `Movement list` stehen nicht in der README, das Verhalten ist gleich.
- infrastructure: passt (`[]`).
Es gibt keine Delta-Dateien für andere BCs.

Gate: `./verify.sh` meldet `VERIFY: PASS (dotnet 7825 grün, node 465 grün, Browser-Tests außer [fable] übersprungen, dotnet build, npm run build, guard:classes, guard:tokens grün)`.

Zeile für die Kann-Sammlung infrastructure (wie in der Task genannt, nicht gebaut): `src/Server/SyncSessionManager.fs:33` wirft per `failwith`, wenn beim Status-Update keine Sitzung läuft.
