---
id: ledger-t7k2w
title: Tagesköpfe und Tagessumme entfallen im Kassenbuch. Am PC steht das Datum einmal je Tag mit Trennlinie, am Handy ist die Liste flach.
status: done
type: feature
context: ledger
created: 2026-12-04
completed:
depends_on: []
blocks: []
tags: [kassenbuch, tagesgruppe, liste, platz]
related_adrs: [0049, 0051]
related_research: []
prior_art: [ledger-pnjz3, ledger-bn913, ledger-n4vte]
---

## Why

Roman (2026-12-04, Screenshot der PC-Tabelle mit Suche „konzerte“, 29 Buchungen über alle Konten): Bei Suchtreffern
steht fast jeder Tag allein, jede Buchung trägt einen eigenen Tageskopf, die Liste braucht fast doppelt so viel Höhe.

Ein erster Ansatz (Kopf erst ab zwei Buchungen am Tag) scheiterte im Vergleich: Ein Einzeltag direkt unter einem Block
mit fünf Buchungen sieht aus wie dessen sechste Buchung. Roman hat sechs Varianten verglichen (Skizze unten) und
entschieden:

- Die **Tagessumme braucht es nicht**, Roman hat sie nie angeschaut.
- **PC: Variante E.** Keine Tagesköpfe. Bei Sortierung nach Datum steht das Datum nur in der ersten Zeile eines Tages,
  eine Linie trennt die Tage.
- **Handy: Variante F.** Flache Liste wie heute bei jeder anderen Sortierung: kein Kopf, keine Linie, das Datum vorn in
  Zeile 2 jeder Zeile. Datum einmal je Tag wäre am Handy verwirrend.

Ersparnis laut Skizze (gerechnet aus den Styleguide-Höhen): gemischte Liste am PC 701 → 526 px, Handy 857 → 682 px;
Suchliste mit sieben Einzeltagen am PC 595 → 350 px, Handy 679 → 434 px.

## What

**PC-Tabelle, Sortierung nach Datum (beide Richtungen):** Die Zeilen bleiben nach Kalendertag geordnet (`groupByDate`,
`entryDay` bleiben, ledger-pnjz3). Es gibt keine Kopfzeile mehr. Die Spalte „Datum“ zeigt das Datum nur in der ersten
Zeile eines Tages, die übrigen Zeilen des Tages lassen sie leer. Jede erste Zeile eines Tages außer der obersten trägt
oben eine 1-px-Linie in `border` (`#2a2a4a`, Token `Borders.default` bzw. `--color-border-default`; Wert aus der Skizze,
dort nicht erfunden). Sonst ist die Zeile unverändert (44 px, Spalten, Kästchen, Statuskante, Auswahl).

**PC-Tabelle, jede andere Sortierung:** unverändert flach, Datum in jeder Zeile, keine Linien.

**Handy-Liste, jede Sortierung:** flach. Jede Zeile zeigt das Datum vorn in Zeile 2 (`formatEntryDate`), wie heute die
flache Liste. Keine Köpfe, keine Linien.

**Tagessumme:** entfällt ganz (`daySum`, `daySumText`, `daySumWithout` und ihre Tests), ebenso `dateGroupHeader` und
`dateGroupRow`. `Table.calmGroupRow` wird nur noch in der Styleguide-Route gezeigt; hat sie danach keinen Nutzer in der
App, entfällt sie samt Demo, und Abschnitt 8a der Route zeigt die neue Tagesgrenze.

## Acceptance criteria

- [ ] Reine Funktionen in `Components/Ledger/View.fs` legen je Zeile der PC-Tabelle fest, ob sie das Datum zeigt und ob
      sie die Tageslinie trägt. Expecto-Tests in `LedgerViewTests` (oder `LedgerSortClientTests`): Tag mit fünf Zeilen
      gefolgt von einem Einzeltag, beide Sortierrichtungen, oberste Zeile ohne Linie, andere Sortierung ohne Linie und mit
      Datum in jeder Zeile.
- [ ] PC-Tabelle bei Sortierung nach Datum: keine `calmGroupRow`/Kopfzeile im DOM; Datum nur in der ersten Zeile je Tag;
      Linie über der ersten Zeile jedes Tages außer dem obersten.
- [ ] Handy-Liste (412 px) bei Sortierung nach Datum: kein Tageskopf, jede Zeile mit Datum vorn in Zeile 2, keine Linien.
- [ ] Eine gelöschte Buchung, die als Zeile an ihrem Platz steht (`withDeletedPlaced`, ledger-k68sd), zählt zu ihrem Tag:
      Ist sie die erste Zeile, trägt sie Datum und Linie. Test dazu.
- [ ] Tagessumme ist aus Code, Tests und Oberfläche entfernt; kein toter Code bleibt (`daySum*`, `dateGroupHeader`,
      `dateGroupRow`, ggf. `calmGroupRow`).
- [ ] Browser-Tests: ein `[layout]`-Test mit gemocktem Kassenbuch (Tag mit mehreren Buchungen, danach ein Einzeltag)
      prüft am PC Datum einmal je Tag und die Linie, bei 412 px Datum in jeder Zeile und keinen Kopf.
      `scripts/ledger-sort-headers.test.mjs` und andere Tests oder Fixtures, die Tagesköpfe oder Tagessummen erwarten,
      sind nachgezogen.
- [ ] Seite neben der Skizze verglichen (Artboards E am PC, F am Handy), Abweichungen nur die genannten; Screenshot-Vergleich
      im Outcome.
- [ ] Die Liste wirkt am PC ruhig, Tage sind ohne Kopf klar voneinander getrennt. [human-eye]
- [ ] ADR 0049 bekommt einen Nachtrag zu Punkt 8 (Datumsgruppen ohne Kopf und ohne Tagessumme, Entscheidung Roman
      2026-12-04). Styleguide (`standards/frontend/styleguide.md`, Tabelle „Ruhige Listen“: Zeilen „Datum“ und
      „Datumskopf“) und Ledger-README („Tagesgruppe (Kassenbuch)“, „Sortierung im Client“, die Erwähnung der Tagessumme
      unter „Betrag bearbeiten“) beschreiben das neue Verhalten.

## Notes

- Skizze (von Roman freigegeben 2026-12-04): https://claude.ai/artifact/Js4o78JEWmQakdnh54qUdv, Artboards
  `E-datum-einmal.dc.html` (PC-Teil gilt) und `F-flach.dc.html` (Handy-Teil gilt). Die Daten dort sind erfunden. Der
  Conductor legt Dateien und Screenshots beim Dispatch in den Scratchpad (Worker können Artifacts nicht öffnen).
- Bewusste Abweichung von der Skizze: keine. Die Skizze zeigt Konto als eigene Spalte in der Gesamtsicht; in einem
  einzelnen Konto fehlt die Spalte wie heute.
- Code: `groupByDate`, `dayGroups`, `usesDayGroups`, `mobileRowDateText` oben in `Components/Ledger/View.fs`, Aufrufer
  bei der Handy-Liste (`row false` je Gruppe, künftig flach) und der PC-Tabelle (`dateGroupRow`).
- Der React-Key `group-yyyy-MM-dd` entfällt mit den Köpfen; die Keys der Zeilen bleiben.
- ledger-zqst5 (Suche und Filter am Handy haften) verlor dadurch sein Kriterium zu haftenden Tageskopfzeilen.

## Verifier note (iteration 1)

**REASONS:** Check 5 (BC README sync): `.agentheim/knowledge/contexts/ledger/README.md:703`, Absatz „**Liste.**“, sagt „Am Handy Datum als Gruppenkopf, je Zeile Payee, Kategorie, Betrag …“. Nach dem Diff ist die Handy-Liste bei jeder Sortierung flach, jede Zeile zeigt ihr Datum vorn in Zeile 2. Keine der drei README_DELTA-Ops berührt diesen Absatz; `check:readme-delta` sieht ihn nicht (nur Backtick-Begriffe und „…“-Sätze). Alles andere geprüft und in Ordnung (VERIFY: PASS, dotnet 6083, node 434; Kriterien 1, 2, 4, 5, 6, 7, 9 erfüllt; 8 human-eye offen).

**SUGGESTED_FIX:** Vierte replace-Op im README_DELTA für den Absatz „**Liste.**“ (Zeile 703): Handy flach mit Datum vorn in Zeile 2 jeder Zeile; PC-Tabelle bei Sortierung nach Datum mit Datum nur in der ersten Zeile eines Tages und Tageslinie. Der Absatz hat keinen fetten Bullet-Kopf: Umgehung aus CLAUDE.md (auf den nächstgelegenen verankerbaren Block ankern, ganzen Extent ausgeben), danach `npm run check:readme-delta` erneut. Ändert nur den RESULT-Block, das `VERIFY: PASS` von wip-Commit b73f0429 gilt weiter.

**ITERATION_HINT:** likely-fixable

## Outcome

Tagesköpfe und Tagessumme sind aus dem Kassenbuch entfernt (Skizze Variante E am PC, F am Handy).

- **Reine Funktionen** in `src/Client/Components/Ledger/View.fs`: `tableDayRows sort entries` liefert je Zeile der PC-Tabelle eine `DayRowMark` (`ShowsDate`, `DayLine`). Bei Sortierung nach Datum trägt nur die erste Zeile eines Tages das Datum, jede erste Zeile außer der obersten die Linie (`dayLineClassName` = `border-t` + `Tokens.Borders.default'`, also `border` #2a2a4a). Andere Sortierung: Datum in jeder Zeile, keine Linie. `dayOrdered` ordnet die flache Handy-Liste (bei Datum Tag für Tag über `dayGroups`). `groupByDate`, `entryDay`, `dayGroups`, `usesDayGroups` bleiben.
- **PC-Tabelle**: `entryListDesktop` rendert `tableDayRows` direkt in `tbody`, keine Kopfzeile mehr. `entryTableRow` zeigt das Datum nach `mark.ShowsDate` und trägt die Linie nach `mark.DayLine`. Die Zeile am Platz einer gelöschten Buchung (`deletedEntryTableRow`, ledger-k68sd) zählt zu ihrem Tag: trägt sie das Datum, steht es in der Spalte Datum (Kästchen-Spalte leer, der Baustein über die übrigen Spalten), als erste Zeile des Tages trägt sie die Linie. Bei anderer Sortierung trägt sie damit wie jede Zeile ihr Datum; vorher lief sie dort über alle Spalten ohne Datum.
- **Handy-Liste**: flach bei jeder Sortierung, `mobileRowDateText today entry` liefert immer das Datum (der Parameter `flat`/`flatDate` entfällt in der ganzen Zeilenkette).
- **Entfernt**: `daySum`, `daySumText`, `daySumWithout`, `dateGroupHeader`, `dateGroupRow`, der React-Key `group-yyyy-MM-dd`, der dadurch unbenutzte Parameter `includeDeleted` der beiden Listen, `Table.calmGroupRow` (hatte danach nur noch die Styleguide-Demo). Abschnitt 8a der Route `/styleguide` zeigt jetzt die Tagesgrenze (Datum einmal je Tag, Linie über „Gestern“), `Table.calmRow` bleibt dort in Gebrauch.
- **Tests**: `LedgerViewTests` „tableDayRows“ (Tag mit fünf Zeilen und Einzeltag absteigend und aufsteigend, oberste Zeile ohne Linie, andere Sortierungen mit Datum überall ohne Linie, leere Liste); `LedgerEntryDeletionClientTests` „die Zeile am Platz trägt als erste Zeile ihres Tages Datum und Tageslinie“; `LedgerSortClientTests` „dayOrdered …“ und das neu gefasste „mobileRowDateText: jede Handy-Zeile zeigt ihr Datum“. Gegenprobe: mit `DayLine = (rowIndex = 0)` (Linie auch ganz oben) werden 2 der 4 tableDayRows-Tests rot. Entfernt: die sechs daySum-Tests, der daySumWithout-Test und die Tagessummen-Zeilen in den groupByDate-Tests.
- **Browser**: neu `scripts/ledger-day-rows.test.mjs` `[layout]` (PC 1440: acht Zeilen ohne `td[colspan]`, Datum nur in Zeile 1, 6, 7, Linie 1 px über Zeile 6 und 7; Handy 412 mit Touch: keine Tabelle, jede Zeile mit Datum vorn in Zeile 2, kein Kopf). Nachgezogen: `scripts/ledger-sort-headers.test.mjs` zählt Tageslinien statt Kopfzeilen; `scripts/ledger-detail.test.mjs` erwartete über die Zeilenzahl indirekt zwei Tagesköpfe (`rows >= 4` bei zwei Buchungen), jetzt `>= 2`.
- **Styleguide** `standards/frontend/styleguide.md`, Tabelle „Ruhige Listen“: Zeile „Datum“ neu gefasst, Zeile „Datumskopf“ ersetzt durch „Tagesgrenze“.
- **Skizzenvergleich**: Screenshots mit denselben Payees und Tagen wie die Skizze, gemockt: `/private/tmp/claude-501/-Users-romansachse-src-BudgetBuddy/e02d7b07-35f0-4616-9490-dbd385d403be/scratchpad/skizze-t7k2w/bb-pc.png` (1280 px, Alle Konten) und `.../skizze-t7k2w/bb-handy.png` (412 px) neben `skizze-gemischt.png`. PC: Datum 17.02. nur in der ersten von fünf Zeilen, dann 15.02., 14.02., 12.02. je mit Linie darüber, keine Köpfe, keine Summe; das deckt sich mit E. Handy: flach, jede Zeile mit Datum vorn in Zeile 2, keine Köpfe; das deckt sich mit F. Unterschiede kommen nur aus dem heutigen Zeileninhalt von BB, den die Skizze nicht festlegt: am PC steht bei offenem Panel statt der Konto-Spalte das Kontokürzel vor dem Payee (Spalten nach Breite, ledger-qh9qx), am Handy trennt BB die Zeilen wie bisher mit einer feinen `border-subtle`-Linie, die Skizze ohne.
- **ADR 0049, Nachtrag zu Punkt 8** (vom Conductor anzuhängen; nicht als neues ADR gemeldet, damit keine Kopie unter neuer Nummer entsteht):
  „## Nachtrag 2026-12-04: Datumsgruppen ohne Kopf und ohne Tagessumme (ledger-t7k2w)
  Punkt 8 gilt so nicht mehr (Entscheidung Roman 2026-12-04 nach dem Vergleich von sechs Varianten). Es gibt keinen Tageskopf und keine Tagessumme. Am PC steht bei Sortierung nach Datum das Datum nur in der ersten Zeile eines Tages, über jeder ersten Zeile außer der obersten eine 1-px-Linie in `border`. Bei jeder anderen Sortierung trägt jede Zeile ihr Datum, ohne Linie. Am Handy ist die Liste bei jeder Sortierung flach, jede Zeile trägt ihr Datum vorn in Zeile 2. Grund: bei Suchtreffern stand fast jeder Tag allein, die Köpfe verdoppelten die Höhe der Liste, und die Tagessumme wurde nicht gelesen.“
- **README-Delta** (`npm run check:readme-delta -- --bc ledger`, Exit 0): „Sortierung im Client“, „Betrag bearbeiten“ (Tagessumme gestrichen) und „Tagesgruppe“ ersetzt. Ganz nachlesen: `## Key commands` BetragSetzen (gemeinsam `IsTrackingAccount`): passt; `## Ereignisse` EntryImportedFromIng (gemeinsam `date`): passt.
- Gate: `./verify.sh` VERIFY: PASS (dotnet 6083, node 434). Der erste Lauf war rot (Klassen-Wächter wegen `$"{Table.calmRowClass edge} …"` in der Styleguide-Demo, und die Zeilenzahl in `ledger-detail.test.mjs`); beides behoben.
- Offen für Roman: [human-eye] „Die Liste wirkt am PC ruhig, Tage sind ohne Kopf klar voneinander getrennt.“
- **Iteration 2 (Verifier-FAIL Iteration 1, nur RESULT-Block geändert, Code auf wip b73f0429 mit VERIFY: PASS unverändert)**: Der Absatz „**Liste.**“ im Abschnitt `## Oberfläche (ledger-xbrht, 2026-09-12)` der Ledger-README beschrieb am Handy noch „Datum als Gruppenkopf“. Per README_DELTA ist er nicht erreichbar: er ist kein Spalte-0-Bullet, und kein Bullet desselben Abschnitts steht davor (die erreichbaren termHeads „Prüfvermerk und Flags im Spiegel“, „Available-Betrag je Kategorie.“, „Filter-Chips und Summenzeile über dem Treffer“ folgen erst danach, ihre Extents reichen nur vorwärts). Probe: `npm run check:readme-delta` mit Anker „Liste.“ endet mit „Prüfung 6 (Anker-Erreichbarkeit) verletzt“. Die CLAUDE.md-Umgehung (auf das nächste Bullet ankern, Extent neu ausgeben) greift hier also nicht. **Handplatzierung durch den Conductor** (CLAUDE.md „den README-Block von Hand platzieren“): in `.agentheim/knowledge/contexts/ledger/README.md` die ersten zwei Zeilen des Absatzes
  alt:
  ```
  **Liste.** Am Handy Datum als Gruppenkopf, je Zeile Payee, Kategorie, Betrag, darunter
  klein Memo und nur die abweichenden Kennzeichen. Am PC eine Tabelle mit Sticky-Kopf
  (Auswahl, Datum, Konto in der Gesamtsicht, Payee, Kategorie, Memo, Betrag); die Spalte Status
  ```
  neu (ohne Einrückung, Spalte 0, wie der übrige Absatz):
  ```
  **Liste.** Am Handy eine flache Liste ohne Tageskopf, bei jeder Sortierung: je Zeile Payee und
  Betrag, in Zeile 2 vorn das Datum, dann Kategorie, Memo und nur die abweichenden Kennzeichen
  (ledger-t7k2w). Am PC eine Tabelle mit Sticky-Kopf
  (Auswahl, Datum, Konto in der Gesamtsicht, Payee, Kategorie, Memo, Betrag); bei Sortierung nach
  Datum steht das Datum nur in der ersten Zeile eines Tages, über jeder ersten Zeile außer der
  obersten eine 1-px-Linie in `border` (siehe **Tagesgruppe**); die Spalte Status
  ```
  Der Rest des Absatzes ab „entfällt seit ledger-cnaz3“ bleibt. Der übrige README wurde einmal ganz auf „Gruppenkopf“, „Tageskopf“, „Tagesköpfe“, „Tagessumme“, „Datumskopf“, „Datumsgruppe“, `daySum`, `dateGroup`, `calmGroupRow` durchsucht: außer diesem Absatz nur die drei Bullets, die das README_DELTA schon ersetzt („Sortierung im Client“, „Betrag bearbeiten“, „Tagesgruppe“). README_DELTA selbst unverändert, `npm run check:readme-delta -- --bc ledger` Exit 0.- Integration: Der Absatz „**Liste.**“ der Ledger-README (Abschnitt Oberfläche) war per Delta nicht erreichbar (kein Bullet, kein Anker davor) und wurde vom Conductor von Hand nachgezogen. ADR 0049 trägt den Nachtrag, `related_tasks` um ledger-t7k2w ergänzt.
