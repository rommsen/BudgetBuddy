# /architecture-review: Bestandsreview je BC oder Dimension

Ein periodischer Blick auf den Bestand. Der Verifier prüft pro Task nur den Diff; Fehler, die zwischen mehreren Tasks
entstehen, sieht er nicht. Dieser Command liest die kompakten Regeln, lässt Review-Agents den Code eines BC oder eine
Dimension quer durch den Code prüfen und legt die Befunde als Backlog-Tasks an. Er repariert nichts.

## Kern (projektübergreifend, in Souls und BudgetBuddy wortgleich)

### Aufruf

- `/architecture-review <bc>`: alle Dimensionen des Projektteils für den Code dieses BC.
- `/architecture-review --dimension <name>`: eine Dimension über den ganzen Code, gefiltert nach dem, was die Dimension prüft.

Die Dimensionen, ihr Agent und ihr Schwerpunkt stehen im Projektteil. Ein unbekannter BC oder eine unbekannte Dimension:
abbrechen und die gültigen Namen nennen.

### Kontext

Nur diese Quellen, nichts sonst (keine alten Reviews, keine Archive):

1. `.claude/rules/*.md`, die zum Code des Laufs passen (`paths:`-Frontmatter), und die Rules, die der Projektteil der Dimension zuordnet.
2. Die passenden Dateien aus `standards/`.
3. Bei `<bc>`: die BC-README `.agentheim/knowledge/contexts/<bc>/README.md` (Sprache, Invarianten).
4. Die ADRs aus `.agentheim/knowledge/decisions/`: bei `<bc>` die im BC-INDEX `.agentheim/knowledge/contexts/<bc>/INDEX.md`
   gelisteten plus die mit `scope: global`; bei `--dimension` die mit `scope: global`. Nur `status: accepted` ohne
   `superseded_by` gilt. Eine Entscheidung aus einem ADR ist kein Befund; Code, der einem ADR widerspricht, ist einer.
5. Der Code: bei `<bc>` die Dateien des BC (Quelle im Projektteil), bei `--dimension` der ganze Code, gefiltert nach Dimension.

### Ablauf

1. Kontext sammeln (Liste oben) und je Dimension einen kurzen Brief bauen: Dimension, Schwerpunkt, Kontextdateien, Dateiliste.
2. Ein Review-Agent pro Dimension (nennt der Projektteil zwei, je Code-Ebene einer), alle parallel in einer Nachricht. Steht ein Agent bei mehreren gewählten Dimensionen,
   läuft er einmal und bekommt die Schwerpunkte aller dieser Dimensionen. Parallel laufen höchstens so viele Agents, wie
   der Projektteil Dimensionen nennt.
3. Jeder Agent bekommt im Prompt diese Vorgabe: „Ändere keinen Code und schreibe keine Datei. Gib deine Befunde als
   Antwort zurück, einen pro Zeile, in der Befundform unten. Was ein Wächter-Test schon prüft, meldest du nicht.“
4. Synthese: Befunde mit gleicher Fundstelle und gleicher Regel zusammenführen (höhere Schwere gewinnt). Befunde mit
   derselben Regel und derselben Ursache in einer Datei werden ein Befund mit allen Fundstellen. Befunde ohne
   Fundstelle oder ohne Regel verwerfen. Gegen offene Tasks in `.agentheim/board/*/{backlog,todo,doing}/` abgleichen:
   was dort schon steht, bekommt die Task-Id als Verweis und wird nicht noch einmal vorgeschlagen.
5. Gruppen bilden, Bericht schreiben, dem Owner zeigen und protokollieren (unten). Tasks entstehen erst nach seiner Auswahl.

Der Command repariert nichts. Kein Schritt ändert Code, Tests, Rules, standards oder ADRs.

### Befundform

```
<Datei>:<Zeile> | <Regel: Pfad und Abschnitt der Rule, des standards oder des ADR> | hoch|mittel|niedrig | <Vorschlag in einem Satz>
```

- **hoch:** Sicherheit, Datenschutz oder Zugriffsgrenzen verletzt, oder falsches Verhalten für Nutzer.
- **mittel:** Verstoß gegen eine Rule, ein standards-Muster, eine Invariante der BC-README oder einen ADR, ohne akuten Schaden.
- **niedrig:** Lesbarkeit, Benennung, kleine Abweichung vom Muster.

### Gruppen

Die Befunde werden thematisch gruppiert, über Dateien und Dimensionen hinweg. Eine Gruppe ist ein Thema in Domänensprache
mit gemeinsamer Ursache oder gemeinsamer Lösung, etwa „Regel-Dialog: Ladezustand und Fehler werden verschluckt“.
Höchstens sieben Gruppen je Lauf; was in keine passt, kommt in eine Gruppe „Kleinkram“. `niedrig`-Befunde gehören in die
Gruppe ihres Themas, nicht in eine eigene.

Je Gruppe: Titel, ein Satz zum Kern, höchste Schwere, Zahl der Befunde, betroffene BCs, Liste der Befunde in Befundform.

### Bericht

Der Lauf schreibt genau eine Datei `.agentheim/knowledge/reviews/<JJJJ-MM-TT>-<bc oder dimension>.md`: Kopf mit Datum,
Lauf und Befundzahl je Schwere, dann die Gruppen, absteigend nach höchster Schwere. Die Datei ist der Beleg für spätere
Entscheidungen und wird nach dem Lauf nicht mehr geändert, außer dass hinter einer Gruppe die Task-Id nachgetragen wird.

Dem Owner im Terminal zeigen: eine Tabelle mit einer Zeile je Gruppe (Titel, höchste Schwere, Befunde, BCs) und den Pfad
zum Bericht. Danach per AskUserQuestion fragen, welche Gruppen jetzt eine Task werden (Mehrfachauswahl, dazu „später
entscheiden“). Ohne Auswahl entsteht keine Task. Zur Auswahl stehen höchstens fünf Gruppen, und zwar nur solche, die
die Schwelle der Backlog-Disziplin aus `CLAUDE.md` erfüllen. Der Rest geht als je eine Zeile in die Kann-Sammlung des BC.

### Tasks

- Je gewählte Gruppe eine Backlog-Task über `agentheim:quick-capture` im BC mit den meisten Befunden der Gruppe (BC
  ausdrücklich nennen). Titel ist das Gruppenthema; im What stehen alle Befunde der Gruppe in Befundform und der Pfad
  zum Bericht. Die Task ist bewusst groß; kleiner geschnitten wird im Refinement (`agentheim:modeling`), wenn der
  Owner das will.
- Entscheidet der Owner später, liest der Conductor die Gruppen aus dem Bericht und legt die Tasks dann an.
- Keine Review Decisions. Was entschieden ist, steht in einem ADR; was offen ist, steht im Bericht oder wird eine Task.

### Protokolleintrag

Nach dem Bericht genau ein Eintrag über das agentheim-`log`-Verb, aus dem Repo-Root:

```bash
CLI="$(ls -d "$HOME"/.claude/plugins/cache/agentheim/agentheim/*/lib/task-lifecycle-cli.mjs | sort -V | tail -1)"
node -e "import('$CLI').then(m=>m.main(process.argv.slice(1)))" log \
  '{"title":"Bestandsreview: <bc oder dimension>","body":"**Type:** Review / Bestandsreview\n**Befunde:** hoch <n>, mittel <n>, niedrig <n>\n**Gruppen:** <n>\n**Bericht:** <pfad>\n**Tasks:** <ids, kommagetrennt, oder offen>"}'
```

- `title` ist genau `Bestandsreview: <bc>` bzw. `Bestandsreview: <dimension>`, ohne Zusatz; die Zählregel sucht diesen Wortlaut.
- `body` darf keine Zeile mit `## ` und keine Zeile `---` enthalten (das Verb lehnt sonst ab, `ok:false`).
- Das Verb schreibt `.agentheim/board/protocol.md` und committet nicht. Danach Bericht und Protokoll scoped committen.
  Entstehen die Tasks später, bekommen sie eigene Capture-Commits; der Protokolleintrag bleibt, wie er ist.

### Zählregel

Dieser Eintrag ist der Zeitpunkt, ab dem gezählt wird. Am Session-Ende die erledigten Tasks des BC seit dem letzten
`Bestandsreview: <bc>` zählen, über `protocol.md` und das Archiv `.agentheim/board/protocol/` (neueste Einträge oben):

```bash
cat .agentheim/board/protocol.md $(ls -r .agentheim/board/protocol/*.md) | awk -v bc="<bc>" \
  '/^## .* -- Bestandsreview: /{ if ($ 0 ~ ("Bestandsreview: " bc "$")) exit }
   /^## .* -- .*Task (verified and )?completed( \(verification skipped\))?: /{ if (index($ 0, ": " bc "-")) n++ } END{ print n+0 }'
```

Ab zehn den Lauf `/architecture-review <bc>` vorschlagen, nicht selbst starten. Der Owner entscheidet.

## Projektteil (BudgetBuddy)

Sprache der Tasks und des Protokolls: Deutsch mit echten Umlauten, ohne Gedankenstriche.

**BCs:** `banking-import`, `budgeting`, `categorization`, `design-system`, `factsheets`, `infrastructure`, `ledger`, `ynab-sync`.

**Code eines BC:** Es gibt keine CODE-MAP und die Ordner unter `src/` folgen den BCs nur teilweise. Die Dateiliste sind
die heute vorhandenen Dateien unter `src/` und `scripts/`, die Commits der erledigten Tasks des BC geändert haben:

```bash
for id in $(find .agentheim/board/<bc>/done -name '*.md' -exec grep -h '^id:' {} + | awk '{print $ 2}'); do
  git log --name-only --format= -F --grep="[$id]" -- src scripts
done | sort -u | while read f; do [ -f "$f" ] && echo "$f"; done
```

Ist die Liste leer (heute `banking-import`), abbrechen und den Owner nach den Dateien fragen.

**Dimensionen:**

| Dimension | Agent | Schwerpunkt und Kontext |
|---|---|---|
| `security` | `review-backend` | Bob unter `/bot/` (`.agentheim/knowledge/decisions/0066-bot-schnittstelle-rest-unter-bot-mit-vorschau-und-commit.md`, Grenzen nach `0068-bob-tagesgrenze-datumsfenster-und-drosselung.md`), Secrets nie an den Client (`infrastructure-s1r95`), Live-Dienste nur hinter `RUN_INTEGRATION_TESTS`, `.claude/rules/query-safety.md`, `.claude/rules/persistence-safety.md` |
| `semantik` | `review-backend`, `review-frontend` | Ubiquitous Language der BC-README, `.claude/rules/domain-purity.md`, `.claude/rules/semantic-messaging.md`, `.claude/rules/elmish-state.md`, `.claude/rules/fable-pitfalls.md`, `standards/backend/overview.md`, `standards/frontend/overview.md` |
| `tests` | `review-tests` | `.claude/rules/test-doctrine.md`: Heimat-Ebene, Tautologien, Doppelungen über Ebenen, Szenarien aus `## Szenarien und Tests` der BC-README |
| `design` | `review-design` | `standards/frontend/styleguide.md`, `.claude/rules/design-tokens.md`, `.claude/rules/css-animation-safety.md`; nur Code unter `src/Client/` |
| `komplexitaet` | `review-complexity` | Unnötige Komplexität nach dem Maßstab in `.claude/agents/review-complexity.md`: ohne heutigen Nutzen, mehrere Wege für dasselbe, ableitbarer Zustand, Schichten ohne Leistung; höchstens zehn Befunde und drei Fragen |

`semantik` hat zwei Agents, einen je Code-Ebene (`src/Server/` und `src/Shared/` an `review-backend`, `src/Client/`
an `review-frontend`). Bei `/architecture-review <bc>` laufen damit fünf Agents: `review-backend` mit
`security` und dem Server-Teil von `semantik`, `review-frontend`, `review-tests`, `review-design`, `review-complexity`. Hat
der BC keinen Client-Code in seiner Dateiliste, entfallen `review-frontend` und `review-design`.

`komplexitaet` darf Produktregeln und ADRs anzweifeln, aber nur als Frage. Die Fragen stehen im Bericht als letzter
Abschnitt „Fragen an Roman aus dem Komplexitäts-Review“ und zählen nicht als Befunde. Regel eines Befunds ist
„review-complexity <Nummer> <Name>“, wenn keine Rule passt. Seine Zeilenersparnisse sind Schätzungen und so zu nennen.
Umbauten ohne sichtbaren Nutzen gehen nach der Backlog-Disziplin in die Kann-Sammlung. Meldet er die Ursache hinter
Befunden anderer Agents, stehen beide in einer Gruppe.
