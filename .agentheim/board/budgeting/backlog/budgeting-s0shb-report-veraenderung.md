---
id: budgeting-s0shb
title: "Report „Veränderung“ auf der Seite Reports: wofür mehr und wofür weniger ausgegeben wurde als in denselben Monaten davor, mit Ursache und Sprung zu den Buchungen"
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

## Acceptance criteria
Skizze:
- [ ] Skizze unter `design/skizzen/budgeting-s0shb/` für PC und Handy 412 px, von Roman freigegeben, vorher Funktion für Funktion mit den
      beiden Reports in BB abgeglichen. [human-eye]

Zeitraum:
- [ ] Eigener Report mit eigener Route auf der Seite Reports; `#/reports` öffnet weiter „Einnahmen und Ausgaben“, Neuladen und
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
- [ ] Oben die Summe der Ausgaben jetzt und davor und die Differenz in Euro und Prozent; ohne Prozent, wenn die Summe davor
      nicht über 0 liegt.
- [ ] „Mehr ausgegeben“ und „Weniger ausgegeben“, je mit Summe, die größte Differenz zuerst. Beide Summen ergeben zusammen die
      Differenz oben. Kategorien mit Differenz 0 fehlen.
- [ ] Je Abschnitt zuerst zehn Zeilen, darunter ein Knopf für die übrigen mit ihrer Zahl. Die Summe des Abschnitts zählt immer
      alle.
- [ ] Je Zeile Kategorie, Gruppe, Differenz mit Vorzeichen und die Ursache in Worten, für jede Regel aus budgeting-cjv3s ein Text:
      neu, weggefallen, vor allem eine Buchung (mit Betrag), öfter oder seltener, mehr oder weniger je Buchung, beides,
      weniger oder mehr erstattet. Ohne Ursache stehen nur Anzahl und Ø.
- [ ] Mehr ausgegeben steht nicht in Rot, weil Rot in BB Fehler und Minus heißt.

Einzelheiten:
- [ ] Ein Klick auf eine Zeile öffnet ab 1280 px das Panel, darunter das Sheet, wie bei „Buchungen zu einem Betrag“: Summe,
      Anzahl und Ø in beiden Zeiträumen und die Summe je Monat neben demselben Monat davor.
- [ ] Zwei Sprünge ins Kassenbuch, einer je Zeitraum, mit genau dem Filter Kategorie und Zeitraum (`PresetFilters`); „Ohne
      Kategorie“ mit dem Chip. Zurück führt auf den Report.
- [ ] Bei „vor allem eine Buchung“ führt ein Sprung zu dieser Buchung.

Abschluss:
- [ ] Laden, Fehler mit „Erneut laden“ und leerer Zustand wie in den anderen Reports. Eine späte Antwort eines älteren Zeitraums
      gilt nicht.
- [ ] Per Tastatur bedienbar wie die anderen Reports, Esc schließt Panel, Sheet und Menü mit Fokus zurück auf den Auslöser.
- [ ] `npm run skizze:vergleich -- budgeting-s0shb` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Styleguide §7.4, ADR 0115 (Nachtrag) und README budgeting nennen den dritten Report.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`, danach einmal `npm run test:sweeps`.

## Notes
- Offen, entscheidet Roman an der Skizze:
  1. Name. Vorschlag „Veränderung“, weil der Report beide Richtungen zeigt.
  2. Drei Tabs am Handy. ADR 0115 sagt, die Frage wird neu entschieden, wenn die Tabs nicht mehr passen; die Skizze zeigt es bei
     412 px.
  3. Kategorienfilter. Vorschlag: keiner, die Liste ist schon nach Größe sortiert.
- Skizze liegt unter `design/skizzen/budgeting-s0shb/` und wartet auf Romans Freigabe (2026-12-26): `veraenderung.html` (Liste),
  `veraenderung-kategorie.html` (Panel, Sheet), `veraenderung-zeitraum.html` (Menü), `veraenderung-leer.html` (ohne Vergleich).
  Danach Kriterien je sichtbarem Element ergänzen, Felder der Lesesicht abgleichen und beide Tasks promoten.
- Die Skizze zeigt im Panel die Teile der Zerlegung in Euro. Auf Cent gerundet müssen sie zusammen die Differenz ergeben.
- In der Skizze stehen „mehr“ und „weniger“ ohne Farbe.
- `MAX_LAYOUT_STATES` vor einem neuen Zustand prüfen; Zustände für den Vergleich gehören in `vergleich.mjs`.
- Skizze und Fixtures nur mit erfundenen Zahlen.
