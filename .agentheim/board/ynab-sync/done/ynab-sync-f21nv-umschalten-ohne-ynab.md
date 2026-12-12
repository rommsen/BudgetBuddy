---
id: ynab-sync-f21nv
title: "Umschalten auf „ohne YNAB“ in den Einstellungen: Rückfrage wie „Bank trennen?“, letzter Spiegel-Lauf, in YNAB ausgeblendete Kategorien deaktivieren und danach sichtbar, bei Fehlschlag Ausweg ohne letzten Abruf (Etappe 4 Punkt 7, Teil 2)"
status: done
type: feature
context: ynab-sync
created: 2026-12-11
completed:
depends_on: [ynab-sync-t62zr]
blocks: [ynab-sync-hvgyk]
tags: [etappe-4, ohne-ynab, schalter, client, server]
related_adrs: [0106, 0112, 0083, 0088]
related_research: []
prior_art: [ynab-sync-t62zr]
---

## Why
Etappe 4 Punkt 7. `ynab-sync-t62zr` hat die Entscheidung „ohne YNAB“ gebaut (Einstellung `without_ynab_since`,
`YnabTarget.WithoutYnabSettingKey`) und jede YNAB-Stelle daran gehängt, setzt sie aber nirgends. Diese Task gibt Roman
den einen Knopf dafür. Es gibt keinen Rückweg (Roman, 2026-12-10).

Entscheidungen Roman (2026-12-11):
- Ort: Einstellungen, in der Karte „YNAB Verbindung“, mit Rückfrage, die sagt, dass es keinen Rückweg gibt.
- Scheitert der letzte Spiegel-Lauf, wird nicht umgeschaltet; BB zeigt den Grund und bietet „Ohne letzten Abruf
  umschalten“ an (nach dem 2. Februar ist YNAB sicher nicht mehr erreichbar).
- In YNAB ausgeblendete Kategorien werden beim Umschalten in BB deaktiviert (Fahrplan Etappe 4 Punkt 2).
- Der Token bleibt gespeichert, bis der Rückbau ihn entfernt.

Entscheidungen Roman (2026-12-12, beim Verfeinern):
- Mit dem Umschalten filtert „in YNAB ausgeblendet“ nichts mehr. Heute blendet BB diese Kategorien auf der Seite
  Kategorien (`CategoryList.categoryPageGroups`), im Picker (Abschnitt „ausgeblendet“), auf der Budget-Seite und bei
  Bob (`Ledger/Bot/Domain.fs`) aus. Danach stehen sie als in BB deaktiviert da und lassen sich wieder aktivieren; eine
  mit Geld bleibt aktiv und ist sichtbar. Sonst blieben sie unsichtbar, auch mit Geld, und Roman käme nie wieder an sie.
- Die Rückfrage läuft wie „Bank trennen?“ der Karte Comdirect: Bestätigen schließt sie, der auslösende Knopf trägt den
  Lauf. Keine neue DS-Variante (`BottomSheet.confirmDanger` hat weder `IsBusy` noch einen Platz für einen Fehler).

## What
### Server
- Befehl `leaveYnab` (Weg nach `rules/semantic-messaging.md`) mit einem Schalter `withLastMirror: bool`:
  1. Ist „ohne YNAB“ schon gesetzt: nichts tun, Ergebnis „schon ohne YNAB seit <Datum>“ mit dem ersten Zeitpunkt.
  2. Nur mit `withLastMirror`: ein letzter Spiegel-Lauf über `mirrorYnabBudgetWith` (der Weg von „Jetzt spiegeln“,
     mit Einzel-Flug-Schutz `runMirrorGuarded`). Scheitert er, wird nichts gesetzt, nichts deaktiviert, kein Merkmal
     geändert; das Ergebnis trägt den Grund.
  3. Jede Kategorie und Gruppe der Kategorienliste mit `HiddenInYnab` (nicht `DeletedInYnab`, nicht intern, nicht
     „Credit Card Payments“), die in BB noch aktiv ist, wird deaktiviert, mit denselben Prüfungen und Schreibzugriffen
     wie auf der Seite Kategorien (`deactivationCheck` mit Verfügbar aus dem Stand des laufenden Monats und BBs Soll
     der künftigen Monate; für Gruppen der Weg von `setCategoryGroupActiveWith`). Lehnt die Prüfung ab (Geld, kein Stand
     des laufenden Monats, künftige Monate nicht lesbar), bleibt die Kategorie aktiv und steht mit Name und Grund im
     Ergebnis. `setCategoryActiveWith` selbst passt nicht: es sucht in `categoryPageGroups`, die ausgeblendete
     Kategorien gerade herausfiltert, und fände keine.
  4. In einem Schritt (eine Transaktion): `hidden_in_ynab` in der Kategorienliste für alle Gruppen und Kategorien auf 0
     und „ohne YNAB“ mit dem Zeitpunkt der injizierten Uhr setzen. Weil der Spiegel mit dem Schalter nicht mehr läuft,
     schreibt niemand das Merkmal wieder; jede Stelle, die heute nach ihm filtert, zeigt die Kategorien dann von selbst,
     als deaktiviert (BBs Zustand `Deactivated`) oder, bei Geld, als aktiv.
- Ohne letzten Abruf (`withLastMirror = false`) laufen Schritt 1, 3 und 4: deaktiviert wird nach den Merkmalen aus dem
  letzten gelungenen Spiegel-Lauf, denn das braucht YNAB nicht. (Bisher stand hier „überspringt Schritt 3“. Mit dem
  wegfallenden Filter stünden die ausgeblendeten Kategorien dann aktiv in jeder Liste.) Der Client bietet diesen Weg nur
  nach einem gescheiterten Lauf an; der Server prüft das nicht.
- Sperre: eine eigene Sperre für `leaveYnab`, so gebaut wie `CategoryCommandGuard`, aber eine andere Instanz. Zwei
  Aufrufe gleichzeitig ergeben einen Lauf, der zweite sieht danach Schritt 1. `CategoryCommandGuard` ist ein
  `SemaphoreSlim(1,1)` und nicht wiedereintrittsfähig: wer die Deaktivierung innerhalb von `CategoryCommandGuard.exclusive`
  aufruft, darf nicht selbst schon darin stehen. Das Deaktivieren in Schritt 3 hält `CategoryCommandGuard`, damit es nicht
  mit einem Befehl der Seite Kategorien kollidiert.
- Shared: Endpoint `leaveYnab: bool -> Async<Result<LeaveYnabResult, string>>` in der Settings-API (oder wo der Worker es
  nach `src/Shared/Api.fs` passender findet). `LeaveYnabResult` trägt den Zeitpunkt, ob es schon vorher gesetzt war, und
  die aktiv gebliebenen Kategorien und Gruppen mit Name und Grund. Neues Feld `WithoutYnabSince: DateTime option` in
  `AppSettingsView`. Pipeline-Test, Negativtabelle (`RemotingEndpointNegativeTests`) und Playwright-Fixtures in
  `scripts/*.test.mjs` im selben Schritt (CLAUDE.md, Laufzeitfallen). Live-Anschluss im Strukturwächter (`apiWirings`)
  mit Mutante (Test-Doktrin Punkt 3).

### Client (Einstellungen, Karte „YNAB Verbindung“)
- Unten in der Karte ein Knopf „Ohne YNAB weiter“ (`Button.DangerOutline`), im Lesemodus der Karte, so platziert und
  verdrahtet wie „Bank trennen“ in der Karte Comdirect (`src/Client/Components/Settings/View.fs` um 596 bis 630).
- Klick öffnet im Fluss der Karte `BottomSheet.confirmDanger` in einem `pt-3`-Block, am Handy und am PC:
  - Titel „Ohne YNAB weiter?“, Text: „BB holt ein letztes Mal alles aus YNAB, deaktiviert die in YNAB ausgeblendeten
    Kategorien und schreibt danach nichts mehr nach YNAB. Das lässt sich nicht zurücknehmen.“
  - Bestätigen-Text „Ohne YNAB weiter“, `ReturnFocus` auf den Knopf der Karte.
- Bestätigen schließt die Rückfrage; der Knopf „Ohne YNAB weiter“ bleibt stehen und trägt den Lauf (`IsBusy`,
  fokussierbar), ein zweiter Klick schickt nichts.
- Scheitert der Lauf: der Grund steht in der Karte als `ErrorDisplay.cardCompact` (wie `bankDisconnectNote` mit
  `SettingsNote.Failed`, kein Toast, `rules/task-ui-vorgaben.md`). Der Knopf heißt jetzt „Ohne letzten Abruf umschalten“
  und öffnet eine zweite Rückfrage `confirmDanger`: Titel „Ohne letzten Abruf umschalten?“, Text: „BB konnte YNAB nicht
  erreichen. BB schaltet ohne letzten Abruf um, deaktiviert die in YNAB ausgeblendeten Kategorien nach dem letzten
  Stand und schreibt danach nichts mehr nach YNAB. Das lässt sich nicht zurücknehmen.“, Bestätigen-Text „Umschalten“.
  Danach derselbe Ablauf mit `withLastMirror = false`. Scheitert auch dieser Aufruf (Server oder Netz), steht der Grund
  wieder als `cardCompact`, der Knopf bleibt „Ohne letzten Abruf umschalten“.
- Gelingt es: Die Einstellungen werden neu geladen. Die Karte zeigt „Ohne YNAB seit <Datum>“ (Datum nach Berliner
  Kalender, deutsches Format) und, falls Kategorien aktiv blieben, darunter „Aktiv geblieben:“ mit je einer Zeile
  „<Name>: <Grund>“. Diese Liste steht nur direkt nach dem Umschalten in der Karte, sie wird nicht gespeichert.
- Ist „ohne YNAB“ gesetzt (`WithoutYnabSince` in `AppSettingsView`), zeigt die Karte diesen Stand ohne Knopf. Alles andere
  an YNAB-Texten der Seite räumt `ynab-sync-hvgyk` ab.

## Acceptance criteria
- [ ] GIVEN ein YNAB-Ziel, ein Spiegel-Port, der gelingt, und in der Kategorienliste zwei in YNAB ausgeblendete
      Kategorien (eine leer, eine mit Geld im Stand des laufenden Monats) und eine ausgeblendete leere Gruppe, WHEN
      `leaveYnab true` läuft, THEN ist der Spiegel genau einmal gelaufen, die leere Kategorie und die Gruppe sind in BB
      deaktiviert, die mit Geld nicht und steht mit Name und Grund im Ergebnis, `hidden_in_ynab` ist überall 0 und „ohne
      YNAB“ ist mit dem Zeitpunkt der injizierten Uhr gesetzt.
- [ ] GIVEN derselbe Stand nach dem Umschalten, WHEN die Seite Kategorien (`categoryPageGroups`), der Picker und Bobs
      Kategorienliste gelesen werden, THEN steht die leere Kategorie als deaktiviert auf der Seite Kategorien, die mit Geld
      als aktiv in Seite, Picker und Bobs Liste, und keine Kategorie trägt mehr `Hidden = true`.
- [ ] GIVEN eine in YNAB gelöschte Kategorie (`DeletedInYnab`), WHEN `leaveYnab` läuft, THEN bleibt sie, wie sie war,
      und taucht auf der Seite Kategorien nicht auf.
- [ ] GIVEN ein Spiegel-Port, der scheitert, WHEN `leaveYnab true` läuft, THEN ist nichts gesetzt, nichts deaktiviert,
      `hidden_in_ynab` unverändert, und das Ergebnis trägt den Grund.
- [ ] GIVEN ein Spiegel-Port, der wirft, und eine ausgeblendete leere Kategorie, WHEN `leaveYnab false` läuft, THEN ist
      „ohne YNAB“ gesetzt, kein Spiegel gelaufen, die Kategorie deaktiviert und `hidden_in_ynab` überall 0.
- [ ] GIVEN kein Stand des laufenden Monats, WHEN `leaveYnab` läuft, THEN wird trotzdem umgeschaltet, und jede
      ausgeblendete Kategorie steht mit `NoCurrentMonthStateText` als aktiv geblieben im Ergebnis.
- [ ] GIVEN „ohne YNAB“ schon gesetzt, WHEN `leaveYnab` erneut läuft (beide Varianten), THEN bleibt der erste Zeitpunkt,
      kein Spiegel läuft, nichts wird deaktiviert, und das Ergebnis sagt „schon gesetzt“.
- [ ] GIVEN zwei gleichzeitige Aufrufe, THEN läuft der Spiegel einmal und der Zeitpunkt wird einmal gesetzt; belegt ohne
      feste Wartezeit (Zähler wie `CategoryCommandGuard.waitingCount`).
- [ ] GIVEN ein Befehl der Seite Kategorien läuft gleichzeitig, THEN endet `leaveYnab` (kein Hänger), beide Ergebnisse
      sind gespeichert.
- [ ] `getSettings` liefert `WithoutYnabSince`, aber weiter keinen Token (`SettingsSecretsTests`).
- [ ] Endpoint `leaveYnab`: Pipeline-Test, Zeile in der Negativtabelle, Live-Anschluss im Strukturwächter mit Mutante.
- [ ] Client-`update` unter .NET, als Aufzählung der Reihenfolgen (Doktrin Punkt 20): Knopf, Rückfrage, Abbrechen,
      Bestätigen, Lauf scheitert (Grund in der Karte, Knopf umbenannt), zweite Rückfrage, Abbrechen, „Umschalten“,
      Erfolg (Einstellungen neu geladen, aktiv gebliebene Kategorien im Modell). Während eines Laufs schickt ein zweiter
      Klick nichts.
- [ ] `[flow:ohne-ynab]` in `FLOWS` (`scripts/browser-usage.mjs`): Einstellungen, „Ohne YNAB weiter“, bestätigen, die Karte
      zeigt „Ohne YNAB seit …“ (API gemockt). Für die offene Rückfrage im Layout-Sweep kein neuer Zustand, wenn
      „Bank trennen?“ die Lage schon zeigt; sonst wird jener Zustand um die Karte YNAB erweitert (Doktrin Punkt 5).
      Für den Fehlschlag (Grund in der Karte, Knopf „Ohne letzten Abruf umschalten“) ein Zustand im Layout-Sweep, sofern
      `MAX_LAYOUT_STATES` es zulässt, sonst ein bestehender Zustand der Einstellungen erweitert.
- [ ] Fokus und Tasten beider Rückfragen wie `BottomSheet.confirmDanger` (Abbrechen hat beim Öffnen den Fokus, Escape
      bricht ab, `ReturnFocus` auf den Knopf der Karte), belegt durch den Tasten-Sweep.
- [ ] Die Karte mit offener Rückfrage, während des Laufs, nach einem Fehlschlag und nach dem Umschalten ist bei 412 px und
      am PC lesbar, nichts springt. [human-eye]
- [ ] README ynab-sync beschreibt das Umschalten und den Wegfall des Filters; die Sätze aus `ynab-sync-t62zr` mit „ohne
      Aufrufer in der Produktion bis ynab-sync-f21nv“ (ynab-sync, budgeting, ledger, banking-import) werden zu heutigem
      Verhalten, Handänderungen per `--hand` geprüft. README budgeting nennt, dass ausgeblendete Kategorien nach dem
      Umschalten als deaktiviert auf der Seite Kategorien stehen; der Kommentar an `ListedGroup` („bis zum Schalter
      mitgeführt“) stimmt mit dem Verhalten überein.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; `npm run test:sweeps` grün im Verifier (sichtbare UI-Änderung).

## Notes
- Keine Skizze: der Aufbau folgt „Bank trennen?“ in der Karte Comdirect (Entscheidung Roman 2026-12-12). Ob die
  Prüfliste einen Punkt bekommt, entscheidet der Conductor nach dem Bau (Sichtprüfung nach CLAUDE.md, Prüfliste (a)).
- Der Knopf wird erst gedrückt, wenn alles für Punkt 7 gebaut ist (`ynab-sync-hvgyk` eingeschlossen). Das steht im
  Fahrplan, nicht im Code.
- „Ohne YNAB“ ist Zustand, kein Ereignis (ADR 0083: es geht nicht um Geld). Das Deaktivieren der Kategorien schreibt,
  was der Weg der Seite Kategorien heute schreibt (ADR 0088 Punkt 2).
- Filterstellen für `HiddenInYnab`/`Hidden` heute (Stand 2026-12-12): `CategoryList.categoryPageGroups` (Zeile 246, 254),
  `Budgeting/Categories.fs` um 541 (Picker, `Hidden`), `Budgeting/QueryHandlers.fs` um 259 (Budget-Seite),
  `Ledger/Bot/Domain.fs` um 103 (Bob), im Client `CategoryPicker.fs` und `CategoryMultiSelect.fs` (Abschnitt
  „ausgeblendet“). Weil Schritt 4 das Merkmal in der Liste auf 0 setzt, folgen alle davon, ohne dass ihr Code sich
  ändert. Den dann leeren Abschnitt „ausgeblendet“ im Picker räumt `ynab-sync-hvgyk` oder eine Kann-Zeile ab.
- Die Schattenprüfung der Kategorienliste (`HiddenDiffers`, `CategoryList.fs` um 285) vergleicht mit YNAB und läuft nur
  mit YNAB-Ziel, nach dem Umschalten also nicht mehr.

## Outcome

Der Schalter „ohne YNAB“ aus ynab-sync-t62zr hat jetzt seinen Knopf (Etappe 4 Punkt 7, Teil 2). In der Produktion setzt ihn nur Roman, über „Ohne YNAB weiter“ in der Karte „YNAB Verbindung“ der Einstellungen.

**Server**
- `src/Server/LeaveYnab.fs` (neu, Context ynab-sync): `leaveYnabWith connect lastMirror figures currentMonth now withLastMirror` unter der eigenen Sperre `LeaveYnabGuard` (wie `CategoryCommandGuard`, mit `waitingCount`). Schritt 1: schon gesetzt, dann `AlreadyWithoutYnab` mit dem ersten Zeitpunkt, nichts geändert. Schritt 2: nur mit letztem Abruf `lastMirror`; Fehler oder Wurf ergibt `Error "Letzter Abruf aus YNAB gescheitert, nicht umgeschaltet: <Grund>"` (Wurf: „Der Grund steht im Server-Log.“), nichts geändert. Schritt 3 und 4 in `Categories.leaveYnabInListWith`.
- `src/Server/Budgeting/Categories.fs`: `hiddenInYnabToDeactivate` (rein: ausgeblendete, in BB noch aktive Kategorien der Art `Normal` und Gruppen, ohne gelöschte, ohne interne Gruppe und „Credit Card Payments“) und `leaveYnabInListWith` unter `CategoryCommandGuard`: Verfügbar aus `figures`, Soll künftiger Monate in einer Abfrage (`futureAssignedForOn`), `deactivationCheck` und `groupDeactivationCheck`, Schreiben über `setCategoryActiveOn` und `setCategoryGroupActiveOn`; ohne Stand jede mit `NoCurrentMonthStateText`, künftige Monate nicht lesbar mit `FutureAssignedUnreadableText` bzw. `GroupFutureAssignedUnreadableText`. Dann eine Transaktion: `CategoryList.clearHiddenInYnabInTransaction` (neu) und das Setzen von `without_ynab_since` (`Persistence.Settings.setPlainInTransaction`, neu; gelesen über `getPlainOn`). Ein Wurf ergibt `LeaveYnabNotSavedText`, nicht umgeschaltet.
- `src/Server/Api.fs`: `leaveYnabApiWith` (Uhr, Berliner Monat, Verfügbar über `pickerFiguresOn` wie die Seite Kategorien); `settingsApi` ist jetzt `settingsApi berlinZone` und steht vor `webApp`; Endpoint `leaveYnab` mit `Persistence.getConnection`, `Ledger.CommandHandlers.mirrorYnabBudget`, `liveLedgerActivityPort`, `DateTime.UtcNow`. `readSettingsForClient` füllt `WithoutYnabSince` (nicht lesbarer Wert: `None`).
- `src/Shared`: `AppSettingsView.WithoutYnabSince: DateTime option`, `StayedActive`, `LeaveYnabResult`, `SettingsApi.leaveYnab: bool -> Async<Result<LeaveYnabResult, string>>`.
- Kommentare nachgezogen: `ListedGroup` („YNABs Merkmale, die der Spiegel nachzieht“, beim Umschalten `HiddenInYnab` auf falsch), `YnabTarget.WithoutYnabSettingKey`.

**Client** (`src/Client/Components/Settings/`): `LeaveYnabState` (`LeaveReady`, `LeaveAsking`, `LeaveRunning`, `LeaveDone`), Nachrichten `RequestLeaveYnab`, `AbortLeaveYnab`, `ConfirmLeaveYnab`, `LeaveYnabFinished`, `LeaveYnabSettingsReloaded`, Ports `LeaveYnab` und `GetSettings`. Reine Sicht `leaveYnabCard`, Texte `LeaveYnabButtonText`, `LeaveWithoutMirrorButtonText`, `withoutYnabSinceText` (Berliner Kalender), `stayedActiveLine`. View: Knopf `Button.DangerOutline` in der Knopfzeile des Lesemodus (`data-leave-ynab`, `IsBusy` während des Laufs), Grund als `ErrorDisplay.cardCompact`, Rückfragen als `BottomSheet.confirmDanger` im `pt-3`-Block mit `ReturnFocus` auf den Knopf, danach „Ohne YNAB seit <Tag>“ und „Aktiv geblieben:“ mit Zeilen „<Name>: <Grund>“. „Bearbeiten“ schließt eine offene Rückfrage.

**Tests**
- `src/Tests/LeaveYnabTests.fs` (10, eigene Datenbank je Fall): Kriterien 1 bis 9, auch Wurf des Spiegels mit letztem Abruf, Seite/Picker/Bob nach dem Umschalten, gelöschte Kategorie, beide Sperren ohne feste Wartezeit (`LeaveYnabGuard.waitingCount`, `CategoryCommandGuard.waitingCount`).
- `src/Tests/SettingsLeaveYnabTests.fs` (5): Aufzählung aller Reihenfolgen von Knopf, Abbrechen, Bestätigen, Fehlschlag, Antwort fehlt und Erfolg bis Tiefe 8 durch das echte `update` mit eigenem Orakel (Zustand, Aufrufe samt Schalter, Neulesen, Karte); Neulesen nach Erfolg; Stand ohne Knopf; „Bearbeiten“; Berliner Tag.
- `SettingsSecretsTests` („ohne YNAB“ samt Zeitpunkt, kein Token), `RemotingPipelineTests` („leaveYnab antwortet über Api.webApp …“), Zeile `SettingsApi.leaveYnab` in `RemotingEndpointNegativeTests`, Muster in `apiWirings` (`StructureGuardTests`) mit 6 Mutanten (fremde Datenbank, ohne Spiegel, fremdes Kassenbuch, feste Uhr, fremde Zeitzone, immer mit letztem Abruf).
- Browser: `[flow:ohne-ynab]` in `scripts/settings-secrets.test.mjs`, Zeile in `FLOWS`. Layout-Sweep: kein neuer Zustand (`MAX_LAYOUT_STATES` 63 erreicht, „Bank trennen?“ steht nicht im Sweep), der Zustand `einstellungen` ist erweitert: Fehlschlag in der Karte YNAB und offene zweite Rückfrage. Tasten-Sweep: zwei Einträge in `POPOVERS` (beide Rückfragen, T10 mit neuer Prüfung `openFocus`: „Abbrechen“ hat beim Öffnen den Fokus), Gegenbeweis „verliert Abbrechen den Fokus“; der Gegenbeweis „Esc lässt den Fokus fallen“ nimmt jetzt auch einen nach dem Schließen zurückgegebenen Fokus weg.
- Fixtures mit `WithoutYnabSince: null`: `scripts/layout-states.mjs`, `ledger-filter-bar.mjs`, `move-money.test.mjs`, `settings-secrets.test.mjs`; F#-Konstruktionen von `AppSettingsView` und `SettingsPorts` in 15 Testdateien.
- Gegenprobe (je Mutante rot): ohne `clearHiddenInYnabInTransaction` 4 von 10 LeaveYnabTests rot; ohne `LeaveYnabGuard` und ohne `setCategoryActiveOn` 5 rot (darunter die beiden gleichzeitigen Aufrufe); `withLastMirror` im Client fest `true` macht die Aufzählung rot.

**Gate**: `./verify.sh` endet mit `VERIFY: PASS (dotnet 7064 grün, node 464 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. `npm run test:sweeps` einzeln gelaufen: `layout-invariants.test.mjs` 37 grün, `key-invariants.test.mjs` 20 grün.

**ADR**: Nachtrag „2026-12-12 (ynab-sync-f21nv)“ in `0112-schreibwege-ohne-ynab-ein-ynab-ziel-fuers-kassenbuch.md` (ganzer Text im ADRS-Block, `related_tasks` ergänzt).

**README-Deltas**:
- ynab-sync: README_DELTA oben (auch `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-f21nv.delta-ynab-sync.iter-1.json`): **Ohne YNAB (Schalter)** ersetzt (die beiden „ohne Aufrufer … bis ynab-sync-f21nv“ entfallen), neuer Bullet **Umschalten auf „ohne YNAB“** (samt Wegfall des Filters), Key command *LeaveYnab*. `npm run check:readme-delta -- --bc ynab-sync --delta <datei>`: Exit 0, „Ganz nachlesen: keine Einträge“.
- budgeting: Delta `[]` (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-f21nv.delta-budgeting.iter-1.json`), Handänderungen `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-f21nv.hand-budgeting.iter-1.md` (unten, 9 Paare, darunter der Satz zur Seite Kategorien nach dem Umschalten). Check mit `--hand`: Exit 0, 9 Paare angewendet, „Ganz nachlesen: keine Einträge“.
- ledger: Delta `[]` (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-f21nv.delta-ledger.iter-1.json`), Handänderungen `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-f21nv.hand-ledger.iter-1.md` (8 Paare). Check mit `--hand`: Exit 0, „Ganz nachlesen: keine Einträge“.
- banking-import: Delta `[]` (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-f21nv.delta-banking-import.iter-1.json`), Handänderungen `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ynab-sync-f21nv.hand-banking-import.iter-1.md` (2 Paare). Check mit `--hand`: Exit 0.
Danach steht in keiner README mehr „ohne Aufrufer in der Produktion bis ynab-sync-f21nv“ oder „bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)“: jede Stelle sagt jetzt „in der Produktion nach dem Umschalten auf „ohne YNAB““.

Handänderungen budgeting:
- ALT: ohne YNAB-Ziel planen sie auf BBs Monat, ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“).
  NEU: ohne YNAB-Ziel planen sie auf BBs Monat, in der Produktion nach dem Umschalten auf „ohne YNAB“ (ynab-sync-f21nv).
- ALT: kein Zurückziehen), ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“).
  NEU: kein Zurückziehen), in der Produktion nach dem Umschalten auf „ohne YNAB“ (ynab-sync-f21nv).
- ALT: (Einstellung `without_ynab_since`, ynab-sync-t62zr, ohne Aufrufer in der Produktion bis ynab-sync-f21nv)
  NEU: (Einstellung `without_ynab_since`, ynab-sync-t62zr, gesetzt über das Umschalten in den Einstellungen, ynab-sync-f21nv)
- ALT: (ynab-sync-t62zr, ohne Aufrufer in der Produktion bis ynab-sync-f21nv), stehen Referenz
  NEU: (ynab-sync-t62zr, nach dem Umschalten in den Einstellungen, ynab-sync-f21nv), stehen Referenz
- ALT: ruft die Budget-Seite YNAB nie, ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“), weil Token und Budget dort gesetzt sind und niemand den Schalter setzt.
  NEU: ruft die Budget-Seite YNAB nie; in der Produktion, wo Token und Budget gesetzt sind, gilt das, sobald Roman auf „ohne YNAB“ umgeschaltet hat (ynab-sync-f21nv).
- ALT: Den Weg ohne Ziel nimmt die Produktion erst ohne Token oder Budget, ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“), weil Token und Budget dort gesetzt sind;
  NEU: Den Weg ohne Ziel nimmt die Produktion, wo Token und Budget gesetzt sind, ab dem Umschalten auf „ohne YNAB“ (ynab-sync-f21nv);
- ALT: antworten sie „BB läuft ohne YNAB.“ (ynab-sync-t62zr, ohne Aufrufer in der Produktion bis ynab-sync-f21nv).
  NEU: antworten sie „BB läuft ohne YNAB.“ (ynab-sync-t62zr, nach dem Umschalten in den Einstellungen, ynab-sync-f21nv).
- ALT: ohne YNAB-Ziel antwortet es `MonthUnchanged` ohne YNAB-Aufruf, ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“).
  NEU: ohne YNAB-Ziel (in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv) antwortet es `MonthUnchanged` ohne YNAB-Aufruf.
- ALT: die Gruppe "Internal Master Category" und die Gruppe "Credit Card Payments" fehlen.
  NEU: die Gruppe "Internal Master Category" und die Gruppe "Credit Card Payments" fehlen. Nach dem Umschalten auf „ohne YNAB“ (ynab-sync-f21nv) ist das Merkmal „in YNAB ausgeblendet“ in der **Kategorienliste** überall 0: die vorher ausgeblendeten Kategorien und Gruppen stehen dann auf der Seite als in BB deaktiviert (das Umschalten hat sie deaktiviert) oder, wenn die Prüfung wegen Geld ablehnte, als aktiv, und lassen sich wieder aktivieren.

Handänderungen ledger:
- ALT: banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)) und keine freie Aktion
  NEU: banking-import-m7b3z, in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv) und keine freie Aktion
- ALT: Ohne YNAB-Ziel (banking-import-m7b3z, ADR 0112 Punkt 3, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)) schreibt „Ist neu“
  NEU: Ohne YNAB-Ziel (banking-import-m7b3z, ADR 0112 Punkt 3, in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv) schreibt „Ist neu“
- ALT: `heldDuplicateTextsFor`, banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)), Payee
  NEU: `heldDuplicateTextsFor`, banking-import-m7b3z, in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv), Payee
- ALT: Den Schalter setzt keine Stelle, „ohne YNAB“ ist ohne Aufrufer in der Produktion bis ynab-sync-f21nv.
  NEU: Den Schalter setzt nur das Umschalten auf „ohne YNAB“ in den Einstellungen (ynab-sync-f21nv).
- ALT: ohne Push, ohne Spiegel und ohne Ereignis (ohne Aufrufer in der Produktion bis ynab-sync-f21nv).
  NEU: ohne Push, ohne Spiegel und ohne Ereignis.
- ALT: im PWA-Vordergrund und nach einem Push (ohne Aufrufer in der Produktion bis ynab-sync-f21nv). In der Produktion sind Token und Budget eingerichtet und der Schalter nicht gesetzt: der Fall ohne YNAB-Ziel ist dort ohne Aufrufer in der Produktion bis ynab-sync-f21nv (Umschalten „ohne YNAB“).
  NEU: im PWA-Vordergrund und nach einem Push. In der Produktion sind Token und Budget eingerichtet: den Fall ohne YNAB-Ziel nimmt sie, sobald Roman auf „ohne YNAB“ umgeschaltet hat (ynab-sync-f21nv).
- ALT: (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)): `pushBankImports`
  NEU: (banking-import-m7b3z, in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv): `pushBankImports`
- ALT: (banking-import-m7b3z, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv)): nur
  NEU: (banking-import-m7b3z, in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv): nur

Handänderungen banking-import:
- ALT: ADR 0112 Punkt 8, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv))
  NEU: ADR 0112 Punkt 8, in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv)
- ALT: ADR 0112 Punkt 3 und 8, ohne Aufrufer in der Produktion bis zum Umschalten „ohne YNAB“ (ynab-sync-f21nv))
  NEU: ADR 0112 Punkt 3 und 8, in der Produktion nach dem Umschalten auf „ohne YNAB“, ynab-sync-f21nv)

**Vom Worker entschieden** (für die Prüfliste, Punkt (b)):
1. Nach dem Erfolg setzt der Client `WithoutYnabSince` sofort aus der Antwort und liest die Einstellungen still neu (`LeaveYnabSettingsReloaded`), statt `LoadSettings`: sonst fiele die ganze Seite auf „Einstellungen werden geladen…“ zurück und die Karte spränge.
2. Geht die Antwort verloren, steht „Die Antwort des Servers fehlt. Ob umgeschaltet ist, zeigt die Karte nach dem Neuladen.“ in der Karte, der Knopf heißt „Ohne letzten Abruf umschalten“, und die Einstellungen werden still neu gelesen (war schon umgeschaltet, zeigt die Karte den Stand).
3. Der Knopf steht in der Knopfzeile neben „Bearbeiten“ und „Verbindung testen“ (wie „Bank trennen“), die Zeile bricht um (`flex-wrap`).
4. Scheitert das Umschalten an etwas anderem als dem Spiegel (Liste nicht lesbar, Schreiben gescheitert), heißt der Knopf trotzdem „Ohne letzten Abruf umschalten“; der Grund in der Karte nennt den wahren Fehler.
5. Ein gespeicherter Zeitpunkt, der nicht lesbar ist, zeigt sich im Client als nicht gesetzt; `leaveYnab` antwortet dann „BB läuft ohne YNAB.“ und ändert nichts.

**Kann-Sammlung ynab-sync** (eine Zeile): Startet ein Spiegel-Lauf im Hintergrund genau zwischen dem letzten Abruf und der Transaktion des Umschaltens, kann er YNABs Merkmal „ausgeblendet“ danach wieder schreiben; das Fenster ist kurz, ein erneutes Umschalten hilft nicht (schon gesetzt), ein Rückbau-Schritt müsste das Merkmal dann noch einmal löschen.
