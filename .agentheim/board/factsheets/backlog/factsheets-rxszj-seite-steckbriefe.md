---
id: factsheets-rxszj
title: "Seite Steckbriefe als fünfter Ort „Steckbrief“: Karten nach Kategorie oder nächster Kündigung, Filter nach Art, Sammeltopf, Eingangskorb mit „Keiner nötig“, Panel und BottomSheet zum Lesen, Anlegen, Bearbeiten und Löschen, nach der freigegebenen Skizze"
status: backlog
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
