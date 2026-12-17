---
id: design-system-x1abn
title: "Logo und Icon: Buddy aus den Gemini-Mastern als Marke und PWA-Icon"
status: done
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

## Verifier note (iteration 1)

**REASONS:**
- Check 6c (ADR 0059, mechanize-or-drop): Der readmeDelta ist nicht leer, die Task setzt Konventionen für spätere Tasks: Icons nur über `npm run brand:icons`, nichts von Hand bearbeitet; in der App nur der Kopf, unter 64 px nie die ganze Figur; die Figur wird nie umgefärbt, nachgezeichnet oder nachgeschärft; ihre Farben werden nie Tokens oder UI-Farben. Sie stehen in `standards/frontend/brand/README.md` („Regeln“), in `src/Client/public/icons/README.md` und in der Inventarzeile Navigation des Styleguides. Nichts erzwingt sie (kein Test, kein Lint, kein Wächter), und weder Task noch OUTCOME tragen den Vermerk „prose-only, unenforced“. Vorbild im BC: design-system-an22r.
- Checks 1 bis 6b und 7 bestanden: `./verify.sh` VERIFY: PASS (dotnet 7654, node 537), brand-icons.test.mjs 7/7, `npm run test:sweeps` 63/63, check:readme-delta Exit 0. Aussage zu Handy und Rail am Code vor der Änderung bestätigt. Abgleich mit den Mastern passt. Der weiche Saum (Abweichung 16 bis 24, nur randverbunden) liegt im Kriterium, bleibt Prüfpunkt (b) für Roman.

**SUGGESTED_FIX:** Im OUTCOME eine Zeile ergänzen, etwa „Die Marken-Regeln in standards/frontend/brand/README.md (Icons nur über npm run brand:icons, in der App nur der Kopf, Figur nie umgefärbt oder nachgezeichnet, Figurfarben keine UI-Farben) sind prose-only, unenforced (ADR 0059)“. Oder ein billiger Node-Test, etwa dass favicon.svg genau ein `<image>` mit PNG-Data-URI und keine Vektorpfade enthält. Ändert sich nur der RESULT-Block, gilt das VERIFY: PASS dieser Iteration weiter (CLAUDE.md).

**ITERATION_HINT:** likely-fixable

## Outcome

Buddy aus den Gemini-Mastern ist Marke in der Seitenleiste und Icon der PWA. Alle Größen entstehen per Skript aus
`standards/frontend/brand/master/`, BB zeichnet nichts neu.

Erzeugung
- `scripts/brand-icons.mjs` (`npm run brand:icons`, neu in `package.json`): Playwright-Chromium dekodiert nur die
  JPEGs (Canvas `getImageData`). Zuschnitt, Skalierung per Flächenmittel sowie PNG- und ICO-Kodierung laufen in Node
  ohne neue Abhängigkeit, auch ohne `sharp`. Kein Nachschärfen, kein Umfärben.
- Vorabprüfung: jeder Master quadratisch und mindestens 2048 px (Maße aus dem JPEG-/PNG-Kopf), sonst Abbruch mit
  Name und Maßen.
- Grund: Pixel, die mit dem Bildrand zusammenhängen und höchstens 16 je Kanal von `#08081a` abweichen, werden genau
  `#08081a`. Gemessen 2026-12-17: das Rauschen der Master liegt meist bis 8, in der unteren rechten Ecke bis 16.
  Zwischen 16 und 24 rücken randverbundene Pixel linear zum Grund. Ohne diesen Saum zeigte der Schein der Flamme im
  ersten Lauf eine sichtbare runde Kante (Stufe von 16 Werten). Der dunkle Rand der Figur liegt bei mindestens 31,
  die Figur selbst wird nicht berührt. Am Schein ändern sich nur die äußersten, fast grundfarbenen Pixel
  (Abweichung 17 bis 23). Das ist eine bewusste Auslegung von „Figur bleibt unverändert, auch der Schein der
  Flamme“ und ein Punkt für Romans Blick (b).
- Zuschnitt eng auf die Begrenzung des Motivs (Zeilen und Spalten mit mindestens 0,5 % der Breite außerhalb des
  Grunds). Gemessen: Figur 1573 × 1720 px, Kopf 1638 × 1211 px, Mikro-Kopf 1645 × 1218 px. Anteil an der Kante:
  Figur 84 % (`icon-192`, `icon-512`, `apple-touch-icon` 180 px), maskable 76 %, Kopf 94 % (Favicons, Seitenleiste).
- Logik-Tests in `scripts/brand-icons.test.mjs` (7, ohne Browser): Ablehnung der Master, Maße aus JPEG und PNG,
  Grund samt Saum und eingeschlossenen Pixeln, Begrenzung ohne Ausreißer, Quadrat ums Motiv, Flächenmittel mit Rand
  außerhalb des Bilds, ICO-Gerüst. Die Bilddateien selbst prüft kein Test (Test-Doktrin Punkt 6).

PWA und Browser
- `src/Client/public/icons/`: `icon-192.png`, `icon-512.png`, `apple-touch-icon.png`, `maskable-512.png`,
  `favicon-32.png` (aus `buddy-kopf-2048.jpeg`), `favicon-16.png` (aus `buddy-kopf-micro-2048.jpeg`),
  `favicon.ico` (beide PNGs eingebettet). Alle deckend auf `#08081a`, an den Rändern der großen Icons kein Pixel
  außer `#08081a` (nachgezählt). Bei 16 und 32 px berühren die Ohren den Rand: 3 % Rand sind dort unter einem Pixel.
- `src/Client/public/favicon.svg` enthält den Kopf als eingebettetes PNG (64 px, Data-URI), kein Vektor.
- `icon-master.svg` und `icon-maskable.svg` gelöscht. `scripts/export-design-system.mjs` kopiert jetzt
  `icons/icon-512.png` in das Export-Bundle (Karte „Brand“, Text auf Buddy umgestellt).
  `src/Client/public/icons/README.md` ist neu geschrieben, das „B im Sync-Ring“ fällt weg.
- Manifest unverändert (`vite.config.js`: Name, `theme_color`/`background_color` `#08081a`, `includeAssets`,
  Icon-Dateinamen und Größen). In `src/Client/index.html` ist nur der Kommentar geändert.

In der App
- `Navigation.brandMark` (`src/Client/DesignSystem/Navigation.fs`), Größen `MarkSmall` 24 px, `MarkSide` 30 px,
  `MarkLarge` 64 px: Kachel mit `Backgrounds.void'` (`bg-app`), `Borders.accent` (Rand des Logos im Akzent, ADR
  0087 Nachtrag), `overflow-hidden`, darin `/brand/buddy-kopf-64.png` mit `srcSet` 64w/128w und `sizes` nach
  Anzeigegröße. Maße und Radius kommen aus dem neuen `Tokens.BrandMark` (`small`, `side`, `large`, `radius` =
  `rounded-sm` wie das frühere Feld, gemessen 8 px). Die Marke der Seitenleiste nutzt `brandMark MarkSide`, der
  Schriftzug bleibt („Budget“ `text-primary`, „Buddy“ im Akzent).
- Am Handy und in der Rail (768 bis 1023 px) gibt es heute keine Marke (geprüft im Code: `brand` steht nur in
  `sidebar` und `sidebarPreview`; Screenshot 412 px). Dort ist deshalb nichts dazugekommen.
- `/styleguide`, Abschnitt 21 Navigation: neue Zeile „Zeichen der Marke“ mit 24, 30 und 64 px; die Marke mit
  Schriftzug zeigt die Vorschau der Seitenleiste darunter. Komponenten-Inventar in `standards/frontend/styleguide.md`
  (Zeile Navigation) um `brandMark` und die Verbote „ganze Figur in der App“ und „Figurfarben als UI-Farbe“ ergänzt
  (geprüft mit `git diff --word-diff`).

Aufräumen
- Gelöscht: `standards/frontend/brand/vektor/` (6 SVGs und `zeichnen.mjs`), `buddy-app-symbol.png`,
  `buddy-kopf.png`, `buddy-entwurf-2026-11-07.png`. `standards/frontend/brand/README.md` ist neu geschrieben
  (Vorlage, Master, Regeln).

Abgleich neben den Mastern (Screenshots, außerhalb des Repos)
- Icons neben den Mastern (512, maskable als Quadrat und als Kreis, 192, 180, Kopf 128 und 64, 32 px in 1:1 und
  vierfach, 16 px in 1:1 und achtfach neben dem Mikro-Master, favicon.svg):
  /private/tmp/claude-501/s/737516634781/scratchpad/x1abn/icons-vergleich.png
- Seitenleiste 1440 px: /private/tmp/claude-501/s/737516634781/scratchpad/x1abn/app-1440.png, Ausschnitt der Marke
  bei Pixeldichte 2: /private/tmp/claude-501/s/737516634781/scratchpad/x1abn/app-1440-marke-2x.png (gemessen:
  Kachel 30 px, Radius 8 px, Grund rgb(8, 8, 26), Rand rgb(40, 214, 223))
- Handy 412 px (keine Marke, wie heute): /private/tmp/claude-501/s/737516634781/scratchpad/x1abn/app-412.png;
  Rail 900 px: /private/tmp/claude-501/s/737516634781/scratchpad/x1abn/app-900.png
- Styleguide-Zeile: /private/tmp/claude-501/s/737516634781/scratchpad/x1abn/styleguide-marke.png
- Ergebnis: Die Figur weicht vom Master nur durch Zuschnitt und Skalierung ab. Farben, Glanz, Münze und Düse sind
  wie im Master, der Grund ist ohne erkennbares Quadrat. Bei 16 px bleibt der flache Kopf als Kopf mit Ohren
  erkennbar, das Gesicht nur angedeutet.

Marken-Regeln: prose-only, unenforced (ADR 0059). Die Regeln in `standards/frontend/brand/README.md`,
`src/Client/public/icons/README.md` und in der Inventarzeile Navigation des Styleguides (Icons nur über
`npm run brand:icons`, nichts von Hand bearbeitet; in der App nur der Kopf, unter 64 px nie die ganze Figur; die
Figur wird nie umgefärbt, nachgezeichnet oder nachgeschärft; ihre Farben werden nie Tokens oder UI-Farben) prüft
kein Test, kein Lint und kein Wächter. Grund: Bildinhalt und Farbwahl lassen sich nicht billig per Test prüfen.
Mechanisch geprüft sind nur die Logik des Skripts (`scripts/brand-icons.test.mjs`) und die Tokens über
`guard:tokens` und `guard:classes`.

Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7654 grün, node 537 grün, Builds und beide Wächter grün).
README-Delta und Handänderung mit `npm run check:readme-delta -- --bc design-system --delta … --hand …` geprüft,
Exit 0, „Ganz nachlesen: keine Einträge“. Iteration 2 ändert nur den RESULT-Block: `git diff --quiet babd673c HEAD`
im Worktree endet mit Exit 0, das `VERIFY: PASS` aus Iteration 1 gilt weiter, `check:readme-delta` erneut Exit 0.

Handänderungen:
- ALT: Der **App-Mark** ("B im Sync-Ring") ist die Marken-Identität von BudgetBuddy fürs
  NEU: Der **App-Mark** (Buddy, seit design-system-x1abn) ist die Marken-Identität von BudgetBuddy fürs

Vorschlag für die Kann-Sammlung design-system: Die Überschrift des README-Abschnitts „App-Mark / Branding
(design-system-008, 2026-06-19)“ und der Satz zu `infra-002` im Bullet `theme_color` sind Historie und könnten
beim nächsten Bestandsreview gestrafft werden.
