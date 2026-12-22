---
id: ledger-xk67j
title: "Vermögen gesamt und Verlauf: Summe aller Konten getrennt nach im Budget und außerhalb, Verlauf je Monatsende aus Kontoständen und Depotbeständen"
status: done
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [design-system-001-styleguide, ledger-nwd34]
blocks: []
tags: [vermoegen, net-worth, verlauf, frontend, skizze]
related_adrs: [0117, 0016, 0115]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v, ledger-qj7tk, ledger-k4v9p]
---

## Why
Roman will das Vermögen auf einen Blick und seinen Verlauf über die Zeit (ADR 0117, Fahrplan „Net Worth“).

## What
Lesesicht Vermögen: Summe aller Konten, getrennt nach im Budget und außerhalb, je Konto mit Stand. Verlauf je Monatsende aus Kontoständen (Buchungen) und Depotbeständen (Schnappschüsse).

**Entscheidungen Roman 2026-12-22 (Skizze freigegeben):**
- Zweiter Report unter „Reports“ mit zwei Tabs, kein neuer Ort der Navigation (ADR 0115, Nachtrag 2026-12-22).
- Ein Depot zählt mit dem letzten Kurs aus dem Depotbestand. Die Seitenleiste zeigt weiter den gebuchten Stand, beide können bis zu einem Monat auseinanderliegen.
- Über 24 Monate steht ein Balken je Jahresende statt je Monatsende.
- Neue Tokens `--color-wealth-budget` (#4a63b5) und `--color-wealth-outside` (#a98be0), neue Bausteine `Stats.stackedMonthBars` und `Report.legendTile`.

**Skizze:** `design/skizzen/ledger-xk67j/`
- `vermoegen.html`: zwölf Monate, heute gewählt, Depot ab Juli dabei
- `vermoegen-monat.html`: ein Monat vor dem ersten Depotbestand gewählt
- `vermoegen-anfang.html`: erster Depotbestand im laufenden Monat
- `vermoegen-alles.html`: Zeitraum über 24 Monate, Balken je Jahresende
- `einnahmen-und-ausgaben.html`: der bestehende Report mit neuem Kopf, sonst unverändert

**Rechnung (rein, Stichtag und heute als Parameter):** Stand eines Kontos zu einem Stichtag (Monats- oder Jahresende, im laufenden Zeitraum heute):
- Bankkonto und Bar: Summe der Buchungen bis zum Stichtag.
- Wertpapierkonto: Summe der Positionswerte seiner Papiere aus dem jüngsten Depotbestand bis zum Stichtag, Papiere mit der Marke „neu“ eingeschlossen. Fehlt in einem Monat ein Abruf, gilt der letzte Bestand davor mit seinem Kursdatum.
- Wertpapierkonto vor seinem ersten Depotbestand: Summe der Buchungen. Ist sie 0, gilt das Konto als „noch kein Bestand“. So verschwindet kein Geld, das per Übertrag schon im Konto liegt.

## Acceptance criteria

### Server
- [ ] Ein Endpoint liefert zum Zeitraum je Stichtag Summe, „Im Budget“, „Außerhalb“ und je Konto den Stand oder „noch kein Bestand“, dazu das Kursdatum und den ersten Tag mit Depotbestand. Der Zeitraum wird in `Validation.fs` geprüft (von nicht nach bis, nicht in der Zukunft).
- [ ] Die Rechnung oben ist eine reine Funktion mit Tests: Monatsende, laufender Monat, Bestand fehlt in einem Monat, Konto vor dem ersten Bestand mit und ohne Buchungen, Papier „neu“, Kreditkarte im Minus.
- [ ] Ein Konto ohne Zeile in `ledger_accounts` zählt wie eines im Budget (README **Konto**). Ein geschlossenes Konto erscheint an den Stichtagen, an denen sein Stand nicht 0 ist, sonst nicht. Tests.
- [ ] Kein N+1: die Zahl der Abfragen hängt nicht von der Zahl der Monate oder Konten ab, höchstens von der Zahl der Depots. Test über die Persistenz.
- [ ] Bis zu 24 Monate ein Stichtag je Monat, darüber einer je Jahresende plus heute. Test an der Grenze 24 und 25.

### Kopf beider Reports
- [ ] Titel „Reports“, darunter die Tabs „Einnahmen und Ausgaben“ und „Vermögen“ (`Tabs.bar`). „Vermögen“ hat eine eigene Route (`#/reports/vermoegen`), `#/reports` öffnet weiter „Einnahmen und Ausgaben“; Neuladen und Zurück behalten den Tab. In der Navigation ist an beiden „Reports“ aktiv.
- [ ] „Einnahmen und Ausgaben“ behält unter den Tabs alles: Zeitraum, Kategorien, Gruppen aufklappen, Hinweis, Tabelle, Buchungen in Panel und Sheet.

### Seite „Vermögen“ (Elemente der Skizze)
- [ ] Zeitraum-Zeile mit ‹, Menüknopf und › wie im bestehenden Report, dieselben Optionen, eigener Zeitraum, vorbelegt „Letzte 12 Monate“. Ohne Knopf für Kategorien.
- [ ] Hinweiszeile „Stand je Monatsende, Dezember zeigt heute. Depots zum letzten Kurs des Monats.“ mit dem laufenden Monat; über 24 Monate der Satz zum Jahresende aus `vermoegen-alles.html`. Liegt der laufende Monat nicht im Zeitraum, fällt „… zeigt heute“ weg.
- [ ] Karte oben links: „Heute“ oder „Ende Mai 2026“, darunter die Summe in 28 px, darunter der Satz zum Depot („Vor Jul 2026 ohne Depot.“ oder „Ohne Depot, Bestände gibt es erst ab Jul 2026.“). Ist ein früherer Stichtag gewählt, steht daneben „Heute zeigen“.
- [ ] Beginnt das Depot nicht innerhalb des Zeitraums, steht statt des Satzes die Veränderung der Summe seit dem ersten Stichtag („+4.073,45 € seit Ende Jan“). Beginnt es darin, trägt die Summe keinen Vergleich. Ergänzung zur Skizze, die diesen Fall nicht zeigt.
- [ ] Zwei Kacheln „Im Budget“ und „Außerhalb“ mit Farbfeld, Wert und Veränderung seit dem eigenen ersten Stichtag im Zeitraum (grün, im Minus rot, 0 neutral). Ohne Bestand „–“ und „noch kein Bestand“.
- [ ] Balken je Stichtag, im Budget unten, außerhalb darüber, 2 px Abstand, Skala links ab 0 mit runden Schritten, Beschriftung darunter, laufender Monat mit „läuft“, gewählter Balken auf getönter Spalte und im Akzent. Am Handy steht bei mehr als neun Balken jeder zweite Name, der gewählte immer.
- [ ] Der Beginn der Depotbestände steht als senkrechte Linie mit „Depot ab <Monat Jahr>“, wenn er im Zeitraum liegt.
- [ ] Ein Klick auf einen Balken setzt Summe, Kacheln und Kontenliste auf diesen Stichtag, ohne neue Anfrage. Jeder Balken ist ein Knopf mit `aria-label` (Monat, Summe, im Budget, außerhalb) und `aria-current`; ←→ wechseln den Balken, Enter wählt, nur der gewählte liegt in der Tab-Folge.
- [ ] Kontenliste mit „Im Budget“ und „Außerhalb des Budgets“ samt Summe, je Konto Name und Stand, bei Wertpapierkonten der Kurszeitpunkt. Ab 1280 px rechts neben der Karte, darunter unter ihr. Ein Klick öffnet das Konto im Kassenbuch (`OpenLedgerAccount`).
- [ ] Ist eine Summe negativ, beginnt die Skala unter 0 und das Segment hängt nach unten; der Betrag steht rot. Test der reinen Funktion für die Höhen.
- [ ] Laden: Skeleton an der Stelle von Karte und Liste. Fehler: `ErrorDisplay.cardCompactWith` mit „Erneut laden“. Ohne Konten: `Card.emptyState` wie auf der Übersicht. Nicht in der Skizze, Bausteine wie im bestehenden Report.
- [ ] Tokens und Bausteine stehen im Styleguide (§2, §5) und auf `/styleguide`; §7.4 nennt den zweiten Report.

### Abschluss
- [ ] Skizze je Ansicht freigegeben (Roman, 2026-12-22). [human-eye]
- [ ] `npm run skizze:vergleich -- ledger-xk67j` endet mit Exit 0, Abweichungen nur die genannten. In `einnahmen-und-ausgaben` gilt der Vergleich für den Kopf (`reports-head`).
- [ ] READMEs ledger (Lesesicht Vermögen) und, soweit berührt, budgeting (Reports) nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; danach einmal `npm run test:sweeps` (sichtbare UI-Änderung).

## Notes
- Grundlage: ADR 0117, Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
- `loadDatedAmountsUntil` liefert alle Beträge je Konto in einer Abfrage, `loadDepotSnapshots` alle Bestände eines Depots in zwei (heute nur von Tests gerufen). `getAccountBalancesAtMonthEnds` zählt nur Konten im Budget und liefert nur die Summe.
- Ein Papier, das von „neu“ in ein eigenes Konto wechselt, zählt rückwirkend dort: die Zuordnung ist Zustand ohne Historie. Die Gesamtsumme ändert das nicht.
- `MAX_LAYOUT_STATES` steht bei 66: Zustände für den Vergleich gehören in `vergleich.mjs`; braucht der Sweep einen neuen Zustand, die Zahl vorher prüfen.

## Outcome

Der Report „Vermögen“ ist gebaut und angeschlossen (Tab der Seite Reports, `#/reports/vermoegen`).

- **Server:** reine Rechnung in `src/Server/Ledger/Wealth.fs` (`keyDates`, `wealthView`), Laden in `Ledger.QueryHandlers.getWealthWith` mit `liveWealthPort`, Endpoint `LedgerApi.getWealth`, Prüfung `Validation.validateWealthQuery` (gemeinsamer Kern mit dem Report „Einnahmen und Ausgaben“). Konten, Buchungen und Depots je eine Abfrage, dazu je Depot Zuordnung und Bestände.
- **Client:** `src/Client/Components/Reports/` mit `WealthTypes.fs`, `WealthState.fs`, `WealthView.fs`, gemeinsam `Head.fs` (Titel und Tabs) und `PeriodMenu.fs` (Auswahl des Zeitraums, aus `View.fs` gezogen). Neue Seite `ReportsWealth` in `Types.fs`, Klick auf ein Konto über `OpenLedgerAccount`.
- **DS:** `Stats.stackedMonthBars`, `Report.legendTile`, `Report.changeFigure`, `Report.menuButtonFluid`, `Button.inlineAccentLink`, `PageHeader.topAboveTabs`, `FontSizes.reportTotal`, `WealthTones`, Tokens `--color-wealth-budget` und `--color-wealth-outside`. Eingetragen im Styleguide (§2, §5, §7.4), Beispiele auf `/styleguide` (Stats, Report).
- **Tests:** `src/Tests/LedgerWealthTests.fs` (14, vor der Rechnung mit stummgelegter Logik 11 davon rot gesehen), `src/Tests/WealthClientTests.fs` (23, nach dem Code geschrieben), `scripts/vermoegen.test.mjs` (`[flow:vermoegen]`, `[tastatur]`), dazu Zeilen in Routing-, Negativ- und Retry-Tabelle. Fixture `scripts/wealth-fixture.mjs`.
- **Sweeps:** Zustand `reports-vermoegen` in `scripts/layout-states.mjs` (jetzt 66 von 66), Popover „Vermögen: Zeitraum“ in `scripts/key-invariants.mjs`. Beide einzeln ohne Fund gelaufen, `npm run test:sweeps` nicht.
- **Gate:** VERIFY: PASS (dotnet 6838 grün, node 544 grün, dotnet build, npm run build, guard:classes, guard:tokens grün). Protokoll: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xk67j.gate.log`, danach keine Datei geändert. Es waren drei volle Läufe: Der erste war rot wegen eines Importkreises in der neuen Fixture und wegen `remoting-roundtrip`, der zweite wegen `panel-width-guard`.

**Skizzen-Vergleich:** `npm run skizze:vergleich -- ledger-xk67j` endet mit Exit 1 und 36 Zeilen (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xk67j.vergleich.log`). Die vier Vermögen-Ansichten haben an allen neun Breiten keinen Unterschied. Alle 36 Zeilen stammen aus `einnahmen-und-ausgaben`: `report-unveraendert`, `reports-page`, `sidebar-account`, `sidebar-account-group` „nur in der Skizze“, weil BB dort laut Kriterium nur unter `reports-head` gemessen wird. Der Kopf selbst ist gleich.
Screenshots neben der Skizze (412 und 1440 px) und die Zustände ohne Skizze (`zz-…`: 24 Monate, Minus, Vergleich der Summe, ohne Konten, Fehler, Laden): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xk67j-shots/`.

**Abweichungen von der Skizze:** „Heute zeigen“ nennt in `data-ds` `Button.quietToggle`, hat aber andere Klassen. Die Klassen der Skizze gelten, daraus wurde `Button.inlineAccentLink`. In „Einnahmen und Ausgaben“ bleibt der heutige Abstand zur Tabelle, am Handy 6 px mehr als in der Skizze.

**Selbst entschieden:**
1. Ein Zeitraum über 24 Monate, der nicht bis heute reicht, endet mit seinem letzten Jahresende. Die Monate danach haben keinen Balken (Kriterium „einer je Jahresende plus heute“ wörtlich).
2. „Erster Depotbestand“ eines Kontos ist der erste Bestand mit einem seiner Papiere. So zählt ein neues Budget-Papier bis dahin mit seinen Buchungen, auch wenn das Depot schon Bestände hat.
3. Ein Bestand mit einer Position ohne Wert oder in anderer Währung zählt nicht, es gilt der davor.
4. Vordatierte Buchungen zählen heute noch nicht. Die Seitenleiste zählt sie, das kann ein weiterer Unterschied zu ihr sein.
5. Ein Konto ohne Zeile heißt „Konto ohne Namen“ und steht nur mit Stand ungleich 0.
6. Höchstens 120 Monate, auch bei „Alles“, wie im bestehenden Report.
7. ‹ ist gesperrt, wenn der Zeitraum mit der ersten Buchung beginnt (Skizze `vermoegen-alles`).
8. Über zwölf Balken steht am Handy kein Name direkt neben dem gewählten, sonst überlappen sie. Der Text zur Depot-Linie steht rechts der Linie, wenn sie weit links liegt.
9. Ist der Kurs älter als der Monat des Stichtags, steht „Kurs vom 30.09.“ statt „letzter Kurs im Monat“.
10. Ein Tabwechsel beginnt den Report neu (Zeitraum, Filter), wie jedes Betreten bisher.

**Außerhalb der Task geändert:** `scripts/remoting-roundtrip.test.mjs` schließt seine Kontexte jetzt nach `unrouteAll`. Die Datei wurde rot, wenn beim Schließen noch eine Anfrage lief (`getFactsheetOverview`): vorher in drei von vier Einzelläufen, danach fünfmal grün. Ob das ohne diese Task auch auftritt, habe ich nicht geprüft, das Gate von ledger-p2pgd war grün. `scripts/panel-width-guard.mjs` hat eine Ausnahme mit Grund für `md:w-[340px]` (die zwei Kacheln der Skizze).

**READMEs:** Delta ledger unten, Delta budgeting in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-xk67j.delta-budgeting.iter-1.json`. Beide mit `check:readme-delta` Exit 0, „Ganz nachlesen: keine Einträge“, keine Handänderungen.

Kann-Sammlung ledger: Balken im Report „Vermögen“ sind am Handy bei zwölf Monaten 25 px breit, „Heute zeigen“ hat 44 statt 48 px Trefferhöhe (beides wie die Skizze, Ausnahmen im Zustand `reports-vermoegen`).
Kann-Sammlung ledger: ab 1.000.000 ist die Beschriftung der Skala breiter als ihre Spalte.
Kann-Sammlung ledger: der leere Zustand sagt „Konten erscheinen hier nach dem ersten Spiegeln.“ (Text der Übersicht), den Spiegel gibt es nicht mehr.

**Nachbesserung durch den Conductor:**
- Skizze `einnahmen-und-ausgaben.html`: `data-testid` und `data-ds` an den Hüllen außerhalb des Kopfes entfernt (Klassen, Text und Struktur unverändert). `npm run skizze:vergleich -- ledger-xk67j` endet seitdem mit Exit 0, alle fünf Ansichten, neun Breiten (Lauf des Verifiers). Die 36 Zeilen oben sind damit überholt.
- Nach Verifier-FAIL: README-Satz zur Seitenleiste berichtigt (vordatierte Buchungen, Papiere mit der Marke „neu“); neuer Test „Ein Bestand mit einer Position in fremder Währung zählt nicht, es gilt der davor“, ohne die Währungsprüfung in `Wealth.fs` rot, mit ihr grün.
- Das Gate oben lief vor diesen Änderungen, das volle Gate und die Sweeps folgen auf dem Endstand nach dem Review.

## Verifier note (iteration 1)
**REASONS:** (1) README_DELTA ledger, Eintrag **Vermögen**: „beide können bis zur nächsten **Bewertung** auseinanderliegen“ stimmt nicht, zwei Unterschiede bleiben auch danach (Papiere mit der Marke „neu“, vordatierte Buchungen). (2) Der Währungszweig in `valuedHoldings` hat keinen Test.
**SUGGESTED_FIX:** Satz ersetzen, `check:readme-delta` erneut; einen USD-Fall ergänzen.
**ITERATION_HINT:** likely-fixable

## Nachtrag nach dem Review-Lauf (2026-12-22)
Zwei Entscheidungen Roman, beide gebaut:
- **Überträge nach dem letzten Depotbestand zählen mit** (99358d51), ändert die Rechenregel oben: Ein Wertpapierkonto zählt den jüngsten Bestand bis zum Stichtag plus seine Überträge mit Buchungsdatum danach. Bekannte Grenze: Enthält der Bestand das Papier schon vor dem Buchungsdatum, zählt der Betrag bis zum nächsten Abruf doppelt.
- **Schrittknöpfe am Handy bei mehr als zwölf Balken** (4d1a840b), nicht in der Skizze.
Aus dem Review dazu (ecfdb277): Jahr unter dem ersten Balken und jedem Januar, am Handy der Zeitraum statt „Frei“, „kein Konto“ statt „noch kein Bestand“, wo es kein Konto gibt, „Konto ohne Namen“ nicht klickbar.
