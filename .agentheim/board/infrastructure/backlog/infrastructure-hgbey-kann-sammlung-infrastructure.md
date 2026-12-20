---
id: infrastructure-hgbey
title: "Kann-Sammlung infrastructure"
status: backlog
type: chore
context: infrastructure
created: 2026-11-06
completed:
depends_on: []
blocks: []
tags: [review, einstellungen, secrets, harness, client, feliz, react, kontrast, styleguide]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Kann-Sammlung des BC nach der Regel Backlog-Disziplin in CLAUDE.md. Neue Funde ohne Geld-, Daten-, Sicherheits- oder Alltagsfehler kommen als Zeile hierher. Sie wird nie automatisch gebaut. Bei der Triage vom 2026-11-06 aufgenommen: Kleinkram aus Einstellungen, Eingabeprüfung, Feliz-Upgrade und ein Kontrastbefund aus dem Design-System.

## What
Die aufgenommenen Tickets stehen unten vollständig. Geschnitten und priorisiert wird im Refinement.

## Aufgenommen aus infrastructure-t7qkh (Triage 2026-11-06)
**Einstellungen: Entwürfe bleiben beim Bereichswechsel stehen, Abbrechen setzt Konto-ID und Sync-Tage nicht zurück** (bug, erfasst 2026-10-31)

### Why
`infrastructure-mngfn` leert Zugangsdaten nur bei `CancelEditing`. Wer im Comdirect-Formular tippt und dann im YNAB-Block auf Bearbeiten klickt, verliert das Formular aus dem Blick, der Entwurf bleibt im Modell und geht beim nächsten Speichern mit. Dazu setzt Abbrechen `ComdirectAccountIdInput` und `SyncDaysInput` nicht auf den geladenen Stand zurück.

### What
- `StartEditing` verwirft die Entwürfe einer verlassenen Sektion. Das Formular der Ersteinrichtung (keine aktive Sektion) behält seine Eingaben.
- `CancelEditing` setzt Konto-ID und Sync-Tage auf den geladenen Stand.

### Acceptance criteria
- [ ] Test: Comdirect-Entwurf, Wechsel zur YNAB-Sektion, zurück, speichern. Die gesetzten Werte bleiben unverändert.
- [ ] Test: Konto-ID und Sync-Tage nach Abbrechen entsprechen dem geladenen Stand.
- [ ] `./verify.sh` meldet `VERIFY: PASS`.

### Notes
Hinweis des Verifiers: `SettingsLoaded` füllt Client-ID und Benutzername nicht mehr vor. Ein Entwurf in diesen Feldern bleibt daher auch nach einem Neuladen im Modell stehen, solange niemand abbricht.

## Aufgenommen aus infrastructure-w4mzc (Triage 2026-11-06)
**Einstellungen: ein nicht entschlüsselbarer Wert sieht in loadAppSettingsFrom weiter wie nichts gesetzt aus** (bug, erfasst 2026-10-31)

### Why
`Persistence.Settings.getSetting` macht aus einem Entschlüsselungsfehler `None`. Nach `infrastructure-mngfn` läuft ein Datenbankfehler zum Aufrufer durch, ein falscher Schlüssel aber weiter als "nichts gesetzt". `readEncryptedSetting` kennt den Unterschied schon. Der Task `infrastructure-mngfn` nannte nur `loadAppSettingsFrom`, deshalb blieb das außen vor.

### What
Klären, ob `loadAppSettingsFrom` einen nicht entschlüsselbaren Wert als Fehler melden soll, und welche Aufrufer von `getSetting` das heutige `None` brauchen.

### Acceptance criteria
- [ ] Test: Ein nicht entschlüsselbarer Wert erreicht den Aufrufer von `loadAppSettingsFrom` als Fehler.
- [ ] Test: Ein fehlender Wert bleibt "nicht gesetzt".
- [ ] `./verify.sh` meldet `VERIFY: PASS`.

## Aufgenommen aus infrastructure-q7m2k (Triage 2026-11-06)
**Eingabeprüfung für setDefaultBudget, setDefaultAccount und setQuickAddAccount** (chore, erfasst 2026-10-29)

### Why
Die Endpoint-Tabelle aus infrastructure-am805 fand drei YnabApi-Endpoints ohne jede Eingabeprüfung: `setDefaultBudget`, `setDefaultAccount` und `setQuickAddAccount` speichern jede Id, auch eine leere Budget-Id oder ein unbekanntes Konto. Ihre Tabellenzeilen in `src/Tests/RemotingEndpointNegativeTests.fs` halten nur "angenommen, kein Absturz" fest.

### What
Klären, ob diese Endpoints eine Prüfung brauchen (leere Budget-Id ablehnen, Konto gegen bekannte Konten prüfen). Falls ja: Prüfung in `Validation.fs`, die drei Tabellenzeilen auf echte Negativfälle (Error) umstellen.

### Acceptance criteria
- [ ] Entscheidung festgehalten, ob die drei Endpoints Eingaben prüfen.
- [ ] Falls ja: leere bzw. unbekannte Id liefert Error, die Tabellenzeilen prüfen das.

## Aufgenommen aus infrastructure-f3k7x (Triage 2026-11-06)
**Feliz 2.9 auf 3.x heben, damit React 19 nicht für jede Kinderliste die Key-Warnung meldet** (chore, erfasst 2026-11-03)

### Why
Roman sieht in der Dev-Konsole viele Meldungen "Each child in a list should have a unique key prop", etwa "Check the render method of `Components_LazyView$1`". Sie sind nur im Dev-Build sichtbar und ändern in der Produktion nichts, verdecken aber echte Warnungen.

### What
Ursache, belegt am 2026-11-03 im Browser: Feliz 2.9 übergibt jedes `prop.children` durch `React.Children.toArray` (`fable_modules/Feliz.2.9.0/Properties.fs:439`). React 19.2 markiert dabei jedes Element, das erst durch `toArray` einen Key bekam, mit `_store.validated = 2` und warnt dafür (`react-dom` `warnForMissingKey`, Bedingung `2 === child._store.validated`). Damit warnt jede Kinderliste ohne eigene Keys, je Komponente einmal. React 19 ist seit dem ersten Commit im Projekt, die Meldungen gab es also immer.

Feliz 3.3.3 übergibt Kinder als Argumente an `createElement` (`Html.fs` `createElementWithChildren`) und umgeht die Warnung. Das ist ein Major-Upgrade: `React.fragment` heißt dort `React.Fragment`, Abhängigkeiten auf `Feliz.CompilerPlugins` 3.2, `Fable.React.Types` 18.4. Feliz.Router 4.0 und Fable.Elmish.React 4.0 auf Verträglichkeit prüfen.

Nicht gewählt: eigene Helfer um `React.fragment` (prüfte das Problem nicht, `toArray` sitzt in `prop.children`), React auf 18 senken, `Children.toArray` zur Laufzeit umbiegen.

### Acceptance criteria
- [ ] Feliz auf 3.x, alle Aufrufe angepasst, `dotnet build` und `npm run build` ohne Warnung.
- [ ] Die Budget-Seite, das Kassenbuch und die Regeln laden im Dev-Server ohne Key-Warnung in der Konsole. Beleg im Outcome, wie er gemessen wurde.
- [ ] Kein sichtbares Verhalten ändert sich: Browser-Wächter grün, Obergrenze 116 unverändert.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

### Notes
Messweg aus der Diagnose: im Dev-Server per `initScript` einen Hook `__REACT_DEVTOOLS_GLOBAL_HOOK__` setzen und im `console.error` `renderer.getCurrentFiber()` lesen, dann zeigt die Warnung das betroffene Element.

## Aufgenommen aus design-system-p8kvn (Triage 2026-11-06)
**Badge.neutral und setting-description liegen bei 12 px knapp unter 4,5:1 Kontrast** (bug, erfasst 2026-11-01)

### Why
Aus dem Design-Review zu `banking-import-bftq0`: `Badge.neutral` erreicht rund 4,2:1, `.setting-description` 4,46:1, beide bei 12 px. Nötig sind 4,5:1. Das betrifft das ganze Design-System, nicht nur die Bankverbindung.

### What
Den Tonwert von `text-secondary` oder die betroffenen Flächen so anpassen, dass beide die Grenze erreichen. Werte im Styleguide festlegen, nicht je Komponente.

### Acceptance criteria
- [ ] `Badge.neutral` und `.setting-description` erreichen rechnerisch mindestens 4,5:1.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Die Texte wirken auf `/styleguide` im Tonwert stimmig. [human-eye]

## Aufgenommen aus budgeting-eh8xe (Review 2026-11-06)
- Build: FS0025 (unvollständiger Match) als Fehler, `<WarningsAsErrors>FS0025</WarningsAsErrors>`. Die Warnung machte den Bug 840f213 sichtbar (Monatsfaltung ohne Fall für die Target-Ereignisse); als Fehler fiele so etwas schon beim Bauen auf.

## Aufgenommen aus budgeting-c4ve4 (Review 2026-11-06)
- `scripts/export-design-system.mjs` führt eine eigene Farbtabelle, dort fehlen die neuen Tokens `--color-calm-blue` und `--color-calm-violet` (nur Gelb steht da).

## Aus dem Modeling von infrastructure-vp308 (2026-11-07, Bestandsreviews budgeting Gruppe 2 und ledger Gruppe 4)
- Die übrigen YNAB-Schreib- und Lesewege in `src/Server/YnabClient.fs` geben weiter Rohtext weiter ("Bad request: {bodyText}", "HTTP {statusCode}: {bodyText}", etwa `:1110`, `:1298`, `:1388`, `:1452`, `:1531`, `:1595`, `:1672`, `:1736`, `:1877`, `:2224`, Lesewege `:242`, `:277`, `:614`, `:2154`). Mit den Helfern aus vp308 ein mechanischer Schritt.
- Englische Meldungen mit `ex.Message` in Settings und Regeln (`src/Server/Api.fs:220`, `:279`, `:299`, `:317`, `:412`, `:421`, `:430`, `:573`, `:585`, `:593`, `:727`).
- Der Client zeigt bei einer unerwarteten Ausnahme (Status 500) den englischen Satz des Fable.Remoting-Proxys. Den deutschen Satz aus dem Rumpf zu zeigen hieße, rund 100 Stellen mit `ex.Message` in sieben Client-Dateien über eine Hilfsfunktion neben `Retry.isNetworkError` zu führen (Roman, 2026-11-07: nicht in vp308).
- Nach infrastructure-vp308 (2026-11-07): Die übrigen YNAB-Wege mit Rohtext (Punkt oben) lassen sich jetzt mechanisch auf `statusFailureOf`, `badRequestOf`, `unreadableResponseOf` und `fetchFailureOf` in `YnabClient.fs` umstellen, die HTTP-Methode ist schon ein Parameter.
- Nach infrastructure-vp308 (2026-11-07): `getReadyToAssign` (`YnabClient.fs`) verwirft jeden Fehler ohne Log (`with _ -> return None`), dasselbe Muster wie früher in `reportOf`.
- Review-Lauf 2026-11-07: Die Live-Verdrahtung von `createTransactionVia` und `interpretCreateTransactionResponse` in `createTransactionWithFlag` (`YnabClient.fs:1256`) hat keinen Strukturwächter; der Bob-Test ruft `interpretCreateTransactionResponse` direkt und bleibt grün, wenn die alte Rumpf-Auswertung zurückkäme.
- Review-Lauf 2026-11-07: "Kein Standard-Budget konfiguriert (Settings)" geht in `src/Server/Api.fs` an neun weiteren Stellen als `YnabError.BudgetNotFound` hinaus (etwa `:1281`, `:1299`, `:1317`, `:1335`, `:1351`, `:1390`, `:1417`, `:1441`, `:1502`). `ynabErrorText` macht daraus "Budget in YNAB nicht gefunden", bei `entryPushWith` steht das so als Grund in `events`. Umstellen auf `RefusedByBb` wie bei Quick Add.

## Aus infrastructure-jc1y1 (2026-11-07, Designwert-Tests aufräumen)
- Bei 20 px Grundschrift stehen außerhalb der Budget-Seite noch feste 64-px-Versätze unter der 4rem-Navbar (`.ledger-filter-bar`, `.ledger-account-strip`, `.filters` in `styles.css`). Der Sweep prüft große Schrift nur im Zustand `budget-grosse-schrift`.
- `ledger-selection.test.mjs` prüft das Kästchen am Handy gegen 44 px statt gegen die Styleguide-Schwelle 48 px. `[fable]` in `budget-page.test.mjs` prüft nebenbei „kein horizontales Scrollen“ (Dublette zum Sweep).
- Flow-Tests messen nebenbei Invarianten, die der Sweep auch prüft („Popover liegt im Panel“ in `[flow:kategorie-aendern]` und `[flow:aufteilen]`, „Eintrag im sichtbaren Bereich“ in `budget-page.test.mjs`). Beim Neuschreiben in Etappe 3 weglassen.
- `scripts/move-money.test.mjs` (Panel 1280 × 800) und `scripts/rules-page-mobile.test.mjs` (Mausklick auf den Auslöser im Dialog) tragen `[tastatur]`, prüfen aber einen Mausklick; die Wartebedingung (Capture-Listener, zwei Frames, beim gesperrten Pfeil `pointerup` plus zwei Frames) bleibt ein Zeitfenster. Beim Neuschreiben in Etappe 3 auf eine echte Bedingung warten (Review-Lauf nach jc1y1).
- Review-Lauf 2026-11-12: In `src/Server/Persistence.fs` stehen noch 16 `let conn = getConnection()` ohne `use` (frische Verbindung je Aufruf, nie freigegeben); `latestFinishedStartedAt` ist umgestellt.
- Abgleich ledger-f8d7x 2026-11-14: `npm run screenshot:route -- '#/ledger'` bricht nach 30 s ab, weil `scripts/screenshot-route.mjs` mit `waitUntil: "networkidle"` lädt und das Kassenbuch nie ruhig wird (wiederholte Spiegel-Läufe). `load` plus `waitForPageLoaded` reicht. Die Aufnahme über die ganze Dokumenthöhe macht das Kassenbuch 7770 px hoch und kaum lesbar; eine Option für nur den Viewport fehlt.
- Review-Lauf 2026-11-15 (design-system-gcpws): `[flow:design-system-export]` (`scripts/export-design-system-run.test.mjs`) fiel im vollen Gate dreimal mit Timeout auf `.fixed.inset-0.z-50.overflow-hidden` (Modal-Karte nach `components-categorypicker`), jedes Mal während ein zweites Gate parallel lief; einzeln und im nächsten vollen Lauf grün. Wartezeit oder Last prüfen (passt zu infrastructure-mshaf).
- infrastructure-x7p2e 2026-11-20: Lange Client-Aufzählungen nicht geteilt (Stop-Loss): „Tab-Daten: Generationsregel“ 7 bis 8 s, „Filter-Sheet unter 1024 px“ 5,5 s, „Kassenbuch-Seite: Reduzierer; Über alle Reihenfolgen …“ 4,9 s, „Regeln: Reihenfolge in jeder Reihenfolge“ 4,5 s, „Payee ändern: ein Aufruf zugleich“ 4,4 s. Nicht auf dem kritischen Pfad, solange die DB-Gruppe rund 28 s braucht.
- infrastructure-x7p2e 2026-11-20: Die DB-Gruppe (`TestGroups.InMemoryDb`, rund 28 s) ist die längste Kette von Expecto. Rund 9,6 s davon sind die festen 300-ms-Fenster von `LedgerWriteGuardProbe.commandWaitsForMirror` (36 Fälle). Ein Zähler wartender Befehle an `WriteGuard` (wie `MonthGuard.waitingFor`) könnte die Wartezeit ersetzen, braucht Produktionscode.
- infrastructure-x7p2e 2026-11-20: Budget-Abfragen über alle Monate (`queryMovements` ohne Monat, `loadBudgetEventsOn … OfTypes`) laden und dekodieren jedes Ereignis dieser Typen über alle Streams, im Test rund 125 ms je Aufruf bei rund 1.500 Monats-Streams. In der Produktion heute klein.
- infrastructure-x7p2e 2026-11-20: `Tests.dll --debug` stand nach rund 10 s ohne weitere Ausgabe still (Last um 6, nach 8 Minuten abgebrochen); ohne `--debug` hing in 13 vollen Läufen nichts.
- Verifier infrastructure-x7p2e: DB-Testdateien ohne Markierung (TargetCheckQueryTests, UnderfundedTests außerhalb von „Server-Log“, CategoryLayoutTests, BudgetTakeoverTests, EventStoreTests) laufen jetzt gleichzeitig mit Listen der Gruppe, die über alle Zeilen lesen. Flaken dort, ist das die wahrscheinliche Ursache; dann in die Gruppe aufnehmen.
- Verifier infrastructure-x7p2e: In „Mechanisch geprüft von“ in `.claude/rules/test-doctrine.md` fehlt `src/Tests/TestSequencingGuardTests.fs`.
- Work-Lauf 2026-11-21: Gate-Flakes, seit 2026-11-21 eigenes Ticket infrastructure-q8f3n.

## Aus infrastructure-q8f3n (2026-11-21, Gate ohne Flakes)
- Ein Laufzeit-Wächter, der Schreibzugriffe auf die gemeinsame DB aus Listen außerhalb von `TestGroups.InMemoryDb` meldet. Heute fängt das nur ein roter Replay-Test.
- `BankImportTests.fs` „Automatisch abrufen: der jüngste Abruf aus der Historie“ schreibt `sync_sessions` in der gemeinsamen DB außerhalb der Gruppe (heute kein Flake, laut ADR 0100 gehört es in die Gruppe).
- AC14 in `LedgerPageTests.fs` schreibt weiter 1000 Buchungen in die gemeinsame DB (ADR 0100 Punkt 3). Eine eigene DB bräuchte eine injizierbare Verbindung für `appendAndApply` und `getLedgerEntriesPage`.
- Der Workaround aus 118819ea in `targets-pruefen-nicht-neu-gelesen` (zwei Frames, dann nach oben scrollen) ist mit `scroll-behavior: auto` im Sweep vielleicht entbehrlich.
- Review-Lauf 2026-11-21: bei drei parallelen Gates fiel einmal `[tastatur] PC: beim Öffnen steht der Fokus im Suchfeld …` (`scripts/category-picker.test.mjs`) mit Timeout nach 31 s; die Datei allein 2 von 2 grün. Kein Flake aus q8f3n, beobachten.
- work-Lauf 2026-12-03 (infrastructure-rm6zb): Ob Fable die Ausrichtung `{x,5}` in interpolierten Strings übersetzt, ist ungeprüft; der Formatangaben-Wächter meldet sie nicht.
- work-Lauf 2026-12-03 (Verifier infrastructure-rm6zb, Fix 035da012): `TestSequencingGuardTests` erkennt keine Testliste, die die geteilte In-Memory-DB nutzt (`initializeDatabase`, `loadLastMirrorRun` …) und nicht in `testSequencedGroup TestGroups.InMemoryDb` steht; so wackelte „Ledger Spiegel: Hintergrund-Start“ (Gate einmal ohne Grund rot).
- work-Lauf 2026-12-03 (infrastructure-h4q8n): Prüfen, ob eine neuere Expecto-Version die Sperrreihenfolge in `ANSIOutputWriter` selbst behebt; dann kann `installConsoleWithoutLock` (`src/Tests/Main.fs`) entfallen, `ConsoleDeadlockTests` bleibt als Wächter.
- work-Lauf 2026-12-03 (infrastructure-h4q8n): `dotnet test` mit Filter braucht rund 12 min, die Zeit geht in `Expecto.Impl.getSourceLocation` (Mono.Cecil je Testfall, im YoloDev-Adapter).
- work-Lauf 2026-12-04 (infrastructure-wn83c): Der Python-Teil von `scripts/fints-egress-probe.sh` ist nur im lokalen Docker-Lauf belegt, nicht im Gate, weil ein Test dafür example.org oder die ING aufrufen müsste.
- work-Lauf 2026-12-04 (Verifier infrastructure-kjbhs): `[layout] Sweep` (`scripts/layout-invariants.test.mjs`) einmal rot im vollen Gate mit 20-s-Timeouts in `einstellungen-ing-konten @ 412` und `einstellungen-ing @ 412`, allein 30 von 30 grün, zweiter Gate-Lauf grün. Beobachten.

## Aus infrastructure-v8f6m (2026-12-05, Umstieg auf vite-plugin-fable 0.6.1, Fable 5, Feliz 3)
- Kassenbuch ohne YNAB-Token und mit veraltetem oder fehlendem Spiegel-Lauf ruft `mirrorYnabBudget` und `getLastMirrorRun` ohne Pause im Wechsel auf (rund 800 Aufrufe in 18 s), auch mit dem alten Kompilat. Betrifft nur eine leere Datenbank.
- Konsolenfehler nach einem HMR-Update („createRoot() … already been passed“, „The input string was not in a correct format“), schon vor dieser Task.
- `.claude/rules/fable-pitfalls.md` behauptet für `style.lineHeight 1.5` „1.5px“ und für `sprintf "%.2f"` eine andere Rundung als .NET. Beides war weder mit dem alten noch mit dem neuen Compiler nachstellbar.
- `grep -c "throw 1"` auf dem Bündel als Wächter in `test:scripts` (heute 1: das ungenutzte `Router.router` aus Feliz.Router). Eine erreichbare Stelle leert die App, das fangen heute nur die Browser-Tests.
- `scripts/simplejson-list-fix.mjs` löschen, sobald Fable.SimpleJson Liste und Option vor Union prüft. Im Dev-Server bricht bei fehlendem Modul nichts ab (nur der Bau).
- Fable meldet `view` (DateField) und `memoBlock` (ReviewCard) als React-Komponenten in camelCase (Feliz.CompilerPlugins 3.2).
- Das Formatangaben-Verbot in `$"…"` ist mit Fable 5.21 sachlich überholt (`{x:D2}` wird übersetzt). Wächter und Regel bleiben, bis Roman anders entscheidet.
- Review-Lauf 2026-12-05 (infrastructure-v8f6m): Der Seed in `scripts/remoting-roundtrip.test.mjs` hängt an der JSON-Form von `ledger_mirror_last_run` und an den Spalten von `ledger_entries` und `ledger_accounts`. Ändert sich die Form, startet der Server einen Spiegel-Lauf und der Test endet mit Timeout statt mit Klartext. Abhilfe: nach dem Seed `getLastMirrorRun` prüfen.
- Work-Lauf 2026-12-08 (infrastructure-mshaf, Worker): Bei Umfang `ohne-browser` braucht `test:scripts` noch 83 s für 354 Tests, meist Prozessstart je Datei bei zwei Strängen. Die Tests ohne Browser könnten in einem eigenen Strang mit höherer Parallelität laufen, ohne die Browser-Tests zu belasten (steht auch als Punkt in infrastructure-b2d9t).
- Work-Lauf 2026-12-08 (infrastructure-mshaf, Worker): Bei Umfang `ohne-browser` könnte `npm run build` entfallen, wenn keine `[fable]`-Datei läuft; heute läuft immer mindestens `remoting-roundtrip.test.mjs`.
- Work-Lauf 2026-12-08 (infrastructure-mshaf, Verifier): Die Tests mit echten Wegwerf-Repos in `scripts/gate-scope.test.mjs` rufen `git -C <tmp>`. Aus einem git-Hook heraus (gesetztes `GIT_DIR` oder `GIT_INDEX_FILE`) wirkten diese Variablen vor `-C`. Absichern: die Variablen in `repoGit` leeren.
- Work-Lauf 2026-12-08 (infrastructure-mshaf, Verifier): `core.quotePath=false` ist neben `-z` doppelt, kein Test wird ohne es rot; im Kommentar nennen oder entfernen. `usesBrowser` erkennt nur direkte Playwright-Importe, eine Datei mit Browser über ein Hilfsmodul liefe im reduzierten Lauf ganz (ihre markierten Tests überspringt das Skip-Muster trotzdem).
- Aus dem alten Bündel in infrastructure-mshaf (2026-11-06), nicht gebaut: veraltete Referenz-Assembly des Clients beim Testbau (infrastructure-r6c3v, Abhilfe `obj/.../ref/Client.dll` löschen); `BudgetTakeoverTests.fs` „die Wartefunktion des Servers wartet wirklich“ misst unter Last 49,8 ms gegen 50 ms.
- Review-Lauf 2026-12-08 (infrastructure-mshaf, Conductor): `scripts/worktree-teardown.sh --delete-branch` sucht den Branch `aw/<name>` und lässt Branches mit anderem Präfix stehen (`wt/…`, `rv/…`); im Repo liegen deshalb 36 alte `rv/*`-Branches. Den Branch des Worktrees vor dem Entfernen aus `git worktree list --porcelain` lesen.
- Work-Lauf 2026-12-08 (infrastructure-s4w7k, Worker): `scripts/targets-apply.test.mjs` Zeile 7 nennt noch „die Farbregel desselben Sweeps“ (ADR 0075); die Farbregel gibt es im Sweep nicht mehr (`measurePink` fehlt). Kommentar nachziehen.
- Work-Lauf 2026-12-08 (infrastructure-s4w7k, Worker): Die Live-Region des Teilfehler-Blocks (budgeting-q8m4z) prüft nur `open` von `budget-ausgleichen-teilfehler`; als Aussage über das Markup gehört das eher in einen .NET-Test der View.
- Work-Lauf 2026-12-08 (infrastructure-s4w7k, Gegenprobe): Den Fix 38f2118 (ledger-qh9qx, Spaltenwahl der Gesamtsicht) hat der Sweep nie belegt, weder im gestrichenen noch im bleibenden Zustand; das tun `src/Tests/LedgerVisibleColumnsTests.fs`. Der Kommentar am Zustand `kassenbuch-grosse-schrift` sollte das sagen.
- Work-Lauf 2026-12-08 (infrastructure-b2d9t, Worker): Schon vorher ungenutzt: `entriesForCategoryIds` (`scripts/ledger-filter-bar.mjs`), `SIX_CASE_PAYEES` (`scripts/ledger-status-column.mjs`), `categoryChip` (`scripts/ledger-filter-bar.test.mjs`), der Import `entriesPage` (`scripts/ledger-category-change.test.mjs`); `closeLedgerSheet` und `swipeReviewed` in `scripts/layout-states.mjs` brauchen kein `export` mehr.
- Work-Lauf 2026-12-08 (infrastructure-b2d9t, Verifier): Den Demo-Zähler `data-ds-demo="category-picker-select-count"` samt `selectCount` und `selectCounter` in `src/Client/Components/Styleguide/View.fs` liest kein Test mehr; die Testids `budget-history-button` und `inspector-pin` ebenso.
- Work-Lauf 2026-12-08 (infrastructure-b2d9t, Worker): Den Teil ohne Browser begrenzen wenige lange Dateien mit seriellen Tests von je über 6 s (`verify-lib.test.mjs`, `browser-test-budget.test.mjs`); aufteilen könnte ihn weiter verkürzen (nicht gemessen). `browser-test-budget.test.mjs` startet in Gegenbeweisen kurz Chromium im Teil mit 6 Strängen, nie gleichzeitig mit dem Browser-Teil.
- Work-Lauf 2026-12-08 (infrastructure-b2d9t, Verifier): Weiter streichbar wären die zwei Werkzeug-Tests, die keine Seite prüfen (`[layout]` in `screenshot-route-capture`, `[flow:design-system-export]`).
- Review-Lauf 2026-12-09 (infrastructure-b2d9t, review-tests): Die Zählung der Kennungen über beide Teile von `test:scripts` hat keinen eigenen Gegenbeweis (die Gegenbeweise in `browser-test-budget.test.mjs` laufen mit einem Teil; ein Mutant, der nur die Zeilen des letzten Teils liest, bliebe grün). `runParts([])` ergibt von Hand einen grünen Lauf mit 0 Tests (im Gate fängt `verify.sh` das ab).
- Review-Lauf 2026-12-09 (infrastructure-b2d9t, review-tests): Kein Test liest diese `data-testid` mehr: `budget-history-button`, `inspector-pin`, `category-recent`, `detail-memo-counter`, `history-amount`, `history-subrow`, `history-text`, `ledger-deleted-row`. Entfernen, wenn auch der Sweep sie nicht braucht.
- Review-Lauf 2026-12-09 (infrastructure-b2d9t, review-tests): Der Sweep-Zustand `regeln` prüft das Leuchten innen (design-system-ytgnc) nur über den Namen der Animation; den Zweig für reduzierte Bewegung (`box-shadow: inset` in `src/Client/styles.css`) prüft nichts. Der Kopplungstest „CLAUDE.md nennt die Zahl der Stränge ohne Browser“ liest Quelltext ohne eingebauten Gegenbeweis, nach dem Vorbild für `TEST_CONCURRENCY`.

- Work-Lauf 2026-12-09 (infrastructure-w7x9j, Worker): Prüfung 8 von `check:readme-delta` erkennt eine Task-Id nur mit Präfix eines heutigen BC-Verzeichnisses; Ids umbenannter BCs fallen durch.
- Work-Lauf 2026-12-09 (infrastructure-w7x9j, Worker): Abkürzungen wie „z. B. “ trennen in Prüfung 8 einen Satz; heute ohne Fall, bei Bedarf eine Ausnahmeliste.
- Work-Lauf 2026-12-13 (banking-import, Conductor): Nach dem Übernehmen von Commits aus Worktrees (Squash-Merge, Cherry-Pick, Fast-Forward) lief `./verify.sh` auf `main` ohne Browser-Tests, weil `scripts/gate-scope.mjs` dort nur das Uncommittete zählt (394 statt 465 node-Tests), und wurde als volles Gate gemeldet; ein Fix-Agent meldete zudem eine falsche VERIFY-Zeile. Nachgeholt mit `BB_VERIFY_FULL=1` (grün). Eine feste Regel „immer `BB_VERIFY_FULL=1` nach Übernahme“ (af734275) hat Roman wegen der Laufzeit wieder entfernt (`test:scripts` 72 s gegen 206 s). Tritt das noch einmal auf: `learn` aufrufen; Kandidat ist `BB_VERIFY_BASE=<sha>` in `gate-scope.mjs`, das den Diff seit einem Commit bewertet, sodass nur übernommene Client-Pfade die Browser-Tests auslösen.
- Review-Lauf 2026-12-16 (infrastructure-wva2t, review-tests): Der Unterbefehl `css` von `scripts/skizze.mjs` (`writeSkizzeCss`, Ziel `design/skizzen/skizze.css`) hat keinen CLI-Test, nur `buildSkizzeCss`; ein Test wie der für `artifact` hielte Dateiname und Ort fest.
- Work-Lauf 2026-12-16 (infrastructure-xwkss, Worker/Verifier): Die Testseite `scripts/fixtures/skizze-vergleich/beispiel-liste.html` muss bei jeder Änderung an `design/skizzen/beispiel/liste.html` von Hand mitgezogen werden (sonst wird der Sweep-Test rot); sie ließe sich aus der Skizze erzeugen.
- Work-Lauf 2026-12-16 (infrastructure-xwkss, Worker/Verifier): Die „Fläche dahinter“ im Skizzen-Vergleich folgt den DOM-Vorfahren, nicht der Stapelung; bei `position: fixed` über fremdem Inhalt kann sie vom Sichtbaren abweichen.
- Work-Lauf 2026-12-16 (infrastructure-k7t3q, Worker): `fsStringLiterals` in `scripts/token-guard.mjs` kennt keine Verbatim-Strings (`@"…"`) und keine Char-Literale mit Anführungszeichen; `Tokens.fs` enthält heute keins von beiden.
- Review-Lauf 2026-12-16 (infrastructure-k7t3q, review-tests): In `scripts/token-guard.mjs` haben der Zweig „Tokens.fs fehlt, also leere Skala“ (`fs.existsSync` in `checkTree`) und die Sonderregel für den Operator `(*)` in `fsStringLiterals` keinen eigenen Testfall.
- Work-Lauf 2026-12-19 (banking-import-g8j9q, Worker): `scripts/remoting-roundtrip.test.mjs` wurde einmal rot durch ein Rennen beim Abbau im `before`-Hook („route.fetch: Target page, context or browser has been closed“, unhandledRejection nach Testende), allein grün. Kandidat: `await page.unrouteAll({ behavior: 'ignoreErrors' })` im Abbau.
- Work-Lauf 2026-12-19 (infrastructure-hmg3f, Worker): `src/Server/SyncSessionManager.fs:33` wirft per `failwith`, wenn beim Status-Update keine Sitzung läuft (Port `SetStatus` in `src/Server/Api.fs`); ein No-op wäre dort passender.
- Work-Lauf 2026-12-19 (ynab-sync-km6rx, Worker): `Persistence.Settings.setPlainInTransaction` hat keinen Aufrufer.
- Review-Lauf 2026-12-19 (ynab-sync-km6rx, review-frontend): `isPageReady` für die Einstellungen (`src/Client/State.fs`) wartet nicht auf die Konten der Karte „Konten“ (`IngYnabAccounts`); Screenshot oder Sweep können „Konten werden geladen…“ erwischen. Der Kommentar dort nennt noch die „Kontenliste der ING beim Verbindungstest“.
- Review-Lauf 2026-12-20 (ynab-sync-h9s8f, review-tests): Der Netzwächter-Test „kein Quelltext unter src/ nennt einen Host von YNAB“ prüft nur `src/**/*.fs`, nicht `scripts/*.fsx` (`import-rules.fsx` lud bis ynab-sync-h9s8f den YNAB-Client); eine Zeile im Verzeichnisfilter.
- Review-Lauf 2026-12-20 (ynab-sync-h9s8f, review-tests): `removeStoredWithoutYnabSince` (`Persistence.fs` um 859) belegt nur der Strukturwächter `isWithoutYnabSinceRemovalWired` über den Aufruf in `Program.fs`; ruft der Rumpf versehentlich `removeYnabSecretsOn`, bleibt die Zeile liegen und alles grün. Wächtermuster auf den Rumpf erweitern (gleiches Muster bei `removeStoredYnabSecrets`).
