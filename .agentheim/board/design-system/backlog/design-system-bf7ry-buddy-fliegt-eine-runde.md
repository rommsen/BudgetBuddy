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
vorbei, Looping), der Ansicht „Auf der Stelle“ und drei Tempi. Das Feld unten rechts gehört nur zur Skizze.

Buddy ist unterwegs selbst aktiv (Roman, 2026-12-22: „wenn er selber ein bisschen aktiv Dinger tun würde“). Er blinzelt,
schaut in Flugrichtung, der freie Arm schwingt nach. Dazu je Route: winken, zwinkern, die Münze werfen und fangen
(Runde), winken und zwinkern (Nah vorbei), beide Arme hoch (Looping).

Buddy ist eine 3D-Figur (Roman, 2026-12-22: „als 3D-Figur, sodass er sich auch umdreht, wenn er zurückfliegt“). Er
schaut in Flugrichtung, fliegt mit dem Rücken zum Betrachter zurück und dreht sich vor der Kachel fertig um. Die Münze
steigt beim Wurf senkrecht und nach außen, weg vom Kopf, und überschlägt sich.

Technik der Skizze: WebGL 2 ohne Bibliothek, rund 200 Zeilen im Skript der Skizze. Jedes Teil ist ein aufgeblasener
Umriss (`TEILE` im Skript), von vorn mit den Farben aus `buddy-figur-2048.jpeg` bezogen (`buddy-teile.webp`), die dunkle
Kontur ist eine etwas größere Hülle. Dazu `buddy-flamme.webp`. Beide Bilder zusammen rund 165 KB. `teile.mjs` neben der
Skizze erzeugt `buddy-teile.webp` und `TEILE` neu. Neu gestaltet sind die Rückseiten von Kopf (Lüftungsschlitze) und
Rumpf (Klappe mit Leuchte), in keinem Entwurf gab es sie.

## Acceptance criteria
- [ ] Ruht der Mauszeiger 1 Sekunde auf der Kachel, startet der Flug. Geht er vorher weg oder klickt Roman, passiert
      kein Flug, der Klick führt wie heute zur Übersicht.
- [ ] Beim Halten fliegt er die „Runde“, nach einem Deploy „Nah vorbei“, beide im Tempo „Normal“ (Roman, 2026-12-22).
- [ ] Nach jedem Deploy, auch einem reinen Server-Deploy, fliegt Buddy beim ersten Laden genau einmal, beim nächsten
      Laden desselben Stands nicht. Der Server nennt dafür seine Version, der Client merkt sich die zuletzt gesehene.
      Ohne gemerkte Version (erster Besuch) fliegt er nicht. Ein Neustart ohne Deploy löst keinen Flug aus.
- [ ] Während des Flugs bleibt BB bedienbar: Die Bühne nimmt keine Klicks an, ein zweiter Auslöser startet nichts.
- [ ] Mit `prefers-reduced-motion: reduce`, unter 1024 px und ohne WebGL 2 gibt es keinen Flug und keinen Fehler.
- [ ] Nach der Landung ist die Bühne unsichtbar, der Kopf steht wieder in der Kachel, es läuft kein `requestAnimationFrame`.
- [ ] Die Flugbilder lädt der Client erst für den Flug, nicht beim Start der App.
- [ ] Der Flug ruckelt nicht (Roman, 2026-12-22, Firefox bei 120 Hz): Bilder und Zeichner sind beim Abflug fertig geladen
      (beim Halten vorab), gezeichnet wird nur der Ausschnitt um Buddy in eine feste Fläche von 1600 × 1280 px, die
      Bahn ist ein Spline mit stetiger Beschleunigung. Im Flug wird kein Bild zur Grafikkarte hochgeladen (Augen und Mund
      setzt der Shader), Funken laufen in WebGL, die Uhr ist geglättet und startet erst nach vier ruhigen Bildern. In
      Firefox und Chrome gegen eine leere Seite unter gleicher Last gemessen, Werte im OUTCOME. [human-eye]
- [ ] `npm run skizze:vergleich -- design-system-bf7ry` endet mit Exit 0, Abweichungen nur die genannten: Der Regler der
      Skizze (`skizze-*`) und die Seite dahinter gehören nicht zu BB.
- [ ] Auf dem Rückflug zeigt Buddy den Rücken, bei der Landung schaut er wieder nach vorn. Die Münze berührt beim Wurf
      den Kopf nicht. [human-eye]
- [ ] Winken, Zwinkern, Münzwurf und Jubeln laufen auf den freigegebenen Routen wie in der Skizze, ohne sichtbare Naht
      an Hals, Schultern, Ellbogen und Daumen. [human-eye]
- [ ] Der Flug wirkt weich und sieht aus wie in der freigegebenen Skizze. [human-eye]

## Notes
**Entschieden (Roman, 2026-12-22):** Routen und Tempo wie oben, Flug nach jedem Deploy, Ausnahme von den Markenregeln mit
3D-Form und neuer Rückseite. Looping und „Auf der Stelle“ bleiben nur in der Skizze.
**Offen:** Bestätigung, dass der Flug jetzt weich genug ist.

Zu klären beim Verfeinern:
- Woher der Server seine Version kennt (Commit beim Bauen des Images), im bestehenden Deploy-Weg.
- Markenregeln (`standards/frontend/brand/README.md`): „In der App erscheint nur der Kopf“ und das Verbot im Kommentar
  von `brandMark`, das Bild freizustellen, bekommen die Ausnahme für den Flug (freigegeben). „Nie nachgezeichnet“ ist durch
  3D-Form, Rückseiten und Schattierung beim Drehen berührt.
- Styleguide §6 („Bewegung ist subtil, schnell“) braucht einen Eintrag für diese eine Ausnahme.
- Der Tooltip „Zur Übersicht“ (`title` am Knopf der Marke) erschiene beim Halten über dem Kopf. In der Skizze fehlt er,
  `aria-label` bleibt.
- `teile.mjs` gehört beim Bauen nach `scripts/` neben `brand-icons.mjs`. Die Flamme ist einmalig freigestellt (Transparenz
  aus dem Abstand zum Grund) und kommt als fertige Datei dazu.
- Der Zeichner wird ein eigenes JS-Modul, das F# nur startet. Er lädt erst beim ersten Flug.
- Precache des Service Workers: Die Flugbilder nicht aufnehmen oder bewusst entscheiden.
