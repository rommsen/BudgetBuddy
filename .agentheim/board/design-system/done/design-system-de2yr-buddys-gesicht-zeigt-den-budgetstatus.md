---
id: design-system-de2yr
title: "Buddys Gesicht zeigt den Budgetstatus (grün, gelb, rot), in der Kachel und im Flug, mit Animation beim Wechsel (nur am PC)"
status: done
type: feature
context: design-system
created: 2026-12-31
completed:
depends_on: [design-system-001]
blocks: []
tags: [design-system, marke, motion, budget]
related_adrs: [0087, 0107, 0120]
related_research: []
prior_art: [design-system-bf7ry, design-system-x1abn, design-system-f7pe3]
---

## Why
Roman, 2026-12-31: „ich möchte, dass der roboter je nach budgetstatus unterschiedliche gesichter hat. sowohl der kopf, auch
wenn er fliegt. […] außerdem soll es ne animation geben wenn sich der status ändert“. Ein Blick auf die Seitenleiste sagt
damit auf jeder Seite, wie es um das Budget steht.

## What
**Status** des laufenden Monats (Europe/Berlin), eine reine Funktion über `BudgetMonth`, entschieden von Roman am 2026-12-31:

| Status | Bedingung, von oben geprüft |
|---|---|
| Rot | Zu verteilen plus Überziehung (`MonthOverspent`, negativ oder 0) ist kleiner als 0: Zu verteilen ist im Minus oder reicht nicht, um alles Überzogene zu decken |
| Gelb | etwas ist überzogen, oder einem nicht pausierten Target fehlt noch Geld (`targetUnderfunded` größer 0) |
| Grün | sonst, auch mit Geld in Zu verteilen |

`MonthOverspent` enthält auch Buchungen ohne Kategorie und gelöschte Kategorien. Fehlt es (`None`), zählt die Summe der
negativen Verfügbar aus `Groups`.

**Gesicht:** grün lächelt, gelb schaut neutral, rot ist traurig. Vorlage sind Romans vier Bilder, sie liegen als
`buddy-{kopf,figur}-{gelb,rot}-1024.jpeg` unter `standards/frontend/brand/master/` und decken sich mit den Mastern in Grün.

**Wechsel:** Der Kopf wächst aus der Kachel auf 120 px, blinzelt, tauscht Farbe und Mund, reagiert kurz (grün hüpft, gelb legt
den Kopf schief, rot sinkt und schüttelt den Kopf) und schrumpft zurück, zusammen 1,5 s. Im Flug wechselt das Gesicht mit einem
Blinzeln von 300 ms.

Skizze: `design/skizzen/design-system-de2yr/gesichter.html`. Das Feld unten rechts gehört nur zur Skizze.

## Acceptance criteria
- [ ] Die Statusfunktion hat Tests für jede Zeile der Tabelle und die Grenzen: Überziehung genau gleich Zu verteilen ist gelb,
      ein Cent mehr ist rot, pausiertes Target zählt nicht, `MonthOverspent = None`, nur eine Buchung ohne Kategorie im Minus.
- [ ] Die Kachel zeigt das Gesicht des Status auf jeder Seite, auch wenn BB nicht auf der Übersicht startet. Blättert Roman im
      Budget in einen anderen Monat, bleibt der Status der des laufenden Monats.
- [ ] Nach jeder Änderung in BB, die das Budget des laufenden Monats ändert (Verschieben, Zuweisen, Targets anwenden, Target
      oder Pause ändern, Buchung anlegen, ändern, löschen oder kategorisieren, Abruf der Bank), folgt das Gesicht ohne
      Neuladen, auf jeder Seite. Kommt BB in den Vordergrund und ist der Stand älter als zwei Minuten, liest es ihn nach.
- [ ] Der Wechsel läuft genau einmal je Änderung des Status, nicht bei neuen Zahlen mit gleichem Status. Ändert er sich
      während des Wechsels erneut, folgt danach ein Wechsel zum letzten Stand.
- [ ] Der zuletzt gezeigte Status liegt in `localStorage`. BB startet mit diesem Gesicht; weicht der gelesene Status ab, läuft der
      Wechsel. Ohne gemerkten Status (erster Besuch) kommt das Gesicht ohne Animation, bis dahin steht das grüne.
- [ ] Ist der Monat nicht lesbar, bleibt das letzte Gesicht stehen, ohne Meldung.
- [ ] In beiden Routen („Runde“, „Nah vorbei“) trägt Buddy das Gesicht des Status. Wechselt er im Flug, tauscht es bei
      geschlossenen Augen, und nach der Landung steht dasselbe Gesicht in der Kachel, ohne zweiten Wechsel.
- [ ] Kein Flug während eines Wechsels und kein Wechsel aus der Kachel während eines Flugs. Die Bühne nimmt keine Klicks an, ist
      für Screenreader verborgen und danach unsichtbar.
- [ ] Mit `prefers-reduced-motion: reduce` wechselt nur das Bild in der Kachel. Unter 1024 px passiert nichts, dort gibt es
      keinen Kopf.
- [ ] `npm run brand:icons` und `npm run brand:teile` erzeugen alle neuen Bilder aus den Mastern, nichts ist von Hand bearbeitet.
      Favicon und App-Symbol bleiben bytegleich. Die Mindestgröße von 2048 px gilt weiter für die Master in Grün, für Gelb und
      Rot sind es 1024 px.
- [ ] `standards/frontend/brand/README.md` nennt die neuen Master und erlaubt die drei Gesichter. Styleguide §6 beschreibt den
      Wechsel als zweite Ausnahme neben dem Flug (heute steht dort „keine zweite Animation dieser Art“), §2 und ein Nachtrag
      zu ADR 0087 erlauben Gelb und Rot im Gesicht ohne Wort daneben. `/styleguide` zeigt die Kachel in allen drei Status.
- [ ] `npm run skizze:vergleich -- design-system-de2yr`: für `buddy-*` keine Unterschiede. Abweichungen nur `skizze-*` und die
      Seite Reports dahinter.
- [ ] Die drei Gesichter sind in der Seitenleiste bei 30 px auf einen Blick zu unterscheiden. [human-eye]
- [ ] Wechsel in der Kachel und im Flug sehen aus wie in der Skizze und stören beim Verteilen nicht. [human-eye]

## Notes
- **Freigegeben (Roman, 2026-12-31):** die Skizze samt Statusregel und Wechsel. Zum Ansehen: https://claude.ai/artifact/Q9y61bDZJa7eUbMxCvbhc3
- Mit freigegeben: Der Status wird je Gerät gemerkt (Wechsel auch beim Öffnen, wenn sich
  seit dem letzten Mal etwas geändert hat). Favicon und App-Symbol bleiben grün. Am Handy ändert sich nichts.
- Heute liest nur die Übersicht den laufenden Monat (`Overview.Month`), auf anderen Seiten lädt ihn beim Start niemand. Vorbild
  für einen kleinen Lesezugriff auf jeder Seite ist `CountsNeeded` (`src/Client/State.fs`).
- `Zu verteilen` enthält die offene Überziehung des laufenden Monats noch nicht (ADR 0107, Deckel), die Summe in der Regel zählt
  also nichts doppelt.
- `design/skizzen/design-system-de2yr/gesichter.mjs` löst Augen und Mund vom Visier und hängt sie unten an den Atlas des Flugs
  (rund 35 KB mehr). Die Rechnung gehört in `scripts/brand-icons.mjs` und `scripts/teile.mjs`.
- Im Shader von `buddy-flug.mjs` ändert sich nur `area` je Status, es wird kein Bild im Flug hochgeladen.
- Die Schicht `buddy-wechsel` liegt in der Bühne und braucht ein eigenes `invisible`, sonst erscheint sie im Flug mit.
- Fachlich gehört die Statusregel zu budgeting: Deltas für die READMEs von design-system und budgeting.
- Neue Browser-Tests: `[flow:buddy-wechsel]` in `FLOWS`; Fixtures in `scripts/*.test.mjs` prüfen, wenn neue Aufrufe beim Start
  dazukommen.

## Verifier note (iteration 1)

VERDICT: FAIL, ITERATION_HINT: likely-fixable. Nur Texte, kein Fehler im Code.

- README design-system, Delta „Buddys Gesicht“: „wenn eine Seite einen Monat mit anderem Status liest“ ist falsch. `BudgetFace` liest nur nach, wenn es der laufende Monat ist.
- README ledger, Bullet „Vordergrund“: „Die übrigen Seiten tun nichts.“ stimmt nicht mehr, weil Buddys Gesicht ab 1024 px auf jeder Seite nachliest.

SUGGESTED_FIX: den ersten Satz auf den laufenden Monat ändern, den zweiten von Hand nachziehen. Beides macht der Conductor.

## Outcome
Buddys Gesicht in der Seitenleiste (ab 1024 px) und im Flug zeigt den Budgetstatus des laufenden Monats: Grün lächelt, Gelb schaut neutral, Rot ist traurig. Ändert sich der Status, läuft der Wechsel aus der Skizze (1,5 s), im Flug ein Blinzeln von 300 ms.

**Wo was steht**
- Regel: `src/Client/Components/Budget/Status.fs` (`budgetStatus`).
- Lesen: `src/Client/BudgetFace.fs`, angeschlossen an einer Stelle in `State.updateWith`. Auslöser: Start, `State.budgetMayHaveChanged` (Kassenbuch über `changesBudgetStand`, Budget über das neue `changesBudget`), Abruf der Bank (auch vor der TAN, weil die ING dann schon importiert ist), Vordergrund nach mehr als zwei Minuten, neuer Monat bei offener App (Minutentakt in `App.fs`), Fenster wird breiter als 1023 px.
- Entscheidung über Wechsel, Flug und erstes Gesicht: `src/Client/DesignSystem/BuddyFace.fs` (rein), Ausführung in `BuddyFlight.fs`, Zeichner `buddy/buddy-wechsel.mjs`. Gemerkt wird unter `bb-buddy-gesicht`.
- Bilder: `npm run brand:icons` und `npm run brand:teile`, gemeinsame Rechnung in `scripts/gesicht-loesen.mjs`. Favicon, App-Symbol und die Köpfe in Grün sind nach dem Lauf bytegleich (SHA-256 vorher und nachher, `git status` zeigt unter `public/` nur `icons/README.md` und die vier neuen PNG). Der Atlas des Flugs wächst um rund 37 KB, die alten Stücke behalten ihre Lage.
- Styleguide §2 und §6 samt Inventar, `standards/frontend/brand/README.md`, `/styleguide` mit allen drei Gesichtern.

**Belege**
- Gate: `VERIFY: PASS` in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-de2yr.gate.log` (dotnet 7997, node 602). Danach ist keine Datei des Diffs geändert. Ein erster voller Lauf war rot (4 Tests in `zuruecktaste.test.mjs`): mein neuer Standard-Monat in `mockApp` überschrieb den Monat der Übersicht. Er hängt jetzt am Browser-Kontext, das Gate lief deshalb zweimal. Keine Sweeps gelaufen.
- Tests: 35 in `src/Tests/BuddyFaceTests.fs`, darunter alle Reihenfolgen aus fünf Schritten Status, Flug, Tausch und Ende, und je Antwort der Budget-Seite eine Zeile auf acht Seiten (eine neue Antwort ohne Eintrag macht den Test rot). Dazu `[flow:buddy-wechsel]` in `scripts/buddy-flug.test.mjs` und ein Test zur Mindestgröße der Master.
- Reihenfolge: Regel, `BudgetFace` und `BuddyFace` standen vor ihren Tests, nicht danach. Den Rot-Nachweis liefern deshalb 15 Mutanten (je drei in `Status.fs`, `BuddyFace.fs`, `BudgetFace.fs`, `State.fs` und Budget-`State.fs`, in drei Läufen zu je fünf): in jedem Lauf wurden Tests zu allen fünf geänderten Stellen rot. Die Aussage gilt nur für diese Liste.
- `npm run skizze:vergleich -- design-system-de2yr`: Exit 1 mit 146 Unterschieden, keiner an `buddy-*`. Es sind die in der Task genannten: `skizze-*` und die Seite Reports samt Seitenleiste dahinter (`reports-page`, `report-*`, `nav-user`, `sidebar-account-group`).
- README-Deltas laufen mit Exit 0 durch `check:readme-delta`. budgeting: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-de2yr.delta-budgeting.iter-1.json`.

**Bilder für Roman [human-eye]**, aufgenommen nach dem Gate aus dessen Build (`dist/public`, Testdaten, 1280 px, doppelte Pixeldichte), in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-de2yr-shots/`:
- `kachel-30px.png`, `seitenleiste-{gruen,gelb,rot}.png`, `kachel-vergroessert.png` (BB über Skizze)
- `wechsel-gruen-gelb.png`, `wechsel-gelb-rot.png`, `wechsel-rot-gruen.png`: zwölf Zeitpunkte, BB über Skizze. Höchstens 0,52 % der Pixel weichen um mehr als 8 von 255 ab.
- `flug-gruen-rot.png` (ein Bild je 75 ms, BB über Skizze), `flug-gelandet-rot.png`. Im letzten Bild von BB schließt Buddy die Augen: das ist sein normales, zufälliges Blinzeln.
- `styleguide-navigation.png`

**Vom Worker entschieden**
- Kopfbilder in Gelb und Rot als PNG in 64 und 128 px statt WebP in 128 px wie in der Skizze. Grund: derselbe Weg wie der grüne Kopf, der bytegleich bleiben muss.
- Die drei versteckten `data-kachel`-Bilder der Skizze fehlen in BB. Grund: sie dienten nur dem Vorladen, das neue Bild lädt jetzt, während der Kopf unterwegs ist.
- Fällt beim Laden nach einem Deploy ein Wechsel an, wartet der Flug sein Ende ab. Die Skizze zeigt den Fall nicht. Sonst fiele der Flug bis zum nächsten Laden aus.
- Wechselt der Status im Flug während des Blinzelns noch einmal, tauscht das Gesicht erst beim nächsten Blinzeln. In der Skizze tauschte es bei halb offenen Augen.
- Unter 1024 px liest BB den Status nicht, das spart am Handy Anfragen.
- Liest eine Seite den laufenden Monat mit anderem Status (etwa nach einer Änderung am Handy), liest das Gesicht nach. Die Antwort der Seite selbst übernimmt es nicht, weil sie älter sein kann als die letzte Änderung. Folge: beim Start auf Übersicht und Budget liest BB den Monat zweimal.
- Auch Speichern, Deaktivieren und Aktivieren einer Kategorie lösen das Nachlesen aus, die Task nennt das nicht.

**Nachträge:** ADR 0087, Nachtrag 2026-12-31, ist eingetragen. In der README von ledger ist der Satz zu den übrigen Seiten im Bullet „Vordergrund“ von Hand nachgezogen (Verifier, Iteration 1).
