---
id: 0049
title: Ruhige Listen. In wiederkehrenden Zeilen ist Farbe ein Signal, Beträge und Kategorien bleiben neutral
scope: design-system
status: accepted
date: 2026-10-18
supersedes: []
superseded_by: []
related_tasks: [design-system-q7rkm, ledger-n4vte, ledger-t7k2w, budgeting-c9z7h, ledger-gssdy]
related_adrs: [0031, 0032]
related_research: []
---

# ADR 0049: Ruhige Listen

## Context

Die Kassenbuch-Liste wurde nach dem Claude-Design-Handoff `docs/ux/kassenbuch/handoff-ablauf-1-durchsehen-und-pruefen.md`
gebaut: Kategorie violett, Beträge rot oder grün, Kontostände neongrün. Das folgte dem
Styleguide (§2: "Geld: positiv ist immer Green mit Green-Glow, negativ immer Red";
Purple = Kategorie). Im Vergleich mit der älteren Ansicht "Import prüfen" (SyncFlow) wirkt
das Ergebnis laut und schwer: jede Zeile trägt zwei bis drei Leuchtfarben, und eine
Hierarchie über Größe und Gewicht fehlt.

"Import prüfen" folgt einer anderen Grammatik: Beträge hell und neutral, Eingänge Teal,
Kategorie als leiser Chip, Farbe nur in einer 3px-Statuskante links.

Am 2026-10-18 hat Roman drei Fassungen derselben Liste mit denselben Daten verglichen
(Mockup 1.9, ruhige Tabelle, ruhige Karten) und sich für die ruhige Tabelle entschieden,
am Handy für die entsprechende zweizeilige Form.

## Decision

Für **Listen und Tabellen mit wiederkehrenden Zeilen** (Kassenbuch, Import, Regeln und
alles Gleichartige) gilt:

1. **Farbe ist ein Signal, keine Dekoration.** Pro Zeile höchstens ein farbiger Akzent, der
   einen Zustand meldet (zu prüfen, ohne Kategorie, Fehler).
2. **Beträge neutral** in `text-primary`, Mono, `tabular-nums`, Gewicht 500, ohne Glow.
   Eingänge (positiv) in Teal. Ausgaben bekommen keine eigene Farbe.
3. **Kontostände neutral.** Ein negativer Kontostand wird rot, weil er eine Auffälligkeit
   ist.
4. **Kategorie in `text-secondary`**, nicht violett. "Keine Kategorie" bleibt Orange, weil
   es ein offener Fall ist.
5. **Memo in `text-muted`**, eine Zeile, gekürzt.
6. **Hierarchie über Größe und Gewicht:** Payee und Betrag 14px/500 am PC, 15px/500 am
   Handy. Alles andere 12px. Datum in Mono, gedämpft.
7. **"Zu prüfen" als 3px-Kante in Pink** am linken Zeilenrand, dazu höchstens ein kleines
   Wort in der Statusspalte. Das ersetzt den Punkt aus ADR 0032 in der Form, nicht in der
   Bedeutung.
8. **Datumsgruppen** mit Kopf in Mono 10px, gesperrt, gedämpft, Tagessumme rechts.
9. **Seitenkopf schlank.** Listen-Seiten bekommen keinen 4xl-Gradient-Titel; der Platz
   gehört der Liste. Die Liste füllt die verfügbare Breite.

Für **Einzelbeträge mit Gewicht** (Hero-Saldo, Kennzahl-Kachel, Detail-Sheet-Kopf) bleibt
die bisherige Farbsemantik mit Grün und Rot bestehen.

Rückmeldungen auf Aktionen (Wisch-Geste "Geprüft" mit grünem Leuchten, Toasts) bleiben
farbig, weil sie kurz und an eine Handlung gebunden sind.

## Consequences

- `Money` braucht eine neutrale Listenvariante, `Table` Zellrollen mit diesen Werten,
  `Primitives.Container` eine Variante ohne Breitenbegrenzung.
- Styleguide §2 ist angepasst. Die Werte für Listen im Handoff Ablauf 1 (Farben der
  Beträge und Kategorien) sind damit überholt; Struktur und Verhalten des Handoffs gelten
  weiter.
- Das Claude-Design-Projekt braucht einen Nachtrag in seiner CLAUDE.md, damit die Abläufe
  4 bis 6 in der neuen Grammatik gezeichnet werden.
- Referenz für den Sichttest: Artefakt "Kassenbuch Sichttest", Fassung B.

## Nachtrag 2026-11-08: Farben durch ADR 0087 ersetzt (design-system-dak16)
Die Farbangaben dieses ADR folgen jetzt ADR 0087 (Palette 2). Punkt 4: „Keine Kategorie“ ist Gelb (`attention`), nicht Orange. Punkt 7: „Zu prüfen“ ist eine 3-px-Kante in Gelb mit dem Wort, nicht Pink; Pink gibt es nicht mehr. Punkt 2: Eingänge sind neutral in `text-primary` wie jeder Listenbetrag, nicht mehr Teal; der Akzent gehört nach ADR 0087 Punkt 2 der Hauptaktion und der Auswahl. Struktur, Größen und „ein Akzent pro Zeile“ gelten weiter.

## Nachtrag 2026-12-04: Datumsgruppen ohne Kopf und ohne Tagessumme (ledger-t7k2w)

Punkt 8 gilt so nicht mehr (Entscheidung Roman 2026-12-04 nach dem Vergleich von sechs Varianten). Es gibt keinen
Tageskopf und keine Tagessumme. Am PC steht bei Sortierung nach Datum das Datum nur in der ersten Zeile eines Tages,
über jeder ersten Zeile außer der obersten eine 1-px-Linie in `border`. Bei jeder anderen Sortierung trägt jede Zeile
ihr Datum, ohne Linie. Am Handy ist die Liste bei jeder Sortierung flach, jede Zeile trägt ihr Datum vorn in Zeile 2.
Grund: bei Suchtreffern stand fast jeder Tag allein, die Köpfe verdoppelten die Höhe der Liste, und die Tagessumme
wurde nicht gelesen.

## Nachtrag 2026-12-14: Verfügbar im Budget als Pille (budgeting-c9z7h)
In der Budget-Liste zeigt die Spalte Verfügbar ihren Zustand immer als Pille: Geld da in gedämpftem Grün
(`success-soft`, getönte Fläche, 1 px Kante), 0 in Grau, Minus in Rot. Im Budget ist „hier liegt Geld“ die
Hauptinformation der Zeile, sie stand bisher weiß wie alles andere (Vergleich mit YNAB, Roman 2026-12-14). Eine
überzogene Zeile trägt „überzogen“ in Rot statt „fehlt“ in Gelb; „fehlt“ gilt nur ohne Minus. Gruppensummen und die
übrigen Spalten bleiben neutral. Andere ruhige Listen sind nicht betroffen.

## Nachtrag 2026-12-14: Eingänge in Buchungslisten grün (ledger-gssdy)
Punkt 2 gilt für Eingänge nicht mehr (Entscheidung Roman 2026-12-14 nach dem Vergleich mit YNAB). In jeder Liste von
Buchungen (Kassenbuch am PC und am Handy, Buchungen einer Kategorie im Budget-Inspektor, Buchungen eines Betrags im
Report, Neueste Buchungen auf der Übersicht, Durchgehen) und im Kopf des Buchungs-Details steht ein Eingang halbfett
(600) im gedämpften Grün `success-soft` (#78dc90) mit „+“, eine Ausgabe bleibt neutral in `text-primary` 500 mit „-“.
Maßgeblich ist die Richtung der Buchung, nicht das angezeigte Vorzeichen (im Report steht eine Erstattung als Minus und
ist grün). Grund: die Richtung stand nur im Vorzeichen und musste gelesen werden; zwei Spalten für Eingang und Ausgang
kosten rund 110 px und passen am Handy nicht. Das Grün meldet „Geld kam herein“. Trägt eine Zeile zugleich die
Statuskante „zu prüfen“, zeigen beide ihre Farbe. Neutral bleiben Summen (Treffer, Auswahl, Zelle eines Reports),
Kontostände, Bewegungen zwischen Kategorien und gelöschte Buchungen. Die Regel steht an einer Stelle in `Money`.
