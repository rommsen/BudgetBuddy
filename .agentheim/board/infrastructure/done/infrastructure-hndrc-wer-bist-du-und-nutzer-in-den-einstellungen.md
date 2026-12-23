---
id: infrastructure-hndrc
title: "„Wer bist du?“ je Gerät, Nutzer in den Einstellungen, Name in der Historie"
status: done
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

## Outcome

BB weiß je Gerät, wer es benutzt, und schreibt nur noch mit bekanntem Nutzer.

- **Rand:** `Api.webApp` baut `LedgerApi`, `BudgetApi` und `CategoryApi` je Anfrage über `Remoting.fromContext` mit dem Nutzer aus `X-BB-User`. Jeder schreibende Endpoint läuft über `asUser` (`src/Server/Api.fs`). Ohne, mit unlesbarem oder unbekanntem Header kommt Status 200 mit dem Satz aus ADR 0121, auch bei den Befehlen, die nur Zustand schreiben. `byRomanNow` und `byRoman` sind weg.
- **Nutzer:** `src/Server/UserStore.fs` (Tabelle, Anlegen, Umbenennen) getrennt von den reinen Teilen in `src/Server/Users.fs`, dazu `UsersApi`.
- **Namen:** `UserName` an Buchung, Historienzeile, Bewegung, Pause und Target-Änderung, immer der heutige Name. Eine ungültige Referenz ist jetzt auch im Budget ein Lesefehler.
- **Client:** `src/Client/DeviceUser.fs`, `Components/Settings/{Users,UsersView,NameFields}.fs`. Feld, Fehler, Speichern und Tasten teilen sich die Karten „Personen“ und „Nutzer“ über `NameFields`.
- **Styleguide:** `Button.choiceRow`, `Navigation.userName`, `Card.still`, §7.11.

### Belege

- Gate: `VERIFY: PASS` (dotnet 7104, node 552), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.gate.log`. Danach kamen nur noch die vier Testlisten aus der Nachbesserung und ein Testname dazu (siehe unten).
- `npm run skizze:vergleich -- infrastructure-hndrc`: Exit 0, keine Unterschiede bei allen neun Breiten. `vergleich.mjs` nimmt der heutigen Umgebung die Kennungen und dem Knopf „Hinzufügen“ die Klassen `disabled:` und `aria-disabled:`, die `Button.view` immer trägt und die Skizze nicht zeigt; ohne diese zweite Anpassung meldet das Skript sie als Unterschied.
- `src/Tests/RequestUserTests.fs`: jeder schreibende Endpoint der drei Verträge über `Api.webApp`, ohne Nutzer abgelehnt und mit Lena geschrieben, dazu Lesen ohne Header und zwölf gleichzeitige Anfragen. Ein neuer Endpoint muss dort eingeordnet werden.
- `scripts/remoting-roundtrip.test.mjs`: frischer Server liefert Roman und Lena, Schreiben vor und nach der Wahl. `scripts/wer-bist-du.test.mjs`: zweiter Tab, Neuladen, Fokus bei 412 px.
- Drei Layout-Zustände (`einstellungen`, `budget-historie`, `budget-historie-tab`) einzeln ohne Verletzung gemessen. Die Sweeps liefen nicht.
- Screenshots je 412 und 1440 px: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc-shots/`.
- Die Tests entstanden zusammen mit dem Code, nicht davor. Eine Gegenprobe mit Mutanten gab es nicht.

### Erster Gate-Lauf rot, Ursache behoben

Der erste volle Lauf war rot (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.gate-1-rot.log`): „Urheber je Befehl: Lena entscheidet.Memo einer Umbuchung“. Es war keine Zeitüberschreitung. `newRowsOf` zählt neue Zeilen im ganzen Log, und Testlisten außerhalb von `TestGroups.InMemoryDb` schrieben gleichzeitig in die geteilte Datenbank.

- Sieben Listen sind jetzt in der Gruppe: `LedgerMemoTests` und `LedgerPayeeTests` (Historie), `TargetCheckQueryTests` (Ausgaben), `EventStoreTests`, `MoveMoneyTests` (Zuletzt verwendet), `BudgetMonthStartTests`, `LedgerHeldDuplicateTests` (Domäne). Welche davon den roten Lauf auslöste, ist nicht einzeln nachgewiesen. `newRowsOf` prüft unverändert scharf, der zweite Nutzer `RequestUserTests` liegt in der Gruppe.
- Danach war „Zuletzt verwendet“ zweimal rot: Der Fall setzte voraus, dass seine Verschiebungen die jüngsten im geteilten Log sind, `RequestUserTests` schreibt aber mit der Uhr des Rechners. Er nimmt jetzt einen Zeitpunkt im Jahr 2090.
- Danach zwei Expecto-Läufe und das volle Gate grün. Kein Timeout im Repo oder im Lauf geändert.
- Nach dem Verifier-FAIL in Iteration 1 hat der Conductor vier weitere Listen in die Gruppe genommen: `TargetChangeTests` und `TargetPauseTests` (Grenze), `TargetsApplyTests` (vergangene Monate), `LedgerBookingCaptureTests` (Kategorie zum Payee). Eine vorübergehende Sonde führte alle 5745 Fälle außerhalb der Gruppe einzeln aus und maß `MAX(position)` in `events`: Nur diese vier Listen schrieben. Neun FsCheck-Fälle maß sie nicht. Das volle Gate auf diesem Stand läuft als Endstand-Gate nach dem Review-Lauf.

### Entscheidungen

- Beide Historien zeigen „<Name> in BB“ (in Großbuchstaben im Kürzel), nicht nur den Namen: So steht es im Kriterium für das Kassenbuch. Für die Budget-Historie verlangt es nur den Namen, dort ist es eine eigene Entscheidung, damit beide gleich aussehen (Punkt für die Prüfliste). Das kostet am Handy etwas Breite.
- Quick Add heißt in der Herkunft jetzt auch „<Romans Name> in BB“, „Quick Add“ steht nirgends mehr.
- Ein Name hat höchstens 30 Zeichen. Ein langer Name bricht im Kürzel um und kürzt sich in der Seitenleiste, „Einstellungen“ bleibt dort ganz.
- Die Ablehnung gilt für `LedgerApi`, `BudgetApi` und `CategoryApi`. Einstellungen (auch die Lena-Farbe und die Konten), Regeln, Abruf und Steckbriefe schreiben weiter ohne Nutzer.
- Die Karte „Wer bist du?“ nutzt den neuen Baustein `Card.still`, die Skizze nennt `Card.view`. Beide sehen gleich aus.
- Ohne Nutzer kommt nur dieser eine Grund, Eingabefehler prüft BB erst danach.

### README-Deltas

Alle fünf Prüfungen enden mit Exit 0, „Ganz nachlesen“ ohne Einträge.

- infrastructure: Block `README_DELTA`.
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.delta-ledger.iter-1.json` mit `--hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.hand-ledger.md`
- budgeting: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.delta-budgeting.iter-1.json` mit `--hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.hand-budgeting.md`
- design-system: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.delta-design-system.iter-1.json`

- factsheets: nur Handänderungen, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-hndrc.hand-factsheets.md`

Die Handänderungen stehen nur in den drei Dateien, weil `--hand` alle Paare auf eine README anwendet.

### Nachtrag ADR 0121

**Nachtrag 2026-12-23 (infrastructure-hndrc):** Punkt 5 ist umgesetzt, `src/Server/Api.fs` setzt nicht mehr fest Roman. Die Ablehnung gilt für jeden schreibenden Endpoint von `LedgerApi`, `BudgetApi` und `CategoryApi`, auch für die, die nur Zustand schreiben. Einstellungen, Regeln, Abruf, Steckbriefe, `UsersApi` und `/bot/` brauchen keinen Header. Eine ungültige Referenz ist auch beim Lesen des Budgets ein Fehler. Schema und Saat der Nutzer liegen in `src/Server/UserStore.fs`, die festen Ids weiter in `src/Server/Users.fs`.

### Nach dem Review-Lauf (2026-12-23)

`npm run skizze:vergleich -- infrastructure-hndrc` meldet jetzt je Breite einen Unterschied: `settings-users-hint` gibt es nur in BB. Das ist die leere Live-Region des gelben Hinweises, wie in der Karte „Personen“. Leer nimmt sie keinen Platz ein, sichtbar ändert sich nichts.
