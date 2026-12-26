---
id: budgeting-s0shb
title: "Report „Ausgabenentwicklung“ auf der Seite Reports: wofür mehr und wofür weniger ausgegeben wurde als in denselben Monaten davor, mit Ursache und Sprung zu den Buchungen"
status: backlog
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
