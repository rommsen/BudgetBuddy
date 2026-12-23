# BudgetBuddy

BudgetBuddy wird das führende System für Romans Familienfinanzen, Fähigkeit für Fähigkeit.
YNAB ist seit ADR 0119 (Dezember 2026) ausgebaut; gespeicherte YNAB-Ereignisse bleiben lesbar. Daily Driver
für Roman und Lena, mehrere Nutzer ohne Anmeldung und Rechte (ADR 0121), kein Hobby-Projekt: was nicht
gebraucht wird, fliegt raus. Vision: `.agentheim/knowledge/vision.md`.

## Domäne

- **Kassenbuch** (Ledger): BBs eigenes Buch aller Buchungen über alle Konten, mit lückenloser
  Historie nach Zeitpunkt und Herkunft. Bis Dezember 2026 zog ein Spiegel YNABs Zustand nach und BB pushte
  seine Entscheidungen zu YNAB; beides ist entfernt (ADR 0119).
- **Comdirect-Import** (`banking-import`): OAuth plus Push-TAN, Dedup über die Comdirect-Reference.
  Regeln aus `rules.yml` kategorisieren (`categorization`).
- **Budget** (`budgeting`): Geld auf Kategorien verteilen und verschieben, die nächste große Fähigkeit.
- **Rückfrage** („<Name> fragen“): ein Nutzer fragt einen anderen zu einer Buchung, der Gefragte tippt „Erledigt“. Eigene
  Ereignisse, höchstens eine offene je Buchung (ADR 0122). Auf Wunsch meldet BB neue Fragen über Web-Push,
  je Gerät eingeschaltet (ADR 0124). Ein eigener Schalter, nur auf Romans Geräten, meldet dort auch den Verlust der
  Bankverbindung (Nachtrag zu ADR 0124).
- **Bob**: externer Agent, legt über REST unter `/bot/` Barbuchungen auf dem Quick-Add-Konto an,
  zweistufig `preview` und `commit` (ADR 0066). Actor `Bob`, kein Lesezugriff aufs Kassenbuch.
- **Ereignis oder Zustand**: Geht es um Geld (was passiert ist oder was entschieden wurde), sind es
  Ereignisse in der gemeinsamen Tabelle `events`, alles andere ist Zustand (ADR 0083).
- Bounded Contexts und Sprache: `.agentheim/knowledge/context-map.md`, `contexts/<bc>/README.md`.

## Security-Fallen

- Das Repo ist öffentlich (GitHub). Keine Tokens, Kontodaten oder echten Buchungen in Code,
  Tests, Doku oder Commits. `.env` ist ignoriert und bleibt es.
- Bob-Grenzen (ADR 0068) sind im Code fest: höchstens 500 € je Buchung (`BOT_MAX_AMOUNT_EUR` darf
  nur absenken), je Kalendertag Europe/Berlin höchstens 500 € Summe und 10 Commits, Buchungsdatum
  höchstens 31 Tage zurück, 10 Anfragen pro Minute auf `/bot/`. Bob-Buchungen bekommen kein Flag.
  Diese Grenzen nicht lockern und nicht konfigurierbar machen.
- Secrets gehen nie an den Client. `/api` hat keine eigene Anmeldung, Schutz nur über Tailscale.
  `getSettings` liefert `AppSettingsView` ohne Secrets, `AppSettings` bleibt auf dem Server.
  Vom Schlüsselpaar für Web-Push geht nur der öffentliche Teil an den Client; Adresse und Schlüssel eines Geräte-Abos
  stehen nie in Log oder Fehlertext (ADR 0124).
- Live-Dienste (Comdirect, ING) nur in Integrationstests hinter `RUN_INTEGRATION_TESTS`.
  Ein normaler Testlauf ruft nie echte APIs auf und schreibt nie in eine echte Datenbank
  (`USE_MEMORY_DB` in `src/Tests/Main.fs`).

## Laufzeitfallen (Compiler merkt es nicht)

- Fable.Remoting: ein neues Pflichtfeld in einem Record aus `src/Shared/` bricht die
  Playwright-Fixtures in `scripts/*.test.mjs` und ältere Clients erst zur Laufzeit. Fixtures im
  selben Schritt mitziehen.
- Giraffe: ein Handler im `choose` von `Api.webApp` gibt fremde Pfade per `skipPipeline` weiter.
  `next ctx` beendet jede Anfrage mit 200 und leerem Rumpf, so fiel `/api` aus (Fix 2a5c229,
  Test in `src/Tests/RemotingPipelineTests.fs`).
- Dapper: jeder Row-Typ braucht `[<CLIMutable>]`, jedes Optionsfeld einen registrierten
  `OptionHandler<'T>` (`src/Server/Persistence.fs`, heute für `string` und `DateTime`). Ein
  neuer Optionstyp braucht eine eigene Registrierung.
- Beträge sind im Modell `Money` (decimal), in SQLite Milliunits (`int64`).
- Validierung an der API-Grenze (`src/Server/Validation.fs`), alle Fehler sammeln und konkret
  melden. Domänenlogik bleibt rein, Zeit und Zeitzone kommen als Parameter.
- Große Listen im Client: teure Werte (etwa Kategorie-Optionen) einmal vor der Schleife
  berechnen, inaktive Zeilen schlicht rendern.

## Architektur

- F#: `src/Shared` (Typen, Remoting-Verträge), `src/Client` (Fable, Elmish, Feliz, TailwindCSS 4),
  `src/Server` (Giraffe, Fable.Remoting, SQLite über Dapper), Tests mit Expecto in `src/Tests`.
- Pfadbezogene Regeln liegen in `.claude/rules/`, die Test-Doktrin in `.claude/rules/test-doctrine.md`
  (Bugfix nur mit Regressionstest, der vor dem Fix rot ist).
- Browser-Tests tragen eine Kennung im Namen (`[layout]`, `[fokus]`, `[tastatur]`, `[scroll]`,
  `[fable]`, `[worker]`, `[flow:<name>]`), je Flow höchstens einer; Flows stehen in `FLOWS` in
  `scripts/browser-usage.mjs`. Keine feste Obergrenze, das Gate meldet die Zahl je Kennung
  (Doktrin Punkt 5). Bei einem Diff ohne Client-Pfade laufen im Gate von den Browser-Tests nur die mit
  `[fable]`, die Tests ohne Browser laufen alle; die Sweeps laufen nie im Gate, nur über
  `npm run test:sweeps` (Abschnitt „Gate“). Die Zahl der Zustände in `scripts/layout-states.mjs` hat
  eine Obergrenze im Gate (`MAX_LAYOUT_STATES`).
- UI-Gate ist `standards/frontend/styleguide.md`; die Route `/styleguide` zeigt die echten
  DS-Komponenten aus `src/Client/DesignSystem/`. Werte dort nachschlagen, nie erfinden.

## Dev

- Backend `cd src/Server && dotnet watch run` (Port 5081), Frontend `npm run dev` (Port 5181), beides `npm run dev:all`.
- Lokal starten mit `npm run dev:restart` (`scripts/dev-restart.sh`): beendet, was auf 5081 und 5181 läuft, auch
  verwaiste `dotnet watch`, und startet `dev:all`; Ctrl+C beendet beides. `--stop` beendet nur, etwa vor `./verify.sh`
  (ein paralleles `dotnet watch` stört `dotnet build`). `dotnet watch` beendet sich bei Ctrl+C nicht von selbst.
- Lokal läuft der Server als `Development` (`src/Server/Properties/launchSettings.json`), die Produktion setzt
  `Production` in `compose.yaml`.
- Lokale Datenbank unter `DATA_DIR`, ohne Angabe `~/my_apps/budgetbuddy-dev/`.
- Einzelne Wächter: `npm run test:scripts -- scripts/<datei>.test.mjs`.
- Screenshot einer Route: `npm run screenshot:route`.

## Gate

`./verify.sh` ist das Gate: dotnet build, Expecto über die Tests.dll (Direktaufruf mit
JUnit-Bericht, kein `dotnet test`), npm run build, beide Wächter (`guard:classes`,
`guard:tokens`) und `npm run test:scripts`. Fertig ist eine Änderung erst bei
`VERIFY: PASS`. Übersprungene Pflichttests zählen als rot. Schlägt ein Schritt fehl: Ursache
beheben, nicht umgehen.

`npm run test:scripts` läuft ohne die Sweeps in zwei Teilen nacheinander: erst die Dateien ohne Browser
mit 6 Testdateien parallel (`PLAIN_CONCURRENCY`, `BB_GUARD_PLAIN_CONCURRENCY` überschreibt), dann die mit Browser
mit 2 Testdateien parallel (`TEST_CONCURRENCY` in `scripts/run-guards.mjs`, `BB_GUARD_CONCURRENCY` überschreibt); am
Ende steht eine gemeinsame Zusammenfassung. Berührt der Diff (im Worktree gegen die Merge-Basis mit `main`, auf `main`
das Uncommittete, jeweils samt neuer Dateien) weder `src/Client/`, `src/Shared/`, `scripts/`,
Styles, `vite.config.js`, `index.html` noch `package*.json`, laufen dort nur die Tests ohne Browser und die mit
`[fable]`; die Ausgabe nennt, was übersprungen wurde. Ist der Diff leer oder unbestimmbar oder steht
`BB_VERIFY_FULL=1`, läuft alles aus `test:scripts` (Auswahl in `scripts/gate-scope.mjs`).

Layout-Sweep und Tasten-Sweep samt Gegenbeweisen und Werkzeug-Tests (`scripts/*-invariants.test.mjs`) laufen nicht
im Gate, sondern über `npm run test:sweeps`: bei sichtbarer UI-Änderung einmal auf dem Endstand nach dem Review-Lauf
(„Wann was läuft“) und vor einem Deploy über `scripts/deploy.sh` (bricht bei Rot ab, `--skip-sweeps` überspringt). Ein
direkter `git push deploy` läuft ohne Sweeps.

Hintergrundläufe haben eine Zeitgrenze. `./verify.sh` bricht den Expecto-Schritt selbst nach 15 Minuten ab
und endet rot (`BB_EXPECTO_TIMEOUT`, infrastructure-h4q8n); die Ursache des früheren Hängers ist behoben. Ein
solcher Abbruch ist ein neuer Fall: einmal neu starten, im Bericht nennen. Wer einen Agent im Hintergrund
startet, startet im selben Schritt einen Wächter, der sich spätestens nach 20 Minuten meldet, und wartet nie
allein auf die Abschluss-Benachrichtigung (2026-12-03: 3 h 51 min ohne Ausgabe).

**Wann was läuft** (Roman, 2026-12-22; ledger-hhgab brauchte fünf volle Gates und drei Sweep-Läufe, die Hälfte der Zeit).
Je Task zwei volle Gates und höchstens ein Sweep-Lauf:

- **Worker:** ein volles `./verify.sh` am Ende. Die Ausgabe schreibt er in eine Datei außerhalb des Worktrees und nennt im
  OUTCOME deren Pfad. Danach ändert er keine Datei mehr.
- **Verifier:** startet weder Gate noch Sweeps. Er prüft Kriterien, Diff, Tests und README-Sätze, liest `VERIFY: PASS` im
  Gate-Protokoll und belegt, dass seitdem kein Pfad geändert ist (Worktree sauber, keine Datei des Diffs jünger als das
  Protokoll). Fehlt das Protokoll, ist der Stand ein anderer oder fällt ihm etwas auf, läuft das volle Gate.
- **Nachbesserung nach Verifier-FAIL:** kleine Funde (ein Text, eine Farbe, eine fehlende Prüfung) behebt der Conductor
  selbst im Worktree, größere der Worker. Danach laufen nur die betroffenen Tests, bei einem Bug mit Nachweis „rot vor dem
  Fix“, bei README-Texten `npm run check:readme-delta`. Der Verifier prüft nur die geänderte Stelle.
- **Endstand:** nach dem Review-Lauf einmal das volle Gate auf dem Stand samt Review-Fixes, bei sichtbarer UI-Änderung
  dazu einmal die Sweeps. Dieses Gate läuft auch, wenn der Review nichts geändert hat, aber seit dem Gate des Workers
  nachgebessert wurde oder `main` andere Änderungen enthält. Vorher gilt die Task nicht als fertig, und die nächste Welle
  beginnt nicht. Ist es rot, wird die Ursache auf `main` behoben, bevor etwas anderes integriert wird.

## Ablauf

- Fortschritt und nächster Schritt: `.agentheim/knowledge/fahrplan.md`, Abschnitt „Stand“ (ADR 0086).
  Nach jedem work-Lauf mit Review dort abhaken und „Stand“ neu schreiben. Nach `/compact` zuerst lesen.
- Features und Bugs: `/agentheim:modeling` (capture, refine, promote), dann `/agentheim:work`.
- Skizzen entstehen als HTML unter `design/skizzen/<task-id>/`, eine Datei je Ansicht (`<ansicht>.html`, responsiv
  mit BBs Klassen), mit BBs CSS aus `npm run skizze:css` (`scripts/skizze.mjs`). Eigenes CSS gibt es nur im Block
  `<style data-neu-token>@theme { … }</style>` für neue Tokens; jedes Element mit `data-testid` trägt
  `data-ds="Modul.Baustein"`, `data-ds="neu: Modul.Baustein"` oder `data-ds="frei"`. `guard:classes`, `guard:tokens`
  und `guard:skizze-ds` prüfen die Skizzen, ohne Ausnahmeliste. Eine Arbitrary-Schriftgröße (`text-[15px]`) ist nur
  erlaubt, wenn genau diese Klasse in einem String-Literal von `src/Client/DesignSystem/Tokens.fs` steht. Daten in Skizzen sind erfunden. Zur Freigabe exportiert der Conductor
  die Ansicht mit `npm run skizze:artifact -- <task-id> <ansicht> --out <scratchpad>` und veröffentlicht die Datei
  als Artifact; Änderungen aus der Abnahme macht er in der Repo-Datei und exportiert neu. Ob ein Baustein reicht und
  welchen Wert ein neues Token hat, entscheidet Roman bei der Freigabe. Der Worker überträgt das Markup 1:1 nach
  Feliz (gleiche Klassen, Struktur, `data-testid`, DS-Bausteine laut `data-ds`) und übernimmt neue Tokens
  unverändert nach `src/Client/styles.css`. Den Abgleich prüft `npm run skizze:vergleich -- <task-id>`
  (`scripts/skizze-vergleich.mjs`, Zustände je Ansicht in `design/skizzen/<task-id>/vergleich.mjs`, Details in
  `.claude/rules/skizze-abgleich.md`): Der Worker endet erst mit Exit 0 oder nennt jeden gemeldeten Unterschied im
  OUTCOME als Abweichung aus der Task, der Verifier lässt den Vergleich laufen. Eine Task mit Skizze im Repo trägt
  das Kriterium „`npm run skizze:vergleich -- <task-id>` endet mit Exit 0, Abweichungen nur die genannten“. Im Gate
  läuft der Vergleich nicht. Die Skizze bleibt danach als Beleg im Repo; spätere Änderungen an der
  Seite brauchen keine neue Skizze. Ältere Skizzen als claude.ai-Artifact gelten weiter, bis eine Seite neu
  skizziert wird.
- Skizzen (im Repo oder ältere als claude.ai-Artifact, von Roman freigegeben) sind die Vorlage für Form und Inhalt
  einer Seite.
  Beim Verfeinern jedes sichtbare Element der Skizze als Kriterium übernehmen (Zeilenaufbau, Balken, Farben,
  Texte, Kopf, Panel). Jede Abweichung steht ausdrücklich in der Task, mit Grund, sonst gilt die Skizze. Ein
  Baustein aus dem DS ersetzt ein Element der Skizze nur, wenn er gleich aussieht. Sonst wird er eine neue
  DS-Variante.
  Kann BB heute etwas, das in der Skizze fehlt oder schlechter gelöst ist, gilt BB, bis Roman es ausdrücklich
  streicht (Prototyp Version 14: Split ohne Konten, Historie ohne Beträge, springende Tabs).
- Bevor Roman eine Skizze oder einen Prototyp freigibt, gleicht der Conductor jede Ansicht Funktion für Funktion
  mit der heutigen Seite in BB ab (Screenshot von BB daneben) und nennt jede Funktion, die fehlt oder schlechter
  gelöst ist. Dasselbe gilt, wenn zwei Wege zu einem werden (Quick Add in „Neue Buchung“): Hat eine Funktion auf
  beiden Seiten denselben Namen, vergleicht er, woraus sie gespeist wird, für welches Konto sie gilt, wie viel sie
  zeigt und welche Felder sie füllt, nicht nur, ob es sie gibt (ledger-ea70s: Zuletzt-Chips nur aus BB-Erfassungen,
  drei, ohne Memo, statt fünf aus YNAB mit Memo). Eingaben prüft er mit Touch bei 412 px (Romans Galaxy S25 Ultra):
  Betragsfelder ohne Vorzeichen, weil die Zifferntastatur zu `inputmode="decimal"` je nach Tastatur-App kein Minus hat (die Richtung kommt aus
  Ausgabe/Einnahme oder der Buchung). Der Wechsel zwischen zwei Feldern darf die Tastatur nicht schließen.
- Ein Artifact (claude.ai-Seite) gibt es nur, wenn Roman etwas entscheiden oder selbst ernsthaft prüfen muss
  (Skizze zur Freigabe, Abwägung mit Optionen, Review eines Ergebnisses). Statusmeldungen, nächste Schritte und
  Hinweise wie „Styleguide-Editor starten“ oder „Review-Agents laufen lassen“ stehen kurz in der Antwort, nie
  in einem Artifact.
- **Prüfliste** (https://claude.ai/artifact/L6YCruuxKW9SjWJf7hsJjW, per `ArtifactData`: Punkte in der Sammlung
  `items`, Romans Urteile und Notizen in `checks`, beide mit der Punkt-Id als Schlüssel): Ein Punkt gehört hinein,
  wenn er von Romans Blick auf BB oder seinem Urteil über BBs Verhalten abhängt. Also:
  (a) Sichtprüfung einer gebauten Änderung: Route, Gerät (Handy 412 px, PC), Bedingung, unter der sie sichtbar ist,
  was zu sehen sein soll, Screenshot. Eine konkrete Frage zum Eindruck darf dazu („wirkt das zu laut?“).
  (b) Nachts oder vom Worker entschieden, weil die Skizze oder die Task es offen ließ: vorher und nachher, Grund,
  Bild von Skizze und BB nebeneinander.
  (c) Frage zum Produktverhalten, die Skizze, Task und Styleguide nicht beantworten, mit den Optionen und ihrer Folge.
  (d) Beobachtung, die nur Roman machen kann (echte Daten, sein Gerät), mit einer Anleitung zum Nachstellen.
  Nicht hinein gehört, was den Ablauf betrifft: welcher Lauf oder welche Kette als nächstes, ob ein
  `/architecture-review` oder `/review-agents` laufen soll, Deploy- und Einrichtungsschritte, „los?“-Fragen. Das
  steht kurz in der Antwort und in „Stand“ im Fahrplan. Ebenfalls nicht hinein: was ein Test oder Verifier schon
  belegt. Nach jedem work-Lauf bekommt jede sichtbare Änderung und jede Entscheidung nach (b) einen Punkt; gibt es
  keine, kommt kein Punkt dazu.
  Jede Aussage eines Punkts über das heutige Verhalten von BB („zeigt X statt Y“) prüft der Conductor vorher am Code.
  Ein Screenshot aus Sweep oder Fixtures zeigt die Testdaten: fehlt dort etwas (Kategorie nicht in der gemockten
  Liste, Namen nicht geladen), sieht BB mit echten Daten anders aus. Der Punkt nennt dann den Code-Weg, nicht das Bild
  (factsheets-zpdet: Kategorie-Chip zeigte im Fixture „Kategorie: 1“, in BB steht der Name).
- Nur für ältere Skizzen als claude.ai-Artifact: Worker und Verifier können claude.ai-Artifacts nicht öffnen. Der
  Conductor liest die Skizze (`Artifact` read), legt ihre Dateien und einen Screenshot je Ansicht in den
  Scratchpad und gibt Worker, Verifier und `review-design` die Pfade mit. Die Task trägt ein Kriterium „Seite neben der Skizze verglichen, Abweichungen
  nur die genannten“ mit Screenshot-Vergleich im Outcome.
- Worktrees unter `.worktrees/`: nach `git worktree add` `scripts/worktree-prep.sh`, Abbau nur
  über `scripts/worktree-teardown.sh` (sonst leert `git worktree remove --force` das echte
  `node_modules`).
- Commits scoped mit expliziten Pfaden. Der Hook `.claude/hooks/git-guard.sh` sperrt
  Sammel-Staging und `commit -a` und fragt bei jedem Push.
- Agents (Worker, Verifier, Reviewer) ohne `name` starten. Der Hook `.claude/hooks/agent-guard.sh`
  lehnt `name` ab, weil ein Teammate nach seiner Arbeit als Prozess stehen bleibt. Fortsetzen per
  SendMessage an die Agent-Id.
- Push nur auf ausdrückliche Anweisung. `scripts/deploy.sh` (oder direkt `git push deploy`) baut und
  startet die Produktion; das passiert nie ohne Auftrag. Nur `scripts/deploy.sh` läuft vorher die Sweeps
  (`npm run test:sweeps`), ein direkter `git push deploy` läuft ohne sie.
- `scripts/deploy-rules.sh --clear` löscht alle Regeln der Live-Datenbank und importiert neu:
  nur nach Rückfrage.
- `scripts/backup-db.sh` sichert die Produktions-Datenbank auf docker-host (`backup`, `list`) und spielt eine
  Sicherung zurück (`restore`). Stoppt dafür kurz den App-Container: beides nur auf Romans Auftrag.
- `diary/development.md` ist eingefroren, es kommen keine Einträge mehr dazu.

### Override (C): Reviews nach jeder Welle, auch am Ende des Laufs

Nach jeder Welle von `/agentheim:work` läuft `/review-agents` über die seit dem letzten Review-Lauf
integrierten Tasks, ohne Rückfrage und ohne Vorschlag. Das gilt vor der nächsten Welle (auch nach einer
einzelnen integrierten Task; die Fixes landen auf `main`, bevor die nächste Welle ihre Worktrees anlegt,
Anweisung Roman, 2026-12-02) und genauso nach der letzten Welle, bevor der Session-End-Eintrag geschrieben
wird (Anweisung Roman, 2026-12-11). Der Session-End-Eintrag nennt den Review-Lauf mit Agents und Ergebnis.
Der Skill (`.claude/skills/review-agents/SKILL.md`) wählt die Agents (`review-tests` bei geänderten Tests,
`review-backend` bei `src/Server/**`, `review-frontend` bei `src/Client/**`, `review-design` bei sichtbaren
UI-Änderungen, `review-complexity` ab 150 neuen Zeilen unter `src/` ohne Tests), lässt sie laufen und behebt die Funde selbst. Ausgelassen wird der Lauf nur, wenn seit dem
letzten Review-Lauf nichts integriert wurde oder der work-Lauf mit einer Eskalation an Roman abbricht; dann
steht der offene Review im Session-End-Eintrag und in „Stand“. Liegen seit dem letzten `Bestandsreview: <bc>`
im Protokoll zehn oder mehr erledigte Tasks des BC, zusätzlich `/architecture-review <bc>` vorschlagen (das
bleibt ein Vorschlag).

### Backlog-Disziplin

Für Funde aus einem work-Lauf (Follow-up eines Workers, Anmerkung eines Verifiers, überlebender Mutant einer
Gegenprobe), aus `/review-agents` und aus `/architecture-review` gilt: Ein eigenes Ticket gibt es nur, wenn der Fund
Geld oder Daten verfälscht, im Alltag sichtbar stört, eine Sicherheitsgrenze betrifft oder ein Feature blockiert.
Alles andere wird eine Zeile in der Kann-Sammlung des BC (eine Task je BC mit dem Titel „Kann-Sammlung <bc>“, fehlt
sie, wird sie angelegt). Kann-Sammlungen werden nie automatisch gebaut. Der Conductor wendet die Regel an, wenn er
Follow-ups aus dem RESULT-Block übernimmt. `/architecture-review` legt höchstens fünf Gruppen zur Auswahl vor.

## Lernen

Nach einer Korrektur durch den Owner, einem Verifier-FAIL in der dritten Iteration oder einem
Fehler, der schon einmal vorkam: den globalen `learn`-Skill aufrufen. Er schlägt einen Diff vor
(Check in `./verify.sh`, Rule, Skill, BC-README oder diese Datei); übernommen wird nur nach Freigabe.

## Sprache

UI, Doku und Kommentare Deutsch mit echten Umlauten (ä, ö, ü, ß). Identifier Englisch.

Im Gespräch mit Roman steht hinter jeder Task-Id in Klammern, worum es geht, in wenigen Worten:
`design-system-dak16` (Palette 2 im Token-Layer). Nie die Id allein. Gilt auch für ADR-Nummern.

## README-Deltas (Agentheim)

Vor dem Integrieren eines README_DELTA lokal gegen das echte Grammatik-Modul prüfen: `npm run check:readme-delta -- --bc <kontext> --delta <datei|->` (direkt: `node scripts/readme-delta-check.mjs --bc <kontext> --delta <datei|->`).
Hat das OUTCOME Handänderungen (Paare `- ALT: …` / `  NEU: …`), ist der Aufruf mit `--hand <datei>` Pflicht (Datei mit
dem OUTCOME oder dem ganzen RESULT-Block): für den Worker vor dem RESULT, für Verifier und Conductor vor dem Integrieren.
Das Gate prüft, dass jedes ALT nach dem Delta genau einmal in der README steht, wendet die Paare auf eine Kopie an und
lässt Prüfung 7 und 8 auf dem Endstand laufen (ein Begriff in einem NEU gilt nicht als stehengeblieben). Ein ALT ohne
folgendes NEU ist Exit 2. Die Simulation von Hand entfällt.
Ändert eine Task Code, den ein anderer BC besitzt (etwa `src/Server/Ledger/**` aus einer budgeting-Task), prüft der
Worker auch dessen README gegen den Diff und liefert für jeden betroffenen BC ein eigenes Delta. Der Block
`README_DELTA` trägt den BC der Task, jedes weitere Delta steht als Datei `.worktrees/.results/<task-id>.delta-<bc>.iter-<n>.json`
und ist im OUTCOME genannt; beide laufen vor dem RESULT durch `check:readme-delta` für ihren BC. Verifier und Conductor
prüfen die READMEs aller BCs, deren Code der Diff berührt (banking-import-qyasr: MatchEntryId in der ledger-README,
banking-import-gc66m: „ING Verbindung“ in der ledger-README, budgeting-wbvzn: „Unkategorisiertes je Monat“, je
Verifier-FAIL).
Jeder Satz eines README_DELTA beschreibt, was der Code auf `main` nach dieser Task in der Produktion tut. Ist eine
Fähigkeit gebaut, aber noch nicht angeschlossen (kein Aufrufer außer Tests, Anschluss erst mit einer späteren Task),
sagt der Satz das ausdrücklich mit der Task-Id des Anschlusses („geschrieben erst mit …“, „von „Abrufen“ erst ab …“);
Ziel und ADR-Endbild sind kein heutiges Verhalten. Prüffrage je Satz: Wer ruft das heute in der Produktion auf?
Prüfung 8 des Gates (nicht angeschlossen) hilft dabei: Trägt ein `body` oder NEU „ohne Aufrufer in der Produktion“
(oder steht `--unwired <task-id>`), muss jeder Satz aus Bodies und NEU-Texten, der die Task-Id nennt, „ohne Aufrufer“
tragen, sonst Exit 1 mit dem Satz (bei einem NEU samt ALT). Ein Satz endet an „. “, „; “ oder am Textende, Klammern
gehören zum Satz. Eine begründete Ausnahme (etwa ein Satz über einen stillgelegten Weg) geht per
`--keep-sentence "<anfang>"` und steht mit Grund im OUTCOME. Die Prüffrage gilt trotzdem für jeden Satz, auch ohne
Task-Id.
(ledger-jebte, banking-import-pf5n2, ledger-s2f8v, je Verifier-FAIL in Iteration 1.)
Prüfung 7 des Gates (alter Wortlaut bleibt stehen) sucht nach dem Anwenden die Begriffe in Backticks und die Sätze in „…“ jedes ersetzten Bullets, die in keinem `body` mehr stehen, in der ganzen README: ein seltener Begriff (höchstens dreimal) oder ein Satz, der woanders stehen bleibt, ergibt Exit 1 mit Zeilennummer. Jeder Treffer wird im selben Schritt nachgezogen, Bullets ohne fetten Kopf von Hand; eine bewusste Ausnahme geht nur per `--keep "<begriff>"` und steht mit Grund im OUTCOME (ein `--keep` ohne Treffer ist Exit 2). Die Liste „ganz nachlesen“ nennt Einträge unter `## Key commands`, `## Key events` und `## Ereignisse` mit gemeinsamem seltenen Begriff; jeder Eintrag steht im OUTCOME mit „passt“ oder „nachgezogen“ (ledger-qvjvs, budgeting-e2z7v, ledger-at63w, ledger-ay81j).
Prüfung 9 des Gates (Namen ohne Code) liest bei jedem Aufruf die READMEs aller BCs auf dem Stand nach dem Delta. Ein Name in Backticks (camelCase oder PascalCase aus mehreren Teilen, etwa `addCashBookingWith`), der in `src`, `scripts`, `fints-sidecar` und `vite.config.js` nicht als ganzes Wort steht, ergibt Exit 1 mit Datei, Zeile und Satz. Den Satz kürzen oder nachziehen; hilft die Geschichte noch, trägt derselbe Satz „nicht mehr“, „entfallen“, „gelöscht“ oder „bis <Datum oder Task>“. Namen fremder Bibliotheken und Werkzeuge stehen ohne Backticks. Steht die Korrektur in der Datei eines anderen BC, gehört sie mit `--also <bc>=<datei>` in den Aufruf (`.json` ist ein Delta, alles andere sind ALT/NEU-Paare). `--keep "<name>"` gilt nur für diesen Lauf, mit Grund im OUTCOME. Ebenso ergibt die eigene Task-Id nach „erst mit“ oder „erst ab“ Exit 1, weil der Satz nach der Integration falsch ist; das Gate nimmt sie aus Worktree, Dateiname oder `TASK_ID`, sonst per `--task <id>` (auf `main` meist nötig). Veraltetes Verhalten ohne gelöschten Namen findet die Prüfung nicht (infrastructure-h9xj7, ledger-fb961).
Liegen zwischen RESULT und Integration Review-Fixes oder ein Merge (etwa bei einer geparkten Task), ist das Delta zusätzlich veraltet: vor dem Gate jeden Satz am aktuellen Code prüfen, Verhalten und zitierte Nutzersätze (nicht Log-Sätze). Die bekannten Änderungen nur einzuarbeiten reicht nicht (budgeting-eh8xe, Verifier-FAIL in Iteration 2 und 3).
Ein rotes Gate heißt: den README-Block von Hand platzieren, nicht das Delta blind anwenden.
Exit 1: das Delta wurde inhaltlich abgelehnt, Grund in der Meldung.
Exit 2: das Gate konnte gar nicht urteilen (Plugin-Modul nicht gefunden, Eingabe ungültig), das ist etwas anderes als "abgelehnt".
Umgehung bei einem per replace nicht erreichbaren Bullet: auf das nächstgelegene Spalte-0-Bullet mit fettem Kopf ankern und den ganzen Extent in expected und body mit exakter Einrückung neu ausgeben.
Diese Aufruf-Regel ("vor dem Integrieren durch das Gate") ist prose-only und nicht mechanisch erzwungen (ADR 0059): die Aufrufstelle liegt im Conductor-Plugin-Code, außerhalb dieses Repos.
Erzwungen ist nur das Gate selbst (`npm run test:scripts`) und die Kopplung von Skriptpfad und Text in dieser Datei.
