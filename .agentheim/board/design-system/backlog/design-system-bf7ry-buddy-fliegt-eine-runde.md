---
id: design-system-bf7ry
title: Buddy fliegt eine Runde, wenn der Zeiger auf seinem Kopf ruht und beim ersten Laden nach einem Deploy (nur am PC)
status: backlog
type: feature
context: design-system
created: 2026-12-22
completed:
depends_on: [design-system-001]
blocks: []
tags: [design-system, marke, motion]
related_adrs: [0057, 0087]
related_research: []
prior_art: [design-system-x1abn, design-system-f7pe3]
---

## Why
Roman, 2026-12-22: ein kleines Gadget. Buddy soll aus seiner Ecke kommen, größer werden, einmal weich über den
Bildschirm fliegen und wieder in der Ecke verschwinden. Auslöser: nach einem Deploy und wenn der Mauszeiger länger auf
dem Roboter liegt.

## What
Buddy klettert aus der Kachel in der Seitenleiste (`Navigation.brandMark`, ab 1024 px), fliegt eine Route und landet
wieder in der Kachel. Vorlage ist die Skizze `design/skizzen/design-system-bf7ry/flug.html` mit drei Routen (Runde, Nah
vorbei, Looping) und drei Tempi. Das Feld unten rechts gehört nur zur Skizze.

Bilder: `buddy-koerper.webp` und `buddy-flamme.webp` neben der Skizze (1280 px, zusammen rund 125 KB), freigestellt aus
`buddy-figur-2048.jpeg`.

## Acceptance criteria
- [ ] Ruht der Mauszeiger 1 Sekunde auf der Kachel, startet der Flug. Geht er vorher weg oder klickt Roman, passiert
      kein Flug, der Klick führt wie heute zur Übersicht.
- [ ] Beim ersten Laden eines neuen Client-Stands fliegt Buddy genau einmal, beim nächsten Laden desselben Stands nicht.
      Ohne gemerkten Stand (erster Besuch) fliegt er nicht.
- [ ] Während des Flugs bleibt BB bedienbar: Die Bühne nimmt keine Klicks an, ein zweiter Auslöser startet nichts.
- [ ] Mit `prefers-reduced-motion: reduce` und unter 1024 px gibt es keinen Flug.
- [ ] Nach der Landung ist die Bühne unsichtbar, der Kopf steht wieder in der Kachel, es läuft kein `requestAnimationFrame`.
- [ ] Die Flugbilder lädt der Client erst für den Flug, nicht beim Start der App.
- [ ] Der Flug wirkt weich und sieht aus wie in der freigegebenen Skizze. [human-eye]

## Notes
**Wartet auf Romans Freigabe der Skizze.** Offen:
- Welche Route, welches Tempo? Oder alle drei im Wechsel?
- Woran BB einen Deploy erkennt. Vorschlag: der Hash im Namen des gebauten Client-Skripts, gemerkt in `localStorage`.
  Ein Deploy, der nur den Server ändert, löst dann keinen Flug aus.

Zu klären beim Verfeinern:
- Markenregeln (`standards/frontend/brand/README.md`): „In der App erscheint nur der Kopf“ und das Verbot im Kommentar
  von `brandMark`, das Bild freizustellen, brauchen eine Ausnahme für den Flug. Umgefärbt oder nachgezeichnet wird nichts.
- Styleguide §6 („Bewegung ist subtil, schnell“) braucht einen Eintrag für diese eine Ausnahme.
- Der Tooltip „Zur Übersicht“ (`title` am Knopf der Marke) erschiene beim Halten über dem Kopf. In der Skizze fehlt er,
  `aria-label` bleibt.
- Freistellen gehört nach `scripts/brand-icons.mjs`: Füllung vom Bildrand bis Abweichung 24 vom Grund, unten zusätzlich
  durch warme Pixel (Rot mindestens Blau). Diese warmen Pixel werden die Flamme, Transparenz aus dem Abstand zum Grund.
- Precache des Service Workers: Die Flugbilder nicht aufnehmen oder bewusst entscheiden.
