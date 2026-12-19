---
id: infrastructure-hmg3f
title: Partielle Zugriffe im Server durch Pattern Matching ersetzen, wo der Guard nicht am Zugriff steht
status: backlog
type: chore
context: infrastructure
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Eine Bestandsaufnahme (`/agentheim:inquire`, 2026-12-19) hat im Server partielle Zugriffe gefunden (`Option.get`,
`.Value` auf einer Option, `List.find`, `List.head`), bei denen der Schutz vor der Exception woanders steht als der
Zugriff oder nur als Zusage, die der Typ nicht ausdrückt. Heute wirft keine Stelle im Alltag. Ändert jemand den Guard,
merkt der Compiler es nicht, und der Fehler kommt erst zur Laufzeit.

Stellen, die nach `List.groupBy`, nach einem `| [] ->`-Zweig oder hinter einem direkten Guard stehen, sind bewusst nicht
Teil dieser Task.

## What
Drei Stellen (BCs ledger, banking-import, budgeting):

1. `src/Server/Ledger/CommandHandlers.fs:4924`: `Option.get updated` nach `Ledger.Persistence.loadEntry entryId` im
   Push der Splits. Ist die Buchung zwischen Schreiben und Nachladen weg, wirft das im Async. Stattdessen `match`, bei
   `None` ein benannter Fehlerweg (kein Push, Fehler wie bei einem fehlgeschlagenen Push oder als eigener Fall; die
   Wahl steht im OUTCOME).
2. `src/Server/Validation.fs:145,149,150` (ING-Importkonten): `accountErrors` prüft IBAN in `known`, parsbare
   YNAB-Konto-Id und vorhandenen Stichtag; der Ok-Zweig holt dieselben Werte danach per `List.find`,
   `(ynabGuid choice).Value` und `choice.StartDate.Value` noch einmal. Umbau so, dass je Wahl in einem Durchgang ein
   `Result<IngImportAccount, string list>` entsteht und die Fehler gesammelt werden (Validierungsregel aus CLAUDE.md:
   alle Fehler sammeln). Meldetexte und Reihenfolge der Meldungen bleiben gleich.
3. `src/Server/Budgeting/CommandHandlers.fs:1061,1162`: `List.head movements` verlässt sich darauf, dass `Recorded` nie
   leer ist; garantiert wird das nur per `failwith` in `src/Server/Budgeting/Persistence.fs:1530`. Entweder der
   Rückgabetyp trägt die nicht leere Liste (etwa erstes Element plus Rest oder die `ApplicationId` direkt), oder der
   Aufrufer matcht `head :: _`. Kein neues `failwith` an der Aufrufstelle.

## Acceptance criteria
- [ ] In den drei genannten Stellen steht kein `Option.get`, kein `.Value` auf einer Option, kein `List.find` und kein
      `List.head` mehr.
- [ ] Stelle 1: Regressionstest, der den Fall „Buchung beim Nachladen nicht mehr da“ abdeckt und vor dem Umbau mit der
      Exception rot ist (Test-Doktrin: Verhaltensänderung nur mit Test).
- [ ] Stelle 2: die vorhandenen Tests der ING-Kontenwahl laufen unverändert grün; Meldetexte unverändert.
- [ ] Stelle 3: Verhalten unverändert, vorhandene Tests grün.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Captured on 2026-12-19 aus der inquire-Bestandsaufnahme, noch nicht verfeinert. Vor dem Promote per `modeling`
prüfen, ob die Zeilennummern noch stimmen.

Nicht im Umfang, aber bei der Gelegenheit ansehen: `src/Server/SyncSessionManager.fs:33` wirft per `failwith`, wenn
beim Status-Update keine Sitzung läuft (Port `SetStatus` in `src/Server/Api.fs:903`); ein No-op wäre dort wohl
passender. Nach Backlog-Disziplin eine Zeile für die Kann-Sammlung, falls es nicht hier mitläuft.

`failwith`/`invalidOp` bei unbekannten DB-Strings, unlesbaren Ereignissen und verletzten Invarianten in `apply` bleiben
(`.claude/rules/query-safety.md`).
