---
id: infrastructure-h4q8n
title: "Expecto-Lauf bleibt unter hoher Last ohne Ausgabe stehen"
status: done
type: bug
context: infrastructure
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [tests, gate]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Beim work-Lauf mit drei parallelen Workern (banking-import-j1jy8, 2026-12-03) blieb der Expecto-Schritt von `./verify.sh` zweimal hängen: Tests.dll bei 1 bis 3 % CPU, minutenlang keine Ausgabe, kein Ende. Ein Lauf mit HEAD ohne Änderungen des Workers hing genauso, es liegt also nicht an der Task. Bei niedriger Last lief derselbe Stand in einem Zug durch (6050 grün). Ein hängendes Gate blockiert jede Welle, bis jemand den Prozess beendet.

## What
Beobachtet mit `dotnet Tests.dll --debug`: unter den gestarteten, nie beendeten Fällen standen auch reine Fälle ohne DB und ohne Netz (zum Beispiel „Lena fragen: Ereignisse.Rundreise des Codecs, Namen und Schema-Version 1 für alle drei Typen“, Enumerationen in Client-`update`), daneben DB-Fälle der Gruppe `TestGroups.InMemoryDb` und Fake-Handler-Fälle von `YnabClient`. Load 20 bis 27. Vermutung: eine Typ- oder Modulinitialisierung oder ein Lock, auf den viele Threads warten; Thread-Pool-Engpass nicht ausgeschlossen.

## Acceptance criteria
- [ ] Ursache des Hängers benannt (etwa per Stackdump des hängenden Tests.dll-Prozesses).
- [ ] Unabhängig vom Fix: `verify.sh` beendet den Expecto-Schritt nach einer Zeitgrenze (Standard 15 min,
      überschreibbar mit `BB_EXPECTO_TIMEOUT`) und meldet `Expecto: nach 15 min ohne Ende abgebrochen
      (Hänger, infrastructure-h4q8n)`; das Gate endet rot statt zu warten. macOS hat kein `timeout`,
      also eine Lösung in bash oder perl. Gegenprobe: ein künstlich hängender Befehl mit Zeitgrenze 5 s wird rot.
- [ ] Fix der Ursache, falls sie sich finden lässt.
- [ ] Regressionstest oder reproduzierbarer Nachweis unter künstlicher Last.

## Notes
Refinement 2026-12-03 (learn-Skill nach Romans Korrektur): Die Zeitgrenze im Gate ist die mechanische Absicherung, unabhängig davon, ob die Ursache gefunden wird. Bis sie gebaut ist, gilt die Regel in CLAUDE.md, Abschnitt Gate (Wächter mit 20 Minuten für jeden Hintergrundlauf).

Gefunden in banking-import-j1jy8; Logs lagen im Scratchpad der Sitzung (nicht dauerhaft).

Zweiter Fall am 2026-12-03 gegen 08:03: Im Review-Lauf nach Welle 1 hing `./verify.sh` im Worktree `rv-fetch` über 30 Minuten im Expecto-Schritt ohne Ausgabe, parallel liefen zwei weitere Gates in anderen Worktrees. Der unveränderte zweite Lauf ging grün durch. Ein Stackdump scheiterte, weil `dotnet-stack` fehlt und macOS kein `timeout` hat.

Vierter Fall am 2026-12-03 gegen 11:55: Gate auf `main` (Review-Lauf Welle 2), kein paralleles Gate, Last um 7. Tests.dll hing 3 h 51 min bei 1,5 % CPU ohne Ausgabe in Schritt [2/6], bis Roman nachfragte; der Hänger tritt also auch ohne Last auf und blockiert ohne Zeitgrenze beliebig lange. Prozess beendet, Gate neu gestartet.

## Verifier note (iteration 1)
**REASONS:**
- Regressionstest ist unter `dotnet test` immer rot. `src/Tests/ConsoleDeadlockTests.fs` („Konsole im Testlauf.Expecto schreibt auf die Konsole, ohne auf die Sperre von Console.Out zu warten“) hängt von `installConsoleWithoutLock` in `src/Tests/Main.fs` ab, die nur beim Direktaufruf der Tests.dll läuft; über den YoloDev-Adapter wird `main` nie aufgerufen. Geprüft: `cd src/Tests && dotnet test --no-build --settings test.runsettings --filter "FullyQualifiedName~Konsole"` endet mit „Failed: 1“ („Expectos Konsolen-Schreiber (System.IO.TextWriter+SyncTextWriter) wartet auf die Sperre von Console.Out“, ConsoleDeadlockTests.fs:60). Die BC-README (und das README_DELTA wörtlich im Bullet „Expecto im Gate:“) sagt, `dotnet test` mit `test.runsettings` bleibe für IDE und Einzelaufrufe; nach dieser Task ist dieser Weg dauerhaft rot und der Hänger dort weiter möglich, ohne dass Delta oder OUTCOME es erwähnen. Prüfung 5 schlägt fehl; „Konsole im Testlauf“ erweckt den Eindruck, der Fix gelte für jeden Testlauf.
- Sonst in Ordnung: `./verify.sh` im Worktree (main plus Task) `VERIFY: PASS` (dotnet 6072, node 400, Expecto-Schritt 29 s), `check:readme-delta` Exit 0, Zeitgrenze korrekt mit Gegenprobe.

**SUGGESTED_FIX:** Der Regressionstest darf unter `dotnet test` nicht dauerhaft rot sein. Entweder den Konsolen-Ersatz so installieren, dass er auch über den Adapter vor Expectos erster Ausgabe greift. Oder den Test außerhalb des Direktaufrufs ausdrücklich überspringen (mit Grund) und im README_DELTA (Bullets „Expecto im Gate:“ und „Konsole im Testlauf“) sagen, dass Fix und Test nur für den Direktaufruf der Tests.dll gelten und `dotnet test` den Hänger weiter haben kann.

**ITERATION_HINT:** likely-fixable

## Outcome

Alle vier Kriterien erfüllt. Iteration 2 behebt den Verifier-Fund: Der Regressionstest war unter `dotnet test` immer rot.

**Ursache (Kriterium 1).** `dotnet-stack` und `dotnet-dump` lokal installiert (`dotnet tool install --tool-path` im Scratchpad, nichts global). Der erste Lauf von `Tests.dll --debug` hing schon (Last um 10, parallel lief das Gate von banking-import-gjm4f). Der Stackdump zeigt eine Verklemmung zweier Sperren:
- Ein Testfall (`LedgerPayeeTests` → `YnabClient.sendPayee`, `printfn`) schreibt auf Console.Out. Console.Out ist zu dem Zeitpunkt Expectos Umleitung (`ANSIOutputWriter.FuncTextWriter` in einem `SyncTextWriter`). Der Thread hält die Sperre dieses `SyncTextWriter` und wartet in `prettyPrintInner` auf Expectos Puffer-Sperre (`lock buffer`).
- Expectos Logger hält die Puffer-Sperre und schreibt in `flushInner` auf `origStdOut`, den Console.Out vom Start. Das ist der Konsolen-Schreiber von .NET; `UnixConsoleStream.Write` sperrt dabei `lock (Console.Out)`, also die Sperre, die der erste Thread hält.
- Alle übrigen Logger-Threads warten auf Expectos `sem`, deshalb standen auch reine Fälle ohne DB „gestartet, nie beendet“ im Log. Last macht die Überschneidung nur wahrscheinlicher; der Fall ohne Last (3 h 51 min) passt dazu.

Gelesen per `ilspycmd` aus Expecto 10.2.1 (`ANSIOutputWriter.create` merkt sich `Console.Out` beim ersten Ausgeben, nicht beim Laden).

**Fix (Kriterium 3).** `src/Tests/Main.fs`, `installConsoleWithoutLock`: vor `runTestsInAssemblyWithCLIArgs` werden Console.Out und Console.Error durch `StreamWriter` über `FileStream`s auf die Deskriptoren 1 und 2 ersetzt (AutoFlush, UTF-8 ohne BOM). Expecto merkt sich danach diesen Schreiber, und ein FileStream sperrt Console.Out nicht. Der Kreis ist damit aufgelöst.

Unter `dotnet test` läuft `main` nicht. Laut `ilspycmd` gibt der YoloDev-Adapter (0.14.2, `runMatchingTests`) Expecto dort eigenen Logger (`Global.initialise`) und Printer. Expectos `LiterateConsoleTarget` schreibt dann nicht, und Expecto leitet Console.Out nicht um (`inited` bleibt false). Die Sperrkette entsteht unter `dotnet test` also nicht, ein früherer Einstiegspunkt ist nicht nötig. Ein F#-Modulinitialisierer, der vor dem Adapter liefe, steht ohnehin nicht zur Verfügung. Ein Expecto-Update wurde nicht geprüft.

**Regressionstest und Nachweis (Kriterium 4).**
- `src/Tests/ConsoleDeadlockTests.fs` („Konsole im Testlauf“) liest per Reflection Expectos Zustand (`ANSIOutputWriter.instance`: `inited`, `origStdOut`). Fehlt ein Typ oder Feld, schlägt der Test laut fehl.
  - Hat Expecto Console.Out umgeleitet (Direktaufruf, also das Gate): ein zweiter Thread hält `lock Console.Out`, und der Test schreibt auf `origStdOut`. Ohne den Aufruf in Main.fs ist der Test rot (Schreiber `SyncTextWriter` wartet 3 s), in Iteration 1 und erneut in Iteration 2 geprüft. Mit Fix ist er grün.
  - Sonst (dotnet test): Der Test prüft, dass der innere Schreiber von Console.Out nicht Expectos `ANSIOutputWriter` ist. Er überspringt nichts.
- `cd src/Tests && dotnet test --no-build --settings test.runsettings --filter "FullyQualifiedName~Konsole"`: `Passed! Failed: 0, Passed: 7` (der Filter trifft 7 Tests, darunter diesen). In Iteration 1 war hier „Failed: 1“. Grün heißt hier: Expecto hat nicht umgeleitet. Die strenge Prüfung wäre unter dem Adapter rot, weil `origStdOut` dort der Konsolen-Schreiber von .NET ist. Der Lauf nutzte den Build vor der letzten Änderung in Main.fs, und die betraf nur den Kommentar.
- Wiederholte volle Läufe `Tests.dll --debug` (Hänger = 90 s ohne neue Ausgabe): ohne Fix 4 von 4 gehängt (der erste Lauf mit Stackdump, dazu 3 von 3 mit auskommentiertem Aufruf), mit Fix 6 von 6 durchgelaufen (je 6066 grün, Last 10 bis 15). Bei den drei späteren Hängern ohne Fix bekam `dotnet-stack` keinen Stack („No process with ID“); die Ursache belegt der Stack des ersten Hängers.

**Zeitgrenze (Kriterium 2).** `verify.sh` Schritt 2 läuft über `vl_run_with_timeout` (`scripts/verify-lib.sh`, perl):
- eigene Prozessgruppe, nach Ablauf TERM an die ganze Gruppe, nach 5 s KILL;
- stdin ist /dev/null;
- INT und TERM an den Wächter gehen ebenfalls an die Gruppe.

`BB_EXPECTO_TIMEOUT` gilt in Sekunden, Vorgabe 900; ein ungültiger Wert fällt auf die Vorgabe zurück. Nach Ablauf meldet der Schritt `✗ Expecto: nach 15 min ohne Ende abgebrochen (Hänger, infrastructure-h4q8n)` (bei 5 s: „nach 5 s“), und das Gate endet mit `VERIFY: FAIL` und Exit 1. Die Zeitgrenze gilt in jedem Lauf von `verify.sh`, ohne `BB_EXPOSE`; `dotnet test` hat keine. Die Kopfzeile des Schritts nennt die Zeitgrenze.

Gegenproben in `scripts/verify-lib.test.mjs`:
- End-to-End: Kopie von `verify.sh` in einem Verzeichnis ohne git, mit eigenem TMPDIR, also ohne das echte Lock. Ein falsches `dotnet` hängt mit einem Kindprozess, `BB_EXPECTO_TIMEOUT=5`. Geprüft werden die Meldung, `VERIFY: FAIL (rote Schritte: Expecto)`, kein `VERIFY: PASS`, Exit ≠ 0 und dass Befehl und Kindprozess beendet sind. Mit dem alten `verify.sh` war der Test rot: er hing 300 s, der Kindprozess blieb liegen.
- `vl_run_with_timeout` direkt: Exit-Code und Ausgabe kommen unverändert durch; nach Ablauf Exit 124, Kindprozesse weg; ein Befehl, der TERM ignoriert, wird per KILL beendet.
- Die Vorgabe 15 min und ungültige Werte; jeder Tests.dll-Aufruf in `verify.sh` läuft unter der Zeitgrenze.

**Gate.** `./verify.sh` im Worktree (main 30ecdd2c plus Task) mit Wächter (20 min): `VERIFY: PASS (dotnet 6072 grün, node 400 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, ohne Hänger. `npm run check:readme-delta -- --bc infrastructure`: Exit 0, „Ganz nachlesen: keine Einträge“.

**Hinweis für den Conductor.** Die Regel in CLAUDE.md, Abschnitt Gate (Wächter nach 20 Minuten, Hänger von Hand beenden), stammt aus der Zeit vor Zeitgrenze und Fix. Ob sie gelockert wird, entscheiden Conductor und Roman; hier ist sie nicht geändert. Möglicher Kann-Punkt: prüfen, ob eine neuere Expecto-Version die Sperrreihenfolge in `ANSIOutputWriter` selbst behebt. Dann kann `installConsoleWithoutLock` entfallen, und der Regressionstest bleibt als Wächter. Nebenbeobachtung: `dotnet test` mit Filter braucht rund 12 Minuten, die Zeit geht in `Expecto.Impl.getSourceLocation` (Mono.Cecil je Testfall, im Adapter).

Dateien: `verify.sh`, `scripts/verify-lib.sh`, `scripts/verify-lib.test.mjs`, `src/Tests/Main.fs`, `src/Tests/ConsoleDeadlockTests.fs`, `src/Tests/Tests.fsproj`.