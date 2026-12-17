---
id: design-system-x1abn
title: "Logo und Icon: Buddy aus den Gemini-Mastern als Marke und PWA-Icon"
status: doing
type: feature
context: design-system
created: 2026-11-11
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [etappe-3, frontend, marke]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
BB hat noch kein eigenes Logo. Die Versuche, die Gemini-Vorlage als flaches SVG nachzuzeichnen (Entwurf
2026-11-15, `standards/frontend/brand/vektor/`), haben die Figur verändert oder zu stark vereinfacht.
Roman will Buddy so, wie er in der Vorlage aussieht.

## What
Buddy wird Marke in der Navigation und Icon der PWA. Quelle sind Raster-Master, die Roman mit Gemini aus der
Vorlage erzeugt. BB zeichnet nichts neu: alle Größen entstehen per Skript durch Zuschneiden und Skalieren.

## Entscheidungen
- Neuer Weg (Roman, 2026-12-17): Gemini-PNG als Master statt Vektor von Claude. Ersetzt F1 (a) vom 2026-11-15.
- Die Figur bleibt in den Farben, dem Glanz und den Verläufen des Masters, samt oranger Ohren, Gelenke und
  Düse. Die Regel „Palette 2, kein Orange, kein Verlauf, kein Glühen“ gilt für die Figur nicht mehr. Ersetzt F3:
  die Düse bleibt, wie im Master.
- F2 bleibt: Münze mit „€“ (macht Gemini im Master).
- Der Schriftzug folgt weiter der App: „Budget“ in `text-primary`, „Buddy“ im Akzent. Grün und Gold aus dem
  Vorlagen-Schriftzug kommen nicht in die App.
- Die Palette der App bleibt (Roman, 2026-12-17). Die Farben des Maskottchens sind keine UI-Farben: Grün heißt in
  BB „gelungen“ und „Geld da“, Orange gibt es nur als Flag-Farbe (ADR 0087, eine Farbe, eine Bedeutung). Kein
  Token aus der Figur, keine UI-Fläche in ihrem Grün oder Orange.

## Master
Liegen seit 2026-12-17 unter `standards/frontend/brand/master/`, mit Gemini aus der Vorlage erzeugt und von
Roman freigegeben. JPEG, 2048 × 2048 px, Grund gemessen `#08091b` bis `#0a0b1d` (Rauschen um `#08081a`):

| Datei | Inhalt | Quelle für |
|---|---|---|
| `vorlage-tech-buddy.jpeg` | Entwurfsblatt „Der warmherzige Tech-Buddy“, nur Referenz, nicht ausliefern | nichts |
| `buddy-figur-2048.jpeg` | ganze Figur mit €-Münze und Düse, glänzend | App-Symbol, maskable |
| `buddy-kopf-2048.jpeg` | nur der Kopf, glänzend, Kopf auf etwa 80 % der Breite | Seitenleiste, Favicon ab 32 px, `favicon.svg` |
| `buddy-kopf-micro-2048.jpeg` | derselbe Kopf flach, ohne Glanz | `favicon-16.png` |

Probe in echter Größe (2026-12-17, nur skaliert): Bei 16 und 32 px wird der Kopf mit dem Rand der Master
winzig; bei 16 px liest sich der flache Kopf besser als der glänzende.

## Acceptance criteria

Erzeugung
- [ ] Ein Skript `scripts/brand-icons.mjs` (Aufruf `npm run brand:icons`) erzeugt alle Icon-Dateien aus den
      Mastern. Es skaliert und schneidet zu, es verändert weder Farben noch Form (kein Nachschärfen, kein
      Umfärben). Ohne neue Laufzeitabhängigkeit; als Werkzeug reicht Playwright-Canvas oder `sharp` als
      devDependency, der Worker wählt.
- [ ] Das Skript prüft vorab, dass jeder Master quadratisch ist und mindestens 2048 px hat, und bricht sonst mit
      einer konkreten Meldung ab.
- [ ] Zuschnitt: Für Favicon und Seitenleiste schneidet das Skript eng auf den Kopf zu (Begrenzung des Kopfs
      samt Ohren, ermittelt gegen den Grund, wenige Prozent Rand), statt das ganze Quadrat zu verkleinern.
      Für App-Symbol und maskable gilt dasselbe für die ganze Figur samt Münze und Flamme, danach mit dem Rand
      aus den Kriterien unten.
- [ ] Grund: Pixel des Hintergrunds (nah an `#08081a`, zusammenhängend mit dem Bildrand) setzt das Skript auf
      genau `#08081a`, damit auf dem Grund der App kein Quadrat zu ahnen ist. Die Figur selbst bleibt unverändert,
      auch der Schein der Flamme.

PWA und Browser
- [ ] App-Symbol aus `buddy-figur-2048.jpeg`: `icon-192.png`, `icon-512.png`, `apple-touch-icon.png` (180 px,
      deckend), Figur auf etwa 84 % der Kantenlänge.
- [ ] `maskable-512.png`: Figur in der sicheren Zone (höchstens 76 % der Kantenlänge), Rest `#08081a`.
- [ ] Favicon aus dem Kopf, eng zugeschnitten: `favicon-32.png` aus `buddy-kopf-2048.jpeg`, `favicon-16.png` aus
      `buddy-kopf-micro-2048.jpeg`, `favicon.ico` mit beiden.
- [ ] `favicon.svg` bleibt als Dateiname (in `includeAssets` und `index.html`), enthält den Kopf als
      eingebettetes PNG (64 px, Data-URI). Kein nachgezeichneter Vektor.
- [ ] `icon-master.svg` und `icon-maskable.svg` entfallen samt Verweisen; `src/Client/public/icons/README.md`
      neu geschrieben (Herkunft aus den Mastern, `npm run brand:icons`, Größen); das alte „B im Sync-Ring“
      entfällt.
- [ ] Manifest unverändert in Name, `theme_color` und `background_color` (`#08081a`). Dateinamen und Größen der
      Icons wie heute (`vite.config.js` `includeAssets`, `manifest.icons`), `npm run build` grün.

In der App
- [ ] Seitenleiste ab 1024 px (`Navigation.brand`): der eng zugeschnittene Kopf aus `buddy-kopf-2048.jpeg` (als
      PNG unter `src/Client/public/brand/`, 64 und 128 px für scharfe Darstellung bei 30 px) ersetzt das Zeichen
      „B“ im 30-px-Feld, als Kachel mit dem `#08081a`-Grund und den runden Ecken des heutigen Felds (kein
      Freistellen). Daneben der Schriftzug wie unter „Entscheidungen“. Am Handy und in der Leiste 768 bis
      1023 px dort, wo heute die Marke steht.
- [ ] Unter 64 px nur der Kopf, nie die ganze Figur.
- [ ] Farben, Abstände und Radien um das Zeichen kommen aus den Tokens (`Tokens.fs`), das Bild selbst bleibt
      unverändert.

Aufräumen
- [ ] `standards/frontend/brand/vektor/` entfällt, ebenso `buddy-app-symbol.png`, `buddy-kopf.png` und
      `buddy-entwurf-2026-11-07.png`. `standards/frontend/brand/README.md` neu geschrieben: Vorlage, Master,
      Regeln (nur Kopf in der App, Figur nur im App-Symbol, Schriftzug folgt der App, Figur wird nie umgefärbt
      oder nachgezeichnet, ihre Farben sind keine UI-Farben).

Tests und Abgleich
- [ ] Kein eigener Test für Bilddateien (Test-Doktrin Punkt 6); die Größen prüft der Abgleich im Outcome.
- [ ] `/styleguide` zeigt Marke und Kopf in 24, 30 und 64 px.
- [ ] Neben den Mastern verglichen: Screenshots der Seitenleiste bei 1440 px, des Handy-Kopfs bei 412 px und der
      Icons (16, 32, 192, 512, maskable) im Outcome. Die Figur weicht vom Master nur durch die Skalierung ab.

## Offene Fragen
- Keine. Die Master liegen vor, die Task kann nach todo.

## Notes
Schnitt aus Etappe 3 (Fahrplan, Roman 2026-11-11). Marke im Akzent (Roman, 2026-11-08).
Prompts für Gemini (2026-12-17): ganze Figur, Kopf, Mikro-Kopf, je mit Liste „bleibt gleich“ und „ändert sich“,
Grund einfarbig `#08081a`; neuer Gemini-Chat nur mit der Vorlage, der Kopf aus dem Figur-Ergebnis.
Früherer Weg: Prototyp https://claude.ai/artifact/CE3WJZHhPX6NABosJaviRg (Version 17), Vektor-Vorschau
https://claude.ai/artifact/3hSxBqGL5XCUzECNgNpVVC (überholt).
Baut der Schnitt eine Seite um, fliegen ihre `[flow]`-, `[tastatur]`-, `[fokus]`- und `[scroll]`-Tests raus und
werden gegen die Muster aus dem Styleguide neu geschrieben, je Flow einer.
