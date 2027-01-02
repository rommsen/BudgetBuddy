---
id: budgeting-s0shb
title: "Report „Ausgabenentwicklung“ auf der Seite Reports: wofür mehr und wofür weniger ausgegeben wurde als in denselben Monaten davor, mit Ursache und Sprung zu den Buchungen"
status: done
type: feature
context: budgeting
created: 2026-12-26
completed:
depends_on: [design-system-001-styleguide, budgeting-cjv3s]
blocks: []
tags: [report, vergleich, frontend, skizze]
related_adrs: ["0115"]
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: [budgeting-jjy6p, budgeting-rp097, ledger-xk67j]
---

## Why
Roman will sehen, was teurer geworden ist und woran es liegt, ohne zwei Zeiträume von Hand zu vergleichen (2026-12-26).

## What
Ein dritter Report auf der Seite Reports mit den Zahlen aus budgeting-cjv3s. Oben die Veränderung der gesamten Ausgaben, darunter
„Mehr ausgegeben“ und „Weniger ausgegeben“, je Kategorie eine Zeile mit Differenz und Ursache in Worten. Eine Zeile öffnet
Einzelheiten und führt zu den Buchungen.

**Entscheidungen Roman 2026-12-26:**
- Freier Zeitraum über das Zeitraum-Menü der anderen Reports, verglichen mit denselben Monaten davor.
- Beide Richtungen.
- Ein einzelner großer Kauf zählt mit und wird benannt, kein eigener Abschnitt.
- Name „Ausgabenentwicklung“ (Romans Richtung „Kostenentwicklung oder Ausgabenentwicklung“; BB sagt überall Ausgaben).
- Drei Tabs, auch am Handy. Kein Kategorienfilter.
- Mehr ausgegeben gelb, weniger ausgegeben grün, in Balken und Beträgen. Die Gesamtsumme bleibt neutral.

## Acceptance criteria
Vorlage ist die Skizze unter `design/skizzen/budgeting-s0shb/`: `entwicklung.html` (Liste), `entwicklung-kategorie.html` (Panel
und Sheet), `entwicklung-zeitraum.html` (Menü), `entwicklung-leer.html` (ohne Vergleich).

Kopf:
- [ ] Drei Tabs „Einnahmen und Ausgaben“, „Vermögen“, „Ausgabenentwicklung“, auf allen drei Reports gleich. Am PC stehen die Namen
      in einer Zeile (Breite 560 px), bei 412 px bricht der dritte mit weichem Trennstrich zu „Ausgaben-entwicklung“ um.

Zeitraum:
- [ ] Eigene Route `#/reports/ausgabenentwicklung`; `#/reports` öffnet weiter „Einnahmen und Ausgaben“, Neuladen und
      Zurück behalten den Report.
- [ ] Zeitraum-Zeile mit ‹, Menüknopf und › wie in den anderen Reports, vorbelegt „Letzte 12 Monate“.
- [ ] Der laufende Monat zählt nie mit: „Letzte 3/6/12 Monate“ sind die letzten vollen Monate, „Dieses Jahr“ endet mit dem
      letzten vollen Monat und fehlt im Januar, „Frei“ geht bis zum letzten vollen Monat und höchstens 60 Monate. „Alles“ fehlt,
      weil es dazu keinen Vergleich gibt.
- [ ] Unter dem Kopf stehen beide Zeiträume ausgeschrieben, etwa „Dez 2025 – Nov 2026 gegen Dez 2024 – Nov 2025“, und dass der
      laufende Monat nicht zählt.
- [ ] Beginnt das Kassenbuch erst im Vergleichszeitraum, steht dort, ab welchem Monat es Buchungen gibt. Liegt der ganze
      Vergleichszeitraum davor, steht statt der Listen ein leerer Zustand mit dem Grund.

Liste:
- [ ] Karte „Ausgaben insgesamt“: Differenz groß mit Vorzeichen und neutral, darunter „<n> % mehr als im Zeitraum davor“ oder
      „weniger“, daneben die Kacheln „Davor“ und „Jetzt“. Liegt die Summe davor nicht über 0, entfällt die Zeile mit Prozent.
- [ ] „Mehr ausgegeben“ und „Weniger ausgegeben“, je mit Summe, die größte Differenz zuerst. Beide Summen ergeben zusammen die
      Differenz oben. Kategorien mit Differenz 0 fehlen.
- [ ] Je Abschnitt zuerst zehn Zeilen, darunter „<n> weitere zeigen“. Die Summe des Abschnitts zählt immer alle.
- [ ] Je Zeile Kategorie, Gruppe, Differenz mit Vorzeichen und die Ursache in Worten, für jede Regel aus budgeting-cjv3s ein Text:
      neu, weggefallen, vor allem eine Buchung (mit Betrag), öfter oder seltener, mehr oder weniger je Buchung, beides,
      weniger oder mehr erstattet. Ohne Ursache stehen nur Anzahl und Ø.
- [ ] Ab 768 px steht in der Zeile ein Balken, in beiden Abschnitten im selben Maßstab (größte Differenz = volle Breite) und davor
      die Gruppe. Darunter nur Name, Ursache und Betrag.
- [ ] Mehr ausgegeben: Balken `bg-attention`, Beträge `text-attention-soft`. Weniger ausgegeben: `bg-success-soft` und
      `text-success-soft`. Der Styleguide (§2) nennt beide Bedeutungen für diesen Report. Kein Rot.

Einzelheiten:
- [ ] Ein Klick auf eine Zeile öffnet ab 1280 px das Panel, darunter das Sheet; die Zeile ist markiert. Oben Gruppe, Name und
      Differenz, dann die Tabelle „Davor“ und „Jetzt“ mit Summe, Buchungen, Ø je Buchung und, wenn es welche gibt, „Erstattet“.
      „Ohne Kategorie“ zeigt nur die Summe.
- [ ] Block „Woraus sich der Unterschied ergibt“ mit den Teilen der Zerlegung in Euro, wenn die Lesesicht sie liefert; Teile mit 0
      fehlen.
- [ ] „Je Monat“: je Monat des Zeitraums eine Zeile mit zwei Balken und beiden Beträgen, Davor in `bg-report-bar`, Jetzt in
      `bg-text-secondary`. Ein Monat mit Netto-Erstattung hat keinen Balken und einen Betrag im Minus.
- [ ] Zwei Sprünge ins Kassenbuch, einer je Zeitraum, mit genau dem Filter Kategorie und Zeitraum (`PresetFilters`); „Ohne
      Kategorie“ mit dem Chip. Zurück führt auf den Report.
- [ ] Bei „vor allem eine Buchung“ steht „Die große Buchung“ mit Tag, Payee („ohne Payee“, wenn er fehlt) und Betrag da, ein Klick
      öffnet sie im Kassenbuch.

Abschluss:
- [ ] Laden, Fehler mit „Erneut laden“ und leerer Zustand wie in den anderen Reports. Eine späte Antwort eines älteren Zeitraums
      gilt nicht.
- [ ] Per Tastatur bedienbar wie die anderen Reports, Esc schließt Panel, Sheet und Menü mit Fokus zurück auf den Auslöser.
- [ ] `npm run skizze:vergleich -- budgeting-s0shb` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Styleguide §7.4, ADR 0115 (Nachtrag) und README budgeting nennen den dritten Report.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`, danach einmal `npm run test:sweeps`.

## Notes
- Skizze: Roman hat Name, Tabs, Filter und Farben am 2026-12-26 an der Skizze entschieden.
- Das Ø-Zeichen und „Buchungen“ statt „Käufe“, weil auch Beiträge und Abschläge darunter fallen.
- Zustände der Skizze, die sie nicht zeigt: Laden, Fehler und das Kassenbuch, das mitten im Vergleichszeitraum beginnt.
- `MAX_LAYOUT_STATES` vor einem neuen Zustand prüfen; Zustände für den Vergleich gehören in `vergleich.mjs`.
- Skizze und Fixtures nur mit erfundenen Zahlen.

## Outcome

Der Report „Ausgabenentwicklung“ ist gebaut und angeschlossen: dritter Tab der Seite Reports, Route `#/reports/ausgabenentwicklung`, Zahlen aus `getSpendingTrendReport`.

- **Client:** `src/Client/Components/Reports/TrendTypes.fs` (rein: Zeitraum, Abschnitte, Ursachen, Einzelheiten, Filter), `TrendState.fs`, `TrendView.fs`. `PeriodMenu.fs` bekommt die Auswahl als `PeriodOptions` und hat die gemeinsame Zeitraum-Zeile `row` (auch „Vermögen“). Sprünge in `src/Client/State.fs`.
- **DS:** `Report.figureTilesBeside`, `trendHead`, `trendAmount`, `drillEntryFluid`, `ledgerLinkFluid`, `Card.emptyStatePlain`, `Detail.panelWithAppSurface`, `TrendTones`, `FontSizes.rowFigure`, `compactFromXl`. `Tabs.bar` gibt dem Screenreader einen Namen ohne weichen Trennstrich. Styleguide §2, §4, §5, §7.4, §7.6 nachgezogen, die Report-Bausteine stehen auf `/styleguide`.
- **Gate:** `VERIFY: PASS` (dotnet 7670, node 595). Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-s0shb.gate.log`, danach keine Datei geändert.

**Kriterien und Belege** (.NET: `src/Tests/TrendClientTests.fs`, Browser: `scripts/ausgabenentwicklung.test.mjs`)
- Drei Tabs, 560 px, Umbruch bei 412 px: Skizzen-Vergleich `reports-head`, Screenshots `liste-*`, `zz-tab-*`.
- Route, Neuladen, Zurück: `RoutingTests.fs`, `[flow:ausgabenentwicklung]`.
- Zeitraum-Zeile, Vorgaben, Januar, „Frei“ bis 60 Monate, kein „Alles“, ‹ und ›: Liste „Zeitraum“ (Vergleichszeitraum und Obergrenze gegen den Server geprüft; die anderen Reports: „Das Menü von „Einnahmen und Ausgaben“ und „Vermögen“ behält …“).
- Beide Zeiträume im Satz, Beginn des Kassenbuchs, leerer Zustand, Prozent: Liste „Kopf und Summe“.
- Abschnitte, Summen, zehn Zeilen, Maßstab der Balken: Liste „Abschnitte“. Balken erst ab 768 px und Farben: Skizzen-Vergleich, Screenshots.
- Ursache in Worten je Regel: Liste „Ursachen in Worten“ (19 Fälle).
- Panel ab 1280 px, Sheet darunter, Tabelle, Zerlegung, große Buchung, je Monat: Liste „Einzelheiten“, Skizzen-Vergleich an neun Breiten.
- Beide Sprünge mit genauem Filter, „Ohne Kategorie“ mit Chip, große Buchung öffnen: Liste „Zustand“ (über `State.update`), der Rückweg im Flow-Test.
- Laden, Fehler, späte Antwort: Liste „Zustand“, Screenshots `zz-laden-*`, `zz-fehler-*`.
- Esc und Fokus: `[fokus]`-Tests für Sheet (1100 und 412 px) und Menü. Das Panel prüft nur der Tasten-Sweep (`POPOVERS`, zwei neue Einträge), einzeln ohne Fund gelaufen.
- Styleguide §7.4: gebaut. ADR 0115: der Nachtrag liegt unter `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-s0shb.adr-0115-nachtrag.md` und muss noch eingetragen werden.
- **Offen:** `npm run test:sweeps` (macht der Conductor). Einzeln gelaufen und ohne Fund: die drei `reports*`-Zustände des Layout-Sweeps (11 Läufe) und die sechs Report-Popover.

**Zu den Tests:** Sie entstanden nach dem Code, nicht vorher. Zur Gegenprobe liefen 14 Änderungen an `TrendTypes.fs` und `TrendState.fs` zusammen in einem Lauf: 16 Tests rot. Welche Änderung welchen Test rot macht, ist nicht einzeln belegt.

**Skizzen-Vergleich:** Exit 1 mit 27 Zeilen (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-s0shb.vergleich.log`). `entwicklung`, `entwicklung-kategorie` und `entwicklung-leer` ohne Unterschied. Alle Zeilen stammen aus `entwicklung-zeitraum`, je neun Breiten: `report-period-options` nur in BB, bei `report-period-from` und `report-period-to` fehlt `w-full`. Grund: das Menü ist laut Task das der anderen Reports, die sich nicht ändern dürfen; es sieht gleich aus.
`vergleich.mjs` misst nur die Seite und das offene Sheet. Navigation, Buddy und das geschlossene Sheet verlieren vorher ihre `data-testid`, weil die Skizze dort keine trägt.

**Weitere Abweichungen von der Skizze**
1. Auf der gewählten Zeile steht die Gruppe in `text-secondary` statt `text-muted`: der Kontrast war 4,44 zu 1, der Sweep verlangt 4,5. Seit a6ab3427 entfallen: Die gewählte Zeile trägt `ListRoles.selectedRow` (Roman, 2026-12-27), auf der blasseren Fläche reicht `text-muted`.
2. Der Fokusring um Zeilen und „weitere zeigen“ liegt innen, die Karte schnitt ihn sonst ab (`styles.css`).

**Selbst entschieden**
1. Einzelheiten schließen (×, Tipp daneben, Esc): der Fokus geht immer auf die Zeile, wie im Skript der Skizze. Im Report „Einnahmen und Ausgaben“ tut das nur Esc.
2. „weitere zeigen“ gibt den Fokus an die erste neue Zeile, weil der Knopf verschwindet.
3. Über zwölf Monate steht in „Je Monat“ das Jahr unter dem ersten Monat und jedem Januar, wie bei „Vermögen“.
4. „Von“ bietet 120 Monate an, solange die erste Buchung nicht bekannt ist: die Antwort nennt sie nur, wenn sie nach dem Anfang des Vergleichszeitraums liegt. Danach beginnt die Liste mit ihr.
5. Gibt es in keinem Zeitraum Ausgaben, steht „Keine Ausgaben“ mit beiden Zeiträumen. Ein Abschnitt ohne Zeile fehlt.
6. Texte für Fälle ohne Vorlage: „so viel wie im Zeitraum davor“, „nur Erstattungen“, „2 Buchungen und Ø 50,00 € wie davor“, drei Treiber als „öfter, mehr je Buchung und weniger erstattet“.
7. Der Layout-Zustand `reports-vermoegen` zeigt bei 390, 1024 und 1280 px den neuen Tab, die Zahl der Zustände bleibt 66.
8. Neue Ausnahmen: `md:w-[320px]` in `scripts/panel-width-guard.mjs` (Kacheln der Skizze), drei Schriftgrößen mehr in `scripts/token-guard-exceptions.json`.

**Screenshots** (BB neben Skizze bei 1440 und 412 px, `zz-*` ohne Skizze): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-s0shb-shots/`.

**READMEs:** Delta budgeting im Block, dazu `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-s0shb.delta-ledger.iter-1.json` und `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-s0shb.delta-design-system.iter-1.json`. Alle drei mit `check:readme-delta` Exit 0, „Ganz nachlesen: keine Einträge“, keine Handänderungen.

Kann-Sammlung budgeting: ändern sich bei wenigen Buchungen nur die Erstattungen, nennt die Zeile Anzahl und Ø „wie davor“ und erklärt die Differenz nicht; „Erstattet“ steht in den Einzelheiten.

**Nachbesserung des Conductors vor der Integration:** Die 27 gemeldeten Unterschiede des Vergleichs lagen an der Skizze (Hülle `report-period-options` fehlte, `w-full` an den Monatsfeldern zu viel). Skizze berichtigt, BB unverändert; `npm run skizze:vergleich -- budgeting-s0shb` endet seitdem mit Exit 0 über alle vier Ansichten.
