---
id: budgeting-c9z7h
title: Budget-Liste mit Verfügbar als Pille, „überzogen“ in Rot und Gruppenkopf mit Summen zum Einklappen
status: backlog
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
