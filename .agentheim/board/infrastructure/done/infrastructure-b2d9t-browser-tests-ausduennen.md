---
id: infrastructure-b2d9t
title: "Browser-Tests im Gate ausdünnen: es bleibt, was nur der Browser zeigen kann oder ein täglicher Ablauf ist"
status: done
type: chore
context: infrastructure
created: 2026-12-08
completed:
depends_on: [infrastructure-mshaf]
blocks: []
tags: [gate, playwright, laufzeit, flackern, doktrin]
related_adrs: []
related_research: []
prior_art: [infrastructure-phadg, infrastructure-mshaf]
---

## Why
Nach infrastructure-mshaf bleiben rund 102 Browser-Tests in `test:scripts` (`[flow]` 38, `[tastatur]` rund 19,
`[fokus]` rund 18, `[fable]` 13, `[scroll]` 7, einzelne `[layout]`), seit dem 2026-11-10 von 97 auf 147 gewachsen
(mit Sweeps). Roman (2026-12-08): wirklich reduzieren. Jeder Browser-Test ist unter Last ein möglicher Timeout.

## What
- Jeder Browser-Test in `test:scripts` wird einzeln beurteilt. Er bleibt, wenn er (a) eine Laufzeitfalle abdeckt, die
  Expecto nicht sieht (Fable-Kompilat, Remoting gegen den echten Server, Fokus, Tastatur oder Scrollen am echten DOM),
  oder (b) einen Ablauf, den Roman täglich nutzt (Erfassen, Durchgehen, Kategorie ändern, Aufteilen, Abrufen, Geld
  zuweisen und verschieben). Er fällt weg, wenn ein anderer Browser-Test oder ein Expecto-Test dieselbe Aussage trifft,
  oder wenn die Aussage keinen Browser braucht (dann zieht sie nach Expecto um, sofern es dort noch keinen Test gibt).
- Erwartung: 60 bis 70 Tests bleiben. Die Zahl ergibt sich aus dem Durchgehen, sie ist kein Ziel für sich.
- Feste Wartezeiten (`waitForTimeout`) in bleibenden Tests werden durch Warten auf eine Bedingung ersetzt (aus dem
  Bündel vom 2026-11-06: `ledger-split-cashback`, `ledger-read-retry`).
- `FLOWS` in `scripts/browser-usage.mjs` und die Zählung je Kennung bleiben stimmig.
- Die Tests ohne Browser laufen bei Umfang `ohne-browser` in einem eigenen Strang mit höherer Parallelität (heute 83 s für 354 Tests, fast nur Prozessstart je Datei bei zwei Strängen); die Browser-Tests bleiben bei zwei Strängen. Dauer vorher und nachher im Outcome.

## Acceptance criteria
- [ ] Im Outcome steht je gestrichenem Test eine Zeile: Name, Datei, Grund, und welcher Test die Aussage jetzt trägt
      (mit `datei:zeile`) oder „bewusst aufgegeben“ mit einem Satz.
- [ ] Kein `[fable]`-Test fällt ohne Ersatz weg; die Laufzeitfallen aus `CLAUDE.md` (neues Pflichtfeld in `src/Shared`,
      Giraffe-Pipeline) sind weiter durch einen Test belegt, im Outcome je Falle genannt.
- [ ] Kein `waitForTimeout` mit fester Frist mehr in einem bleibenden Test, oder die Ausnahme steht mit Grund im Outcome.
- [ ] Zahl der Browser-Tests je Kennung vorher und nachher im Outcome, Dauer von `test:scripts` vorher und nachher.
- [ ] Drei volle `./verify.sh`-Läufe hintereinander enden mit `VERIFY: PASS`; ist einer rot, steht der Test im Outcome.
- [ ] Für die Prüfliste: die „bewusst aufgegebenen“ Aussagen als Liste.

## Notes
- Verfeinert am 2026-12-08 mit Roman. Vor dem Promoten an infrastructure-mshaf nachsehen.
- Am Ergebnis von infrastructure-mshaf und infrastructure-s4w7k nachgesehen (2026-12-08): `test:scripts` hat im Gate
  443 Tests in zwei Strängen (`DEFAULT_CONCURRENCY` in `scripts/run-guards.mjs`), das Gate auf `main` braucht bei
  vollem Umfang rund 366 s. Welche Datei einen Browser nutzt, entscheidet `usesBrowser` in `scripts/gate-scope.mjs`,
  die Auswahl bei Umfang `ohne-browser` trifft `reducedFiles` dort und `planRun` in `scripts/run-guards.mjs`; der
  eigene Strang für Tests ohne Browser setzt an dieser Stelle an. Die Zahl je Kennung meldet `test:scripts` in der
  Zeile „Browser-Tests je Kennung“; der Worker nimmt die Zahl aus einem Lauf vorher, nicht aus dem „Why“ oben.
- Zustände, die Tests über `stateNamed` aus `scripts/layout-states.mjs` holen, dürfen nicht ins Leere zeigen; fällt ein
  solcher Test weg, bleibt der Zustand (er gehört dem Sweep). Die Sweep-Dateien `scripts/*-invariants.test.mjs` sind
  nicht Teil dieser Task.
- Berichtigt: Die Angabe „vier `waitForTimeout` außerhalb der Sweeps“ war falsch (Conductor), die Treffer lagen im Wächter `scripts/browser-test-budget.test.mjs`, der sie verbietet. In Testdateien stand schon vorher keines.
- Nachträge aus dem alten Bündel in infrastructure-mshaf, die hierher gehören: `[flow:bank-trennen]` („element not
  stable“ unter Last), `scripts/budget-page.test.mjs` Suche 117 statt 120 px unter Last.

## Outcome

Browser-Tests in `npm run test:scripts` einzeln beurteilt und von 96 auf 77 gestrichen (Stand nach Iteration 2); `scripts/run-guards.mjs` läuft die Dateien ohne Browser in einem eigenen Teil mit mehr Strängen. Kernpunkte: `scripts/run-guards.mjs` (`runParts`, `DEFAULT_PLAIN_CONCURRENCY`, `combinedTail`), `scripts/run-guards.test.mjs`, `scripts/browser-usage.mjs` (`FLOWS`), CLAUDE.md Abschnitt „Gate“.

### Gestrichene Browser-Tests (19, Nr. 19 aus Iteration 2)

| # | Gestrichener Test | Datei | Grund | Trägt die Aussage jetzt | Bugbezug |
|---|---|---|---|---|---|
| 1 | `[flow:uebersicht]` Mit einer ungeprüften Buchung führt „Jetzt durchgehen“ in Zu tun ins Durchgehen | scripts/uebersicht.test.mjs (gelöscht) | derselbe Weg steht am Anfang von `[flow:durchgehen]` | scripts/durchgehen.test.mjs:66 (Tipp auf „Jetzt durchgehen“ in Zu tun, :79), „+ Buchung“ ruhig: src/Tests/OverviewTodoTests.fs:227 | e59c5ef0 (bug) änderte nur die Reihenfolge der Mocks, keine Aussage; keiner |
| 2 | `[flow:buchung-oeffnen]` PC: Klick auf die Payee-Zelle öffnet das Panel … | scripts/ledger-detail.test.mjs (gelöscht) | Öffnen per Klick auf die Zeile machen andere Browser-Tests als ersten Schritt; „kein Zellmenü“ ist ein Rückbau-Wächter (Doktrin 7), Überlappung prüft der Sweep | scripts/ledger-category-change.test.mjs:163 und scripts/ledger-lena.test.mjs:173 (Klick auf die Payee-Zelle, Panel offen), Layout-Sweep Zustand kassenbuch-detail (scripts/layout-states.mjs:1413, PC-Klick :1427), Markierung der Zeile: Tasten-Sweep T1 | a009eb9c (fix) änderte einen früheren, längst gelöschten Test der Datei; keiner |
| 3 | `[flow:bestell-link-oeffnen]` PC: das Seitenpanel zeigt den Bestell-Link … | scripts/ledger-external-links.test.mjs (gelöscht) | kein täglicher Ablauf; Abbildung der Links ist rein | src/Tests/LedgerDetailTests.fs:508 (Beschriftung und Adresse), Layout-Sweep kassenbuch-detail wartet am Handy und am PC auf `detail-external-link` (scripts/layout-states.mjs:1431); `target="_blank"`/`rel`: bewusst aufgegeben | keiner |
| 4 | `[flow:lena-fragen-mehrere]` PC: Lena fragen für zwei Buchungen … | scripts/ledger-lena-batch.test.mjs (gelöscht) | kein täglicher Ablauf; Regeln liegen unter .NET | src/Tests/LedgerLenaFlagBatchClientTests.fs:92, :127, :190, :243; der Knopf in der Zusammenfassung: bewusst aufgegeben | keiner |
| 5 | `[flow:kassenbuch-sortieren]` Klick auf Betrag sortiert … | scripts/ledger-sort-headers.test.mjs (gelöscht) | kein täglicher Ablauf; Sortierung, Richtung, aria-sort und Tagesgruppen sind rein | src/Tests/LedgerSortClientTests.fs:110, :122, :161, :192, src/Tests/LedgerSortTests.fs:211; der Klick auf den Kopf: bewusst aufgegeben | keiner |
| 6 | `[layout]` Kassenbuch nach Datum: Datum einmal je Tag … | scripts/ledger-day-rows.test.mjs (gelöscht) | Welche Zeile Datum und Linie trägt, ist rein | src/Tests/LedgerViewTests.fs:504 (tableDayRows), :97; Linie im DOM: bewusst aufgegeben | keiner |
| 7 | `[layout]` Handy (412): Wisch, Spiegeln, Neue Buchung, Kategorie, Memo und Löschen nacheinander, kein Toast | scripts/ledger-no-toast.test.mjs (gelöscht) | „kein Toast“ ist je Aktion eine Aussage von `update` | src/Tests/LedgerCategoryChangeClientTests.fs:236, src/Tests/LedgerAmountClientTests.fs:336, src/Tests/LedgerCaptureClientTests.fs:328, src/Tests/LedgerEntryDeletionClientTests.fs:95, src/Tests/LedgerReviewMarkClientTests.fs:262; im Browser `expectNoToast` in den Sweep-Zuständen kassenbuch-kategorie-rueckgaengig (scripts/layout-states.mjs:1671) und kassenbuch-leiste-geprueft (:1702) | keiner |
| 8 | `[flow:budget-historie]` Handy: Historie öffnen, über Zeigen filtern, aufklappen, zurück | scripts/budget-history.test.mjs (gelöscht) | kein täglicher Ablauf | Layout-Sweep budget-historie (scripts/layout-states.mjs:1189, klappt auf) und budget-historie-zeigen (:1205), Tasten-Sweep Dialog „Historie zeigen“ (scripts/key-invariants.test.mjs:265), src/Tests/BudgetGeneralHistoryClientTests.fs; Knopf „Historie“ und „Zurück“: bewusst aufgegeben | cbfd6645 (bug, a3k7m) betraf den früheren [layout]-Test, seit infrastructure-s4w7k im Sweep-Zustand budget-historie; keiner für den Flow |
| 9 | `[flow:target-anlegen]` Handy: für eine Kategorie ohne Target 50 € monatlich anlegen | scripts/target-change.test.mjs | gleiches Formular und gleicher Aufruf wie `[flow:target-aendern]` | scripts/target-change.test.mjs:114 (Formular, Fable-Dezimal, Aufruf), src/Tests/TargetChangeClientTests.fs:452 (was Anlegen sendet), Sweep-Zustand budget-target-anlegen | keiner |
| 10 | `[flow:kategorie-anpinnen]` Am Handy eine Kategorie im Detail anpinnen … | scripts/kategorie-anpinnen.test.mjs | kein täglicher Ablauf | scripts/kategorie-anpinnen.test.mjs:35 (anpinnen, speichern, Übersicht zeigt sie), src/Tests/OverviewPinsTests.fs, src/Tests/PinnedCategoriesTests.fs; Pin-Knopf im Kategorie-Detail am Handy: bewusst aufgegeben | 5e437c9f (bug) änderte nur den bleibenden [tastatur]-Test; keiner |
| 11 | `[flow:regel-anlegen]` Am Handy auf dem Tab Regeln eine neue Regel anlegen, sie steht am Ende | scripts/regeln-tab.test.mjs | dasselbe Formular und derselbe Aufruf wie `[flow:regel-aus-buchung]` | scripts/regel-aus-buchung.test.mjs:39 (Formular, Picker, createRule), scripts/regeln-tab.test.mjs:81 (Neue Regel am Handy öffnen), Sweep-Zustand regeln-sheet-picker; „am Ende“: src/Tests/RulesListTests.fs:190 und :817; Leuchten innen: Sweep-Zustand `regeln` (scripts/layout-states.mjs:1900, Prüfung :1913, Handy und PC, läuft in `npm run test:sweeps`, auch über den Tasten-Sweep-Dialog „Kategorie in der Regel“) | zwei Fixes: 2efcf3c0 (bug, categorization-m47g8, neue Regel ans Ende) und 26dc663e (bug(design-system), design-system-ytgnc, Leuchten der Regelzeile innen). Gegenproben siehe unten, beide rot |
| 12 | `[flow:kassenbuch-filtern]` Handy: Filter-Sheet, Kategorien wählen, „n zeigen“, Chip mit „×“ | scripts/ledger-filter-bar.test.mjs | den Weg geht der Sweep | scripts/layout-states.mjs:520 (`openFilteredOut`, Handy: Filter-Sheet, Kategorie, Übernehmen, „zeigen“, Chip), src/Tests/LedgerHandyFilterTests.fs:140, :229; Tipp auf „×“ am Chip: bewusst aufgegeben | keiner |
| 13 | `[flow:memo-setzen]` PC: Memo hinzufügen setzt das Memo … | scripts/ledger-memo.test.mjs | Memo setzen ist kein täglicher Ablauf, die Regeln liegen unter .NET | scripts/ledger-memo.test.mjs:90 (Editor öffnen, Enter sendet `setEntryMemo`), src/Tests/LedgerMemoClientTests.fs:88, :107, :137, :152; Rückgängig am Feld: scripts/ledger-category-change.test.mjs:163 (dieselbe Feldzeile `detail-note`) | keiner |
| 14 | `[flow:bank-trennen]` Bank trennen am Handy … | scripts/settings-secrets.test.mjs | kein täglicher Ablauf, „element not stable“ unter Last | src/Tests/BankConnectionTests.fs:591, :621; Rückfrage ohne Zeitlimit: src/Tests/ClientCommandTests.fs:113 | 7932e6bf (bug, kqj13) strich im Flow die Reihenfolge-Prüfung; der Fix (kein Zeitlimit) war im Flow nie prüfbar, die Regression trägt ClientCommandTests.fs:113 |
| 15 | `[layout]` Handy (412): Kategorie ändern im Sheet, Bestätigung am Feld ohne Scrollen … | scripts/ledger-category-change.test.mjs | als eigener Test gestrichen, die Aussagen sind in den Flow gezogen (Iteration 2) | scripts/ledger-category-change.test.mjs:163 `[flow:kategorie-aendern]` jetzt PC und Handy: am Handy Picker im Sheet, nichts liegt über der Bestätigung (:231), Tipp auf „Rückgängig“ trotz `swallowNextClick` sendet die alte Kategorie (:238); ohne Scrollen erreichbar und kein Toast: Sweep-Zustand kassenbuch-kategorie-rueckgaengig (scripts/layout-states.mjs:1671) | c819eebe (bug(design-system), Toasts über allen Sheets, am Handy verdeckte das Detail-Sheet die Rückmeldung samt „Rückgängig“), mit ledger-p5y9s auf die Bestätigung am Feld umgeschrieben. In Iteration 1 fälschlich „keiner“. Gegenprobe siehe unten, rot |
| 16 | `[tastatur]` PC: beim Öffnen Fokus im Suchfeld, ein Mausklick wählt genau einmal …; Pfeile, Enter und Esc | scripts/category-picker.test.mjs | dieselben Aussagen am echten Picker | Tasten-Sweep P1 bis P3, Dialog „Kategorie in der Regel“ (scripts/key-invariants.test.mjs:170), Mausklick wählt einmal und schließt: scripts/ledger-category-change.test.mjs:163, Esc schließt nur den Picker: scripts/ledger-selection.test.mjs:326 | keiner |
| 17 | `[tastatur]` Maus 900 px: nach einem Klick auf die Zeile wählt die Leertaste die markierte Zeile | scripts/ledger-compact-mouse.test.mjs | Leertaste auf der markierten Zeile prüft der Nachbar | scripts/ledger-compact-mouse.test.mjs:115 (Leertaste wählt die markierte Zeile), Tasten-Sweep T1 bei 1024 px (Kompaktliste, Fokus auf `body` nach Klick) | keiner |
| 18 | `[tastatur]` PC 1440x900: Kästchen, Shift-Spanne mit Anker, Kopfzeilen-Kästchen und Leiste | scripts/ledger-selection.test.mjs | eigentlich Maus, keine Taste; Regeln rein | src/Tests/LedgerSelectionTests.fs:170, :202, :216; Umschalt-Klick und Leiste am PC: scripts/ledger-selection.test.mjs:130; Kästchen-Klick: scripts/ledger-compact-mouse.test.mjs:115 | keiner |
| 19 | `[flow:zuletzt-verwendet-merken]` PC: der Kategorie-Filter merkt Zuletzt verwendet im localStorage, auch nach Neuladen | scripts/ledger-review-state.test.mjs | kein täglicher Ablauf (Iteration 2, Hinweis des Verifiers) | Liste neueste zuerst, höchstens fünf: src/Tests/LedgerReviewStateTests.fs:88; Speicherform hin und zurück: :97; „Übernehmen“ erst mit Änderung: :105; das echte Lesen und Schreiben über `localStorage` nach Neuladen: bewusst aufgegeben | keiner (Blame, `git log -L` und Suche wie unten) |

Gegenprobe zu Nr. 11 (Doktrin Punkt 8, Fix 2efcf3c0, categorization-m47g8): in `src/Client/Components/Rules/State.fs` (`RuleCreated`) die angelegte Regel wieder vorn eingesetzt (`rule :: …` statt `… @ [ rule ]`), `dotnet build src/Tests`, Expecto mit `--filter-test-case "Nach dem Anlegen steht die Regel am Ende"`: beide Tests rot („Regeln: Panel und Sheet …“ src/Tests/RulesListTests.fs:190 und „Regeln: Formular aus einer Buchung …“ :817). Danach zurückgesetzt, `touch`, kein Diff.

Geprüft und bewusst behalten, obwohl kein täglicher Ablauf, weil sie einen Bugbezug tragen und eine Gegenprobe mehr gekostet hätte als der Test: `[flow:verschiebung-erneut-senden]` (move-money.test.mjs, bug-Commits 7cb8540b und 58503136 haben Aussagen darin), `[flow:pruefliste-abarbeiten]` (Kommentar zu ledger-ef068), `[flow:kategorien-neu-laden]` (ledger-dmw83), `[flow:zugangsdaten-speichern]` (Secrets, infrastructure-s1r95), alle `[fokus]`-Tests zu `ReadOnly` statt `disabled` (kyxjj, bh4kx, f4k9n, g2ty9), die beiden Popover-Tests zu budgeting-nfrds (verschiedene `onMouseDown`-Stellen), die Regel-Bugs cgq35 und f955d. Nicht beurteilt geblieben ist keine Datei.

### Zahl der Browser-Tests je Kennung (aus „Browser-Tests je Kennung“)

- Vorher (0a60659c, Umfang `alle`): layout 5, fokus 17, tastatur 17, scroll 7, fable 12, flow 38, Summe 96.
- Nachher (Iteration 2): layout 2, fokus 17, tastatur 14, scroll 7, fable 12, flow 25, Summe 77 (Iteration 1: flow 26, Summe 78). Zwei der 77 prüfen Werkzeuge, keine Seite (`[layout]` screenshot-route-capture, `[flow:design-system-export]`).
- `FLOWS` hat 25 Einträge, jeder mit genau einem Test; gestrichen: uebersicht, buchung-oeffnen, bestell-link-oeffnen, lena-fragen-mehrere, kassenbuch-sortieren, budget-historie, target-anlegen, kategorie-anpinnen, regel-anlegen, kassenbuch-filtern, memo-setzen, bank-trennen, zuletzt-verwendet-merken.

### Dauer von test:scripts (Wert `ℹ duration_ms`, dazu die Wanduhr samt vite build bei eigenem Build, `uptime` vor dem Lauf)

| Umfang | vorher | nur Streichungen, alter Lauf | nachher (zwei Teile) |
|---|---|---|---|
| `alle` | 250,6 s, 443 Tests (Wand 288 s, Last 1,56) | 202,0 s, 424 Tests (Wand 233 s, Last 1,89) | 191,9 s, 433 Tests: ohne Browser 28 Dateien 38,2 s, mit Browser 36 Dateien 153,9 s (Wand 223 s, Last 1,53) |
| `ohne-browser` | 85,8 s, 359 Tests (Wand 122 s, Last 2,64) | nicht gemessen | 71,1 s, 367 Tests: ohne Browser 38,2 s, mit Browser (9 Dateien mit [fable]) 33,1 s (Wand 103 s, Last 2,90) |

Mit `BB_GUARD_PLAIN_CONCURRENCY=10` bei `ohne-browser`: Teil ohne Browser 34,0 s statt 38,2 s; den Teil begrenzen offenbar die längsten Dateien (verify-lib.test.mjs, browser-test-budget.test.mjs mit einzelnen Tests von je über 6 s), nicht die Zahl der Stränge.

### Drei volle Gate-Läufe im Worktree (Iteration 1, Stand vor Iteration 2)

1. `VERIFY: PASS` (dotnet 6720, node 433), 293 s, Last vorher 3,81.
2. `VERIFY: PASS` (dotnet 6720, node 433), 273 s, Last vorher 2,72.
3. `VERIFY: PASS` (dotnet 6720, node 433), 281 s, Last vorher 1,94.
Umfang war jeweils `alle` (Diff berührt `scripts/`). Danach einmal `npm run test:sweeps`: 49 Tests grün, 195,4 s (Wand 228 s).

### Laufzeitfallen und ihr Beleg

- Neues Pflichtfeld in einem Record aus `src/Shared/` (Fable.Remoting, Fixtures): `[fable]` scripts/remoting-roundtrip.test.mjs:141, :290, :350, :417 gegen den echten Server; die Fixtures der bleibenden Flows (etwa scripts/ledger-capture.test.mjs:34, scripts/target-change.test.mjs:114) laufen weiter mit. Alle 12 `[fable]`-Tests bleiben.
- Giraffe-Pipeline (`skipPipeline` statt `next ctx`, Bug 2a5c229): src/Tests/RemotingPipelineTests.fs:98 („jedes Remoting-Interface antwortet über Api.webApp mit JSON-Rumpf“), im Browser zusätzlich die Rundreise gegen den echten Server in remoting-roundtrip.test.mjs.

### Feste Wartezeiten

`waitForTimeout` steht schon vor der Task in keiner Testdatei mehr (Wächter scripts/browser-test-budget.test.mjs:42, Zahl 0); die „vier Stellen“ aus den Notes ließen sich nicht finden. Die Schleife mit fester Schrittzahl in `[flow:kategorie-aendern]` (50 mal 40 ms, dann prüfen) wartet jetzt per `pollUntil` auf den zweiten Aufruf (scripts/ledger-category-change.test.mjs:204); die zweite und dritte solche Schleife fielen mit den gestrichenen Tests (Kategorie am Handy, Memo am PC). Ausnahmen mit Grund: scripts/ledger-background-refresh.test.mjs:111 wartet in 30-ms-Schritten, bis die Lage einer Zeile 300 ms steht (Bedingung Stillstand), scripts/budget-page.test.mjs:392 fragt die Zahl der `keydown`-Handler höchstens 5 s lang ab (Bedingung Zahl). Nachträge aus infrastructure-mshaf: `[flow:bank-trennen]` („element not stable“) ist gestrichen; der `[layout]`-Test „Suche 117 statt 120 px“ in budget-page.test.mjs gibt es seit infrastructure-s4w7k nicht mehr.

### Eigener Teil für Tests ohne Browser

`runParts` (scripts/run-guards.mjs) teilt die Dateien über `usesBrowser` (gate-scope.mjs, dieselbe Auswahl wie bei `ohne-browser`): erst ohne Browser mit `DEFAULT_PLAIN_CONCURRENCY` 6 (`BB_GUARD_PLAIN_CONCURRENCY`), dann mit Browser mit `TEST_CONCURRENCY` 2, nacheinander. `runNodeTest` hält je Teil die Zusammenfassung des spec-Reporters zurück, `combinedTail` druckt am Ende eine gemeinsame (Summen, alle roten Tests unter einem `✖ failing tests:`), davor „Teile von test:scripts: …“. verify.sh und verify-lib.sh bleiben unverändert. Tests in scripts/run-guards.test.mjs (8 neu in Iteration 1, 1 in Iteration 2), Gegenprobe mit sieben Mutanten, jeder rot: alles in einen Teil, Teil ohne Browser mit zwei Strängen, gleiche Zahl der Stränge, eigene Zusammenfassung je Teil, nur der letzte Teil zählt, rote Tests nur aus dem letzten Teil, Stränge nicht an `node --test` übergeben. Ein Test liest die gemeinsame Ausgabe mit den echten `vl_node_count` und `vl_node_failed_tests`, einer lässt zwei echte Teile mit einem roten Test laufen. Kopplung an CLAUDE.md: neuer Wächter „CLAUDE.md nennt die Zahl der Stränge ohne Browser“, der alte für `TEST_CONCURRENCY` unverändert grün.

### README_DELTA

`npm run check:readme-delta -- --bc infrastructure --delta …` mit Exit 0. Liste „ganz nachlesen“: keine Einträge. Kein `--keep`.

### Für die Prüfliste: bewusst aufgegeben

- Bestell-Link: /ledger, PC, Detail einer Amazon-Buchung, Link „Bestellung bei Amazon … öffnen“ öffnet einen neuen Tab. Nicht mehr gemeldet: der Link öffnet im selben Tab oder ohne `rel="noopener"`.
- Lena fragen für mehrere: /ledger, PC, zwei Buchungen per Kästchen wählen, „Lena fragen“ in der Zusammenfassung. Nicht mehr gemeldet: der Knopf löst nichts aus.
- Sortieren: /ledger, PC, Klick auf den Spaltenkopf „Betrag“. Nicht mehr gemeldet: der Klick sortiert nicht (Logik weiter unter .NET geprüft).
- Tageslinien: /ledger, PC, Sortierung nach Datum, Datum nur in der ersten Zeile eines Tages mit Linie darüber. Nicht mehr gemeldet: die Tabelle zeichnet Datum oder Linie anders als `tableDayRows` sagt.
- Budget-Historie: /budget, Handy, Knopf „Historie“ und danach „Zurück“. Nicht mehr gemeldet: einer der beiden Knöpfe führt nicht an sein Ziel.
- Anpinnen: /budget, Handy, Kategorie-Detail, Pin-Knopf, danach auf der Übersicht unter „Angepinnt“. Nicht mehr gemeldet: der Pin-Knopf im Detail speichert nicht.
- Filter-Chip: /ledger, Handy, Filter setzen, dann „×“ am Chip. Nicht mehr gemeldet: „×“ nimmt den Filter nicht zurück.
- Zuletzt verwendet: /ledger, PC, im Kategorie-Filter eine Kategorie übernehmen, Seite neu laden, Filter öffnen; die Kategorie steht unter „Zuletzt verwendet“. Nicht mehr gemeldet: das Merken über ein Neuladen geht verloren.
- Bank trennen: /settings, Handy, Karte Comdirect, „Bank trennen“, Rückfrage „Trennen“. Nicht mehr gemeldet: der Knopf in der Rückfrage löst nichts aus.

### Vom Worker entschieden

- 77 statt der erwarteten 60 bis 70: Tests mit Bugbezug sind geblieben, wo eine Gegenprobe mit zurückgedrehtem Fix nötig gewesen wäre (Liste oben), und alle `[fokus]`, `[scroll]` und `[fable]`-Tests treffen nach Durchsicht eine eigene Aussage am echten DOM.
- `[flow:verschiebung-erneut-senden]` zunächst gestrichen, nach Blick auf die bug-Commits wieder hergestellt.
- Zwei Teile gelten auch bei Umfang `alle` (Messung: 191,9 s gegen 202,0 s mit dem alten Lauf auf demselben Stand; der Teil mit Browser läuft nie neben dem ohne Browser).
- 6 Stränge statt 10 für den Teil ohne Browser: 10 brachten nur 4 s, 6 lassen Luft für fremde Last.
- Auswahl der Teile nur über `usesBrowser`; browser-test-budget.test.mjs startet in seinen Gegenbeweisen Chromium über ein anderes Paket und läuft deshalb im Teil ohne Browser (vor dem Teil mit Browser, nie gleichzeitig mit ihm).
- In `scripts/layout-states.mjs` in Iteration 1 nur ein Kommentar geändert; in Iteration 2 prüft der Zustand `regeln` beim Herstellen zusätzlich das Leuchten innen (design-system-ytgnc). Die Zahl der Zustände bleibt 61.

### Kann-Zeilen (Kann-Sammlung infrastructure)

- Ungenutzt schon vor der Task: `entriesForCategoryIds` (scripts/ledger-filter-bar.mjs), `SIX_CASE_PAYEES` (scripts/ledger-status-column.mjs), `categoryChip` (scripts/ledger-filter-bar.test.mjs), Import `entriesPage` (scripts/ledger-category-change.test.mjs).
- `closeLedgerSheet` und `swipeReviewed` in scripts/layout-states.mjs sind nur noch intern genutzt, das `export` ist überflüssig.
- Der Demo-Zähler `data-ds-demo="category-picker-select-count"` samt `selectCount`/`selectCounter` in src/Client/Components/Styleguide/View.fs wird seit dem Streichen von Nr. 16 von keinem Test mehr gelesen (Produktivcode der Styleguide-Seite, in dieser Task nicht entfernt).
- Den Teil ohne Browser begrenzen wenige lange Dateien mit seriellen Tests von je über 6 s (verify-lib.test.mjs, browser-test-budget.test.mjs); sie aufzuteilen könnte den Teil weiter verkürzen (nicht gemessen).

### Iteration 2

Anlass: Verifier-FAIL, Nr. 11 und Nr. 15 trugen einen Bugbezug, den die Tabelle nicht nannte. Beide Aussagen sind wieder belegt, die Tabelle oben ist nachgezogen.

**Nr. 11, design-system-ytgnc (Fix 26dc663e):** Die Prüfung „das Leuchten einer Regelzeile liegt innen“ steht jetzt im Sweep-Zustand `regeln` (scripts/layout-states.mjs:1900, Fehler mit Bug-Id :1913), bei 412 und 1440 px; sie läuft in `npm run test:sweeps` (Layout-Sweep und Tasten-Sweep, Dialog „Kategorie in der Regel“), nicht im Gate, wie Doktrin Punkt 8 es für Layoutbugs vorsieht. Gegenprobe: in src/Client/Components/Rules/View.fs an beiden Stellen `+ Feedback.flashInside` entfernt (Zustand vor 26dc663e), Bündel mit `vite build` in ein Verzeichnis im Scratchpad, den Zustand mit einem Prüfskript über `stateNamed("regeln").open` geladen: rot bei 412 und 1440 px mit „Bug design-system-ytgnc: das Leuchten einer Regelzeile liegt nicht innen (Animation feedbackFlash), die Karte schnitte den Ring ab“. Danach zurückgesetzt, `touch`, kein Diff; mit dem echten Bündel grün.

**Nr. 15, c819eebe:** `[flow:kategorie-aendern]` (scripts/ledger-category-change.test.mjs:163) läuft jetzt am PC und danach am Handy (412, Touch): Kategorie im Detail-Sheet ändern, nichts liegt über der Bestätigung am Feld (`elementFromPoint`, :231), Tipp auf „Rückgängig“ sendet die alte Kategorie (:238). Kein zweiter Flow-Test, die Zahl bleibt. Gegenprobe gegen die Schichtung (heutiger Ort der Regel aus c819eebe): `.bottom-sheet` in src/Client/styles.css von `z-index: 60` auf 40 gesenkt, unter die Abdunklung (50), Bündel im Scratchpad gebaut, Test rot mit „<div class="overlay active"></div> intercepts pointer events“ (Playwright trifft beim Tipp im Sheet die Abdunklung; die Zeile mit `elementFromPoint` erreicht der Lauf deshalb nicht). Zurückgesetzt, `touch`, kein Diff. Gegen die `swallowNextClick`-Sperre gibt es keine Gegenprobe: der Test prüft die Sperre nicht, er wiederholt den Tipp, bis er ankommt (bis zu 5 Versuche, je höchstens 500 ms auf den Aufruf); fiele die Sperre weg, käme der erste Tipp an und der Test bliebe zu Recht grün. Ein eigener Test für die Sperre wäre eine neue Aussage, die der gestrichene Test auch nicht traf.

**Probe auf Bugbezug für alle 19:** Je gestrichenem Test der Zeilenbereich in 0a60659c (Test samt Kommentar direkt davor), dann drei Wege: (1) `git blame -s -l -L <von>,<bis> 0a60659c -- <datei>` und Betreff jedes Commits auf `bug(` oder `fix`; (2) `git log -L <von>,<bis>:<datei> 0a60659c` für die ganze Geschichte der Zeilen; (3) `git log -S` über `scripts/` für jede Meldung in einem `assert` und für `elementFromPoint`, `feedbackFlashInset`, `swallowNextClick`, `boundingBox`. Ergebnis: Blame und `log -L` finden 2efcf3c0 und 26dc663e (Nr. 11), 7932e6bf, 7f63f720 und 31f15e04 (Nr. 14, Karte und Rückfrage, Regression in src/Tests/ClientCommandTests.fs:113 und BankConnectionTests.fs:591), e59c5ef0 (Nr. 1, nur Reihenfolge der Mocks) und a009eb9c (Nr. 2, änderte damals einen anderen Test derselben Datei). Nr. 15 finden beide nicht, weil der Test später umgeschrieben wurde; Weg (3) findet c819eebe über `elementFromPoint`. Die übrigen Treffer von Weg (3) hängen an allgemeinen Selektoren (`.bottom-sheet.active`, `table tbody tr`, `.toast-layer`) und betreffen andere Tests; geprüft für b486b060 (gehört zum bleibenden `[flow:kategorien-neu-laden]`) und 27d1fc7b (Stabilität eines anderen Tests). Ein dritter Fall mit Bugbezug ist nicht offen.

**Hinweis a, `holdTail`:** Der Teil wird ab der ersten Zeile `ℹ tests N` gehalten, die Zusammenfassung beginnt aber erst an der letzten (`splitTail` in scripts/run-guards.mjs); was davor steht, geht am Ende des Teils noch auf stdout. Test „splitTail beginnt die Zusammenfassung an der letzten Zeile …“ (scripts/run-guards.test.mjs:257), dazu druckt im Test „zwei echte Teile …“ (:298) ein Test des ersten Teils selbst `ℹ tests 99`, ein späterer Test muss in der Ausgabe stehen. Gegenprobe: `splitTail` durch das alte Verhalten ersetzt (alles ab der ersten Zeile ist Zusammenfassung), „zwei echte Teile …“ rot.

**Hinweis b:** Kann-Zeile zum Demo-Zähler ergänzt.

**Hinweis c, fünf bleibende Tests:**
- `[scroll]` Handy 412x915 und PC 1440x900 in scripts/ledger-background-refresh.test.mjs: bleiben beide. Bugbezug 9e19592e (bug(ledger), Liste lädt nach Spiegel-Lauf im Hintergrund nach) per `log -L`; Handy und PC sind zwei Listen (Karten mit langem Drücken, Tabelle mit Kästchen), eine Gegenprobe müsste beide Wege zeigen.
- `[tastatur] Barrierefreiheit …` in scripts/budget-page.test.mjs:427: bleibt. Bugbezug 58503136 (bug(budgeting), Review-Korrekturen samt Barrierefreiheit) per `log -L`; Pfeiltasten auf den Tabs und `tabIndex` sind DOM-Verhalten.
- `[fokus] Neue Buchung: am PC Fokus im Betrag, am Handy kein Autofokus` in scripts/ledger-capture.test.mjs:79: bleibt. Kein Bugbezug, aber Erfassen ist ein täglicher Ablauf; der Tasten-Sweep setzt den Fokus im Betragsfeld selbst (`DIALOG_STEPS`) und prüft das Autofokus beim Öffnen nicht, und er läuft nicht im Gate.
- `[flow:zuletzt-verwendet-merken]` in scripts/ledger-review-state.test.mjs: gestrichen (Nr. 19), kein Bugbezug, trägt LedgerReviewStateTests.fs:88, :97, :105, das echte `localStorage` über ein Neuladen ist bewusst aufgegeben (Prüfliste).
- `[flow:konto-wechseln]` in scripts/ledger-account-choice.test.mjs: bleibt. Kein Bugbezug; Konto wechseln am Handy gehört zum täglichen Weg ins Kassenbuch, und nur dieser Test prüft das Merken der Kontowahl über ein Neuladen am echten `localStorage` (der Sweep wechselt nur über das Sheet).

**Läufe Iteration 2** (nacheinander, `uptime` vorher):
- `./verify.sh` im Worktree: `VERIFY: PASS` (dotnet 6720, node 433), 286 s, Last vorher 1,61. Umfang `alle`.
- `npm run test:sweeps`: 49 Tests grün, 192,5 s (Wand 226 s), Last vorher 2,23.
Zum Kriterium „drei volle Läufe“: die drei Läufe aus Iteration 1 belegen den Stand davor; für den Stand nach Iteration 2 zählen dieser Lauf, der Lauf des Verifiers und der auf `main` zusammen. Zahlen in README_DELTA und CLAUDE.md bleiben gültig (433 Tests bei `alle`, Stränge unverändert), `npm run check:readme-delta` erneut mit Exit 0.
