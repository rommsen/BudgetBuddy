---
id: budgeting-c9z7h
title: Budget-Liste mit Verfügbar als Pille, „überzogen“ in Rot und Gruppenkopf mit Summen zum Einklappen
status: done
type: feature
context: budgeting
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, design-system-y63wj]
blocks: [budgeting-xq9zb, budgeting-me13q]
tags: [budget, frontend, skizze, farbe, gruppen, filter]
related_adrs: [0049, 0075, 0087]
related_research: []
prior_art: [budgeting-me13q, budgeting-ys1w7, budgeting-h3k9d]
---

## Why
Roman am 14.12.2026 im Vergleich mit YNAB: die Budget-Liste führt das Auge nicht. Im Budget ist „hier liegt Geld“
die Hauptinformation, sie steht aber weiß wie alles andere (ADR 0049, Ruhige Listen). Der Gruppenkopf ist 10 px
klein und ohne Summen, Gruppen lassen sich nicht einklappen.

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansichten „Budget am PC, nichts gewählt“
(`Main.dc.html`, 1440 × 900) und „Budget am Handy“ (`Handy.dc.html`, 390 × 844), Stufe „gedämpft“. Diese Task deckt
die Liste ab: Zeilen und Gruppenköpfe. Kopf und Monatserster baut budgeting-xq9zb, das Panel budgeting-me13q.

Von Roman entschieden (14.12.2026):
- **Verfügbar als Pille** (Baustein aus design-system-y63wj): Geld da Grün gedämpft, 0 Grau, Minus Rot.
- **Gruppenkopf** mit eigener Fläche, Name halbfett, Summen Zugewiesen, Aktivität, Verfügbar (am Handy Zugewiesen
  und Verfügbar), **einklappbar**, Zustand **nur für die Sitzung** (R3).
- **Überzogene Kategorie wie in der Skizze** (R6): das Wort „überzogen“ in Rot neben der roten Pille, kein gelbes
  „fehlt <Betrag>“ in dieser Zeile. „fehlt“ in Gelb bleibt für Kategorien, denen Geld zum Target fehlt und die nicht
  überzogen sind.
- **Handy-Zeile bleibt dreizeilig** (Roman: „das soll so bleiben mit Target und Aktivität“); neu sind nur Pille,
  Gruppenkopf und das Wort „überzogen“.

### Was R6 an Filter und Zählung ändert (Festlegung)
Heute ist „Überzogen“ eine Teilmenge von „Fehlt“: `missingAmount` (`src/Shared/Budgeting.fs`) zählt jedes Minus als
Fehlbetrag, der Filter Fehlt (`Month.matchesFilter MissingOnly`) und seine Zahl zählen überzogene Kategorien mit, und
die Zeile zeigt bei Minus „fehlt <Betrag>“. Nach R6 trägt eine überzogene Zeile kein „fehlt“ mehr. Damit Chip und
Zeilen übereinstimmen, gilt:
- **Fehlt** = Kategorien mit Fehlbetrag, die **nicht** überzogen sind (genau die Zeilen mit dem gelben „fehlt“).
- **Überzogen** = Verfügbar unter 0 (unverändert).
- Die beiden Mengen sind getrennt, „Fehlt (n)“ zählt keine überzogenen mehr. Eine Kategorie steht in höchstens einem
  der beiden Filter.
- `missingAmount` in `src/Shared` bleibt, wie es ist: es speist den Fehlbetrag-Knopf beim Zuweisen
  (`Moves.fs`) und gehört nicht zur Liste. Die neue Regel lebt in einer reinen Funktion des Clients (etwa
  `listStatus : BudgetCategory -> ListStatus` mit `Overdrawn | Missing of Money | NoStatus`), die Zeile, Filter und
  Zählung gemeinsam nutzen.
- Unverändert: „Überzogene decken“ (zählt Verfügbar unter 0), Targets anwenden (Fehlbeträge aus `Underfunded`), das
  Zuweisen mit Fehlbetrag-Knopf.
Kann Roman die Trennung so nicht mittragen, ist die Alternative: „Fehlt“ zählt weiter alle mit Fehlbetrag oder Minus,
die Zeile sagt nur „überzogen“. Das ist ein Punkt für die Prüfliste nach (b).

### Stand im Code
- Liste in `src/Client/Components/Budget/MonthView.fs`: `desktopTable`, `desktopRow`, `mobileGroup`,
  `mobileStatusLine`, `missingBadge`, Verfügbar über `availableAmount` (`Money.available`). Gruppenkopf heute
  `ListRoles.groupHeader` (Mono 10 px) als eigene Tabellenzeile bzw. `h2`.
- Filter, Suche und Zahlen in `Month.fs` (`shownGroups`, `filterGroups`, `filterCount`, `filterChipLabel`,
  `missingText`). Die Zahlen zählen den ganzen Monat, unabhängig von der Suche (von Roman bestätigt).
- `BudgetMonth` trägt keine Summen, `BudgetGroup` nur `Name` und `Categories` (keine Id). Summen rechnet der Client.
- Auswahl und Pfeiltasten: `Inspector.selectCategory`, `stepCategory`, `neighbourCategory`, `stepSelection`
  (überspringen heute Zeilen außerhalb von Filter und Suche).
- Vorbild fürs Einklappen: `Folds` der Reports (`Components/Reports/Types.fs`, budgeting-ys1w7), Schlüssel
  Gruppenname, gilt solange die Seite offen ist.

## Acceptance criteria
- [ ] **PC-Tabelle, Spalte Verfügbar:** jede Kategorie-Zeile zeigt Verfügbar als `Money.availablePill`
      (design-system-y63wj), rechtsbündig. Test-Id `budget-available` bleibt.
- [ ] **Status in der Zeile** über `listStatus`: überzogen zeigt hinter dem Namen „überzogen“ 12 px in `error`
      (`Colors.error`, gleiche Lage und Kürzungsregel wie heute `fehlt`, Test-Id etwa `budget-overdrawn`); mit
      Fehlbetrag und nicht überzogen „fehlt <Betrag>“ wie heute in Gelb (`ListRoles.missing`); sonst nichts. Am Handy
      steht der Status in Zeile 3 an der Stelle von `fehlt` (auch ohne Target, wie heute bei `fehlt`).
- [ ] **Filter und Zahlen nach der Festlegung oben:** `matchesFilter MissingOnly` nutzt `listStatus` (nur `Missing`),
      `OverdrawnOnly` bleibt Verfügbar unter 0. Tests unter .NET: eine überzogene Kategorie mit Target-Fehlbetrag steht
      nur unter Überzogen, eine mit Fehlbetrag ohne Minus nur unter Fehlt, eine pausierte ohne Minus in keinem;
      „Fehlt (n)“ und „Überzogen (n)“ zählen getrennt; die Zahlen bleiben unabhängig von der Suche.
- [ ] **PC-Gruppenkopf:** eine Tabellenzeile 40 px hoch, Fläche `bg-hover`, Linie 1 px `border` oben und unten. Spalte
      Kategorie: der Gruppenkopf-Knopf mit Pfeil links (11 px, `text-secondary`, offen nach unten, zu nach rechts,
      `Transitions.fast`, ohne Bewegung bei `prefers-reduced-motion`, 8 px zum Namen, `aria-expanded`) und dem Namen in
      Inter 600, 15 px, `text-primary`, mit Ellipse und `title`, wenn er nicht passt. Spalte Target leer. Zugewiesen,
      Aktivität, Verfügbar: Summen der Gruppe in Mono 600, 13 px, `text-primary`, rechtsbündig, mit €. Die Summe
      Verfügbar trägt rechts 10 px Innenabstand, damit ihre Ziffern mit denen der Pillen enden. Summen bleiben neutral,
      auch im Minus.
- [ ] **Handy-Gruppenkopf** (und Zeilen wie am Handy am PC unter rund 1340 px): 48 px hoch, gleiche Fläche und Linien,
      Seitenrand 16 px; links Pfeil und Name in Inter 600, 16 px, Trefferfläche 48 px; rechts Summe Zugewiesen in Mono
      600, 12 px (Spalte 88 px), 8 px Abstand, Summe Verfügbar in Mono 600, 13 px mit 10 px Innenabstand rechts (Spalte
      112 px). Kein `mb-4` mehr zwischen den Gruppen.
- [ ] **Handy-Zeile:** Zeile 1 Name (15 px, 500, gekürzt) und rechts die Pille in Handy-Größe; Zeile 2 wie heute
      (`mobileFiguresText`, „noch nicht in YNAB“, „deaktiviert“); Zeile 3 Target, „· pausiert“ und der Status nach
      `listStatus`. Innenabstand 9 px oben und unten, Trefferfläche mindestens 48 px.
- [ ] **Summen als reine Funktion** in `Month.fs` (etwa `groupTotals : BudgetGroup -> ListTotals`): Zugewiesen,
      Aktivität, Verfügbar über alle Kategorien der Gruppe im geladenen Monat, auch deaktiviert gezeigte, **unabhängig
      von Suche und Filter**. Ungerundet summiert, gerundet nur in der Anzeige (`moneyText`, kein `Math.Round` im
      Client). Tests unter .NET: Plus und Minus gemischt, leere Gruppe 0, Filter und Suche ändern die Summe nicht.
- [ ] **Einklappen:** Klick oder Tipp auf den Gruppenkopf (neue Nachricht etwa `ToggleGroup of name: string`) klappt
      die Gruppe zu oder auf; zu steht nur der Kopf mit Summen. Zustand `Model.CollapsedGroups: Set<string>`
      (Gruppenname), nur für die Sitzung: bleibt beim Monatswechsel und beim Verlassen und Wiederkommen der Seite, ein
      Neuladen der App klappt alles auf. Kein Server, kein Schreiben.
- [ ] **Einklappen mit Suche und Filter:** steht eine Suche oder ein Filter außer „Alle“, sind alle gezeigten Gruppen
      offen, der gespeicherte Zustand bleibt und gilt wieder, sobald beides leer ist; der Kopf zeigt dann keinen Pfeil
      und ist kein Knopf. Reine Funktion (etwa `visibleGroups`), die View ruft sie nur auf. Tests unter .NET: zu ohne
      Suche verbirgt Zeilen, mit Suche oder Filter offen, nach Leeren wieder zu.
- [ ] **Einklappen und Auswahl:** eine gewählte Kategorie bleibt gewählt, wenn ihre Gruppe zuklappt (Panel und Sheet
      zeigen sie weiter). Pfeiltasten überspringen Zeilen zugeklappter Gruppen und laufen von der Position der gewählten
      aus weiter, auch wenn sie verborgen ist. Eine reine Funktion zum Aufklappen der Gruppe einer Kategorie (etwa
      `expandGroupOf : Guid -> Model -> Model`) steht bereit; budgeting-me13q ruft sie aus „Braucht dich“. Tests über das
      echte `update` unter .NET (Zuklappen mit Auswahl, Pfeil über eine zugeklappte Gruppe, Aufklappen über
      `expandGroupOf`).
- [ ] **Styleguide** `standards/frontend/styleguide.md`, „Ruhige Listen“, Besonderheiten der Budget-Liste: neuer Punkt
      „**Verfügbar als Pille:** Die Spalte Verfügbar zeigt ihren Zustand immer (`Money.availablePill`): Geld da Grün
      gedämpft, 0 Grau, Minus Rot, auf getönter Fläche. Eine überzogene Zeile trägt dazu „überzogen“ in Rot, eine
      nicht überzogene mit Fehlbetrag „fehlt“ in Gelb; beides zusammen kommt nicht vor. Gruppensummen bleiben neutral.“
      Punkt „Dichte Zeile am PC“: statt „der Gruppenkopf höchstens 32 px“ nun „der Gruppenkopf 40 px mit Fläche
      `bg-hover`, Linien `border`, Name 15 px halbfett und den Summen der Gruppe, er klappt die Gruppe ein (am Handy
      48 px)“. Punkt „Dritte Zeile am Handy“: der Status ist „überzogen“ (Rot) oder „fehlt“ (Gelb). Der Satz in §2
      „Trägt eine Zeile zwei Zustände zugleich … Rot am Verfügbar-Betrag im Minus und `fehlt` in Gelb“ bekommt ein
      anderes Beispiel oder den Zusatz „(gilt im Budget nicht mehr, dort „überzogen“, budgeting-c9z7h)“.
- [ ] **ADR:** der Worker meldet im RESULT einen Nachtrag zu ADR 0049 (der Conductor schreibt ihn):
      „## Nachtrag 2026-12-14: Verfügbar im Budget als Pille (budgeting-c9z7h). In der Budget-Liste zeigt die Spalte
      Verfügbar ihren Zustand immer als Pille: Geld da in gedämpftem Grün (`success-soft`, getönte Fläche, 1 px Kante),
      0 in Grau, Minus in Rot. Im Budget ist „hier liegt Geld“ die Hauptinformation der Zeile, sie stand bisher weiß
      wie alles andere (Vergleich mit YNAB, Roman 2026-12-14). Eine überzogene Zeile trägt „überzogen“ in Rot statt
      „fehlt“ in Gelb; „fehlt“ gilt nur ohne Minus. Gruppensummen und die übrigen Spalten bleiben neutral. Andere ruhige
      Listen sind nicht betroffen.“ Dazu ein Nachtrag zu ADR 0075, falls er Rot und Gelb in einer Budget-Zeile vorsieht
      (der Worker prüft den Wortlaut und nennt den Satz).
- [ ] **README_DELTA** `budgeting`: Bullet **Budget-Seite** (Pille, „überzogen“, Fehlt ohne überzogene, Gruppenkopf mit
      Summen und Einklappen für die Sitzung; der Satz „Überzogen … ist eine Teilmenge von Fehlt“ wird ersetzt), geprüft
      mit `npm run check:readme-delta -- --bc budgeting` (bei Handänderungen mit `--hand`), Prüfung 7 beachten.
- [ ] **Browser-Wächter** ziehen mit, wo sie `fehlt` an überzogenen Zeilen, die Zahl hinter „Fehlt“ oder den alten
      Gruppenkopf erwarten (Suche in `scripts/*.test.mjs` nach `budget-missing`, `budget-group`, „Fehlt (“). Keine
      neuen Browser-Tests.
- [ ] **Layout-Sweep ohne neuen Zustand** (`MAX_LAYOUT_STATES` 63, belegt 63): `budget` (412, 1440) zeigt Pillen in drei
      Tönen, „überzogen“ und „fehlt“, Gruppenköpfe mit dem langen Gruppennamen und fünfstelligen Summen; `budget-kopf-minus`
      bei 1280 zeigt Zeilen wie am Handy neben dem Panel mit Pille und Handy-Gruppenkopf. Kommentare an den Zuständen
      nennen budgeting-c9z7h. `npm run test:sweeps` grün.
- [ ] **Liste neben der Skizze verglichen, Abweichungen nur die genannten:** Screenshots von BB (PC 1440 ohne Auswahl,
      Handy 390 und 412) neben den Skizzen-Screenshots des Conductors, nur der Bereich Liste; Pfade und Abweichungen im
      Outcome.
- [ ] [human-eye] Das Grün wirkt bei echten Daten ruhig, Rot und Gelb fallen daneben auf (PC 1440, Handy 412).
- [ ] [human-eye] Gruppenkopf und überfahrene Zeile (beide `bg-hover`) sind am PC unterscheidbar.
- [ ] `./verify.sh` mit `VERIFY: PASS`.

## Gilt weiter
- „pausiert“, „noch nicht in YNAB“, „deaktiviert“ in der Zeile; gewählte Zeile mit Akzent-Fläche.
- Suche mit Leeren-Knopf, Tippen springt in die Suche, Filter-Chips Alle, Fehlt, Überzogen mit Zahl für den ganzen
  Monat, am Handy haften die Chips in der Liste; Leerzustände „Keine Kategorien“, „Keine Kategorie passt zu …“,
  „Keine Kategorie in dieser Ansicht.“.
- Tastatur (Pfeile, Enter, Esc), Zeilen wie am Handy am PC unter rund 1340 px (§7.6), Monatswechsel gedimmt.
- Spalten Target, Zugewiesen, Aktivität und Spaltenkopf wie heute.

## Abweichungen von der Skizze (mit Grund)
1. Filter-Chips behalten „Fehlt (n)“ mit Klammer, die Skizze schreibt „Fehlt 1“. Grund: nicht unter den Neuerungen
   (Notiz n1 der Skizze).
2. Spaltenkopf (`Table.calmHeaderCell`, 42 px) und Target (Betrag Mono, Rhythmus Inter, 14 px `text-secondary`)
   bleiben; die Skizze zeichnet 36 px und Target 12 px ganz in Mono. Grund: nicht unter den Neuerungen, Styleguide
   „Dichte Zeile am PC“.
3. Handy Zeile 2 bleibt `text-muted` (Skizze `text-secondary`), Markierungen als Badge. Grund: Roman „das soll so
   bleiben“.
4. Zugeklappter Gruppenkopf (Pfeil nach rechts) und Kopf ohne Pfeil bei Suche zeigt die Skizze nicht. Prüflisten-Punkt
   nach (b).
5. „Fehlt“ zählt keine überzogenen mehr (Festlegung oben, Folge von R6). Prüflisten-Punkt nach (b).

## Notes
- Werte der Skizze: Gruppenkopf Fläche `#1e1e3c`, Linien `#2a2a4a`, Name 15 px 600 (Handy 16 px), Summen Mono 13 px 600
  (Handy Zugewiesen 12 px), Zeile 40 px. „überzogen“ `#fd4f75` 12 px, „fehlt“ `#cdb27a` 12 px.
- Skizze: Quelltext unter `/private/tmp/claude-501/s/444968196774/scratchpad/skizze-final/` (kann nach einem Neustart
  fehlen; der Conductor legt die Dateien vor dem work-Lauf neu ab). Screenshots besorgt der Conductor vor dem work-Lauf.
  Die Skizze kommt nicht ins Repo, sie enthält echte Buchungen. Zustände dort sind Beispiele; keine Beträge oder Namen
  daraus übernehmen.
- Herkunft: budgeting-me13q (geteilt am 14.12.2026). Danach budgeting-xq9zb (Kopf, Monatserster) und budgeting-me13q
  (Panel), die dieselben Dateien berühren.
- Nachtrag Conductor, 14.12.2026: Screenshots und Quelltext der Skizze liegen dauerhaft unter
  `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/` (`Main.png`, `Handy.png`, `KassenbuchPc.png`,
  `KassenbuchPcDetail.png`, `KassenbuchHandy.png`, je 2x, dazu die `.dc.html`). Das ersetzt frühere Sätze, die
  Screenshots fehlten. Außerhalb des Repos, weil die Skizze echte Buchungen zeigt; nichts davon ins Repo kopieren.

## Outcome

Die Budget-Liste führt das Auge nach der Skizze „Auge führen“, Stufe „gedämpft“.

**Was gebaut ist**
- Status je Zeile als reine Funktion `listStatus : BudgetCategory -> ListStatus` (`Overdrawn | Missing of Money | NoStatus`) in `src/Client/Components/Budget/Month.fs`. Überzogen (Verfügbar unter 0) geht vor dem Fehlbetrag. `missingText` liefert nur noch bei `Missing` „fehlt <Betrag>“. `missingAmount` in `src/Shared/Budgeting.fs` ist unverändert (Fehlbetrag-Knopf beim Zuweisen, „Überzogene decken“, Targets anwenden unberührt).
- Filter: `matchesFilter MissingOnly` nutzt `listStatus` (nur `Missing`), `OverdrawnOnly` bleibt Verfügbar unter 0. „Fehlt (n)“ zählt keine überzogenen mehr. Die Übersicht („Im Minus“) und die Leiste Monatserster lesen weiter `filterCount OverdrawnOnly`, unverändert.
- Zeile (`MonthView.fs`): Verfügbar als `Money.availablePill` am PC und am Handy, Test-Id `budget-available` bleibt. „überzogen“ 12 px in `error` (`ListRoles.overdrawn`, Test-Id `budget-overdrawn`) an der Stelle von `fehlt`, mit derselben Kürzungsregel. Handy-Zeile dreizeilig wie bisher, Innenabstand 9 px (`Button.selectableBudgetRow`, `ListRoles.budgetRowPadding`), Höhe 61 bis 83 px.
- Summen: `groupTotals : BudgetGroup -> ListTotals` über alle Kategorien der Gruppe im geladenen Monat, ungerundet, unabhängig von Suche und Filter.
- Einklappen: `Model.CollapsedGroups: Set<string>`, Nachricht `ToggleGroup of name`, `toggleGroup`. `visibleGroups collapsed filter search groups : ListGroup list` (Fold `Unfoldable | FoldOpen | FoldClosed`); mit Suche (`CategoryPicker.isSearching`) oder Filter außer Alle sind alle Gruppen offen und ohne Pfeil. `visibleRows`/`visibleRowsOf` speisen Pfeiltasten, Erste/Letzte Zeile (`Inspector.stepSelection`, `selectRow`) und die Schrittpfeile im Sheet (`View.fs`). `expandGroupOf : Guid -> Model -> Model` steht für budgeting-me13q bereit, heute ohne Aufrufer in der Produktion. `enterPage` und `select` lassen den Zustand stehen.
- Gruppenkopf PC (`desktopGroupHead`): Tabellenzeile 40 px (gemessen), `ListRoles.budgetGroupHead` (`bg-surface-hover`, `border-y border-border-default`), Pfeil und Name als `Button.budgetGroupToggle` mit `aria-expanded`, Name `ListRoles.budgetGroupName` (Inter 600 15 px, Ellipse und `title` über `Truncate.text`), Target leer, Summen `ListRoles.budgetGroupSum` (Mono 600 13 px), Verfügbar mit `pr-2.5`. Die ganze Zeile klappt, der Knopf stoppt die Weitergabe.
- Gruppenkopf Handy (`mobileGroupHead`): `Button.budgetGroupHead` 48 px (gemessen), Seitenrand 16 px, Name 16 px halbfett, Zugewiesen 12 px in 88 px, Verfügbar 13 px in 112 px mit 10 px rechts. Ohne Pfeil ein `div`. Kein `mb-4` mehr.
- Pfeil: ein volles Dreieck „▼“ 11 px (`FontSizes.microPlus`) in `text-secondary` wie die Skizze, zu um 90° nach rechts gedreht, `Transitions.fast`, `motion-reduce:transition-none`.
- Neue Tokens in `src/Client/DesignSystem/Tokens.fs` (`ListRoles.overdrawn`, `budgetGroupHead`, `budgetGroupName`, `budgetGroupNameMobile`, `budgetGroupSum`, `budgetGroupSumSmall`, `budgetRowPadding`), Zähler in `scripts/token-guard-exceptions.json` 14 auf 16 (zwei neue arbiträre Schriftgrößen 15 und 13 px, nur in Tokens.fs). Neue DS-Knöpfe `Button.selectableBudgetRow`, `Button.budgetGroupHead`, `Button.budgetGroupToggle` in `src/Client/DesignSystem/Button.fs` (die View enthält keinen rohen `Html.button`, Wächter in `TargetsApplyClientTests`).
- Styleguide `standards/frontend/styleguide.md`: neuer Punkt „Verfügbar als Pille“ (Wortlaut der Task), „Dichte Zeile am PC“ mit Gruppenkopf 40 px (Handy 48 px), „Dritte Zeile am Handy“ mit Status „überzogen“ oder „fehlt“, der Satz in §2 zu zwei Zuständen trägt „(gilt im Budget nicht mehr, dort „überzogen“, budgeting-c9z7h)“, die Button-Zeile nennt die drei neuen Knöpfe.

**Tests** (`src/Tests/BudgetListTests.fs`, 17 neu, über reine Funktionen und das echte `update`): Status je Zeile, getrennte Filter und Zahlen, Summen (Plus und Minus, leere Gruppe 0, Filter und Suche ändern nichts), Einklappen mit und ohne Suche und Filter samt Rückkehr nach dem Leeren, Auswahl bleibt beim Zuklappen, Pfeil über eine zugeklappte Gruppe und von einer verborgenen Auswahl, Erste/Letzte Zeile, `expandGroupOf`, Zustand beim Monatswechsel und beim Betreten. Gegenprobe: `matchesFilter` auf die alte Regel und den Schritt auf `shownGroups` zurückgedreht, 5 der neuen Tests rot, danach wiederhergestellt. Angepasst in `src/Tests/BudgetPageTests.fs`: „Fehlt (2)“ wird „Fehlt (1)“, `filterCount MissingOnly` 2 wird 1, die erste Zeile unter Fehlt ist Kino statt der überzogenen Essen. Browser-Wächter brauchten keine Änderung (keiner prüft `fehlt` an überzogenen Zeilen oder die Zahl hinter Fehlt; `budget-group` zählt weiter die Handy-Gruppen). Keine neuen Browser-Tests.

**Layout-Sweep** ohne neuen Zustand (63 bleiben): `budget` wartet zusätzlich auf „überzogen“ und die Gruppensumme 13.933,17 €, Kommentare an `budget` und `budget-kopf-minus` nennen budgeting-c9z7h (`scripts/layout-states.mjs`). Die Fixture zeigt schon Pillen in drei Tönen, „überzogen“ (Essen), „fehlt“ (lange Kategorie), den langen Gruppennamen und fünfstellige Summen. `npm run test:sweeps` grün (57 von 57). `./verify.sh`: VERIFY: PASS (dotnet 7338 grün, node 469 grün).

**Vergleich mit der Skizze** (nur Liste): BB-Screenshots
- /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-c9z7h/pc-1440.png (PC 1440 ohne Auswahl)
- /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-c9z7h/handy-390.png
- /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-c9z7h/handy-412.png
- /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-c9z7h/pc-1280-kopf-minus.png (Zeilen wie am Handy neben dem Panel)
neben `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/Main.png` und `Handy.png`. Abweichungen außer den fünf in der Task genannten:
1. Am PC kürzt der Gruppenname in der Spalte Kategorie („Rücklage…“ bei 1440 neben dem Panel), weil die Spalte Target leer bleiben soll und die Pillen die Spalte Verfügbar breiter machen. Die Skizze hat nur kurze Namen. Ellipse und `title` sind da.
2. Am PC rückt der Status bei 1440 neben dem Panel bei langen Namen in die zweite Zeile („überzogen“ unter „Essen“, Zeile 45 px); das ist die bestehende Regel (unter 80 px Rest), in der Skizze steht er daneben, weil dort die Spalte Kategorie breiter ist.
3. Am Handy läuft die Liste jetzt wie die Skizze bis an den Bildschirmrand (`-mx-4 md:mx-0` am Handy-Container), Gruppenkopf und Linien ohne Seitenrand, Text 16 px eingerückt. Vorher lag die Liste 16 px eingerückt. Ab 768 px unverändert in der Spalte.
4. Der Pfeil ist das Textzeichen „▼“ wie in der Skizze, kein Icon aus `Icons` (ein Chevron sah anders aus).
5. Die Pille am Handy ist höher als Zeile 1 (20 px) und ragt wie in der Skizze leicht darüber hinaus; mit „noch nicht in YNAB“ in Zeile 2 berühren sich Pille und Badge fast (Sweep ohne Befund).

**Nachträge zu ADRs (schreibt der Conductor):**

ADR 0049 (`.agentheim/knowledge/decisions/0049-ruhige-listen-farbe-als-signal.md`), ans Ende anhängen, Wortlaut aus der Task:
„## Nachtrag 2026-12-14: Verfügbar im Budget als Pille (budgeting-c9z7h)
In der Budget-Liste zeigt die Spalte Verfügbar ihren Zustand immer als Pille: Geld da in gedämpftem Grün (`success-soft`, getönte Fläche, 1 px Kante), 0 in Grau, Minus in Rot. Im Budget ist „hier liegt Geld“ die Hauptinformation der Zeile, sie stand bisher weiß wie alles andere (Vergleich mit YNAB, Roman 2026-12-14). Eine überzogene Zeile trägt „überzogen“ in Rot statt „fehlt“ in Gelb; „fehlt“ gilt nur ohne Minus. Gruppensummen und die übrigen Spalten bleiben neutral. Andere ruhige Listen sind nicht betroffen.“

ADR 0075 (`.agentheim/knowledge/decisions/0075-farbrollen-gelb-und-neutrale-knoepfe.md`) sieht Rot und Gelb in einer Budget-Zeile vor: Punkt 4 „**Rot und Gelb dürfen in einer Budget-Zeile zusammenstehen.** Das ist eine Ausnahme von "ein Akzent pro Zeile" (ADR 0049 Punkt 1) und gilt nur für die Budget-Seite.“ und im Nachtrag vom 2026-11-08 der Satz „Punkt 4 gilt allgemein: trägt eine Zeile zwei Zustände (Minus und `fehlt`), zeigen beide ihre Farbe.“ Ans Ende anhängen:
„## Nachtrag 2026-12-14: In der Budget-Liste überzogen statt fehlt (budgeting-c9z7h)
Punkt 4 gilt in der Budget-Liste nicht mehr: eine überzogene Kategorie trägt „überzogen“ in Rot neben der roten Pille Verfügbar und kein gelbes „fehlt“, auch wenn ihr Geld zum Target fehlt. „fehlt“ in Gelb steht nur an Kategorien ohne Minus. Der Filter Fehlt zählt damit keine überzogenen mehr, eine Kategorie steht in höchstens einem der Filter Fehlt und Überzogen (Roman 2026-12-14, Skizze „Auge führen“). Für andere Listen gilt Punkt 4 in der Fassung des Nachtrags vom 2026-11-08 weiter.“

**README_DELTA**: `npm run check:readme-delta -- --bc budgeting --delta <datei>` Exit 0, Prüfung 8 für budgeting-me13q (der Satz zu `expandGroupOf` trägt „ohne Aufrufer in der Produktion“), „Ganz nachlesen: keine Einträge“. Keine Handänderungen.

**Für die Prüfliste** (Conductor): (a) Pillen, „überzogen“ und Gruppenkopf am PC 1440 und Handy 412, dazu die beiden [human-eye]-Kriterien (Grün ruhig, Rot und Gelb fallen auf; Gruppenkopf und überfahrene Zeile, beide `bg-hover`, unterscheidbar). (b) Abweichungen 4 und 5 der Task (zugeklappter Kopf, Kopf ohne Pfeil bei Suche; Fehlt ohne überzogene) und hier Punkt 3 (Liste am Handy randlos).
