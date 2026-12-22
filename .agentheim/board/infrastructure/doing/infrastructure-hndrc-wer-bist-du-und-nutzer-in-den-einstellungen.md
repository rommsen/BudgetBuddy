---
id: infrastructure-hndrc
title: "„Wer bist du?“ je Gerät, Nutzer in den Einstellungen, Name in der Historie"
status: doing
type: feature
context: infrastructure
created: 2026-12-22
completed:
depends_on: [infrastructure-dt2ta]
blocks: [ledger-p2hd0]
tags: [backend, frontend, multi-user, einstellungen]
related_adrs: [0083, 0087]
related_research: []
prior_art: []
---

## Why
Erst mit der Auswahl trägt eine Änderung den richtigen Menschen.

## What
`UsersApi` (`getUsers`, `addUser`, `renameUser`), Header, `fromContext`, Ablehnung ohne Nutzer, Dialog, Karte, Namen in den Historien.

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
- [ ] GIVEN zwei gleichzeitige Anfragen mit verschiedenen Headern über `Api.webApp` THEN tragen ihre Ereignisse verschiedene `actor_ref`.
- [ ] GIVEN kein, ein unlesbarer oder ein unbekannter Header WHEN ein Schreibbefehl von Kassenbuch oder Budget läuft THEN 200 mit dem Satz unter „Fehlender oder unbekannter Nutzer“, kein Ereignis. Der Test deckt jeden schreibenden Endpoint ab.
- [ ] GIVEN kein Header THEN antworten alle Leseabfragen wie bisher.
- [ ] GIVEN kein gemerkter Nutzer und geladene Liste THEN fragt BB einmal; nach der Wahl und nach Neuladen nicht mehr. GIVEN eine gemerkte unbekannte Id THEN fragt BB neu.
- [ ] Wechsel in den Einstellungen gilt sofort, auch in einem zweiten offenen Tab.
- [ ] Leerer, zu langer und doppelter Name werden abgelehnt, alle Gründe zusammen. Es gibt kein Löschen.
- [ ] Historie und Herkunft zeigen „<Name> in BB“, alte Ereignisse und QuickAdd zeigen Romans Namen, Budget-Historie nennt den Namen je Eintrag. Eine Umbenennung wirkt auch auf alte Einträge.
- [ ] `RemotingPipelineTests`, `RemotingEndpointNegativeTests` und die Verdrahtungsmuster sind nachgezogen, Bob unter `/bot/` läuft ohne Header.
- [ ] `npm run skizze:vergleich -- infrastructure-hndrc` endet mit Exit 0, Abweichungen nur die genannten. Eingaben bei 412 px bedienbar.
- [ ] Ab `lg` steht der Name des Nutzers dieses Geräts am Eintrag „Einstellungen“ der Seitenleiste.
- [ ] GIVEN ein frisch gestarteter Server THEN liefert `getUsers` Roman und Lena (belegt den Aufruf von `initializeUsersSchema` in `Program.fs`, `scripts/remoting-roundtrip.test.mjs`).
- [ ] Jeder schreibende Endpoint von Kassenbuch und Budget reicht den Nutzer aus dem Header durch, belegt mit Lena.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Entscheidungen Roman, 2026-12-22: Nutzer ohne Login, Rechte und Passwort. Nur zuweisen, ohne Fragetext und Antwort. Nachricht 5 Minuten nach der letzten Frage, nur Name und Zahl. Skizzen vor dem Bau.

Skizze von Roman freigegeben am 2026-12-22. Skizzen: `design/skizzen/infrastructure-hndrc/` (`wer-bist-du`, `einstellungen`). Die Karte „Kassenbuch: Lena fragen“ entfällt erst mit ledger-p2hd0 („<Nutzer> fragen“).

Aus dem Review von infrastructure-dt2ta: `byRomanNow` und `byRoman` in `Server/Api.fs` ersetzt eine gemeinsame Funktion, die den Nutzer aus dem Header bestimmt (Zeitpunkt als Parameter, die Budget-API hat eine eingespeiste Uhr). Mit `getUsers`, Anlegen und Umbenennen die reinen Teile von `Server/Users.fs` (`Decision`, Ids) vom Datenbankzugriff trennen. Die Zuletzt-Chips bleiben gemeinsam für alle Nutzer.

Dateien: `Shared/{Api,Domain,Budgeting}.fs`, `Server/{Api,Users,Validation}.fs`, `Server/{Ledger,Budgeting}/QueryHandlers.fs`, `Client/{Api,State,Types,View}.fs`, `Client/Components/Settings/*`, `Client/Components/Ledger/View.fs`, `Client/Components/Budget/HistoryView.fs`, Fixtures in `scripts/`.
