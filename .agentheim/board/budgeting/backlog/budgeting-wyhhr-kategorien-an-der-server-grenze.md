---
id: budgeting-wyhhr
title: "Budget-Grenze: Kategorie-Ids ungeprüft, Target-Übernahme rechnet den Monat in UTC"
status: backlog
type: bug
context: budgeting
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [bestandsreview, targets, categories, server]
related_adrs: [0084, 0087, 0088]
related_research: []
prior_art: []
---

## Why
Bestandsreview budgeting vom 2026-12-05, Gruppe G2. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md`:

### G2 Kategorien an der Server-Grenze: Bob sieht deaktivierte, Ids ungeprüft, Übernahme rechnet den Monat in UTC (mittel, 4 Befunde, budgeting, ledger)
Die Kategorienverwaltung (ADR 0088) kam nach Bob und nach den ersten Budget-Endpoints. Mehrere Stellen kennen ihre Regeln nicht.

- src/Server/Api.fs:1996 | standards/backend/overview.md „Konventionen“ (Validierung an der API-Grenze) | mittel | `retryTargetToYnab` prüft die Kategorie-Id nicht; bei `Guid.Empty` oder unbekannter Kategorie meldet `retryTargetWriteWith` `Ok ()`, also „in YNAB“. Leere und unbekannte Ids an der Grenze ablehnen.
- src/Server/Api.fs:2092 | standards/backend/overview.md „Konventionen“, .claude/rules/semantic-messaging.md | mittel | `setCategoryActive` ruft `Categories.setCategoryActiveWith` ohne Prüfung, während `setCategoryGroupActive` (Api.fs:2104) `validateCategoryGroupActiveSave` nutzt. Ein `validateCategoryActiveSave` ergänzen, damit keine Layout-Zeile für `Guid.Empty` entsteht.
- src/Server/Budgeting/CommandHandlers.fs:265 | README budgeting, Budget-Seite („Der laufende Monat ist der Monat des Berliner Kalendertags“), .claude/rules/domain-purity.md | mittel | `takeOverIfAwaited` bestimmt „vergangen“ über `monthKeyOf now` in UTC statt über den Berliner Monat. Den laufenden Berliner Monat als Parameter hineingeben wie bei `setTargetPause` und `changeTarget`.

Dazu aus der Kann-Sammlung budgeting-h9c3w, im Bericht unter „Schon erfasst“:

- src/Server/Api.fs:1957 | standards/backend/overview.md „Konventionen“ | mittel | `Guid.TryParse` der Anwendungs-Id von `retryFailedTargets` nach Validation.fs.

Der Befund `src/Server/Ledger/Bot/Domain.fs:96` (Bob sieht deaktivierte Kategorien) ist in eine eigene Task im BC ledger abgespalten.

## Acceptance criteria

Ids an der Grenze (`src/Server/Api.fs`, `src/Server/Validation.fs`):

- [ ] `retryTargetToYnab` mit `Guid.Empty` lehnt an der Grenze ab („Keine Kategorie angegeben.“, Funktion in `Validation.fs`), ohne YNAB-Aufruf und ohne Ereignis.
- [ ] `retryTargetToYnab` für eine Kategorie ohne jede Target-Entscheidung in BB (kein Target-Stream) antwortet `Error` („Für diese Kategorie hat BB kein Target.“), ohne YNAB-Aufruf und ohne Ereignis. Eine Kategorie mit Entscheidungen, aber ohne offenes Schreiben, antwortet wie heute `Ok ()` (schon in YNAB, etwa nach Erneut senden in einem zweiten Tab).
- [ ] `setCategoryActive` mit `Guid.Empty` lehnt an der Grenze ab (`validateCategoryActiveSave`, „Keine Kategorie angegeben.“), beim Aktivieren wie beim Deaktivieren. Es entsteht keine Zeile in `budget_category_layout`.
- [ ] Deaktivieren einer Kategorie, die im laufenden Berliner Monat in YNAB nicht vorkommt, lehnt mit „Kategorie nicht gefunden.“ ab (wie `GroupNotFoundText`), ohne Layout-Zeile. Aktivieren bleibt ohne YNAB-Aufruf.
- [ ] `retryFailedTargets`: Die Prüfung der Anwendungs-Id steht in `Validation.fs`, der Text bleibt gleich („Ungültige Anwendung: '…'“), die Negativzeile in `RemotingEndpointNegativeTests.fs` bleibt grün. Keine Vertragsänderung, keine Umbenennung.

Target-Übernahme am Berliner Monat (`src/Server/Budgeting/CommandHandlers.fs`):

- [ ] Die Target-Übernahme entscheidet „vergangen“ am laufenden Berliner Monat, der als Parameter hineinkommt (wie `currentMonth` bei `setTargetPause` und `changeTarget`). `targetRulesBestEffort` und `targetRulesForCommand` lesen keine Uhr mehr für den Monat.
- [ ] Regressionstest mit injizierter Uhr auf der Handler-Ebene (Port als Funktionswert, Zähler für `FetchCategoryGoals`), vor dem Fix rot. Kaputt: Gegeben `now` = 2026-11-30T23:30Z (Berlin 2026-12-01 00:30) und eine Kategorie im Monat 2026-11 mit übernehmbarem YNAB-Goal, die BB nicht führt. Wird der November gelesen, ruft BB `FetchCategoryGoals` nicht auf und hängt kein `TargetTakenOverFromYnab` an. Intakt: Derselbe Zeitpunkt mit Monat 2026-12 übernimmt. Sommerfall: `now` = 2026-07-31T22:30Z (Berlin 2026-08-01 00:30), der Juli wird nicht übernommen.

Tests:

- [ ] Validation-Ebene (`src/Tests/ValidationTests.fs`): beide neuen Funktionen mit leerer und gültiger Id.
- [ ] Handler-Ebene: „kein Target-Stream“ und „nichts offen“ (`src/Tests/TargetToYnabTests.fs`), „unbekannte Kategorie deaktivieren“ ohne Layout-Zeile (`src/Tests/CategoryAdminTests.fs`). Jeder vor dem Fix rot, der Kommentar nennt den Bug.
- [ ] Negativtabelle `src/Tests/RemotingEndpointNegativeTests.fs`: Zeilen für `retryTargetToYnab` (leere Id) und `setCategoryActive` (leere Id, nichts gespeichert) ergänzt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: Die drei Befunde am Code auf `main` nachgelesen, sie gelten. Der Bob-Befund (`Ledger/Bot/Domain.fs:96`) ist als eigene Task nach ledger abgespalten (Sicherheitsgrenze, andere Dateien, Nachtrag zu ADR 0097), keine Abhängigkeit zwischen beiden. Der Befund `Api.fs:1957` (`retryFailedTargets`) stand schon in budgeting-h9c3w (Kann-Sammlung, Zeile „Benennung“) und wird hier mit erledigt, aber nur das Verschieben der Prüfung; die Umbenennungen bleiben dort.

Was die Befunde heute bewirken:

- `retryTargetToYnab` mit unbekannter Id: `sendOpenDecision` findet keinen Stream, `retryTargetWriteWith` antwortet `Ok ()`, der Client behandelt das als „in YNAB“. Aus der UI kaum erreichbar, ein direkter Aufruf bekommt eine Erfolgsmeldung für nichts.
- `setCategoryActive`: Mit `Guid.Empty` und `Active = true` entsteht sofort eine Layout-Zeile. Beim Deaktivieren einer unbekannten Id findet `FetchMonth` nichts, der Name wird „Die Kategorie“, das Verfügbare 0, `deactivationCheck` lässt durch (`Categories.fs:213-232`).
- `takeOverIfAwaited` (`CommandHandlers.fs:265`): Das Fenster ist am Berliner Monatsersten 00:00 bis 01:00 (Winterzeit) bzw. 00:00 bis 02:00 (Sommerzeit). Wer dann den Vormonat liest, löst eine Übernahme aus, die nur für den laufenden Monat gedacht ist. Geld wird nicht falsch, die Übernahme käme beim Lesen des laufenden Monats ohnehin.

Für den Worker:

- Alle Aufrufer von `targetRulesBestEffort` und `targetRulesForCommand` bekommen den Berliner Monat: `QueryHandlers.fs:304`, `:535`, `:786` und `CommandHandlers.fs:500`. Jeder Anschluss, auch live, wird nach Doktrin Punkt 3 aufgelistet und belegt. Den Monat in `Api.fs` aus `today ()` über `Server.Budgeting.Domain.currentMonthKey` bilden, wie bei `setTargetPauseWith`. Den Kommentar `CommandHandlers.fs:244-246` neu schreiben.
- Tests zu `targetRulesBestEffort` stehen in `src/Tests/TargetChangeTests.fs`.
- README_DELTA budgeting: **KategorieAktivSetzen** (leere Id lehnt `validateCategoryActiveSave` ab, Deaktivieren einer unbekannten Kategorie „Kategorie nicht gefunden.“), **TargetErneutSenden** (leere Id an der Grenze abgelehnt, ohne Target in BB `Error`, nichts offen `Ok`). Bei Prüfung 7 auf „Aktivieren prüft nichts weiter“ achten, der Satz wird für die leere Id falsch.
- Kein ADR nötig, Validierung nach `standards/backend/overview.md`.
- Kein Record in `src/Shared/` ändert sich.
- Kann-Sammlung budgeting-h9c3w: der Teilsatz zum `Guid.TryParse` der Anwendungs-Id ist mit dieser Task erledigt (der Conductor streicht ihn beim Integrieren).
