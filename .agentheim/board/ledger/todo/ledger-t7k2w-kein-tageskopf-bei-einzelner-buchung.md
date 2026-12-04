---
id: ledger-t7k2w
title: Kein Tageskopf für einen Tag mit nur einer Buchung, in PC-Tabelle und Handy-Liste
status: todo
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
steht fast jeder Tag allein. Jede Buchung trägt dann einen eigenen Tageskopf, die Liste braucht doppelt so viel Höhe
und zeigt kaum Treffer auf einen Blick. Der Kopf sagt bei einer einzelnen Buchung nichts Neues: Die Tagessumme ist ihr
Betrag, und am PC steht das Datum schon in der Spalte „Datum“.

## What

Bei Sortierung nach Datum (`usesDayGroups`) bekommt eine Tagesgruppe mit genau einer angezeigten Zeile keinen Tageskopf,
weder in der PC-Tabelle (`dateGroupRow`) noch in der Handy-Liste (`dateGroupHeader`). Ab zwei Zeilen bleibt der Kopf mit
Datum und Tagessumme wie heute (ADR 0049 Punkt 8).

Am Handy steht das Datum in der gruppierten Liste heute nur im Kopf (`mobileRowDateText` mit `flat = false` gibt `None`).
Eine Zeile ohne Kopf zeigt das Datum deshalb wie in der flachen Liste vorn in Zeile 2 (`formatEntryDate`). Die
Entscheidung „Datum in Zeile 2“ hängt damit an der Zeile (steht sie unter einem Kopf?), nicht mehr nur an der Liste.

Entscheidung Roman (2026-12-04): beide Ansichten, nur Einzeltage. Tagesköpfe am PC ganz abschaffen stand zur Wahl und
wurde abgelehnt.

## Acceptance criteria

- [ ] Eine reine Funktion in `Components/Ledger/View.fs` entscheidet je Tagesgruppe, ob sie einen Kopf bekommt: genau
      bei zwei oder mehr Zeilen. Expecto-Tests in `LedgerViewTests` decken einen Tag mit einer, einen mit zwei Zeilen
      und eine gemischte Liste in beiden Sortierrichtungen ab.
- [ ] PC-Tabelle bei Sortierung nach Datum: ein Tag mit einer Buchung erscheint als Datenzeile ohne `calmGroupRow`
      davor; ein Tag mit zwei Buchungen hat seinen Kopf mit Tagessumme wie bisher.
- [ ] Handy-Liste bei Sortierung nach Datum: ein Tag mit einer Buchung hat keinen `dateGroupHeader`, die Zeile zeigt das
      Datum vorn in Zeile 2 im selben Format wie die flache Liste; Zeilen unter einem Kopf zeigen weiter kein Datum.
- [ ] Gezählt werden die angezeigten Zeilen der Gruppe, also auch eine gelöschte Buchung, die als Zeile an ihrem Platz
      steht (`withDeletedPlaced`, ledger-k68sd). Ein Tag mit einer Buchung und einer gerade gelöschten behält den Kopf.
      Test dazu.
- [ ] Flache Liste (jede andere Sortierung) unverändert.
- [ ] Ein Browser-Test `[layout]` in `scripts/*.test.mjs` mit gemocktem Kassenbuch (ein Einzeltag, ein Tag mit zwei
      Buchungen) prüft bei 412 px und am PC: genau ein Tageskopf, die Einzelzeile trägt am Handy das Datum. Bestehende
      Fixtures und Tests, die Tagesköpfe zählen, sind nachgezogen.
- [ ] Die Suchliste aus Romans Screenshot (viele Einzeltage) braucht sichtbar weniger Höhe, Tage stehen ohne Lücke
      untereinander. [human-eye]
- [ ] ADR 0049 bekommt einen Nachtrag zu Punkt 8 (Kopf erst ab zwei Buchungen am Tag), die Ledger-README
      („Tagesgruppe (Kassenbuch)“, „Sortierung im Client“) beschreibt das neue Verhalten.

## Notes

- Code: `groupByDate`, `dayGroups`, `mobileRowDateText` (oben in `Components/Ledger/View.fs`), Aufrufer um Zeile 2844
  (Handy) und 3068 (PC-Tabelle). Die Handy-Liste übergibt heute `row false` für alle Zeilen einer Gruppe; das wird
  `row (not hasHeader)`.
- Nachladen per Seite: Ein Tag, dessen zweite Buchung erst auf der nächsten Seite kommt, steht zunächst ohne Kopf und
  bekommt ihn nach dem Nachladen. Das ist hinnehmbar, kein eigenes Kriterium.
- Der React-Key `group-yyyy-MM-dd` bleibt nur für tatsächlich gerenderte Köpfe; doppelte Keys vermeiden (ledger-pnjz3).
- Styleguide (`standards/frontend/styleguide.md` Zeile 122, „Datumskopf“) legt nur das Aussehen des Kopfs fest, nicht
  wann er steht. Der Kopf bleibt optisch unverändert; der Styleguide bekommt einen Halbsatz „erst ab zwei Buchungen am Tag“.
- Haften der Tagesköpfe am Handy ist ledger-zqst5 (Suche und Filter am Handy haften), unabhängig davon.
