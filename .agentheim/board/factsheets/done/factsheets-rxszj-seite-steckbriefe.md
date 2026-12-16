---
id: factsheets-rxszj
title: "Seite Steckbriefe als fünfter Ort „Steckbrief“: Karten nach Kategorie oder nächster Kündigung, Filter nach Art, Sammeltopf, Eingangskorb mit „Keiner nötig“, Panel und BottomSheet zum Lesen, Anlegen, Bearbeiten und Löschen, nach der freigegebenen Skizze"
status: done
type: feature
context: factsheets
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, factsheets-mww7f, factsheets-bzan0, factsheets-aa7y2, design-system-hcexn]
blocks: [factsheets-zpdet]
tags: [steckbrief, frontend, navigation, client, skizze]
related_adrs: [0116, 0115, 0087]
related_research: []
prior_art: [factsheets-bzan0]
---

## Why
Mit dieser Task wird die Übersicht der Steckbriefe benutzbar: Roman sieht seine Verträge als Karten, legt aus dem
Eingangskorb neue an, nimmt Kategorien ohne Vertrag aus dem Korb und liest den nächsten Kündigungstermin ab (Vision,
Revision 2026-12-14). Server und Lesemodell stehen (factsheets-bzan0, factsheets-aa7y2).

## What
**Vorlage ist die freigegebene Skizze** (Roman 2026-12-15): https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW.
Dateien: `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/project/` (`Main.dc.html` PC,
`Handy.dc.html`, `HandyDetail.dc.html`, `HandyBearbeiten.dc.html`, `Navigation.dc.html`, `canvas.json` mit den Notizen).
Screenshots je Ansicht: `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/screenshots/`
(`Main.png` Übersicht, `Main-steckbrief-gewaehlt.png`, `Main-sammeltopf-gewaehlt.png`, `Main-neu-aus-eingangskorb.png`,
`Main-nach-kuendigung.png`, `Handy.png`, `HandyDetail.png`, `HandyBearbeiten.png`, `Navigation.png`). Neu rendern,
auch mit anderem Zustand: `node /private/tmp/claude-501/s/523154514984/scratchpad/render-dc.mjs <project> <ausgabe>
'Main.dc.html|{"sel":"haft"}|name'`.

Jedes sichtbare Element der Skizze ist ein Kriterium. Karte und Sammeltopf kommen als DS-Varianten aus
design-system-hcexn (samt Hover „anheben“).

### Fünfter Ort
- Beschriftung **„Steckbrief“**, Symbol Ausweis (Rechteck mit Kopf und zwei Linien, wie in der Skizze), Route
  `#/steckbriefe`, in Leiste unten (5 Spalten, Beschriftung 12 px wie die übrigen), Rail (10 px) und Seitenleiste,
  als letzter Ort nach Reports. Kein Zähler.
- Was bleibt: der Zähler an der Übersicht, das Zahnrad, am PC die Konten unter den Orten (Artboard Navigation).
- `Types.Place`, `placeOf`, `Navigation` (alle drei Formen), `UrlRouter`. Styleguide §7.4 heißt danach „Fünf Orte und
  Navigation“ und nennt ADR 0116.

### Übersicht (PC, `Main.png`)
- Kopf: „Steckbriefe“ (Überschrift), daneben „N Steckbriefe an M Kategorien, K beendet“, rechts Hauptknopf
  „+ Steckbrief“.
- Filter nach Art als Chips mit Zahl: Alle, Versicherung, Abo, sonstiger Vertrag, frei. Kein Chip mit 0.
- Umschalter „Sortieren: nach Kategorie | nächste Kündigung“ als Segmented. Vorgabe nach Kategorie (Roman
  2026-12-15).
  - Nach Kategorie: Abschnitte je Kategoriegruppe mit Kopf (13 px halbfett, `text-secondary`), Gruppen in der
    Reihenfolge der Budget-Seite.
  - Nach nächster Kündigung: eine Liste, früheste zuerst. Ohne Termin am Ende, gekündigt nach „endet am“.
- Karten in zwei Spalten am PC, eine am Handy. Ein Sammeltopf (Kategorie mit 2 oder mehr Steckbriefen) über die volle
  Breite.
- Beendete unten eingeklappt: „▶ Beendet (N)“, aufgeklappt ruhige Zeilen (Kachel 32 px gedämpft, Anbieter,
  „<Kategorie> · <Art> · beendet“).
- Rechtes Panel (Muster Panel statt Dialog, ADR 0087, Hülle `Detail.panelWith` wie Budget und Kassenbuch).
  Ohne Auswahl:
  - „NÄCHSTE TERMINE“: die drei nächsten Termine (Anbieter, Datum, bald in `warning`), Klick wählt den Steckbrief.
  - „KATEGORIEN OHNE STECKBRIEF“ mit Zahl und dem Satz aus der Skizze. Gruppen einklappbar mit Zahl, je Kategorie
    „Keiner nötig“ (leiser Knopf) und „+ Steckbrief“ (umrandet, Akzent). „+ Steckbrief“ öffnet „Neuer Steckbrief“ mit
    vorbelegter Kategorie. „Keiner nötig“ nimmt die Kategorie aus dem Korb (factsheets-aa7y2).
  - Ausgeblendete Kategorien lassen sich zurückholen: unter dem Korb „Ausgeblendet (N)“, eingeklappt, je Zeile
    „Zurückholen“. **Abweichung:** Die Skizze zeigt das nicht. BB braucht es, weil „Keiner nötig“ sonst nicht
    umkehrbar wäre.

### Steckbrief lesen (`Main-steckbrief-gewaehlt.png`, Handy `HandyDetail.png`)
- Oben „‹ Übersicht“ und ✕. Esc und ein zweiter Klick auf die gewählte Karte wählen ab, wie Budget und Kassenbuch.
- Kachel 48 px, Anbieter (Space Grotesk 18 px), „<Kategorie> · <Art> · <Zustand>“.
- Termin-Block: Kopf („Kündigen bis“, „Gekündigt, endet am“, „Jederzeit kündbar, frühestes Ende“, „Termin“), Datum
  groß (bald in `warning`, am Handy mit getönter Fläche), Zeile darunter („in N Tagen · sonst verlängert bis …“,
  „Periode endet …“).
- Felder als Zweispalter: Betrag („<Betrag> <Rhythmus> · aus dem Target“, im Sammeltopf „gemeinsam für N
  Steckbriefe“), Nummer (Mono), läuft bis, verlängert sich um, Kündigungsfrist, läuft auf, Portal ↗, Kündigen ↗,
  Notiz. Leere Felder zeigen „–“.
- Links öffnen in neuem Tab mit `rel="noopener noreferrer"`. Am Handy Portal und Kündigen als zwei Knöpfe
  nebeneinander.
- Zeilen „Kategorie „<Name>“ im Budget ›“ und „Buchungen der Kategorie ›“ stehen da, die Sprünge baut
  factsheets-zpdet. Bis dahin fehlen die Zeilen. **Abweichung** mit Grund: Sprünge sind Teil von zpdet.
- Fuß: „Bearbeiten“.

### Anlegen und Bearbeiten (Panel, Handy `HandyBearbeiten.png`)
- Felder in dieser Reihenfolge:
  - Art (Segmented 4: Versicherung, Abo, Vertrag, frei)
  - Zustand (Segmented 3)
  - Kategorie (Auswahl, beim Anlegen aus dem Korb vorbelegt)
  - Anbieter
  - Kunden- oder Vertragsnummer
  - läuft bis (DateField)
  - verlängert sich um (Zahl, „Monate“)
  - Kündigungsfrist (Zahl und Segmented Tage, Wochen, Monate)
  - Zeile „Ergibt: <Termin>“, live aus `Shared.Factsheets.deadlineOf` mit dem Berliner Tag
  - Portal-Link, Kündigungslink
  - Notiz (mehrzeilig)
  - läuft auf (Auswahl der Personen und „niemand“)
  - Satz „Betrag und Rhythmus kommen aus dem Target der Kategorie: …“
- PC: Fuß mit „Speichern“ (Hauptknopf), „Abbrechen“, rechts „Löschen“ in `danger`. Handy: Kopf mit „Abbrechen“,
  Titel und „Speichern“, Löschen unten im Formular.
- Löschen fragt nach (Muster des Styleguides für endgültige Aktionen).
- Meldungen der Validierung stehen am Feld, alle auf einmal, die Eingaben bleiben erhalten
  (`.claude/rules/task-ui-vorgaben.md`).
- Zahlenfelder ohne Vorzeichen (`inputmode="numeric"`), Felder 48 px und 16 px am Handy, `enterkeyhint="next"`, der
  Wechsel zwischen zwei Feldern schließt die Tastatur nicht.

### Zustände
- Leer: „Noch kein Steckbrief“ mit dem Satz aus der Skizze, der Eingangskorb ist der Einstieg (Tweak „leer“).
- Laden und Fehler über `RemoteData`, Fehler mit Wiederholen.
- Am Handy (`Handy.png`): Kopf „Steckbriefe“ mit „+“, darunter die Zeile „Kategorien ohne Steckbrief <N> ›“. Sie
  öffnet den Korb als BottomSheet, mit derselben Gliederung wie das Panel. Danach Chips (waagrecht scrollbar),
  Umschalter Sortieren, Karten. Detail und Bearbeiten als BottomSheet.

### Abweichungen von der Skizze, mit Grund
1. „Ausgeblendet (N)“ mit „Zurückholen“ (siehe oben): sonst wäre „Keiner nötig“ eine Einbahnstraße.
2. „NÄCHSTE TERMINE“ streng nach Datum. Die Skizze zeigt Kinoflux (15.01.) nach Stadtwerk (17.01.), das ist ein Fehler
   der Skizze.
3. Der Umschalter Sortieren steht am PC rechts in der Zeile der Chips. In der Skizze bricht er in eine zweite Zeile um,
   das ist ein Platzfehler der Skizze. Reicht der Platz nicht, darf er umbrechen.
4. Die Sprung-Zeilen zu Budget und Buchungen kommen erst mit factsheets-zpdet.
5. Personen in den Einstellungen sind eine eigene Task (factsheets-pqk6h).

## Acceptance criteria
- [ ] Seite neben der Skizze verglichen bei 412 px und am PC, je Screenshot der Skizze ein Screenshot von BB im
      Outcome. Abweichungen nur die fünf genannten.
- [ ] Der fünfte Ort „Steckbrief“ ist in Leiste unten, Rail und Seitenleiste erreichbar, der aktive Ort trägt
      `aria-current="page"`, die vier bisherigen Orte, der Zähler an der Übersicht und das Zahnrad bleiben. Bei 412 px
      ist keine Beschriftung abgeschnitten (Sweep).
- [ ] Sortierung nach Kategorie (Vorgabe) und nach nächster Kündigung. Die Reihenfolge kommt aus einer reinen Funktion
      mit Tests unter .NET (früheste zuerst, ohne Termin am Ende, Gruppenreihenfolge wie Budget).
- [ ] Der Filter nach Art zeigt nur Karten der gewählten Art, ohne Chip mit 0 (reine Funktion, Test unter .NET).
- [ ] Eine Kategorie mit zwei Steckbriefen erscheint als Sammeltopf mit dem Betrag einmal, nicht je Karte.
- [ ] Ein Steckbrief lässt sich aus dem Eingangskorb anlegen, bearbeiten und löschen. Danach zeigt die Übersicht den
      neuen Stand ohne Neuladen. Die Kategorie fehlt im Korb oder steht wieder dort.
- [ ] „Keiner nötig“ nimmt eine Kategorie aus dem Korb, „Zurückholen“ bringt sie zurück.
- [ ] Die Zeile „Ergibt“ zeigt beim Tippen denselben Termin wie das Lesemodell nach dem Speichern (beide aus
      `deadlineOf`, Test unter .NET mit dem Berliner Tag).
- [ ] Ein im Client gewähltes Datum (31.01.) kommt im Rundlauf unverändert in `runs_until` an (Hinweis aus dem
      Review von factsheets-bzan0: `RunsUntil` hat keinen festen `Kind`).
- [ ] Fehler der Validierung stehen am Feld, alle auf einmal, die Eingaben bleiben erhalten.
- [ ] Eingaben mit Touch bei 412 px: Zahlenfelder ohne Vorzeichen, der Feldwechsel schließt die Tastatur nicht.
- [ ] Links mit `rel="noopener noreferrer"` und `target="_blank"`. Ein gespeicherter Link mit `javascript:` kann nicht
      vorkommen (Server lehnt ab), der Client rendert Links trotzdem nur bei `http`/`https`.
- [ ] Browser-Test `[flow:steckbrief]` (in `FLOWS` eingetragen): Anlegen aus dem Eingangskorb bis zur Karte. Die
      Zustände der Seite (Übersicht PC, Panel gewählt, Sheet am Handy) stehen in `scripts/layout-states.mjs` innerhalb
      von `MAX_LAYOUT_STATES`. Die Task nennt, welcher Zustand dafür wegfällt oder warum keiner.
- [ ] Styleguide §7.4 nachgezogen. `guard:classes` und `guard:tokens` grün.
- [ ] Fixtures der Browser-Tests nur mit ausgedachten Anbietern, Nummern und Links. Neue Pflichtfelder aus
      `src/Shared/` im selben Schritt in den Fixtures.
- [ ] `npm run test:sweeps` grün (sichtbare UI-Änderung), `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Die Seite wirkt als Teil von BB und die Karten sind auf einen Blick lesbar. [human-eye]

## Notes
- Freigabe der Skizze: Roman 2026-12-15, mit den Antworten „Steckbrief“ als Name, „Keiner nötig“, kein Zähler,
  Sortierung nach Kategorie mit Umschalter „nächste Kündigung“, Hover „anheben“, und den Punkten der orangen Notiz
  (Portal und Kündigen als Knöpfe am Handy, „läuft“ grau, „gekündigt“ gelb, Betrag nur am Sammeltopf, freier
  Steckbrief ohne Anbieter heißt wie seine Kategorie).
- Die Leiste unten hat mit fünf Orten rund 82 px je Spalte bei 412 px. „Steckbrief“ ist bei 12 px rund 62 px breit.
- Fable.Remoting: neue Pflichtfelder in Records aus `src/Shared/` brechen Fixtures erst zur Laufzeit, im selben
  Schritt mitziehen.
- Nach dem Bau ein Punkt in der Prüfliste je sichtbarer Änderung (Route, Gerät, was zu sehen sein soll).
- Aus dem Review von factsheets-bzan0 (2026-12-15): `RunsUntil` wird im Server nur mit `.Date` normalisiert, ohne
  festen `Kind`. Ein Test, der ein im Client gewähltes Datum (31.01.) als Rundlauf bis in die Spalte `runs_until`
  prüft, fängt eine Verschiebung um einen Tag durch die Zeitzone.
- Aus dem Review-Lauf vom 15.12. (review-frontend zu design-system-hcexn): `Card.factsheetDue` entscheidet heute im DS, ob ein Termin bald ist (30 Tage, „heute“, „in 1 Tag“). Beim Anschluss prüfen, ob die Seite die Tage und den Text aus `factsheets` liefert und die Karte nur färbt, damit die Terminregel nicht an zwei Orten getestet wird.

## Verifier note (iteration 1)

**REASONS**
- Kriterium „Seite neben der Skizze verglichen … Abweichungen nur die genannten“ nicht erfüllt: Bei 1440 px brechen die Filter-Chips in zwei Zeilen um (shots-rxszj/pc-uebersicht.png, steckbriefe-1440.png, pc-neu-aus-eingangskorb.png). Die Skizze zeigt alle fünf Chips in einer Zeile (Main.png, Main.dc.html Zeile 63 bis 68). Abweichung 3 erlaubt nur, dass der Umschalter „Sortieren“ umbricht, nicht die Chips.
- Ursache ist der Umschalter: DS-`Segmented` mit 48 px und 14 px halbfett (src/Client/Components/Factsheets/View.fs:174-186), die Skizze setzt 32 px, 13 px, normale Schrift (Main.dc.html:68). Ebenso Art, Zustand und Fristeinheit im Formular am PC (BB 48 px gegen etwa 34 px) und die Chips (`ChipBar` 12 px halbfett gegen 14 px normal, Main.dc.html:65). CLAUDE.md: ein DS-Baustein ersetzt ein Element der Skizze nur, wenn er gleich aussieht, sonst wird er eine neue DS-Variante.
- Im Eingangskorb ist am PC ohne Auswahl die erste Gruppe aufgeklappt (Skizze: `open: 'Versicherungen'`, Main.dc.html:206 und 242). In BB sind beim Betreten alle Gruppen zu (`OpenInboxGroups = Set.empty` in `initAt`). Diese Abweichung steht nicht in der Task.
- Sonst geprüft und in Ordnung: `./verify.sh` VERIFY: PASS auf dem gemergten Stand, Sweeps 58/58, README-Gate Exit 0, keine Konfliktmarker.

**SUGGESTED_FIX**
Den Umschalter „Sortieren“ am PC in die Zeile der Chips setzen, bei Platzmangel nur ihn umbrechen lassen, nie die Chips. Größen über eine kompakte DS-Variante an die Skizze angleichen: Segmented 32 px, 13 px normal am PC (auch Art, Zustand, Fristeinheit im Formular), Chips 14 px normal; Inventar und /styleguide nachziehen. Beim Betreten die erste Gruppe des Korbs aufklappen wie in der Skizze. Vergleichsbilder neu aufnehmen.

**ITERATION_HINT:** likely-fixable

## Verifier note (iteration 2)

**REASONS**
- Abgleich mit der Skizze weiter nicht erfüllt: Felder, die die Skizze in Mono zeichnet (`class="fld mono"`: Kunden- oder Vertragsnummer, „läuft bis“, „verlängert sich um“, Zahl der Frist; HandyBearbeiten.dc.html:33-38, Main.dc.html:185-189), stehen in BB in Sans (shots-rxszj/handy-bearbeiten.png). View.fs:541, :639, :667 setzen `Fonts.mono`, die ungeschichtete Regel `.input-field` (styles.css:918) überschreibt das; styles.css:948 vermerkt das schon. Die richtige Klasse ist `.input-field.input-mono` (styles.css:975).
- `Segmented.viewCompact Fill` (Art, Zustand, Fristeinheit) zeichnet Trennlinien (`divide-x`, Segmented.fs:267), die Segmente im Formular der Skizze haben keine (Main.dc.html:181-182, 189; `.seg` in HandyBearbeiten.dc.html:30, 38); nur „Sortieren“ hat sie (Main.dc.html:68). Die Formular-Segmente sind in der Skizze 12 px, `viewCompact` setzt 13 px. Der Styleguide-Eintrag beschreibt die Trennlinien für `Fill` falsch.
- Behoben aus Iteration 1: Chips in einer Zeile, „Sortieren“ 32 px/13 px mit Linie, Chips 14 px normal, erste Gruppe offen.

**SUGGESTED_FIX**
Im Formular `input-mono` statt `Fonts.mono` (View.fs:541, :639, :667 und das DateField „läuft bis“), abgesichert durch eine Prüfung der berechneten Schriftfamilie (Layout-Zustand oder Browser-Test). Trennlinien aus `viewCompact Fill` entfernen (für `Fit` behalten), Formular-Segmente 12 px wie in der Skizze, Styleguide-Inventar und /styleguide berichtigen, Vergleichsbilder neu aufnehmen.

**ITERATION_HINT:** likely-fixable

## Verifier note (iteration 3)

**REASONS**
- Abgleich mit der Skizze weiter nicht erfüllt (gemessene Stile bei 1440 px, ver3/probe.mjs):
  - „+ Steckbrief“ im Kopf (View.fs:962-966, `Button.Small`): 28 px, 12 px, Radius 16; Skizze 36 px, 14 px, Radius 8, ohne Glow (Main.dc.html:49). Die Begründung „wie „+ Buchung““ trägt nicht, „+ Buchung“ ist `Button.Primary` in Standardgröße.
  - „+ Steckbrief“ im Eingangskorb (View.fs:219, `rounded-lg` = 16 px): Pille statt Radius 8 (Main.dc.html:137), nicht genannt.
  - Zeile „Ergibt“ (View.fs:700, `Backgrounds.dark`): gleiche Farbe wie das Panel (rgb 17,17,40), ohne Rand unsichtbar; in der Skizze hebt sich die Box #111128 vom Panel #0c0c20 ab. Nicht genannt.
  - Felder am PC 46 px/16 px (Select 44 px/14 px) gegen 38 px/12 px der Skizze (Main.dc.html:18); `Input.Small` (36 px) liegt nahe. Genannt, aber nicht zwingend begründet.
  - Feldlabels am Handy 12 px statt 13 px (HandyBearbeiten.dc.html:16).
- Anerkannt: 48 px Tippflächen am Handy (Styleguide), Satz zu Betrag und Rhythmus nach Task-Wortlaut.
- Behoben aus Iteration 1 und 2: Mono-Felder, `viewCompact Fill`, Fußknöpfe. Gate VERIFY: PASS, Sweeps 58/58, README-Gate Exit 0.

**SUGGESTED_FIX**
„+ Steckbrief“ im Kopf als Variante nach der Skizze (36 px, 14 px halbfett, Radius 8, ohne Glow), im Korb Radius 8, „Ergibt“-Box heller als das Panel, kompakte Felder am PC (nahe 38 px, Schrift ab 14 px als genannte Abweichung vertretbar), Labels 13 px am Handy. Oder Roman übernimmt diese Punkte ausdrücklich als Abweichungen in die Task.

**ITERATION_HINT:** likely-fixable

## Salvage note

Eskaliert nach Iteration 3 (2026-12-15 19:28). Worktree und Branch bleiben: `/Users/romansachse/src/BudgetBuddy/.worktrees/factsheets-rxszj` (`aw/factsheets-rxszj`, enthält `main` mit design-system-n7q3d). Gesicherter Diff gegen `main`: `/Users/romansachse/src/BudgetBuddy/.agentheim/salvage/factsheets-rxszj-escalated-iter3.patch`. Gesicherte Buchführung des Workers (README_DELTA, OUTCOME aus Iteration 3): `/Users/romansachse/src/BudgetBuddy/.agentheim/salvage/factsheets-rxszj-escalated-iter3.bookkeeping.md`.

## Entscheidung Roman nach der Eskalation (2026-12-16)

„Nachbessern“: eine weitere Runde im selben Worktree, die fünf Punkte aus `## Verifier note (iteration 3)` nach der Skizze angleichen (Felder am PC kompakt, Schrift ab 14 px als genannte Abweichung zulässig), danach ein neuer Verifier.

## Verifier note (iteration 4)

**REASONS**
- Box „Ergibt“ am Handy unsichtbar: Iteration 4 setzt `Backgrounds.surface` für beide Breiten (View.fs:705-706), rgb(26,26,54) auf dem BottomSheet mit derselben Farbe (ver4/form-412.png). Vorher stand am Handy `Backgrounds.dark` und hob sich ab. Die Messung des Workers fand die Fläche am Handy nicht.
- Notiz am PC 16 px statt der im OUTCOME behaupteten 14 px: `lg:text-sm` (View.fs:728) verliert gegen die ungeschichtete Regel `.input-field`.
- Wert in „Ergibt“ am PC bei nahem Datum in `attention`, die PC-Skizze schreibt #e8e8f0 (nur die Handy-Skizze #cdb27a). Nicht genannt.
- Behoben aus Iteration 3 (gemessen): beide „+ Steckbrief“, Box am PC, Felder am PC 38 px/14 px, Labels 13/12 px, Mono-Felder, Chips, „Sortieren“. Gate, Sweeps und README-Gate in dieser Runde nicht gelaufen (Abbruch bei Prüfung 1).

**SUGGESTED_FIX**
Box am Handy wieder abgesetzt (etwa `Backgrounds.dark`), am PC `surface` lassen. Notiz am PC wirklich 14 px (Regel `.field-compact .input-field` oder eine Klasse, die `.input-field` schlägt). Farbe des Werts am PC wie die Skizze oder als Abweichung nennen. Danach neu messen, auch die Fläche hinter der Box bei 412 px, und Gate, Sweeps, README-Gate laufen lassen.

**ITERATION_HINT:** likely-fixable

## Entscheidung Roman (2026-12-16, nach Iteration 4)

„Noch eine Runde“: die drei Punkte aus `## Verifier note (iteration 4)` im selben Worktree beheben, danach Verifier mit vollem Gate und Sweeps.

## Merge-conflict note (iteration 5)

Beim Übernehmen von `main` (07a737cf26069872dcb7c027e6a964d1f97ff46e, mit budgeting-hv4t8) in den Branch: Konflikte in `src/Tests/LedgerKeyboardTests.fs` und `standards/frontend/styleguide.md`. Auflösung durch den Worker im selben Worktree, beide Absichten bleiben.

## Outcome

Gebaut ist die Seite Steckbriefe als fünfter Ort „Steckbrief“ nach der freigegebenen Skizze (ADR 0116, Panel statt Dialog nach ADR 0087 Punkt 16). Damit hat der Vertrag `FactsheetApi` seine Aufrufer in der Produktion: Lesemodell, Personen, `saveFactsheet`, `deleteFactsheet`, `markNoFactsheetNeeded`, `unmarkNoFactsheetNeeded`.

- **Fünfter Ort:** `Types.Page.Factsheets`, `Place.FactsheetsPlace`, `placeOf`, `placePage`, Routing `#/steckbriefe` (`src/Client/Types.fs`), `NavPage.Factsheets` mit Beschriftung „Steckbrief“ und Symbol `Icons.idCard` (Rechteck, Kopf, zwei Linien, Pfad aus der Skizze), Leiste unten `grid-cols-5` (`src/Client/DesignSystem/Navigation.fs`), Root-Modell, Laden beim Betreten (`pageLoadCmd`), `isPageReady` (`src/Client/State.fs`, `src/Client/View.fs`). Kein Zähler. Zähler an der Übersicht, Zahnrad und Konten am PC bleiben. Bei 320 px kürzt „Kassenbuch“ in der Leiste unten mit Ellipse und `title` (der Sweep fand das, Invariante 4); bei 412 px passt jede Beschriftung.
- **Logik, rein** (`src/Client/Components/Factsheets/Types.fs`): `sortByDeadline` (früheste zuerst, gekündigte nach „endet am“, ohne Termin am Ende, stabil), `sectionsByCategory` (Gruppen in der Folge des Lesemodells, also von BBs Kategorienliste wie die Budget-Seite), `kindChips` (ohne Chip mit 0, beendete zählen nicht), `blocksOf` (Sammeltopf an der Stelle des ersten Steckbriefs), `nextDeadlines` (drei ab heute, streng nach Datum), `countLine`, `cardDue`, `deadlineBlock`, `safeLink` (nur `http`/`https` mit Host), Formular `FactsheetForm` mit `formToSave` (prüft im Client mit denselben Sätzen wie der Server, alle Fehler auf einmal), `fieldOfError` (jeder Satz des Servers an sein Feld), `formPreview` (Zeile „Ergibt“).
- **Terminregel geteilt:** `Shared.Factsheets.deadlineFor` (Zustand und die Felder der Regel); `deadlineOf` ruft sie für den gespeicherten Steckbrief, `formPreview` für die Eingaben. Die Sätze der Prüfung und ihre Grenzen liegen jetzt in `Shared.Factsheets`, `Server.Validation` verweist mit denselben Namen darauf (Verhalten unverändert).
- **Update** (`src/Client/Components/Factsheets/State.fs`): Ports `FactsheetPorts`, angeschlossen an genau einer Stelle (`update` = `updateWith livePorts`, aufgerufen aus dem Root-`update`). Zweiter Klick auf die gewählte Karte und Esc wählen ab; Speichern, Löschen, „Keiner nötig“ und „Zurückholen“ gehen je nur einmal raus, solange keine Antwort da ist; nach jedem Schreiben liest die Seite das Lesemodell neu, ohne Neuladen des Browsers. Löschen fragt nach (`Modal.confirmDanger` am PC, `BottomSheet.confirmDanger` im Sheet).
- **View** (`src/Client/Components/Factsheets/View.fs`): ab 1024 px Liste und `Detail.panelWith` (ohne Auswahl „Nächste Termine“ und der Korb; gewählt `Detail.quietBackRow` „‹ Übersicht“ mit ✕, Termin-Block, Felder im Zweispalter, Fuß „Bearbeiten“ (`Detail.panelButton`); Formular mit Fuß „Speichern“, „Abbrechen“ (`Detail.panelButton`), rechts „Löschen“ als roter Textknopf), darunter die Zeile „Kategorien ohne Steckbrief N ›“, der Korb als `BottomSheet.view`, Detail und Formular als neues `BottomSheet.withHead`. Karten und Sammeltopf aus `Card.factsheet` und `Card.factsheetGroup`. Ob ein Termin bald ist, entscheidet weiter `Card.factsheetDue`: die Seite liefert Text und Tage (`cardDue`) und fragt für Panel und Detail dieselbe Funktion (`isDueSoon`), die Regel steht an einem Ort. Links mit `target="_blank"` und `rel="noopener noreferrer"`, nur bei `http`/`https`. Zahlenfelder `inputmode="numeric"`, Textfelder `enterkeyhint="next"`, Felder 48 px und 16 px am Handy (DS-Feld), die Einheit der Frist nimmt dem Feld den Fokus nicht (`KeepsFocus`).
- **Neue DS-Variante:** `BottomSheet.withHead` mit `headAction` (`Quiet`, `Lead`), `headTitle`, `headSpacer` (`src/Client/DesignSystem/BottomSheet.fs`), weil der Kopf der Skizze am Handy („‹ Übersicht“ und „Bearbeiten“, „Abbrechen“, Titel und „Speichern“) mit keinem vorhandenen Sheet-Kopf gleich aussieht. Inventar in `standards/frontend/styleguide.md` (Zeile BottomSheet, hinter dem Eintrag `confirm`, geprüft mit `git diff --word-diff`), Demo auf `/styleguide` (Abschnitt 18, „Kopf eines Sheets“).
- **Styleguide §7.4** heißt „Fünf Orte und Navigation“ und nennt ADR 0116; die Zeile Navigation im Inventar sagt „fünf Orte“.
- **Tests unter .NET** (`src/Tests/FactsheetsPageTests.fs`, 25 Fälle): Reihenfolge, Gruppenfolge wie Budget (über das echte `overviewOf` des Servers), Filter und Chips, Sammeltopf, Kopfzeile, nächste Termine, Termin-Texte, Links, Zuordnung jedes Server-Satzes zu seinem Feld, alle Fehler auf einmal mit erhaltenen Eingaben, „Ergibt“ gleich dem Lesemodell nach dem Speichern (fünf Formulare über `FactsheetApi` am Berliner Tag), Update mit Ports (Abwählen, kein Aufruf bei Fehlern, Ablehnung am Feld, Doppeltipp, Löschen mit Rückfrage), Ablauf Anlegen aus dem Korb, Bearbeiten und Löschen sowie „Keiner nötig“ und „Zurückholen“ über `FactsheetApi` auf eigener In-Memory-Datenbank. Gegenprobe mit vier Mutanten (Sortierung ohne Termin zuerst, „Ergibt“ ohne Zustand, ein Satz ohne Feld, Sammeltopf erst ab 3): jeder macht genau den zugehörigen Test rot. Die Tests entstanden jeweils nach der Funktion, deshalb die Gegenprobe statt eines roten Laufs vor dem Code. `RoutingTests` um den fünften Ort erweitert, `LedgerKeyboardTests` kennt die Seite als Nutzer von `PageKeys.OnDocument` (nur mit Auswahl oder Formular, nur Esc).
- **Browser:** `[flow:steckbrief]` in `scripts/steckbriefe.test.mjs` (in `FLOWS`): am Handy mit Touch über die Leiste unten, Korb als Sheet, „+ Steckbrief“ an „Hausrat“, Kategorie vorbelegt, Anbieter und Frist tippen, `inputmode="numeric"`, nach dem Tipp auf „Wochen“ bleibt der Fokus im Fristfeld, speichern, neue Karte in der Übersicht. `[fable]` in `scripts/remoting-roundtrip.test.mjs`: der Tag „31.01.2027“, gelesen wie im Datumsfeld (`DateField.parseGermanDate`, Probe `saveFactsheetRunsUntil` in `src/Client/RemotingProbe.fs`), kommt mit dem Browser in Auckland, Los Angeles und Berlin als `2027-01-31` in `runs_until` an. `scripts/navigation.test.mjs` erwartet fünf Einträge und markiert „Steckbrief“. Fixture `scripts/factsheet-fixture.mjs` mit erfundenen Anbietern, Nummern, Links und den Personen „Erika“ und „Max“; neue Pflichtfelder in `src/Shared` gibt es nicht.
- **Layout-Zustände:** `steckbriefe` (PC Übersicht mit Panel, Korb und „Ausgeblendet“ offen, „Beendet“ offen; Handy Korb als Sheet), `steckbriefe-gewaehlt` (Panel und Sheet gewählt), `steckbriefe-bearbeiten` (Formular mit Fehlern am Feld, Primärknopf erreichbar). `MAX_LAYOUT_STATES` von 63 auf 66 (`scripts/gate-scope.mjs`): kein bestehender Zustand zeigte die Seite, ihr Panel oder ihre Sheets, keiner fiel weg. `/steckbriefe` steht in `KNOWN_ROUTES` von `scripts/screenshot-route.mjs`.
- **Fürs Gate nötig (Iteration 1):** `.claude/rules/skizze-abgleich.md` hatte `paths` als einen Text mit Komma, `scripts/claude-harness-check.test.mjs` war deshalb auf `main` (434e69f2) rot. Die gleiche Korrektur kam mit design-system-n7q3d über `main`, die Datei weicht jetzt nicht mehr von `main` ab.
- **Gate** (Endstand nach dem Merge von `main` mit budgeting-hv4t8): `./verify.sh` endet mit `VERIFY: PASS (dotnet 7605 grün, node 472 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. `npm run test:sweeps`: 58 von 58 grün, darin der Layout-Zustand `steckbriefe-bearbeiten` mit der Prüfung der Mono-Schrift. (Iteration 1: der erste Sweep fand die Leiste unten bei 320 px, behoben.)

**Iteration 2 (Verifier-FAIL):**
- Neue DS-Varianten statt der lauten Bausteine, Werte aus `Main.dc.html` Zeile 63 bis 68 und 181 bis 190: `Segmented.viewCompact` (`Fit`, `Fill`; Rand `border` ohne Innenabstand, Trennlinie, Radius 8 px am PC und 10 px am Handy, 32 px hoch, 13 px normal, aktiv `bg-input` im Akzent, am Handy 48 px) für „Sortieren“ und im Formular für Art, Zustand und Einheit der Frist; `ChipBar.chipCompact` und `ChipBar.compactRow` (Pille mit Rand, 32 px, 14 px normal am PC, 13 px am Handy, Zahl in Mono mit 80 % Deckkraft in derselben Farbe, aktiv 10 % Akzent mit Akzentrand, Zeile ohne Umbruch). Inventar (`standards/frontend/styleguide.md`: Zeile Segmented ergänzt, neue Zeile ChipBar) und `/styleguide` (Abschnitte Segmented und Filterleiste) nachgezogen.
- Am PC stehen die Chips in einer Zeile; der Umschalter steht rechts daneben und bricht bei Platzmangel allein um (`lg:ml-auto`).
- Beim Betreten steht die erste Gruppe des Korbs offen wie in der Skizze (`open: 'Versicherungen'`): `OverviewLoaded` setzt sie beim ersten Lesen nach `Entered`, späteres Nachlesen ändert das Klappen nicht. Neuer Test „Beim Betreten steht die erste Gruppe des Korbs offen …“ (rot ohne die Änderung). Layout-Zustand `steckbriefe`, Flow-Test und Screenshot-Skript klicken die Gruppe nicht mehr auf.
- Vergleichsbilder neu aufgenommen (gleiche Pfade wie oben).

**Iteration 3 (Verifier-FAIL):**
- Mono-Felder: Kunden- oder Vertragsnummer, „verlängert sich um“ und die Zahl der Frist tragen `input-mono` (`.input-field.input-mono`, styles.css), „läuft bis“ steht in einem Rahmen `.field-mono` (neue Regel `.field-mono .input-field` in `src/Client/styles.css`, weil `DateField` keine Klasse annimmt). Berechnete Schrift vorher Inter, jetzt JetBrains Mono. Abgesichert im Layout-Zustand `steckbriefe-bearbeiten`: er liest `getComputedStyle(...).fontFamily` der vier Felder und bricht ohne Mono ab (vorher rot nachgewiesen mit demselben Messskript, `fontFamily=Inter` für alle vier).
- `Segmented.viewCompact Fill` ohne Trennlinie und am PC 12 px (am Handy 13 px); `Fit` behält Trennlinie und 13 px. Inventar und `/styleguide` berichtigt.
- Systematischer Abgleich mit berechneten Stilen (Playwright, `getComputedStyle`, Skript `/private/tmp/claude-501/s/109918918769/scratchpad/css-rxszj.mjs`, Ergebnis `/private/tmp/claude-501/s/109918918769/scratchpad/rxszj/css-after.txt`) für Panel „gewählt“ und Formular am PC (`Main.dc.html`) sowie Detail- und Formular-Sheet am Handy (`HandyDetail.dc.html`, `HandyBearbeiten.dc.html`). Gleich wie die Skizze: Kachel 48 px Radius 12, Name Display 18 px 600, Meta 12 px `#a3a3bd`, Termin-Block (Fläche `#111128`, Rand `#1c1c38`, Radius 12, Innenabstand 14, Datum 18 px am PC und 20 px am Handy, 600, gelb bei bald; am Handy Fläche und Rand gelb getönt), Felder 130 px Spalte, 13 px am PC und 14 px am Handy, Nummer und Daten in Mono, Links im Akzent, Link-Knöpfe am Handy 48 px Radius 10 Rand `#2a2a4a` 15 px; Formular: Labels 12 px `#a3a3bd`, Segmente Rand `#2a2a4a` Radius 8 (Handy 10), aktiv `#16162e` im Akzent, inaktiv `#a3a3bd`, normal, 34 px am PC; Mono-Felder in Mono; Feldfläche `#16162e`, Rand `#6a6c86`, Text `#e8e8f0`; Kopf des Sheets 56 px mit Linie, „Abbrechen“ 15 px `#a3a3bd`, Titel Display 600 15 px, „Speichern“ 15 px 600 im Akzent.
- Dabei gefunden und behoben: „‹ Übersicht“ im Panel war der umrandete Akzent-Knopf `Detail.backRow`, die Skizze zeichnet einen Textknopf 36 px in `#a3a3bd` ohne Rand: neue DS-Variante `Detail.quietBackRow`. Fuß-Knöpfe am PC („Bearbeiten“, „Speichern“, „Abbrechen“) waren DS-Knöpfe halbfett mit Radius 16 und Glow, die Skizze zeichnet 38 px, Radius 8, „Abbrechen“ und „Bearbeiten“ normal mit Rand ohne Fläche: neue DS-Variante `Detail.panelButton` (`PanelLead`, `PanelPlain`). „Löschen“ am PC stand grau (die Farbklasse kam gegen `Ghost` nicht an), jetzt Textknopf in `error` 14 px normal 38 px; „Steckbrief löschen“ am Handy war ein umrandeter Knopf, jetzt Textknopf 48 px, 15 px, `error`, ohne Rand. „Monate“ hinter „verlängert sich um“ am PC 12 px `text-secondary`, am Handy 13 px hell. Zeile „Ergibt“ am PC 12 px mit Radius 8 (Handy 13 px, Radius 10). Notiz 70 px hoch statt 94 (Skizze 64 und 72). Kopf-Knöpfe des Sheets und die Link-Knöpfe in 15 px. Inventar (Zeile Detail, BottomSheet, Segmented) und `/styleguide` nachgezogen.

**Iteration 4 (Verifier-FAIL in Iteration 3, Entscheidung Roman nach der Eskalation am 2026-12-16):**
- „+ Steckbrief“ im Kopf: neuer Ton `Detail.PageHeadLead` von `Detail.panelButton`, gemessen 36 px, 14 px halbfett, Radius 8 px, ohne Glow, Fläche Akzent, Text dunkel.
- „+ Steckbrief“ im Eingangskorb: Radius 8 px (`Radius.tileSmall`), gemessen 32 px, 12 px, Rand `#2a2a4a`, Text im Akzent.
- Zeile „Ergibt“ am PC: Fläche `bg-surface-elevated` (gemessen rgb 26,26,54) auf dem Panel rgb 17,17,40, eine Stufe heller wie Box `#111128` auf Panel `#0c0c20` der Skizze.
- Felder am PC kompakt: `Input.Small` und die neue Klasse `field-compact` am Formular (`src/Client/styles.css`, ab 1024 px Innenabstand 8 × 10 px für `.input-field` und `.select-field`, ohne Layer, weil sonst `.input-field` den Innenabstand überstimmt); gemessen alle Felder und Auswahlen 38 px, 14 px, Innenabstand 8 × 10 px, Radius 8 px. (Die Notiz stand dabei noch in 16 px, behoben in Iteration 5.)
- Labels am Handy 13 px, am PC 12 px: neue DS-Variante `Input.groupForFormLabel` (auch für die Köpfe von Art und Zustand).
- Inventar (`Input`, `Detail`) und `/styleguide` nachgezogen.
- Messung mit `getComputedStyle` und Ausgabe des Tags je Selektor (Skript `/private/tmp/claude-501/s/109918918769/scratchpad/css-rxszj.mjs`, Ergebnis `/private/tmp/claude-501/s/109918918769/scratchpad/rxszj/css-iter4.txt`): jeder Fuß- und Kopfknopf trifft das `<button>` selbst (in Iteration 3 maß der Selektor für die Fußknöpfe den Text darin).

**Iteration 5 (Verifier-FAIL in Iteration 4, Entscheidung Roman 2026-12-16):** gemessen mit `getComputedStyle` bei 1440 und 412 px, samt der ersten nicht durchsichtigen Fläche hinter der Box (Skript `/private/tmp/claude-501/s/109918918769/scratchpad/m5-rxszj.mjs`, Ergebnis `/private/tmp/claude-501/s/109918918769/scratchpad/rxszj/css-iter5.txt`).
- Zeile „Ergibt“ am Handy wieder `bg-surface-card` (gemessen rgb 17,17,40, Radius 10 px, 13 px) auf dem Sheet `.bottom-sheet` (gemessen rgb 26,26,54), hebt sich ab wie in der Handy-Skizze (`#111128` auf `#0c0c20`). Am PC bleibt `bg-surface-elevated` (rgb 26,26,54, Radius 8 px, 12 px) auf dem Panel `aside.list-panel` (rgb 17,17,40).
- Notiz am PC wirklich 14 px (gemessen 14 px, 60 px hoch, Innenabstand 8 × 10 px): `Input.textarea` setzt 16 px als Inline-Stil, das schlug auch die Klasse `lg:text-sm`. Die Regel `.field-compact textarea.input-field` in `src/Client/styles.css` setzt ab 1024 px 14 px mit `!important`, weil nur das gegen einen Inline-Stil hilft. Am Handy bleibt sie 16 px (gemessen).
- Wert in „Ergibt“ am PC immer `text-primary` wie die PC-Skizze (gemessen rgb 232,232,240 bei „kündigen bis“ in 16 Tagen); am Handy bei nahem Termin `attention` wie die Handy-Skizze (gemessen rgb 205,178,122).

**Merge mit `main` (budgeting-hv4t8), Konflikte aufgelöst:**
- `src/Tests/LedgerKeyboardTests.fs`: beide Kommentarzeilen bleiben (Steckbriefe hören nur mit Auswahl oder Formular; die Erklärung zur Überziehung nur bei offenem Popover), die Liste der Nutzer von `PageKeys.OnDocument` enthält `Components/Factsheets/View.fs` und `DesignSystem/Explanation.fs`.
- `standards/frontend/styleguide.md`: Zeile Icons von `main` (`headTool`, budgeting-hv4t8), Zeile Navigation mit „fünf Orte“, die neue Zeile Explanation von `main`, Zeile BottomSheet mit `withHead`; gegen die Merge-Basis geprüft, jede Seite behält ihre Änderung.
- Automatisch zusammengeführt und geprüft: `scripts/layout-states.mjs` hat 66 Zustände, `MAX_LAYOUT_STATES` ist 66 (budgeting-hv4t8 brachte keinen neuen Zustand); `src/Client/styles.css`, `src/Client/Components/Styleguide/View.fs` und `src/Client/DesignSystem/Detail.fs` bauen und bestehen Gate und Sweeps.

**Neben der Skizze verglichen** (BB-Bilder unter `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/`, Skizze unter `/private/tmp/claude-501/s/109918918769/scratchpad/skizze-steckbriefe/screenshots/`; Werte aus `Main.dc.html`, `Handy.dc.html`, `HandyDetail.dc.html`, `HandyBearbeiten.dc.html` gelesen):
- `Main.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/pc-uebersicht.png` und `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/steckbriefe-1440.png`: Kopf „Steckbriefe“ 20 px Display, daneben „8 Steckbriefe an 7 Kategorien, 1 beendet“ 12 px, rechts „+ Steckbrief“; Chips mit Zahl, ohne 0; Umschalter „Sortieren: nach Kategorie | nächste Kündigung“; Abschnitte je Gruppe 13 px halbfett `text-secondary`; zwei Spalten, Sammeltopf über die volle Breite; „Nächste Termine“ und der Korb im Panel mit Satz, Gruppen mit Pfeil und Zahl, „Keiner nötig“ leise, „+ Steckbrief“ umrandet im Akzent; „▶ Beendet (1)“ unten mit ruhiger Zeile.
- `Main-steckbrief-gewaehlt.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/steckbriefe-gewaehlt-1440.png`: „‹ Übersicht“ und ✕, Kachel 48 px, Name 18 px Display, Termin-Block (Kopf, Datum gelb, „in 16 Tagen · sonst verlängert bis …“), Zweispalter 130 px mit Betrag „· aus dem Target“, Nummer und Daten in Mono, Portal ↗ und Kündigen ↗ im Akzent, Notiz, Fuß „Bearbeiten“ als Rahmenknopf.
- `Main-sammeltopf-gewaehlt.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/pc-sammeltopf-gewaehlt.png`: Steckbrief im Topf gewählt, Betrag „gemeinsam für 2 Steckbriefe“.
- `Main-neu-aus-eingangskorb.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/pc-neu-aus-eingangskorb.png`: „Neuer Steckbrief“ mit vorbelegter Kategorie, Felder in der Folge der Task, „Ergibt: noch kein Termin“, Fuß „Speichern“ und „Abbrechen“.
- `Main-nach-kuendigung.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/pc-nach-kuendigung.png`: eine Liste ohne Gruppenköpfe, früheste zuerst.
- `Handy.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/handy-uebersicht.png`: Kopf mit „+“, Zeile „Kategorien ohne Steckbrief 11 ›“ (Zahl gelb), Chips waagrecht scrollbar, Umschalter, Karten in einer Spalte, Leiste unten mit fünf Orten; Korb als Sheet in `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/steckbriefe-412.png`.
- `HandyDetail.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/steckbriefe-gewaehlt-412.png`: Kopf „‹ Übersicht“ und „Bearbeiten“ im Akzent, Termin-Block gelb getönt bei bald, Zeilen mit Linie, Portal und Kündigen als zwei Knöpfe.
- `HandyBearbeiten.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/handy-bearbeiten.png` und `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/steckbriefe-bearbeiten-412.png`: Kopf „Abbrechen“, Titel, „Speichern“, Segmented für Art, Zustand und Einheit, Felder 48 px, Fehler am Feld, „Steckbrief löschen“ unten im Formular.
- `Navigation.png` neben `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/tablet-rail.png` und der Seitenleiste in den PC-Bildern: fünfter Ort mit Ausweis-Symbol, Rail, Zähler und Zahnrad unverändert.
- Leer (Tweak „leer“): `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/pc-leer.png`, `/private/tmp/claude-501/s/109918918769/scratchpad/shots-rxszj/handy-leer.png`.

Abweichungen von der Skizze: die fünf der Task (1 „Ausgeblendet (N)“ mit „Zurückholen“; 2 „Nächste Termine“ streng nach Datum; 3 der Umschalter „Sortieren“ steht rechts in der Zeile der Chips und bricht bei 1440 px mit Panel allein in die Zeile darunter, rechtsbündig, die Chips bleiben in einer Zeile; 4 ohne Sprung-Zeilen bis factsheets-zpdet; 5 Personen in den Einstellungen). Dazu, je mit Grund (aus dem Abgleich der berechneten Stile in Iteration 3):
- Felder am PC 38 px hoch mit Innenabstand 8 × 10 px wie `.fld` der Skizze, aber mit 14 px statt 12 px (die 12 px der Skizze kommen geerbt vom Label `.lbl`; 14 px ausdrücklich freigegeben von Roman am 2026-12-16). Notiz am PC 60 px statt 64 px (zwei Zeilen à 14 px mit 8 px Innenabstand). Felder am Handy DS-Feld 48 px, 16 px, Radius 8 px und Innenabstand 10 × 14 px statt Radius 10 px und 12 px der Handy-Skizze (dasselbe Feld wie in jedem Formular von BB). „läuft bis“ ist `DateField` (am Handy 46 px, Kalender-Knopf daneben), wie die DS-Zuordnung der Skizze sagt.
- Chips, „Sortieren“ und die Segmente im Formular haben am Handy 48 px Trefferfläche statt 40 und 44 px (Mindestmaß des Styleguides, Layout-Invariante).
- Satz „Betrag und Rhythmus kommen aus dem Target der Kategorie: …“ auch am Handy in `text-secondary` und mit dem Wortlaut der Task; die Handy-Skizze schreibt „Kategorie „…“ · Betrag aus dem Target: …“ in `text-muted`.

Vom Worker entschieden, weil Skizze oder Task es offen ließen (Kandidaten für die Prüfliste, Punkt b):
- Beendete Zeilen sind tippbar und öffnen den Steckbrief, damit er sich wieder bearbeiten lässt (in der Skizze ein `div`).
- Nur ein Kündigungstag trägt Tage und kann gelb werden; „endet am“ eines gekündigten Vertrags bleibt grau (wie Glasnetz in der Skizze).
- Zeile unter dem Termin: bald „in N Tagen · sonst verlängert bis …“, sonst „Periode endet …“; gekündigt „danach Steckbrief auf „beendet“ setzen“; jederzeit kündbar „heute plus <Frist> Frist“.
- Steckbriefe einer deaktivierten, in YNAB gelöschten oder nicht gelisteten Kategorie stehen ohne eigenes Merkmal; ohne Kategorie in BBs Liste steht „Kategorie fehlt“. Die Auswahl der Kategorie bietet Korb, ausgeblendete und die Kategorien vorhandener Steckbriefe (aktiv oder in BB deaktiviert).
- Sammeltopf ohne Target zeigt „–“ und „ohne Target, gemeinsam“; ohne Person steht „niemand“.
- Die Zahl im Korb-Eintrag am Handy steht gelb wie in der Skizze, bei 0 grau.

Prüfliste (Punkt a): `#/steckbriefe` am PC 1440 px (Übersicht, Panel gewählt, Formular) und am Handy 412 px (Übersicht, Korb-Sheet, Detail-Sheet, Formular-Sheet), dazu die Leiste unten mit fünf Orten bei 412 px.

README-Gate: `npm run check:readme-delta -- --bc factsheets --delta <delta> --hand <result>` endet mit Exit 0, 3 Handänderungen angewendet, „Ganz nachlesen“: keine Einträge.

Handänderungen:
- ALT: Stand 2026-12-15: Tabellen, Vertrag `FactsheetApi`, Terminregel und Lesemodell gebaut (factsheets-bzan0, „Keiner nötig“ mit factsheets-aa7y2). In der Produktion ruft heute nur die Karte „Personen“ der Einstellungen den Vertrag auf (factsheets-pqk6h): Personen und Lesemodell lesen (das Lesemodell nur für die Zahl der Steckbriefe je Person), Personen anlegen, umbenennen und löschen. Die Seite der Steckbriefe kommt erst mit factsheets-rxszj, bis dahin sind `saveFactsheet`, `deleteFactsheet`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded` ohne Aufrufer in der Produktion.
  NEU: Stand 2026-12-15: Tabellen, Vertrag `FactsheetApi`, Terminregel und Lesemodell gebaut (factsheets-bzan0, „Keiner nötig“ mit factsheets-aa7y2). In der Produktion rufen die Seite Steckbriefe, der fünfte Ort „Steckbrief“ (factsheets-rxszj), und die Karte „Personen“ der Einstellungen (factsheets-pqk6h) den Vertrag auf. Die Sprünge zur Kategorie im Budget und zu ihren Buchungen kommen erst mit factsheets-zpdet.
- ALT: Im Vertrag `FactsheetApi` (factsheets-bzan0 und factsheets-aa7y2): `addPerson`, `renamePerson`, `removePerson`, aufgerufen von der Karte „Personen“ der Einstellungen (factsheets-pqk6h). `saveFactsheet` (anlegen ohne Id oder als Ganzes bearbeiten), `deleteFactsheet`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded` sind ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj.
  NEU: Im Vertrag `FactsheetApi` (factsheets-bzan0 und factsheets-aa7y2): `addPerson`, `renamePerson`, `removePerson`, aufgerufen von der Karte „Personen“ der Einstellungen (factsheets-pqk6h). `saveFactsheet` (anlegen ohne Id oder als Ganzes bearbeiten), `deleteFactsheet`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded`, aufgerufen von der Seite Steckbriefe (factsheets-rxszj).
- ALT: - Steckbriefe einer deaktivierten, in YNAB gelöschten oder nicht mehr gelisteten Kategorie bleiben lesbar und tragen im Lesemodell den Zustand der Kategorie (`AnchorState`; gezeigt erst mit factsheets-rxszj, bis dahin ohne Aufrufer in der Produktion). Wie die Seite sie zeigt, legt die Task der Seite fest.
  NEU: - Steckbriefe einer deaktivierten, in YNAB gelöschten oder nicht mehr gelisteten Kategorie bleiben lesbar und tragen im Lesemodell den Zustand der Kategorie (`AnchorState`). Die Seite Steckbriefe (factsheets-rxszj) zeigt sie ohne eigenes Merkmal wie alle anderen; fehlt die Kategorie in BBs Liste, steht „Kategorie fehlt“. Ob die Seite den Zustand der Kategorie zeigen soll, ist offen.

Kann-Sammlung factsheets: keine neuen Zeilen.
