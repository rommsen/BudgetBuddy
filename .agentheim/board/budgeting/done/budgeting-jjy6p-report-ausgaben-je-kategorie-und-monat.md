---
id: budgeting-jjy6p
title: Seite „Reports“ mit dem Report „Ausgaben je Kategorie und Monat“, Einnahmen nach Payee, Gruppen mit Zwischensumme, Durchschnitt und Summe
status: done
type: feature
context: budgeting
created: 2026-12-10
completed:
depends_on: [budgeting-t5ke3]
blocks: [budgeting-rp097]
tags: [report, aktivitaet, etappe-4]
related_adrs: ["0115"]
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: []
---

## Why
Etappe 4 Punkt 6 im Fahrplan (Roman, 2026-12-04): Roman öffnet YNAB heute noch für den Report „Income v Expense“.
Ab dem Termin (2. Februar 2027) gibt es YNAB nicht mehr, BB braucht diesen einen Report selbst. Mehr Reports baut BB
bis zum Termin nicht; die Seite ist aber die Vorlage für spätere Reports (Roman, 2026-12-10).

## What
Eine neue Seite **Reports** (`#/reports`) als vierter Punkt der Navigation nach Übersicht, Kassenbuch und Budget, in
der Seitenleiste am PC und in der unteren Leiste am Handy. Bis zum Termin öffnet sie direkt den Report **Einnahmen und
Ausgaben**; eine Übersicht mit Kacheln kommt erst mit einem zweiten Report. Die Zahlen liefert `getIncomeExpenseReport`
(budgeting-t5ke3). Die Buchungen zu einem Betrag kommen mit budgeting-rp097.

Vorlage ist die von Roman am 2026-12-10 freigegebene Skizze https://claude.ai/artifact/WSsLp9mZvWhuwJ8Y7GZxag,
Board A (PC), C (Handy 412 px) und E (Zeitraum und Kategorien), mit den Änderungen aus der Freigabe (Nullen als „0,00“,
kein CSV-Export). Vorbild für den Aufbau ist YNABs „Income v Expense“ (Screenshot von Roman, echte Daten, nicht im Repo).

## Entscheidungen (Roman, 2026-12-10)
- Ort: eigene Seite „Reports“ in der Navigation, kein Tab im Budget.
- Spalte Durchschnitt, Gruppen mit Zwischensumme, Einnahmen nach Payee mit Netto: ja.
- Kein Kontofilter: es zählen alle Konten im Budget, wie die Aktivität im Budget.
- Ausgaben stehen positiv und ohne Rot. Eine Kategorie mit mehr Erstattung als Ausgabe steht im Minus, gedämpft, ohne Rot.
- Der laufende Monat steht gedämpft als „<Monat> · läuft“ da und zählt nicht in den Durchschnitt.
- Ausreißer: ein voller Monat ab dem 1,5-Fachen des eigenen Ø und mindestens 50 € darüber ist gelb hinterlegt.
- Handy: Tabelle mit fester Kategoriespalte, wischen für ältere Monate.
- Nullen stehen als „0,00“ (gedämpft). Kein CSV-Export.

## Acceptance criteria
Kopf (Board A, PC):
- [ ] Titel „Einnahmen und Ausgaben“ (Display-Schrift wie Seitentitel in BB), darunter eine Zeile: Knopf ‹ „Früherer
      Zeitraum“, Knopf „<Zeitraum> · <Mon Jahr> – <Mon Jahr>“ mit Pfeil nach unten, Knopf › „Späterer Zeitraum“, daneben
      Knopf „Alle Kategorien“ bzw. „<n> Kategorien“ mit Pfeil. Kein Export-Knopf.
- [ ] Darunter gedämpft 12 px: „Beträge in €. Ø über die <n> vollen Monate <Mon> bis <Mon>, <Monat> läuft und zählt
      nicht mit. Gelb: deutlich über dem eigenen Ø.“ Der Satz zum Klick auf einen Betrag kommt erst mit budgeting-rp097.
      Ohne laufenden Monat im Zeitraum entfällt der Teil zum laufenden Monat, ohne vollen Monat der Teil zum Ø.
- [ ] Start beim Betreten: „Letzte 6 Monate“ (der laufende und die fünf davor), alle Kategorien.
- [ ] ‹ verschiebt den Zeitraum um seine Länge nach vorn, der Knopf zeigt dann „Frei · <Mon Jahr> – <Mon Jahr>“;
      › verschiebt zurück und ist gesperrt, solange der Zeitraum den laufenden Monat enthält.

Tabelle (Board A):
- [ ] Spalten: Kategorie, je Monat „<Mon> <Jahr>“ (der laufende als „<Mon> · läuft“ mit leicht getönter Spalte und
      gedämpften Beträgen), dann mit Trennlinie links „Ø <n> Mon.“ und „Summe“. Ohne vollen Monat steht nur „Ø“ und die
      Spalte bleibt leer.
- [ ] Abschnitt „Einnahmen“ (Kopf mit Pfeil, zuklappbar, ohne Farbe): je Payee eine Zeile, darunter „Summe Einnahmen“
      auf getönter Zeile, halbfett.
- [ ] Abschnitt „Ausgaben“ (Kopf mit Pfeil, zuklappbar, ohne Farbe; Abweichung von YNAB: dort rot, in BB heißt Rot
      Fehler und Minus): je Gruppe eine Zeile mit Pfeil und der Zwischensumme halbfett, darunter eingerückt ihre
      Kategorien; Gruppen auf- und zuklappbar; „Ohne Kategorie“ als eigene Zeile, wenn vorhanden (nicht in der Skizze,
      sonst fehlten diese Beträge in den Summen); am Ende „Summe Ausgaben“ auf getönter Zeile, halbfett.
- [ ] Letzte Zeile „Netto“ auf getönter Zeile: je Monat, Ø und Summe; positiv grün mit „+“, negativ rot mit „−“.
- [ ] Beträge in Mono mit gleich breiten Ziffern, rechtsbündig, ohne €-Zeichen, deutsches Format („1.150,00“). Null als
      „0,00“ gedämpft. Ø auf Kategoriezeilen gedämpft. Kategorie mit Netto-Erstattung: „−120,00“ gedämpft, ohne Rot.
- [ ] Ausreißer (aus `getIncomeExpenseReport`): Zelle gelb hinterlegt, Betrag hell-gelb. Nur Ausgabenzeilen
      (Kategorien und „Ohne Kategorie“), Einnahmen nie: Abweichung von Board A (dort Finanzamt Sep gelb), Entscheidung
      Roman 2026-12-10, eine hohe Einnahme ist keine Warnung und Gelb heißt in BB „ansehen“.
- [ ] Am PC sind beim Start alle Abschnitte und Gruppen offen. Kopfzeile und erste Spalte bleiben beim Scrollen stehen.
- [ ] Zeile 34 px, Linien nur waagerecht; Tabelle in einer Karte mit Rand.

Handy 412 px (Board C):
- [ ] Titel 20 px, darunter ‹ [Zeitraum ▾] › in einer Zeile (je 44 px hoch), darunter „Alle Kategorien ▾“ volle Breite,
      darunter gedämpft „<Mon> – <Mon Jahr>, Beträge in €. Nach rechts wischen für ältere Monate.“
- [ ] Tabelle mit fester Kategoriespalte (136 px, Schatten zur Seite), dann Ø, dann die Monate neueste zuerst (der
      laufende zuerst, „· läuft“), am Ende Summe; nach rechts wischen zeigt ältere Monate, die angeschnittene Spalte am
      Rand zeigt, dass mehr kommt. Abweichung von Board C: das Board zeigt nur fünf Monate und keine Summe, gemeint sind
      alle Monate und am Ende die Summe.
- [ ] Beim Start sind Einnahmen und alle Gruppen zu (je eine Zeile mit Summe), aufklappbar per Tipp auf den Pfeil.
- [ ] Zeilen 44 px, Beträge 12 px Mono; „Summe Ausgaben“ und „Netto“ wie am PC.

Zeitraum und Kategorien (Board E):
- [ ] Zeitraum-Menü (PC Popover unter dem Knopf, Handy Sheet): Auswahl „Letzte 3 Monate“, „Letzte 6 Monate“, „Letzte 12
      Monate“, „Dieses Jahr“, „Letztes Jahr“, „Alles“ (ab dem ersten Monat mit Buchung), „Frei“ mit „Von“ und „Bis“ als
      Monatsauswahl; rechts je der Zeitraum gedämpft („Jul – Dez“). Die Vorgaben bleiben relativ und rücken am
      Monatsersten weiter.
- [ ] Kategorien-Menü (PC Popover, Handy Sheet): Suchfeld, „Alle“, „Keine“, „<n> von <m>“, je Gruppe ein Kästchen mit
      Zahl, darunter eingerückt ihre Kategorien; abgewählte grau. Abgewählte Kategorien fehlen in Zeilen und Summen.
- [ ] Der Zustand (Zeitraum, Kategorien, offene Gruppen) gilt, solange die Seite offen ist.

Allgemein:
- [ ] Navigation: „Reports“ als vierter Punkt mit Symbol in Seitenleiste und unterer Leiste, aktiv markiert wie die anderen.
- [ ] Laden mit Skeleton der Tabelle, Fehler mit „Erneut laden“ (Styleguide), späte Antworten nach einem Wechsel des
      Zeitraums gelten nicht (Lade-Nummer).
- [ ] Seite neben der Skizze verglichen (Board A, C, E), Abweichungen nur die genannten, Screenshot-Vergleich im Outcome.
- [ ] Layout-Sweep: Zustände Reports PC und Handy 412 px, Zeitraum-Menü offen; welcher Zustand dafür wegfällt oder
      warum keiner, steht im Outcome. Der Tasten-Sweep erreicht alle Knöpfe und Menüs.

## Notes
- Research (2026-12-10, beide mit Review PASS): `.agentheim/knowledge/research/reports-apps-im-vergleich-2026-12-10.md`
  (Apps, Bedienung, Bausteine) und `.agentheim/knowledge/research/reports-muster-handy-nutzerstimmen-2026-12-10.md`
  (laufender Monat, Ausreißer, Drilldown, Handy, Nutzerstimmen).
- Skizzen-Dateien: `/private/tmp/claude-501/s/261758140715/scratchpad/skizze-jjy6p/project/Main.dc.html`,
  `Handy-Tabelle.dc.html`, `Steuerung.dc.html`; Screenshots je Board (A bis E) liegen unter
  `/private/tmp/claude-501/s/311465107859/scratchpad/skizze-jjy6p/static/` (Kopie der Dateien unter `../project/`).
- Farben der Skizze sind BBs Tokens (Karte, Rand, Text, gedämpft, Akzent, Gelb `attention`, Grün, Rot); Tönungen
  (laufender Monat, Ausreißer, Summenzeilen) kommen aus dem Token-Layer, fehlt einer, wird er dort angelegt.
- Vorlage für spätere Reports: Kopf mit Zeitraum und Kategorien, Tabelle mit Abschnitten und Gruppen als DS-Bausteine
  anlegen, nicht nur in der Seite.
- Vertrag aus budgeting-t5ke3 nach dem Review (01a2aa0d): `ReportMonth.Kind: MonthKind` statt `IsRunning`. „Läuft“ ist
  `CurrentMonth`, volle Monate sind `PastMonth`, künftige Monate zählen weder in den Ø noch als Ausreißer.
- Der Anfangssaldo eines neuen Kontos (Payee „Starting Balance“) steht bewusst als Einnahme-Zeile im Report
  (Roman, 2026-12-10, README budgeting).
- Prüfliste nach dem Bau: Zahlen gegen YNABs „Income v Expense“ für denselben Zeitraum vergleichen (Roman, echte Daten).

## Verifier note (iteration 1)

**REASONS**
- Kriterium „Der Tasten-Sweep erreicht alle Knöpfe und Menüs“ nicht erfüllt: `scripts/key-invariants.mjs` ist nicht erweitert (weder `LISTS` noch `DIALOG_STEPS`), der Tasten-Sweep besucht `/reports` nie. Native `button`/`select` ersetzen das im Kriterium genannte Werkzeug nicht; die Task nennt es nicht als Abweichung.
- Die Lücke verdeckt einen Verstoß gegen Styleguide §7.8 Punkt 6 (Esc schließt das oberste Popover, der Fokus geht auf den Auslöser): nach einem Klick ins Zeitraum- oder Kategorien-Popover lässt Esc den Fokus auf `body` (vom Worker selbst als Kann-Sammlung-Zeile gemeldet). Ursache in `src/Client/Components/Reports/View.fs`: der `escape`-Handler sitzt nur an der Kopfzeile, `FilterPopover.view` wird ohne Fokus-Rückgabe aufgerufen.
- Gate nicht entschieden (Lauf nach dem FAIL in Prüfung 1 abgebrochen; die Zeile „JUnit-Bericht nicht lesbar“ stammt vom Abbruch). Sweeps nicht gelaufen. Alles andere geprüft und in Ordnung (README_DELTA, Rundung, Fixture `FirstBookingMonth`, Skizzenvergleich, FLOWS, `MAX_LAYOUT_STATES`).

**SUGGESTED_FIX**
Die Reports-Popover in den Tasten-Sweep aufnehmen (etwa ein `DIALOG_STEPS`-Eintrag oder eine neue Ebenenform in `scripts/key-invariants.mjs` auf dem Layout-Zustand `reports`): Zeitraum- und Kategorien-Menü bei 1024/1440 öffnen, Esc schließt und der Fokus kehrt auf `report-period` bzw. `report-categories` zurück. Dann die Fokus-Rückgabe in `Components/Reports/View.fs` beheben, bis der Sweep grün ist, die Fokus-Zeile aus der Kann-Sammlung nehmen, `./verify.sh` und `npm run test:sweeps` durchlaufen lassen.

**ITERATION_HINT:** likely-fixable

## Verifier note (iteration 2)

**REASONS**
- `npm run test:sweeps` im Worktree rot (Exit 1): „[layout] Sweep: jeder Zustand hält bei jeder Breite alle Layout-Invarianten“ meldet `reports @ 412 px, Invariante 6: [data-testid="report-table"] th und [data-testid="report-table"] th: überlappen 8 × 36 px`. Einzeln wiederholt, gleiches Ergebnis. Der Sweep-Lauf des Workers (15:30, vor dem Commit der Iteration 2) war grün, 51 von 51; der Befund ist also umgebungs- oder zeitabhängig, aber beim Verifier reproduzierbar. Vermutlich überlappt die feste Kategoriespalte (136 px) der Handy-Tabelle in `src/Client/DesignSystem/Report.fs` die nächste Kopfzelle (Kopfzeile 36 px).
- Alles andere geprüft und in Ordnung: die Gründe aus Iteration 1 sind behoben (T10 im Tasten-Sweep samt Gegenbeweis, Esc-Fokus nach §7.8, Kann-Sammlung-Zeile entfernt, begrenzte Wartezeiten), `./verify.sh` VERIFY: PASS (dotnet 6893, node 458), README-Delta Exit 0.

**SUGGESTED_FIX**
Die Überlappung der beiden Kopfzellen der Handy-Tabelle bei 412 px beheben (Invariante 6, 8 × 36 px), dann `npm run test:sweeps` erneut laufen lassen, bis alles grün ist, und die Sweep-Zahl im OUTCOME mit dem neuen Log nachziehen.

**ITERATION_HINT:** likely-fixable

## Outcome

Die Seite **Reports** (`#/reports`) steht als vierter Ort in Leiste, Rail und Seitenleiste (Balken-Symbol, aktiv
markiert) und zeigt den Report „Einnahmen und Ausgaben“ aus `getIncomeExpenseReport`. ADR 0115 (provisorisch) hält den
vierten Ort fest (Styleguide §7.4 verlangte eine ADR).

Wichtige Dateien:
- `src/Client/Components/Reports/Types.fs`: reine Logik. Zeitraum (`periodRange`, `shiftPeriod`, `canShiftLater`,
  `withFrom`, `withTo`, `monthChoices`, `presetHint`), Sätze (`noteText`, `mobileNoteText`, `monthHeader`,
  `averageHeader`), Kategorienfilter (`withoutCategories`, `figuresOf` rechnet wie `Domain.reportFigures`,
  `selectionCounts`, `categoryButtonText`, `toggleGroup`), Klappen je Gerät (`isOpen`), Töne und Format der Beträge
  (`amountTone`, `amountText` mit „−“ und „+“).
- `src/Client/Components/Reports/State.fs`: Betreten (Letzte 6 Monate, alle Kategorien), Laden mit Nummer, Menüs.
- `src/Client/Components/Reports/View.fs`: Kopf PC und Handy, Popover am PC und Sheet am Handy, Tabelle. Esc schließt
  das offene Menü und gibt den Fokus an seinen Auslöser (Styleguide §7.8 Punkt 6), auch nach einem Klick ins Popover:
  der Kopf hört Esc in der Capture-Phase (`FilterPopover` hält Esc an), das Ziel rechnet `escapeFocusTarget` in
  `Types.fs` (`menuTrigger`: `report-period`, `report-categories`).
- `src/Client/DesignSystem/Report.fs` (neuer DS-Baustein, auf `/styleguide` als „28. Report“, Zeile im Styleguide §5):
  `stepButton`, `menuButton`, `periodOption(s)`, `monthSelect`, `categoryFilter`, `table` (`Wide`/`Narrow`).
- Token-Layer: `Tokens.ReportTones`, `FontSizes.reportSection` und `compactFromMd`, in `styles.css`
  `--color-surface-report-running|total|total-running|outlier`, `--color-attention-soft`, `--shadow-sticky-column`;
  Kontrastwächter um die Ausreißer-Fläche erweitert (`scripts/contrast-guard.test.mjs`).
- Server: `IncomeExpenseReport.FirstBookingMonth` (Shared), `IncomeExpenseInputs.FirstBooking`, Port
  `IncomeExpensePort.FirstEntryDate` = `Ledger.Persistence.loadFirstEntryDate` (Strukturwächter samt Gegenbeweis
  erweitert, Handler-Test prüft den Monat aus dem Port). Kein neuer Endpoint, daher keine neue Zeile in der
  Negativtabelle.

Tests: `src/Tests/ReportsClientTests.fs` (31 Fälle, darunter `escapeFocusTarget`: Vorgaben, Monatserster, ‹ ›, Von/Bis mit 120-Monats-Grenze,
Hinweise im Menü, Satzvarianten, Spaltenköpfe, Betragsformat und Töne, Filter samt Gruppensumme, Summe der Ausgaben und
Netto, Rundung gleich Server, Klappen je Gerät, späte Antworten in beiden Reihenfolgen, Erneut laden, Zustand bleibt bis
zum Verlassen); `scripts/reports.test.mjs` `[flow:report]` (neue Zeile in `FLOWS`); `scripts/navigation.test.mjs` auf
vier Orte; `RoutingTests` mit Route und Ort. Iteration 3: `./verify.sh` VERIFY: PASS (Log
`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-iter3-verify.log`), `npm run test:sweeps` 51 grün, 0 rot (Log
`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-iter3-sweeps.log`), der Layout-Sweep allein dreimal grün
(`jjy6p-iter3-layout-1.log` bis `-3.log` im selben Verzeichnis).

Layout-Sweep: neuer Zustand `reports` (Handy 412: Tabelle mit fester Spalte und aufgeklappter Gruppe; PC 1440: offenes
Zeitraum-Menü über der Tabelle). Dafür fiel kein Zustand weg: die neue Seite zeigte kein Zustand; `MAX_LAYOUT_STATES`
von 61 auf 62 (Kommentar in `scripts/gate-scope.mjs`). Das Handy-Sheet des Zeitraums misst der Sweep nicht eigens
(gemeinsames `BottomSheet`, in anderen Zuständen gemessen). Tasten-Sweep (Iteration 2, nach Verifier-FAIL): neue Invariante T10 in `scripts/key-invariants.mjs` (`POPOVERS`,
Läufer `runPopover`) auf dem Layout-Zustand `reports`: Zeitraum- und Kategorien-Menü bei 1024 und 1440 px, je mit der
Tastatur geöffnet (Fokus auf dem Auslöser, Enter) und mit der Maus samt Klick hinein; geprüft: Auslöser per Tab
erreichbar, Esc schließt, Fokus danach auf `report-period` bzw. `report-categories`. Jeder Warte- und Bedienschritt ist
begrenzt (10 s je Schritt, 60 s je Lauf, Fehler mit Ort statt Hängen). Ein erster Lauf über `run-guards` mit
`--test-name-pattern` blieb ohne Ausgabe hängen und wurde vom Conductor beendet; die Ursache ist nicht belegt, die
Schranken sorgen dafür, dass ein Hänger künftig als Fehler endet. In
`scripts/key-invariants.test.mjs` der Test „[tastatur] Popover im Kopf …“ und der Gegenbeweis T10 (ein Esc, das den
Fokus fallen lässt, und eines, das niemand hört, werden je Popover gemeldet). Regressionsbeleg: mit dem alten
Esc-Handler aus Iteration 1 meldet T10 bei beiden Menüs und beiden Breiten „Klick hinein: nach Esc steht der Fokus
nicht auf dem Auslöser, sondern auf BODY“ (Log
`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-keysweep-before-fix.log`), mit dem Fix ist er grün
(`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-keysweep.log`).

Iteration 3 (Verifier-FAIL, Invariante 6 bei `reports` @ 412 px, „th und th überlappen 8 × 36 px“): Ursache war die
Handy-Tabelle (`Report.table Narrow`) mit festen Spaltenköpfen (`sticky top-0`) neben der festen ersten Spalte
(`sticky left-0`). Der Zustand tippt auf den Pfeil der Gruppe „Freizeit“; Playwright rollt den Knopf dabei ins Bild, und
der Wischbereich stand danach 8 px seitlich verschoben. Dann liegt die feste Ecke „Kategorie“ (0 bis 136 px) über dem
festen Kopf „Ø 5 Mon.“ (128 bis 214 px): zwei feste Köpfe überlappen. Warum der Lauf um 15:30 nicht rollte, ist nicht belegt
(vermutlich Zeitpunkt oder Schrift); der Fix hängt davon nicht ab. Web-Schriften musste ich zum Nachstellen nicht
sperren, der Befund kam schon im normalen Lauf. Nachgestellt mit `runState` aus `scripts/layout-invariants.mjs`
für `reports` @ 412 (Skript `/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-layout.mjs`): ohne Zutun rot mit
genau dem Befund (scrollLeft nach dem Öffnen 8 px), mit seitlich ganz gerolltem Wischbereich rot mit 66 und 70 px
(`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-iter3-repro.log`). Behebung in
`src/Client/DesignSystem/Report.fs`: am Handy sind die Spaltenköpfe nicht mehr fest (die Tabelle scrollt dort nur
seitlich, ein fester Kopf brachte nichts), die Ecke bleibt nur links fest; am PC bleiben Kopf und erste Spalte fest wie
verlangt. Damit gibt es am Handy keine zwei festen Köpfe mehr, die sich bei irgendeiner Wischposition überlappen
können. Nach dem Fix ist derselbe Lauf grün, auch mit ganz gerolltem Wischbereich für Invariante 6
(`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-iter3-afterfix.log`; Invariante 8 meldet dort nur den
Kopf „Ø“, der links unter der festen Spalte aus dem Bild gerollt ist, eine Lage, die der Sweep nicht herstellt).

Skizzenvergleich (Screenshots mit Skizzen-Zahlen über `scripts/report-fixture.mjs`):
`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-shots/pc-1440.png` neben Board A (`Main.png`),
`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-shots/handy-412.png` neben Board C (`Handy-Tabelle.png`),
`/private/tmp/claude-501/s/311465107859/scratchpad/jjy6p-shots/pc-zeitraum.png`, `pc-kategorien.png` und
`handy-zeitraum.png` (gleiches Verzeichnis) neben Board E (`Steuerung.png`). Tabelle, Zahlen, Töne, laufende Spalte,
Ø-Linie, Summen- und Netto-Zeilen, Popover-Inhalte stimmen überein. Abweichungen:
- Die in der Task genannten: Nullen „0,00“, kein Export, kein Satz zum Klick (rp097), „Ohne Kategorie“-Zeile, Ausgaben
  ohne Rot, Handy mit allen Monaten und Summe, Finanzamt (Einnahme) nicht gelb.
- Knöpfe im Kopf mit Rand `border-strong` statt `#1c1c38`: ADR 0087 Punkt 5 (Rand, der ein Bedienelement erkennbar
  macht, 3:1).
- Handy: Knöpfe und Tabellenzeilen 48 px statt 44 px (Trefferfläche 48 px, Styleguide §4, Sweep-Invariante 2).
- Titel 20 px (`PageHeader.top`, Seitentitel in BB) statt 22 px am PC.
- Seitenleiste ist BBs eigene (Marke, Symbole, Konten), die Skizze zeigt eine vereinfachte.
- Die Kategorien-Liste im Menü zeigt unter jeder Gruppe alle Kategorien; die Skizze zeigt unter Alltag nur eine
  (offenbar ein Ausschnitt).

Entscheidungen, die Skizze und Task offen ließen (für die Prüfliste):
- „Dieses Jahr“ endet mit dem laufenden Monat (vorher offen, nachher Jan bis heute): künftige Monate wären leere Spalten.
- „Alles“ nimmt höchstens die letzten 120 Monate (Grenze des Reports), ohne bekannte erste Buchung nur den laufenden Monat.
- Der Knopf zeigt den Zeitraum kurz „Jul – Dez 2026“ wie die Skizze, über den Jahreswechsel „Nov 2025 – Feb 2026“
  (Task schrieb „<Mon Jahr> – <Mon Jahr>“).
- › verschiebt nie über den laufenden Monat hinaus; nach ‹ und › bleibt der Zeitraum „Frei“, auch wenn er wieder einer
  Vorgabe gleicht.
- „Von“ und „Bis“ stehen immer unter „Frei“ (wie Board E) und machen den Zeitraum frei; „Bis“ vor „Von“ zieht das
  andere Feld mit.
- Ohne vollen Monat entfällt auch „Gelb: deutlich über dem eigenen Ø.“ (ohne Ø kein Ausreißer); bei genau einem vollen
  Monat heißt es „Ø über den vollen Monat Nov“.
- Ein zugeklappter Abschnitt zeigt seine Summe in der Kopfzeile und keine eigene Summenzeile (Board C zeigt so
  „Einnahmen“); am PC gilt dasselbe.
- Der Kategorienfilter wirkt sofort ohne „Übernehmen“ (Board E hat keinen Knopf); abgewählte Kategorien bleiben beim
  Wechsel des Zeitraums abgewählt, beim Betreten beginnt alles neu.
- Laufender und künftiger Monat in Summen- und Gruppenzeilen gedämpft wie in der Skizze.

Kann-Sammlung budgeting (Zeilen, keine eigenen Tickets):
- Nach ‹/› wieder zur Vorgabe zurückfinden, wenn der Zeitraum ihr gleicht.
- Beim Wechsel des Zeitraums zeigt die Seite das Skeleton statt der alten Tabelle (kurzer Sprung).
