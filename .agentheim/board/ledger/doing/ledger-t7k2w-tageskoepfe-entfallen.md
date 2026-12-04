---
id: ledger-t7k2w
title: Tagesköpfe und Tagessumme entfallen im Kassenbuch. Am PC steht das Datum einmal je Tag mit Trennlinie, am Handy ist die Liste flach.
status: doing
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
