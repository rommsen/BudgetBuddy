---
id: infrastructure-dt2ta
title: "Nutzer anlegen und den Urheber durch alle Befehle führen"
status: doing
type: feature
context: infrastructure
created: 2026-12-22
completed:
depends_on: []
blocks: [infrastructure-hndrc]
tags: [backend, multi-user, events, urheber]
related_adrs: [0083, 0084, 0066]
related_research: []
prior_art: []
---

## Why
`events` ist append-only, der Urheber muss stimmen, bevor ein zweiter Nutzer schreibt. Der große mechanische Umbau läuft allein, damit infrastructure-hndrc („Wer bist du?“) und ledger-p2hd0 („<Nutzer> fragen“) klein bleiben.

## What
`UserId`, Tabelle `users` mit Saat, `UserInBb of UserId`, `Decision` statt `now` in allen Schreibbefehlen von Kassenbuch und Budget. Am Rand steht noch fest Roman.

### Entwurf: Nutzer
**Empfehlung: Kontext `infrastructure`, Tabelle `users (user_id, name, position)`, `UserId of Guid` in `Shared/Domain.fs`, reiner Zustand (ADR 0083).**
- Gegen `ledger`: budgeting braucht den Urheber ebenso. Gegen einen eigenen Kontext: eine Tabelle, zwei Befehle, eine Regel. Gegen `factsheets`: Roman hat zwei Listen entschieden.
- Vorbild ist die Personenliste (`Server/Factsheets/CommandHandlers.fs:82-104`): Name ohne Rand 1 bis 80 Zeichen, eindeutig ohne Groß- und Kleinschreibung.

**Alte Ereignisse:** zwei feste Guids im Code, `romanUserId` und `lenaUserId`. `UserInBb` wird zu `UserInBb of UserId`.
- Lesen (`actorFromColumns`, `Ledger/Events.fs:2606`): `UserInBb` ohne Referenz ergibt Roman, mit gültiger Guid diesen Nutzer, mit ungültiger einen Fehler. `QuickAdd` bleibt eine eigene Art, nur die Anzeige nennt Roman.
- Schreiben: immer mit Id. `events` bleibt unverändert.
- Gegen eine Einstellung „Standardnutzer“: Wer sie ändert, verschiebt die Urheber der ganzen Historie.

**Frische Datenbank:** Roman und Lena werden immer gesät, `ON CONFLICT(user_id) DO NOTHING`, damit ein Neustart keine Umbenennung überschreibt. Den Zustand „kein Nutzer“ gibt es damit nicht. Die Namen stehen schon heute im öffentlichen Repo.

**Löschen:** gibt es nicht, auch kein Deaktivieren. Entschieden sind Anlegen und Umbenennen, ein Tippfehler wird umbenannt. Der architect schlug Deaktivieren vor. Das bräuchte Regeln für offene Fragen, Topic und Geräte und lässt sich später ergänzen.

**Unbekannter Nutzer im Header:** Schreiben wird abgelehnt (Entwurf „Urheber im Befehl“). Der Client gleicht beim Start die gemerkte Id mit der Liste ab, vergisst eine unbekannte und fragt neu. Das deckt eine zurückgespielte Datenbank ab.

### Entwurf: Urheber im Befehl
**Empfehlung: Header `X-BB-User` mit der Id, `Remoting.fromContext` für Ledger und Budget, danach ein expliziter Parameter.**
- `now: DateTime` der Schreibbefehle wird zu `by: Decision = { At: DateTime; User: UserId }`. Die Zahl der Argumente bleibt gleich. In Tests ändert sich je Aufruf ein Wert (`now` zu `romanAt now`). Gezählt sind rund 350 Aufrufe von Ledger- und 85 von Budget-Befehlen, `UserInBb` steht 233-mal in 42 Testdateien.
- Mit dem Pflichtargument an `UserInBb` meldet der Compiler jede Stelle.
- Budget: `toNewEvent` (`Budgeting/Events.fs:869`) bekommt `Decision` und setzt `ActorRef` nur, wenn `actorKindOf` (`:315`) `UserInBb` ergibt. `EventMigration.fs:432` bleibt unberührt.
- Bob und Import behalten ihren Actor als Parameter (`CommandHandlers.fs:120`).

**Gegen `AsyncLocal` am Append-Engpass:** Der Diff wäre viel kleiner. `events` ist aber append-only (`EventStore.fs:116-119`), eine falsche Zuordnung bleibt für immer. Die Regel `domain-purity.md` verlangt Werte als Parameter, und ein Hintergrundlauf aus einer Anfrage erbte den Nutzer still. Rückfallweg, falls der Umbau scheitert: `AsyncLocal`, das beim Anhängen ohne Nutzer wirft.

**Fehlender oder unbekannter Nutzer:** Jeder Schreibbefehl in Kassenbuch und Budget antwortet mit `Error` im Ergebnis bei Status 200. Lesen geht immer. Text: „Nicht gespeichert: BudgetBuddy weiß nicht, wer du bist. Bitte die Seite neu laden.“
- Ein 401 oder eine Ausnahme käme beim Client nur als „Http error (401)“ an, der Satz stünde im Rumpf. Die betroffenen Endpoints liefern `Result<_, string>` (`Shared/Api.fs`), auch ein alter Client zeigt den Satz.
- Gegen „dann eben Roman“: Lenas offener Tab schriebe nach dem Deploy unkorrigierbar als Roman. Preis: jedes offene Gerät lädt einmal neu. Das weicht von der bisherigen Linie ab, dass alte Clients weiter buchen, und steht deshalb im ADR von infrastructure-dt2ta (Nutzer und Urheber).

**Client:** Auswahl in `localStorage`, beim Laden gelesen, nach Auswahl oder Wechsel `location.reload()`. Andere Tabs laden über das `storage`-Ereignis neu.

**Fallen**
- Giraffe: `fromContext` braucht keinen neuen Handler im `choose`, die `next ctx`-Falle entfällt. Das neue Interface `UsersApi` braucht eine Zeile in `RemotingPipelineTests.fs`, jeder neue Endpoint eine in `RemotingEndpointNegativeTests.fs`.
- Playwright: Die Frage „Wer bist du?“ erscheint erst, wenn die Nutzerliste geladen ist, denn sie zeigt deren Namen. Fixtures ohne Mock für `getUsers` bekommen dann keinen Dialog, die bestehenden Tests bleiben damit weitgehend unberührt. Scheitert das Laden in der Produktion, bleibt BB lesbar, Schreiben meldet den Satz oben.
- `LedgerOrigin` bekommt keinen neuen Fall: eine geänderte Union bricht alte Clients. Der Name kommt als eigenes Optionsfeld (`UserName: string option`) an `LedgerHistoryLine`, `LedgerEntryView`, `HistoryMovement`, `HistoryPause` und `HistoryTargetChange`.

## Acceptance criteria
- [ ] GIVEN ein Ereignis `UserInBb` ohne `actor_ref` THEN liest es sich als Roman; mit gültiger Guid als dieser Nutzer; mit ungültiger als Fehler.
- [ ] GIVEN eine Entscheidung in Kassenbuch oder Budget THEN trägt jede neue Zeile mit `actor_kind = 'UserInBb'` Romans Id in `actor_ref`.
- [ ] Import, Regel, Order-ID-Abgleich, Bob und Depot schreiben `actor_kind` und `actor_ref` wie vorher.
- [ ] GIVEN eine Buchung, die ein anderer Nutzer in BB erfasst hat THEN lässt sie sich verwerfen; eine von Bob nicht.
- [ ] GIVEN eine leere Datenbank THEN gibt es Roman und Lena mit festen Ids; GIVEN Lena heißt „Helena“ und BB startet neu THEN bleibt „Helena“.
- [ ] Replay = Zustand auf einem Log mit alten und neuen Ereignissen. Keine Änderung an bestehenden Zeilen in `events`.
- [ ] Die Oberfläche ist unverändert, „Roman in BB“ steht weiter da.
- [ ] Ein ADR (global) hält Nutzer ohne Login, die zwei festen Ids, den Urheber in `actor_ref` und die Ablehnung ohne Nutzer fest; ADR 0083 bekommt einen Nachtrag.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Entscheidungen Roman, 2026-12-22: Nutzer ohne Login, Rechte und Passwort. Nur zuweisen, ohne Fragetext und Antwort. Nachricht 5 Minuten nach der letzten Frage, nur Name und Zahl. Skizzen vor dem Bau.

Header, `fromContext`, Ablehnung und Anzeige der Namen baut erst infrastructure-hndrc („Wer bist du?“). Keine sichtbare Änderung, keine Skizze.

Dateien: `Shared/Domain.fs`, neu `Server/Users.fs`, `Server/Program.fs`, `Server/Api.fs`, `Server/Ledger/{Events,Domain,CommandHandlers,Persistence,QueryHandlers}.fs`, `Server/Budgeting/{Events,Persistence,CommandHandlers}.fs`, rund 45 Testdateien, `StructureGuardTests.fs`. README-Deltas: infrastructure, ledger, budgeting.
