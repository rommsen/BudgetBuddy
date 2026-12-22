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

**Version des Servers:** `scripts/deploy-build.sh` gibt dem Bau von `budgetbuddy:latest` den Zeitpunkt (UTC) als Build-Argument
mit, das Dockerfile legt ihn als `BB_VERSION` in der letzten Stufe ab. Jeder Deploy hat damit eine neue Version, ein
Neustart des Containers behält sie. Der Server gibt sie über einen eigenen Lesezugriff heraus, ohne Secrets. Lokal fehlt
sie, dann gibt es keinen Flug nach einem Deploy.

**Freigegeben (Roman, 2026-12-22):** Skizze samt 3D-Form und neuer Rückseite, „Runde“ beim Halten, „Nah vorbei“ nach jedem
Deploy, Tempo „Normal“, Ausnahme von den Markenregeln. Looping, „Auf der Stelle“, die anderen Tempi, der Messwert und
das Feld unten rechts bleiben nur in der Skizze.

## Acceptance criteria
- [ ] Ruht der Mauszeiger 1 Sekunde auf der Kachel, startet die „Runde“ im Tempo „Normal“, vorher zittert der Kopf wie in
      der Skizze. Geht der Zeiger vorher weg oder klickt Roman, gibt es keinen Flug, der Klick führt wie heute zur
      Übersicht. Für einen zweiten Flug muss der Zeiger die Kachel verlassen und neu ruhen.
- [ ] Nach jedem Deploy, auch einem reinen Server-Deploy, fliegt Buddy beim Laden genau einmal „Nah vorbei“: Die Version
      des Servers weicht von der zuletzt gemerkten ab (`localStorage`). Ohne gemerkte Version (erster Besuch), ohne
      Version vom Server oder bei einem Fehler beim Lesen gibt es keinen Flug und keine Meldung.
- [ ] Gemerkt wird die Version nach der Landung (beim ersten Besuch sofort). Lädt die PWA nach dem Deploy noch einmal neu
      (ADR 0057), fliegt Buddy nach dem Neuladen, nicht davor: Solange ein neuer Service Worker wartet, startet nichts.
- [ ] Der Zeitstempel kommt beim Bauen ins Image: `scripts/deploy-build.sh` übergibt ihn, ein Neustart ohne Deploy ändert
      ihn nicht.
- [ ] Während des Flugs bleibt BB bedienbar: Die Bühne nimmt keine Klicks an und ist für Screenreader verborgen, ein
      zweiter Auslöser startet nichts.
- [ ] Mit `prefers-reduced-motion: reduce`, unter 1024 px und ohne WebGL 2 gibt es keinen Flug und keinen Fehler.
- [ ] Nach der Landung ist die Bühne unsichtbar, der Kopf steht wieder in der Kachel, es läuft kein `requestAnimationFrame`.
- [ ] Zeichner und Bilder (`buddy-teile.webp`, `buddy-flamme.webp`, `TEILE`) lädt der Client erst beim Halten oder vor dem Flug
      nach einem Deploy, als eigenes JS-Modul außerhalb des App-Bündels. Die Bilder stehen nicht im Precache.
- [ ] Der Knopf der Marke hat keinen `title` mehr (der Tooltip läge beim Halten über dem Kopf), `aria-label` bleibt.
- [ ] `standards/frontend/brand/README.md` und der Kommentar an `Navigation.brandMark` nennen die Ausnahme für den Flug
      (ganze Figur, freigestellt, 3D-Form, neue Rückseiten, Schattierung). Styleguide §6 hat einen Eintrag für diese
      eine Ausnahme von „subtil, schnell“ mit Auslösern, Wann und Wann nicht, das Inventar nennt `Navigation.buddyFlight`.
- [ ] `teile.mjs` liegt unter `scripts/` neben `brand-icons.mjs` und schreibt Bild und `TEILE` für die App, die Marken-README
      nennt den Aufruf.
- [ ] Der Flug ruckelt nicht: Aufbau wie in der Skizze (Ausschnitt in fester Fläche von 1600 × 1280 px, kein Hochladen von
      Bildern im Flug, Funken in WebGL, geglättete Uhr mit Start nach vier ruhigen Bildern, Spline mit stetiger
      Beschleunigung). In Firefox und Chrome gegen eine leere Seite unter gleicher Last gemessen, Werte im OUTCOME.
- [ ] `npm run skizze:vergleich -- design-system-bf7ry`: für `buddy-*` keine Unterschiede. Abweichungen nur `skizze-*` (Regler)
      und die Seite Reports dahinter, beide gehören nicht zu dieser Task.
- [ ] Auf dem Rückflug zeigt Buddy den Rücken, bei der Landung schaut er wieder nach vorn. Die Münze berührt beim Wurf
      den Kopf nicht. [human-eye]
- [ ] Flug, Winken, Zwinkern und Münzwurf wirken weich und sehen aus wie in der Skizze, ohne sichtbare Naht oder
      dunkle Striche. [human-eye]

## Notes
- Skizze zum Ansehen: https://claude.ai/artifact/B3aJ1PpSwdFowJRqdotNpP. Aus dem Repo per `file://` geöffnet sperrt der
  Browser die Bilder für WebGL, dafür `npm run skizze:artifact -- design-system-bf7ry flug`.
- Der Zeichner aus `flug.html` wird das JS-Modul, F# startet ihn nur (Route, Kachel). Ob geflogen wird, entscheidet eine
  reine Funktion wie `Pwa.decide`, ohne Browser testbar.
- `globPatterns` in `vite.config.js` enthält kein `webp`, die Bilder kommen also ohne Änderung nicht in den Precache.
- Neuer Lesezugriff: Laufzeitfallen zu Remoting-Fixtures und Giraffe `choose` in `CLAUDE.md` beachten.
- Die Flamme ist einmalig freigestellt (Transparenz aus dem Abstand zum Grund) und kommt als fertige Datei dazu.
- In Firefox kostet jedes Hochladen eines Canvas zur Grafikkarte bis 50 ms, deshalb setzt der Shader Augen und Mund.
