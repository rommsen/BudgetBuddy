---
id: infrastructure-mshaf
title: "Gate ohne Sweeps: Layout- und Tasten-Sweep samt Gegenbeweisen laufen nur noch auf Aufruf und vor dem Deploy, Browser-Tests nur bei Client-Änderungen, zwei Stränge statt vier, Obergrenze für die Zustandsliste"
status: done
type: chore
context: infrastructure
created: 2026-11-06
completed:
depends_on: []
blocks: [infrastructure-s4w7k, infrastructure-b2d9t]
tags: [laufend, verify, gate, laufzeit, test-scripts, playwright, flackern, sweep, doktrin]
related_adrs: []
related_research: []
prior_art: [infrastructure-nx14s, infrastructure-d1dwb, infrastructure-shsvf]
---

## Why
Das Gate dauert rund 8 Minuten, davon 6 in `npm run test:scripts`, und war am 2026-12-08 in drei Läufen hintereinander
rot, jedes Mal durch andere Browser-Timeouts unter Last (Lastschnitt 11 bis 13), bei einem Diff, der `src/Client` und
`src/Shared` nicht anfasst. Roman (2026-12-08): Er will das Gate so nicht, die Browser-Tests sollen wirklich weniger
werden; mehr Parallelität ist nicht die Antwort, wenn es schon unter Last bricht.

Messung vom 2026-12-08 (erster Lauf auf `main`, Summe der Laufzeiten über vier Stränge): 144 Browser-Tests, rund
700 s. Der Layout-Sweep 167 s, der Tasten-Sweep 72 s, die 40 Gegenbeweise zu den Sweeps rund 215 s; die übrigen 102
Tests zusammen rund 150 s. Die Zustandsliste `scripts/layout-states.mjs` ist seit dem 2026-11-10 von 1100 auf 4220
Zeilen gewachsen (rund 165 Zustände, etwa 300 Browser-Läufe in einem Test), weil die Doktrin (Punkt 5 und 8) jeden
Layoutbug als neuen Zustand anhängt und nichts herausfällt.

## What
Drei Tasks, diese ist die erste. Sie baut das Gate um; infrastructure-s4w7k streicht danach die Zustandsliste
zusammen, infrastructure-b2d9t dünnt die übrigen Browser-Tests aus.

1. **Sweeps und Gegenbeweise raus aus dem Gate.** `[layout] Sweep`, `[tastatur] Tasten-Sweep`, alle `Gegenbeweis`-Tests
   zu den Invarianten beider Sweeps (auch `[fokus] Gegenbeweis P1`) und die Tests der Sweep-Werkzeuge (`settle`,
   Ausnahmen) laufen nicht mehr in `npm run test:scripts` und damit nicht mehr in `./verify.sh`. Sie laufen über
   `npm run test:sweeps`. Vorschlag für die Trennung: eigene Dateien nach einem Muster, das `run-guards.mjs` ausschließt
   und `test:sweeps` einschließt; der Worker darf einen anderen Weg wählen und begründet ihn.
2. **`scripts/deploy.sh` ruft vor dem Deploy `npm run test:sweeps`** und bricht bei Rot ab, mit einem ausdrücklichen
   Schalter zum Überspringen, der in der Ausgabe genannt wird.
3. **Browser-Tests nur bei Client-Änderungen.** `./verify.sh` bestimmt die geänderten Pfade (im Worktree gegen die
   Merge-Basis mit `main` samt uncommitteten und neuen Dateien; auf `main` die uncommitteten und neuen Dateien gegen
   `HEAD`). Berührt der Diff `src/Client/**`, `src/Shared/**`, `scripts/**`, Styles, `vite.config.js`, `index.html` oder
   `package*.json`, laufen alle Tests aus `test:scripts`. Sonst laufen nur die Tests ohne Browser und die mit Kennung
   `[fable]` (Vertrag zwischen Server und Client). Lässt sich der Diff nicht bestimmen oder ist er leer, läuft alles.
   Die Ausgabe nennt, was übersprungen wurde und warum. `BB_VERIFY_FULL=1` erzwingt alles aus `test:scripts`.
4. **Zwei Stränge statt vier** (`TEST_CONCURRENCY` in `scripts/run-guards.mjs`), samt dem Wächter für die Kopplung.
5. **Obergrenze für die Zustandsliste.** Ein Test ohne Browser in `test:scripts` zählt die Zustände in
   `scripts/layout-states.mjs` und wird rot, wenn es mehr sind als eine Konstante. Die Konstante steht in dieser Task auf
   dem heutigen Stand; infrastructure-s4w7k senkt sie.
6. **Doktrin und CLAUDE.md nachziehen** (von Roman am 2026-12-08 freigegeben):
   - `.claude/rules/test-doctrine.md` Punkt 5 und 8: Ein Layoutbug bekommt nur dann einen neuen Zustand, wenn der Sweep
     seine Lage noch nicht zeigt (Seite, Art der Ebene, Breite); sonst wird ein bestehender Zustand erweitert. Wer einen
     Zustand hinzufügt, nennt in der Task, welcher dafür wegfällt, oder warum keiner. Die Obergrenze steht im Gate.
     Die Sweeps laufen nicht im Gate, sondern über `npm run test:sweeps`: bei einer Task mit sichtbarer UI-Änderung
     einmal im Verifier, und vor jedem Deploy.
   - `CLAUDE.md` Abschnitt „Gate“ und der Absatz zu den Browser-Kennungen: was `./verify.sh` jetzt läuft, was nicht,
     und wann `test:sweeps` läuft.
   - `.claude/agents/review-tests.md` und `review-design.md`, falls sie den Sweep als Teil des Gates nennen.

## Acceptance criteria
- [ ] `./verify.sh` auf einem Diff nur unter `src/Server/**` und `src/Tests/**` startet keinen Browser-Test außer denen
      mit `[fable]`, nennt die übersprungenen Gruppen und endet mit `VERIFY: PASS`. Dauer im Outcome, Ziel unter 2,5 min.
- [ ] `./verify.sh` auf einem Diff, der `src/Client/**` berührt, läuft alle Tests aus `test:scripts` ohne Sweeps und
      Gegenbeweise. Dauer im Outcome, Ziel unter 4 min.
- [ ] `npm run test:sweeps` läuft beide Sweeps, alle Gegenbeweise und die Werkzeug-Tests; die Zahl der Tests steht im
      Outcome und stimmt mit dem Stand vor der Task überein (keiner geht verloren, keiner läuft doppelt).
- [ ] Ein Wächter (ohne Browser, in `test:scripts`) belegt: kein Sweep- oder Gegenbeweis-Test wird von `test:scripts`
      gewählt, und jeder Test mit Browser gehört zu genau einem der beiden Läufe. Mit Gegenbeweis (eine Sweep-Datei, die
      das Muster verfehlt, macht ihn rot).
- [ ] Die Pfadauswahl ist als reine Funktion getestet (Pfadliste rein, Auswahl raus): nur Server, nur Doku, Client,
      Shared, `scripts/`, leerer Diff, unbestimmbarer Diff, `BB_VERIFY_FULL=1`.
- [ ] `TEST_CONCURRENCY` steht auf 2; `BB_GUARD_CONCURRENCY` überschreibt weiter.
- [ ] Der Zustandszähler ist rot, wenn `layout-states.mjs` einen Zustand mehr hat als die Konstante (Gegenbeweis).
- [ ] `scripts/deploy.sh` ruft `test:sweeps` vor dem Deploy, bricht bei Rot ab, der Schalter zum Überspringen ist in
      der Ausgabe genannt. Der Deploy selbst wird in dieser Task nicht ausgeführt.
- [ ] Doktrin Punkt 5 und 8, `CLAUDE.md` und die Agent-Definitionen sind nachgezogen; `grep` nach „Sweep“ in
      `CLAUDE.md`, `.claude/` und `standards/` findet keinen Satz mehr, der den Sweep als Teil des Gates beschreibt.
- [ ] Drei volle `./verify.sh`-Läufe hintereinander auf dem Endstand, Ergebnis und Dauer je Lauf im Outcome. Ist einer
      rot, stehen Test, Datei, Zeile und Fehlermeldung im Outcome und der Lastschnitt (`uptime`) dazu.
- [ ] `npm run test:sweeps` einmal auf dem Endstand, Ergebnis und Dauer im Outcome.

## Notes
- Verfeinert am 2026-12-08 mit Roman. Die Task war seit dem 2026-11-06 ein Bündel aus sechs Tickets; Parallelität
  (hwfkn, pgpb6) ist verworfen (Roman: nicht die Antwort), der gezielte Lauf (ztgge) ist Punkt 3 dieser Task, die
  übrigen stehen unten als Archiv und gehen in die Kann-Sammlung infrastructure oder in infrastructure-b2d9t.
- Der Preis, von Roman hingenommen: Ein Layout- oder Tastenfehler fällt nicht mehr bei der Task auf, die ihn einbaut,
  wenn der Verifier den Sweep nicht laufen lässt, sondern erst vor dem Deploy.
- 13 Testdateien importieren `stateNamed` aus `layout-states.mjs` (budget-page, durchgehen, kategorie-anpinnen,
  ledger-capture, ledger-category-change, ledger-filter-bar, ledger-no-toast, minus-ausgleichen, navigation,
  regel-aus-buchung, regeln-tab, sync-start, target-change, uebersicht). Sie bleiben in `test:scripts`.
- Der Worker ändert keine Zustände und löscht keine Tests; das tun infrastructure-s4w7k und infrastructure-b2d9t.

## Archiv: das Bündel vom 2026-11-06 (nicht Teil dieser Task)

## Aufgenommen aus infrastructure-hwfkn (Triage 2026-11-06)
**Spike: Kernbudget für gleichzeitige Gate-Läufe messen. Parallelität je Lauf, Sperre um test:scripts und Zahl gleichzeitiger Worktrees zusammen entscheiden** (spike, erfasst 2026-11-05)

### Why
Nach infrastructure-d1dwb und infrastructure-shsvf dauert ein Gate 221 s, davon 153 s in Schritt 6 (`npm run test:scripts`, Messung 2026-11-05). Zwei Stellschrauben bestimmen, wie schnell mehrere Tickets durchkommen, und beide verteilen dieselben 10 Kerne (16 GB):

- **Parallelität je Lauf:** `TEST_CONCURRENCY` in `scripts/run-guards.mjs` steht auf 4 (gemessen bei infrastructure-eq27s mit 278 Tests, heute sind es 310).
- **Sperre um Schritt 6:** `verify.sh` lässt über `vl_lock_acquire` immer nur einen Lauf in Schritt 6. Ihr Grund laut Kopfkommentar, der 5-Sekunden-Start von `vite preview`, ist seit infrastructure-r5k2w behoben (`PREVIEW_START_TIMEOUT_MS` 60 s). Bei drei Worktrees warten die Läufe deshalb nacheinander, rund 3 × 153 s.

Getrennt optimiert heben sich die beiden auf: 8 je Lauf bringt nichts, wenn drei Läufe gleichzeitig um die Kerne konkurrieren. Ohne Sperre und mit 4 je Lauf liegen 12 Dateien auf 10 Kernen. Die Frage ist deshalb eine gemeinsame: wie verteilt man die Kerne auf die Läufe, die gerade aktiv sind. Diese Task ersetzt infrastructure-hh19s (verworfen 2026-11-05).

### What
Messen, entscheiden, eine Folgeaufgabe für die Umsetzung schreiben. Der Spike ändert keine Gate-Logik dauerhaft.

**Messaufbau.** Gemessen wird Schritt 6 allein, weil nur er unter der Sperre liegt: `npm run test:scripts` mit gesetztem `BB_GUARD_DIST` (ein vorher gebautes `dist/public` je Worktree, nach shsvf baut run-guards dann nicht) und `BB_GUARD_CONCURRENCY=<c>`. "Ohne Sperre" heißt: test:scripts direkt in N Worktrees gleichzeitig starten. "Mit Sperre" heißt: dieselben N Läufe nacheinander, das entspricht dem heutigen Verhalten in Schritt 6. Mindestens die gewählte Variante läuft zusätzlich einmal als voller `./verify.sh`-Lauf in N Worktrees gleichzeitig. So zählen auch dotnet build und npm build als Last mit.

**Matrix** (je Zelle mindestens zwei Durchgänge):

| N gleichzeitige Läufe | Varianten |
|---|---|
| 1 | c = 4, 6, 8 |
| 2 | mit Sperre c = 8; ohne Sperre c = 4, 5 |
| 3 | mit Sperre c = 8; ohne Sperre c = 3, 4 |

**Messgrößen je Zelle:** Zeit, bis alle N Läufe fertig sind (das Warten, das der Builder spürt), Dauer je Lauf, Zahl roter oder abgebrochener Tests mit Namen.

**Entscheidung** zwischen drei Formen, mit Begründung aus den Zahlen:
1. feste Parallelität, Sperre bleibt;
2. feste Parallelität, Sperre fällt;
3. Parallelität richtet sich nach der Zahl aktiver Läufe (die Sperre wird zum Zähler, etwa c = max(2, floor(K / aktive Läufe))).

Stop-Loss: Wenn sich mitten im Spike zeigt, dass die Abhilfe schon bekannt und billig ist, wird sie notiert und der Spike endet dort. Beispiel: schon die Zellen für N = 1 und N = 3 zeigen eindeutig, welche Form gewinnt. Dann werden die übrigen Zellen nicht mehr gemessen.

### Acceptance criteria
- [ ] Messtabelle im Outcome: je Zelle N, Sperre ja/nein, c, Zeit bis alle fertig, Dauer je Lauf, rote oder abgebrochene Tests mit Namen. Gemessen per `date +%s` oder `duration_ms` aus der node-test-Zusammenfassung, gleiche Maschine.
- [ ] Mindestens ein voller `./verify.sh`-Lauf in N ≥ 2 Kopien gleichzeitig mit der gewählten Variante, Zeiten im Outcome. In den Kopien unter `$TMPDIR` darf `verify.sh` dafür angepasst sein (etwa Sperre aus, `BB_GUARD_CONCURRENCY` gesetzt), im Repo nicht.
- [ ] Entscheidung (Form 1, 2 oder 3) mit Begründung im Outcome.
- [ ] Ein Backlog-Eintrag für die Umsetzung im BACKLOG_ITEMS-Block, mit konkreten Akzeptanzkriterien (Werte, Stelle im Code, Wächtertest für die Kopplung). Entfällt nur, wenn die Entscheidung "alles bleibt wie heute" lautet; dann steht der Grund im Outcome.
- [ ] Jeder Test, der in einer Zelle rot war und einzeln grün ist, steht mit Datei, Zeile und Fehlermeldung im Outcome (bekannter Kandidat: `[layout]` in `scripts/budget-page.test.mjs:968`, Suche 117 px statt mindestens 120 px unter Last).
- [ ] Die Gate-Logik im Repo ist nach dem Spike unverändert. Messhilfen liegen außerhalb des Repos oder werden nicht in FILE_LIST gemeldet. Ausnahme: der Kopfkommentar von `verify.sh` zur Sperre darf den aktuellen Stand der Begründung nennen.

### Notes
Refine 2026-11-05. Aus der Sitzung:
- Rechnung (geschätzt, nicht gemessen): heute bei drei Tickets rund 7,5 min, bis Schritt 6 überall durch ist. Mit Sperre und c = 8 vielleicht 5 min. Ohne Sperre und c = 4 vermutlich 3 bis 4 min.
- Gleichzeitige Läufe ohne eigene Worktrees: Ein Worker legt keine git-Worktrees an. Für Schritt 6 ist das auch nicht nötig. N Läufe von `npm run test:scripts` lassen sich gleichzeitig aus demselben Arbeitsverzeichnis starten (Build-Verzeichnisse per `mkdtemp`, Ports per `getFreePort`, Export nach `DS_EXPORT_OUT_DIR`). Genau das verhindert heute die Sperre. Stören sich die Läufe dort gegenseitig (gemeinsame Datei im Repo, fester Port), ist das ein Befund für die Tabelle. Dann wird mit Kopien des Arbeitsverzeichnisses unter `$TMPDIR` weitergemessen (`cp -R` ohne `node_modules`, `node_modules` als Symlink). Für den vollen `./verify.sh`-Lauf gilt dasselbe: Kopien unter `$TMPDIR`, nie `git worktree add`. Kopien und Symlinks werden am Ende entfernt, das echte `node_modules` bleibt unberührt.
- Gleichzeitige Läufe teilen Ports: `getFreePort` reserviert je Server einen freien Port. Ein Kollisionsfehler wäre selbst ein Befund und gehört in die Tabelle.
- Zeitabhängige Wächter (ledger-read-retry, siehe infrastructure-v3tqk) werden unter Last eher wackelig. Dass sie wackeln, ist ein Ergebnis und kein Grund, die Messung abzubrechen.
- pgpb6 (Expecto parallel zum Client-Strang) ist nach d1dwb nur noch rund 14 s wert und hier nicht Thema.

## Aufgenommen aus infrastructure-pgpb6 (Triage 2026-11-06)
**Gate läuft nach dem dotnet build in zwei parallelen Strängen: Expecto neben npm build, Wächtern und test:scripts** (chore, erfasst 2026-11-05)

### Why
`verify.sh` läuft alle sechs Schritte nacheinander. Nach infrastructure-d1dwb braucht Expecto rund 14 s, der Client-Strang (npm build, guard:classes, guard:tokens, test:scripts) weiter mehrere Minuten. Beide hängen nur vom dotnet build ab, nicht voneinander.

### What
Nach Schritt 1 laufen zwei Stränge gleichzeitig: Strang A Expecto (Tests.dll direkt, baut nichts), Strang B npm build, Wächter, test:scripts. Die Ausgabe bleibt je Schritt lesbar (Logs je Schritt wie heute, Zusammenfassung erst nach beiden Strängen), die Schlusszeile und die Gate-Semantik bleiben gleich.

### Acceptance criteria
- [ ] Schritt 2 läuft parallel zu den Schritten 3 bis 6; Gesamtdauer vorher und nachher gemessen.
- [ ] Ausgabe und Schlusszeile bleiben in Form gleich, rote Tests beider Stränge stehen gesammelt am Ende.
- [ ] Ctrl+C beendet beide Stränge ohne verwaiste Prozesse.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

### Notes
Offen für das Refinement:
- Verträgt sich das mit infrastructure-v8m2d (Vite stürzt ab, wenn dotnet parallel das Client-Projekt baut)? Strang A baut nach d1dwb nichts mehr, das Risiko sollte damit entfallen. Nachweisen.
- Lohnt der Umbau nach d1dwb noch? Ersparnis rund 14 s. Erst messen, dann entscheiden; bei zu kleinem Gewinn verwerfen.
- Reicht Bash mit Hintergrundjobs und `wait`, oder wird die Ausgabe dabei zu unübersichtlich?

## Aufgenommen aus infrastructure-ztgge (Triage 2026-11-06)
**Gezielter Testlauf während der Arbeit, volles Gate vor dem Abschluss: verify.sh --changed wählt Schritte nach geänderten Pfaden** (chore, erfasst 2026-11-05)

### Why
Worker lassen während der TDD-Schleife oft das ganze Gate laufen, obwohl ihre Änderung nur einen Teil berührt. Eine reine Server-Änderung braucht keine Browser-Tests, eine Änderung nur an `.agentheim/` oder Doku gar keine Tests. Aufteilen nach Bounded Context passt schlecht: `src/Shared` und die Remoting-Fixtures in `scripts/*.test.mjs` gehen quer durch alle BCs, und dort liegt die bekannte Laufzeitfalle (neues Pflichtfeld bricht die Fixtures erst zur Laufzeit).

### What
Vorschlag aus der Sitzung 2026-11-05:
- `verify.sh --changed` vergleicht gegen `main` (oder den Batch-Start) und wählt Schritte:
  - nur `.agentheim/`, `*.md`, `diary/`: keine Testschritte;
  - nur `src/Server/**`: dotnet build und Expecto;
  - etwas in `src/Client/**`, `src/Shared/**`, `scripts/**`, `vite.config.js`, Styles, `package.json`: alles.
- Die Test-Command-Abschnitte der BC-READMEs unterscheiden: während der Arbeit gezielt (`Tests.dll --filter "<Gruppe>"`, `npm run test:scripts -- scripts/<datei>.test.mjs` oder `--changed`), vor `RESULT: SUCCESS` und im Verifier das volle `./verify.sh`.

### Acceptance criteria
- [ ] Offen, siehe Notes. Vor dem Refinement nicht bereit.

### Notes
Entscheidungen für das Refinement:
- Ändert das, was das Gate garantiert? Der Verifier läuft weiter voll; `--changed` wäre nur für die Arbeitsschleife. Soll der Verifier jemals `--changed` nutzen dürfen?
- Ausgabe bei `--changed`: muss sichtbar sagen, welche Schritte übersprungen wurden, und darf nie `VERIFY: PASS` drucken (sonst verwechselbar mit dem vollen Gate). Vorschlag: eigene Schlusszeile.
- Der Worker-Prompt liegt im Agentheim-Plugin, außerhalb des Repos. Erreichbar ist nur der Test-Command-Abschnitt der BC-READMEs, den `work` an Worker und Verifier weitergibt.
- Eine Testdatei mit `--filter` für Expecto braucht stabile Gruppennamen; prüfen, ob die heutigen `testList`-Namen dafür taugen.

## Aufgenommen aus infrastructure-r6c3v (Triage 2026-11-06)
**Testbau sieht neue öffentliche Client-Werte nicht: veraltete Referenz-Assembly** (bug, erfasst 2026-11-03)

### Why
Bei infrastructure-t5m2b zweimal aufgetreten: Wird im Client ein `[<Literal>]` neu angelegt oder ein `private let` öffentlich, meldet der Bau von `src/Tests` "not defined". `src/Client/obj/Debug/net10.0/ref/Client.dll` und `refint/Client.dll` bleiben veraltet, obwohl `Client.dll` neu gebaut ist. Löschen beider Dateien behebt es. `./verify.sh` ist davon betroffen, solange `obj/` besteht.

### What
Ursache klären, etwa durch `ProduceReferenceAssembly=false` in `Client.fsproj` oder eine bessere Zuordnung der Eingaben, und den Weg ohne Handarbeit stabil machen.

### Acceptance criteria
- [ ] Regressionstest oder reproduzierbarer Ablauf: neues `[<Literal>]` im Client, Testbau sieht es ohne Löschen von `obj/`.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Aufgenommen aus infrastructure-v3tqk (Triage 2026-11-06)
**Wächter ledger-read-retry flackert bei getLedgerPayeeSuggestions unter Last** (bug, erfasst 2026-11-01)

### Why
`scripts/ledger-read-retry.test.mjs:223` ("getLedgerPayeeSuggestions (/ledger) übersteht einen Abbruch") war in einem vollen `./verify.sh`-Lauf rot ("keine Wiederholung" nach 5 s) und ohne Codeänderung im nächsten grün. Das Gate wird dadurch unzuverlässig. Die Vermutung ist ein Lastrennen gegen die feste Frist, nachgewiesen ist sie nicht.

### What
Die Ursache klären und den Test auf eine Bedingung warten lassen statt auf eine feste Frist (Test-Doktrin Punkt 5).

### Acceptance criteria
- [ ] Die Ursache steht im Outcome, mit Beleg.
- [ ] Der Test bleibt in zehn vollen `npm run test:scripts`-Läufen grün.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

### Notes
Dublette von infrastructure-h4q8v. Die Ursache ist dort belegt, Lösung dort. Diese Task entfällt, sobald Roman sie verwirft.

## Aufgenommen aus ledger-vqvq6 (Triage 2026-11-06)
**Playwright-Wächter ledger-split-cashback wartet auf die Settings-Antwort statt fest 400 ms** (chore, erfasst 2026-10-26)

### Why
Der Verifier von ledger-s8t3s hat angemerkt: `scripts/ledger-split-cashback.test.mjs` wartet mit einem festen `waitForTimeout` von 400 ms (`settle`) auf die Settings-Antwort. Das kann je nach Last wackeln.

### What
Das feste Warten durch ein Warten auf die Antwort (z. B. `waitForResponse` auf `getSettings`) oder auf ein sichtbares Element ersetzen.

### Acceptance criteria
- [ ] To be defined during refinement.

### Notes
Captured via `quick-capture` on 2026-10-26, raw, unrefined. Needs a `modeling` refine pass before
it can be promoted. Herkunft: nicht blockierender Hinweis des Verifiers von ledger-s8t3s.

## Nachtrag 2026-11-06 (Verifier budgeting-r4kqm)
- `src/Tests/BudgetTakeoverTests.fs:529` "die Wartefunktion des Servers wartet wirklich" misst unter paralleler Last 49,785 ms gegen eine Untergrenze von 50 ms und wird rot. Ein zweiter Lauf war grün.
- `[flow:bank-trennen]` in `scripts/settings-secrets.test.mjs`: Playwright-Klick lief unter Last ab ("element not stable"), einzeln und im zweiten Lauf grün (Verifier budgeting-b9869).
- Expecto blieb unter Last (über 20) mehrfach hängen, an CmdTiming-, YnabClient-Fake-Handler- und Netz-Wächter-Tests, auch mit der Tests.dll von `main` (Worker budgeting-b9869). Hängende Prozesse ließen sich aus der Session nicht beenden.

## Nachtrag 2026-11-20
- Expecto braucht wieder 65 s statt 14 s. Messung und Hebel stehen in infrastructure-x7p2e (eigene Task, von Roman bestellt). Die Annahme bei pgpb6 („nur noch rund 14 s wert“) ist damit überholt.
- Der Layout-Sweep läuft nur noch bei 412 und 1440 px (512a1cf0, Romans Entscheidung): test:scripts 204 statt 288 s.

## Outcome

Das Gate läuft ohne Sweeps, mit zwei Strängen, und bei einem Diff ohne Client-Pfade ohne Browser-Tests außer `[fable]`.

**Gewählter Trennmechanismus**
- Sweeps: über den Dateinamen. `scripts/*-invariants.test.mjs` (heute `layout-invariants.test.mjs` und `key-invariants.test.mjs`) läuft nur in `npm run test:sweeps` (`run-guards.mjs --sweeps`), `npm run test:scripts` lässt diese Dateien aus. Keine Datei wurde umbenannt, die Namen passen schon auf das Muster; die vielen Verweise in Doku und Kommentaren bleiben gültig. Ein Namensmuster für Tests (`--test-skip-pattern`) allein reicht nicht: node:test führt `before`-Hooks (Frontend und Chromium starten) auch aus, wenn alle Tests einer Datei übersprungen werden (nachgemessen mit Node 26.12.1).
- Browser-Tests nur bei Client-Änderungen: `verify.sh` ruft vor Schritt 6 `node scripts/gate-scope.mjs` (`changedPaths` plus die reine Funktion `selectScope`) und setzt `BB_GUARD_SCOPE`. `changedPaths` ruft git mit `-c core.quotePath=false`, `-z` und beim Diff mit `--no-renames`: eine Umbenennung zählt mit altem und neuem Pfad, Pfade mit Umlaut oder Leerzeichen bleiben ganz. Bei `ohne-browser` lässt `run-guards.mjs` (`planRun`, `reducedFiles`) jede Datei mit echtem Playwright-Import (Import-Zeile am Zeilenanfang oder `import(…)` ohne Anführungszeichen davor; ein Import als Text in Testdaten zählt nicht) ohne `[fable]`-Test ganz weg (heute 35 Dateien) und überspringt in den übrigen per `--test-skip-pattern` die Tests mit `[layout]`, `[fokus]`, `[tastatur]`, `[scroll]`, `[flow:…]`. Übersprungene Tests erscheinen in der node-Zusammenfassung nicht als `skipped`, das Gate bleibt bei „Übersprungene Pflichttests zählen als rot“. Ausgabe von `verify.sh`: Umfang und Grund, die ausgelassenen Dateien, die Sweep-Dateien; Schlusszeile `VERIFY: PASS (…, node N grün, Browser-Tests außer [fable] übersprungen, …)`.

**Vorher und nachher** (vorher: Messung vom 2026-12-08 aus der Task und Zählung; nachher: Läufe auf dem Endstand)

| | vorher (4 Stränge) | nachher, Diff mit Client-Pfaden | nachher, Diff nur `src/Server` und `src/Tests` |
|---|---|---|---|
| dotnet build | | 1 bis 2 s (inkrementell) | 48 s (frische Kopie ohne `obj/`) |
| Expecto | | 48 bis 53 s | 52 s |
| npm run build | | 34 bis 36 s | 38 s |
| guard:classes, guard:tokens | | je 0 bis 1 s | je 0 bis 1 s |
| test:scripts | 350 s, 465 Tests | 243 bis 249 s, 438 (Iteration 1) und 441 Tests (Iteration 2) | 83 s, 354 Tests (Iteration 1) |
| ganzes Gate | rund 8 min | 331, 335, 332 s (Iteration 1), 339 s (Iteration 2) | 223 s (Iteration 1) |
| test:sweeps | im Gate (Sweeps 167 + 72 s, Gegenbeweise rund 215 s Summe über Stränge) | 300 s, 48 Tests, eigener Lauf | |

Zählung test:scripts vorher: 441 nach Iteration 2, minus 24 neue Tests (19 in `gate-scope.test.mjs`, 3 in `deploy-sweeps.test.mjs`, 2 in `run-guards.test.mjs`), plus 48 Sweep-Tests = 465. In `test:sweeps` laufen 48 Tests (35 aus `layout-invariants.test.mjs`, 13 aus `key-invariants.test.mjs`, je Kennung: layout 35, fokus 2, tastatur 11); das sind genau die 48 `test(`-Aufrufe beider Dateien, keiner geht verloren, keiner läuft doppelt (der Wächter belegt, dass jede Testdatei in genau einem Lauf steht).

**Ziele der Task**
- Diff nur Server und Tests: 223 s, Ziel unter 2,5 min (150 s) verfehlt. Die festen Schritte allein (dotnet build 48 s in der frischen Kopie, Expecto 52 s, npm run build 38 s) brauchen 138 s; test:scripts davon unabhängig 83 s. In einem Worktree mit gebautem `obj/` fällt der dotnet build auf rund 2 s, dann geschätzt (nicht gemessen) rund 175 s. Gemessen in einer Kopie des Worktrees unter dem Scratchpad mit eigenem Wegwerf-Git (Commit des Endstands als `main`, Branch mit je einer Kommentarzeile in `src/Server/Program.fs` und `src/Tests/Main.fs`), `VERIFY: PASS`, Lastschnitt 4,37 bis 4,89. Die Kopie ist gelöscht.
- Diff mit Client-Pfaden (dieser Worktree, `scripts/` geändert): 331 bis 335 s, Ziel unter 4 min verfehlt. test:scripts allein 244 s mit 438 Tests. Den Rest holen infrastructure-s4w7k und infrastructure-b2d9t (weniger Browser-Tests); mehr Parallelität ist nach der Task keine Option.

**Drei volle `./verify.sh`-Läufe hintereinander auf dem Stand von Iteration 1** (Umfang `alle`, weil der Diff `scripts/` berührt)
1. `VERIFY: PASS`, 331 s, dotnet 6720 grün, node 438 grün; `uptime` vorher 4,22 4,09 5,01, nachher 3,06 4,21 4,83.
2. `VERIFY: PASS`, 335 s, dotnet 6720 grün, node 438 grün; vorher 3,06 4,21 4,83, nachher 5,40 4,39 4,67.
3. `VERIFY: PASS`, 332 s, dotnet 6720 grün, node 438 grün; vorher 5,40 4,39 4,67, nachher 4,77 4,78 4,85.
Dazu ein erster Lauf vor dem Feinschliff: `VERIFY: PASS`, 386 s (Lastschnitt 4,89 bis 5,07).

**`npm run test:sweeps` auf dem Stand von Iteration 1** (Iteration 2 ändert an Sweep-Dateien und `run-guards.mjs` nichts): grün, 48 von 48, 300 s (eigener vite build eingeschlossen), `uptime` vorher 2,87 4,41 5,42, nachher 4,37 4,11 5,02.

**Weitere Kriterien**
- Wächter ohne Browser in `scripts/gate-scope.test.mjs`: kein Sweep-, Gegenbeweis- oder Werkzeug-Test im Gate-Lauf, jede Testdatei in genau einem Lauf, keine Datei mit `node:test` und Browser außerhalb von `*.test.mjs`. Gegenbeweise: vier Sweep-Dateien, die das Muster verfehlen (Sweep-, Gegenbeweis-, `settle`- und P1-Test), werden je gemeldet; eine Sweep-Datei ohne Browser und eine `.sweep.mjs` ebenso.
- Pfadauswahl als reine Funktion `selectScope` getestet: nur Server und Tests, nur Doku, Client, Shared, `scripts/`, Styles, `vite.config.js`, `index.html`, Paketdateien, ähnliche Namen außerhalb, leerer Diff, unbestimmbarer Diff, `BB_VERIFY_FULL=1`. `changedPaths` gegen echte Wegwerf-Repos unter `os.tmpdir()` (git nur mit `-C`): Umbenennung aus `src/Client/` heraus (committet im Worktree und gestaged auf `main`), neue Client-Datei mit Umlaut (neu und committet), Client-Datei mit Leerzeichen, gelöschte Client-Datei ergeben je `alle`; nur `src/Server/` ergibt `ohne-browser` mit den genauen Pfaden; ohne Zweig `main` ist der Diff unbestimmbar. Gegenprobe ohne `--no-renames`, `-z` und `core.quotePath=false`: Umbenennung und Umlaut ergeben `ohne-browser` (rot gegenüber dem Soll).
- `TEST_CONCURRENCY` 2 (`DEFAULT_CONCURRENCY`, `concurrencyFrom`), `BB_GUARD_CONCURRENCY` überschreibt (auch im Kindprozess geprüft). Kopplungswächter: CLAUDE.md nennt „mit 2 Testdateien parallel (`TEST_CONCURRENCY`“, `run-guards.test.mjs` vergleicht die Zahl.
- Zustandszähler: `MAX_LAYOUT_STATES = 165` in `scripts/gate-scope.mjs` (heutiger Stand, 165 Zustände), `stateLimitViolation`; Gegenbeweis mit 166 Zuständen ist rot und nennt Zahl und Konstante.
- `scripts/deploy.sh` ruft vor dem Push `npm run test:sweeps`, bricht bei Rot mit „Deploy abgebrochen“ und dem Schalter `--skip-sweeps` ab; `--skip-sweeps` meldet „Sweeps übersprungen (--skip-sweeps)“. Belegt in `scripts/deploy-sweeps.test.mjs` mit `git`- und `npm`-Attrappen im PATH (kein echter Push, kein Deploy).
- Doktrin Punkt 5 und 8 (`.claude/rules/test-doctrine.md`), Kopfsatz der Doktrin, `CLAUDE.md` (Abschnitt „Gate“ und der Absatz zu den Browser-Kennungen) und `.claude/agents/review-tests.md` nachgezogen; `review-design.md` nennt den Sweep nicht. `grep -i sweep` in `CLAUDE.md`, `.claude/`, `standards/` findet keinen Satz mehr, der den Sweep als Teil des Gates beschreibt (der Treffer im Styleguide §5 beschreibt nur Invariante 14).

**Vom Worker entschieden**
- Die ganzen Dateien `layout-invariants.test.mjs` und `key-invariants.test.mjs` gehen nach test:sweeps, auch die Positivtests „[tastatur] Dialog-Stufen“ und „[fokus] Auswahl-Dialoge“. Beide prüfen die Sweep-Invarianten T9 und P1 bis P3 über alle Dialoge und gehören zu den Gegenbeweisen T9 und P1, die die Task nennt; der Dateikopf zählt sie zum Tasten-Sweep.
- Der Schalter heißt `--skip-sweeps` (Argument, keine Umgebungsvariable), damit er im Aufruf sichtbar ist; ein unbekanntes Argument bricht ab.
- „Nur Doku“ (etwa `.agentheim/`, `CLAUDE.md`) zählt wie „nur Server“: dotnet build, Expecto und npm build laufen weiter, test:scripts ohne Browser außer `[fable]`. Ein Weglassen ganzer Schritte war nicht Teil der Task.
- `.css` an jeder Stelle zählt als Style-Änderung (auch unter `docs/`), lieber einmal zu viel voll laufen.
- Bei `ohne-browser` laufen Dateien ohne Playwright-Import ganz, auch wenn sie `startFrontend` oder den statischen Server nutzen (`static-serve.test.mjs`); sie starten keinen Browser.

**Iteration 2** (Verifier-FAIL wegen der Pfadauswahl)
- `changedPaths` (`scripts/gate-scope.mjs`): `DIFF_ARGS` mit `--no-renames -z` und `UNTRACKED_ARGS` mit `-z`, beide mit `-c core.quotePath=false`, Trennung an NUL. Vorher fiel eine Umbenennung aus `src/Client/` heraus und jeder Pfad mit Umlaut aus der Client-Erkennung.
- Die git-Attrappe für Worktree und `main` ist durch Tests mit echten Wegwerf-Repos ersetzt (4 Tests statt 2, samt Gegenprobe); die Attrappe bleibt nur für „git scheitert“.
- `usesBrowser` erkennt nur echte Import-Zeilen; neuer Test mit Positiv- und Negativfällen (Import als String in Testdaten, als Kommentar, lokales Modul), dazu die echten Dateien `gate-scope.test.mjs` (kein Browser), `settings-secrets.test.mjs` und `export-design-system-run.test.mjs` (Browser).
- CLAUDE.md (Abschnitt „Gate“ und Push-Absatz), Doktrin Punkt 5 und README_DELTA: Sweeps laufen vor einem Deploy über `scripts/deploy.sh`, ein direkter `git push deploy` läuft ohne Sweeps. Kein Hook.
- CLAUDE.md, Absatz zu den Kennungen: „von den Browser-Tests nur die mit `[fable]`, die Tests ohne Browser laufen alle“.
- Zahlen je Sweep-Datei richtiggestellt (35 und 13).
- Gate auf dem Stand von Iteration 2: `VERIFY: PASS`, 339 s, dotnet 6720 grün, node 441 grün, test:scripts 249 s; `uptime` vorher 4,50 5,93 5,70, nachher 7,16 7,08 6,28. `npm run check:readme-delta -- --bc infrastructure` Exit 0, „ganz nachlesen“: keine Einträge.

**Hinweis zum Vorgehen:** Ein Befehl für die Messkopie lief nach einem gescheiterten `cd` im Haupt-Repo an: `git init` (Re-Init, ändert nichts) und `git add` expliziter Pfade auf sauberem Baum, `git commit` scheiterte mit „nothing to commit“. Danach geprüft: `git status` sauber, nichts gestaged, `HEAD` unverändert (efb8ae73).

**README-Delta:** `npm run check:readme-delta -- --bc infrastructure` endet mit Exit 0, „ganz nachlesen“: keine Einträge.

**Für die Prüfliste:** nichts. Keine sichtbare Änderung an BB; die Zielverfehlungen bei der Dauer stehen oben und sind Ablaufthema.

**Kann-Zeilen (Kann-Sammlung infrastructure)**
- Bei Umfang `ohne-browser` braucht test:scripts noch 83 s für 354 Tests, meist Prozessstart je Datei bei zwei Strängen; die Tests ohne Browser könnten in einem eigenen Strang mit höherer Parallelität laufen, ohne die Browser-Tests mehr zu belasten.
- Bei Umfang `ohne-browser` könnte `npm run build` entfallen, wenn keine `[fable]`-Datei läuft; heute läuft immer mindestens `remoting-roundtrip.test.mjs`.
