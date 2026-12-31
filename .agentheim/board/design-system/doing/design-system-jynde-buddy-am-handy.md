---
id: design-system-jynde
title: "Buddy am Handy mit allen Funktionen: Kopf statt Haus in der Leiste unten, Gesicht nach Budgetstatus, Wechsel, Runde beim Halten, Flug nach einem Deploy"
status: doing
type: feature
context: design-system
created: 2026-12-31
completed:
depends_on: [design-system-001, design-system-de2yr]
blocks: []
tags: [design-system, marke, motion, budget, handy, navigation]
related_adrs: [0087, 0107, 0120]
related_research: []
prior_art: [design-system-de2yr, design-system-bf7ry, design-system-x1abn, design-system-k6kfw]
---

## Why
Roman, 2026-12-31: „der roboter soll auch auf dem handy sein mit allen funktionen“. Bisher gibt es Buddy nur ab 1024 px
(design-system-bf7ry, design-system-de2yr), weil nur die Seitenleiste eine Kachel hat. Am Handy sieht man damit weder den
Budgetstatus noch den Flug.

## What
**Platz (Roman, 2026-12-31):** Buddys Kopf ersetzt am Handy das Haus-Symbol über „Übersicht“ in der Leiste unten. Er ist auf
jeder Seite mit Leiste zu sehen, ein Tipp führt zur Übersicht. Ob die Übersicht aktiv ist, zeigt nur noch die Beschriftung im
Akzent. Blendet BB die Leiste aus (etwa beim Durchgehen), fehlt auch Buddy.

**Funktionen wie am PC:**

| Funktion | Am PC | Am Handy |
|---|---|---|
| Gesicht nach Budgetstatus | Kachel der Seitenleiste | Kopf in der Leiste |
| Animation beim Wechsel (1,5 s) | Kopf wächst nach unten aus der Kachel | Kopf wächst nach oben aus der Leiste |
| „Runde“ | Mauszeiger ruht 1 Sekunde | Finger hält 1 Sekunde |
| „Nah vorbei“ nach einem Deploy | einmal beim ersten Laden | ebenso, je Gerät |

**768 bis 1023 px:** In der Rail ersetzt der Kopf ebenfalls das Haus, sonst verschwindet Buddy, wenn das Handy quer liegt.

**Vorlage** ist die Skizze `design/skizzen/design-system-jynde/handy.html`, freigegeben von Roman am 2026-12-31. Das Feld
`skizze-regler` gehört nur zur Skizze, ebenso die Varianten „30 px“ und „Als Kachel“: gebaut wird der Kopf mit 36 px ohne Grund.

## Acceptance criteria
- [ ] Unter 768 px steht in der Leiste unten Buddys Kopf statt des Haus-Symbols, von 768 bis 1023 px in der Rail: 36 px,
      freigestellt ohne Kachel. „Übersicht“ steht auf derselben Höhe wie die anderen Beschriftungen. `aria-current` und der Zähler
      der Rail bleiben. Ein kurzer Tipp führt zur Übersicht.
- [ ] `npm run brand:icons` erzeugt die drei freigestellten Köpfe aus den Mastern (Vorlage `kopf-frei.mjs`). Die Köpfe der
      Seitenleiste, Favicon und App-Symbol bleiben bytegleich.
- [ ] Der Kopf zeigt unter 1024 px das Gesicht des Budgetstatus nach denselben Regeln wie am PC (Lesen beim Start, nach Änderungen,
      im Vordergrund nach mehr als zwei Minuten, neuer Monat; gemerkt je Gerät). Die Statusregel ändert sich nicht.
- [ ] Ändert sich der Status, läuft der Wechsel aus dem sichtbaren Kopf. Der große Kopf (120 px) bleibt bei 320 und 412 px ganz im
      Bild, samt der Reaktion (rot sinkt).
- [ ] Hält der Finger 1 Sekunde auf dem Ort „Übersicht“ (ganzes Feld), startet die „Runde“. Vorher zittert der Kopf und hebt sich
      wie in der Skizze über den Finger. Loslassen, mehr als 10 px Wegziehen oder Scrollen vorher bricht ab. Das Loslassen nach dem
      Start führt nicht zur Übersicht. Beim Halten öffnet der Browser kein Menü und markiert keinen Text. Für einen zweiten Flug muss
      der Finger neu aufsetzen. Mit der Maus am PC bleibt alles, wie es ist.
- [ ] Nach einem Deploy fliegt Buddy am Handy einmal „Nah vorbei“, mit denselben Regeln wie am PC (Version nach der Landung gemerkt,
      kein Flug vor dem Neuladen durch einen neuen Service Worker).
- [ ] Startet Buddy aus der Leiste unten, fliegt er die Bahnen `runde-hoch` und `nah-hoch` der Skizze. Bei 320 und 412 px liegen Abflug
      und Landung im Bild, und er landet genau im Kopf der Leiste, auch über der Safe-Area. Rail und Seitenleiste behalten die
      heutigen Bahnen.
- [ ] Ist kein Kopf sichtbar (Leiste ausgeblendet, Seite „Wer bist du?“), gibt es weder Flug noch Wechsel und keinen Fehler. Die Version
      bleibt ungemerkt. Erscheint die Leiste wieder, trägt der Kopf das aktuelle Gesicht.
- [ ] Wechselt die Breite zwischen Leiste, Rail und Seitenleiste, zeigt der dann sichtbare Kopf das aktuelle Gesicht, und Flug und
      Wechsel starten von ihm.
- [ ] BB bleibt während des Flugs bedienbar (Tippen und Scrollen gehen durch die Bühne). Mit `prefers-reduced-motion: reduce` wechselt nur
      das Bild, ohne WebGL 2 gibt es keinen Flug und keinen Fehler.
- [ ] Zeichner und Bilder des Flugs lädt das Handy erst beim Halten oder vor dem Flug nach einem Deploy.
- [ ] Der Flug ist bei 412 px mit dreifacher Pixeldichte unter gedrosselter CPU gemessen, Werte im OUTCOME.
- [ ] Die Tests, die heute „unter 1024 px kein Kopf, kein Lesen, kein Flug“ belegen (`BuddyFlightTests.fs`, `BuddyFaceTests.fs`,
      `scripts/buddy-flug.test.mjs`), sind auf das neue Verhalten umgestellt. Dazu kommt ein Browser-Test mit Touch für Halten,
      Abbruch und Tipp.
- [ ] Nachgezogen sind Styleguide §2, §6 und §7.4, `standards/frontend/brand/README.md`, ein Nachtrag zu ADR 0087, die READMEs von
      design-system und ledger (Vordergrund) und `/styleguide` (Leiste und Rail mit Kopf).
- [ ] `npm run skizze:vergleich -- design-system-jynde`: für `buddy-*` keine Unterschiede. Abweichungen nur `skizze-*` und die Seite
      Reports dahinter.
- [ ] Die drei Gesichter sind in der Leiste am Handy auf einen Blick zu unterscheiden. [human-eye]
- [ ] Wechsel und beide Flüge sehen auf Romans Handy weich aus. [human-eye]

## Notes
**Freigegeben (Roman, 2026-12-31):** die Skizze samt Wechsel und beiden Flügen, Kopf 36 px ohne Grund, Kopf auch in der Rail. Mit
freigegeben: der Kopf hebt sich beim Halten über den Finger, gehalten wird auf dem ganzen Ort „Übersicht“. Zum Ansehen:
https://claude.ai/artifact/E6AFU13RLRHYHTjqpgyMcQ. Der freigestellte Kopf in Ruhe ist eine neue Ausnahme in den Markenregeln
(`standards/frontend/brand/README.md`), der Nachtrag zu ADR 0087 nennt sie.

**Was heute an 1024 px hängt**
- `BuddyFlight.allowedNow` und `animatedNow` und `BudgetFace.livePorts.HeadShown` fragen `Viewport.isInspectorPanelViewport`. Sie
  brauchen stattdessen „ist ein Kopf sichtbar“.
- `App.budgetFaceSubscription` hört nur auf die Grenze bei 1024 px (`onInspectorPanelChange`).
- `BuddyFlight.holdStarts` lässt nur `mouse` zu. Der Auslöser hängt an `onPointerEnter` und `onPointerLeave` (`Navigation.FlyingBrand`).
- `BuddyFlight.find tileTestId` nimmt die erste Kachel im Dokument. Leiste, Rail und Seitenleiste stehen gleichzeitig im DOM und werden per
  CSS ausgeblendet: gesucht ist die sichtbare, und `paint` muss alle treffen.

**Was mit einem Kopf unten links nicht passt**
- `buddy-wechsel.mjs`: Der große Kopf wächst 44 px unter die Kachel (`y1 = y0 + 44`), aus der Leiste ragt er aus dem Bild.
- `buddy-flug.mjs`: Abflug und Landung liegen 9 % und 5 % der Fensterhöhe unter der Kachel (`beside`), also außerhalb. Die Routen
  (`ROUTES`) sind für Querformat und einen Start oben links gebaut. „Nah vorbei“ ist bei 412 px mit 1,4 × 330 px breiter als das Bild:
  in der Skizze ansehen.
- Eigene Wegpunkte fürs Hochformat, die Routen am PC bleiben unverändert.

**Folge:** Das Handy liest beim Start und nach Änderungen den laufenden Monat zusätzlich. design-system-de2yr hatte das zum Sparen
ausgelassen.
