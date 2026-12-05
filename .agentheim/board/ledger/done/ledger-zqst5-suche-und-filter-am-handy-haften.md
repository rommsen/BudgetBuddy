---
id: ledger-zqst5
title: "Kassenbuch am Handy: Suche, Filter-Knopf und Chips haften oben beim Scrollen"
status: done
type: feature
context: ledger
created: 2026-11-15
completed:
depends_on: []
blocks: []
tags: [frontend, handy, kassenbuch]
related_adrs: [0087]
related_research: []
prior_art: [ledger-d9z3n]
---

## Why
Am Handy scrollen Suche, Filter-Knopf und Filter-Chips mit der Liste weg. Styleguide §7.3 verlangt, dass Filter unter dem
Kopf haften, damit ein Filterwechsel kein Hochscrollen braucht. Entschieden (Roman, 2026-11-15, BB Prüfliste q-sticky):
haften bleiben.

## What
Unter 1024 px haftet die Zeile mit Suche und Filter-Knopf samt der Chip-Zeile unter dem Seitenkopf (Kassenbuch, Tab
Buchungen). Tagesköpfe gibt es seit ledger-t7k2w nicht mehr.

## Acceptance criteria
- [ ] GIVEN Kassenbuch am Handy (412 px) mit langer Liste, WHEN weit nach unten gescrollt, THEN stehen Suche, Filter-Knopf
      und gesetzte Chips oben im Bild, mit Hintergrund (kein Durchscheinen der Zeilen), wie §7.3.
- [ ] Konto-Feld und Tabs scrollen weg (nur Suche, Filter, Chips haften); fehlt die Chip-Zeile, ist die haftende Zone
      entsprechend niedriger.
- [ ] Tastatur offen in der Suche: die haftende Zone verdeckt das Suchfeld nicht, die Liste darunter bleibt bedienbar.
- [ ] Layout-Sweep: ein Zustand „kassenbuch-handy-gescrollt“ bei 412 px mit Invariante „Suche im Bild nach Scrollen“, mit
      Gegenbeweis.
- [ ] Ab 1024 px unverändert.

## Notes
Prototyp Version 17 (Kassenbuch am Handy). Positionierung in `src/Client/styles.css` wie die Sticky-Filter der Budget-Seite.

## Outcome

Unter 1024 px haften im Tab „Buchungen“ Suche, Filter-Knopf und die Chip-Zeile beim Scrollen oben (Styleguide §7.3, Prüfliste q-sticky). Kontowahl, Tabs und Kopf scrollen weg, ohne Chips ist die Zone um die Chip-Zeile niedriger, ab 1024 px ändert sich nichts (die Zone wird dort nicht gerendert). `./verify.sh`: VERIFY: PASS (dotnet 6237 grün, 17 erlaubte übersprungen; node 462 grün; Build, beide Wächter). Kein Flake im Lauf.

Umsetzung:
- `src/Client/Components/Ledger/View.fs`, `handyControls`: statt eines umschließenden `div` ein Fragment. Ein haftendes Element haftet nur innerhalb seines Elternelements; der alte Behälter war nur so hoch wie Kontowahl und Suche. Jetzt liegen Kontowahl und die neue Zone `ledger-handy-filters` (Suche mit Filter-Knopf, darunter die Chips) direkt in der Spalte mit der Liste. Die Sheets portalen nach `document.body` und nehmen keinen Platz. Die Abstände bleiben wie vorher (12 px unter der Kontowahl, 12 px zwischen Suche und Chips): `-mt-2 -mb-1 py-1 -mx-1 px-1` gleicht den 16-px-Abstand der Spalte und die 4 px Innenabstand aus, die das haftende Suchfeld von der Bildkante trennen.
- `src/Client/styles.css`: `.ledger-handy-filters` steht in derselben Regel wie die Sticky-Filter der Budget-Seite und die PC-Filterleiste (`position: sticky`, `top: env(safe-area-inset-top)`, ab 768 px `top: var(--nav-height)`, `z-index: 20`). Dazu eine eigene Regel mit deckendem `background: var(--bg-app)` ohne Blur (siehe „Vom Worker entschieden“).

Tests:
- Layout-Sweep, neuer Zustand `kassenbuch-handy-gescrollt` (`scripts/layout-states.mjs`, 412 px): Kassenbuch mit langer Liste (49 Buchungen), Chip „Zu prüfen“ über das Filter-Sheet gesetzt. Ausnahme: nur das 24-px-„×“ des Chips (Invariante 2, wie `kassenbuch-filter-gesetzt`, ledger-k4n2s Punkt 1).
- Neue Invariante 15 „Suche im Bild nach Scrollen“ (`scripts/layout-invariants.mjs`, `measureStays`, im Zustand über `stays: { items, focus, under, away }`). Nach dem Scrollen ans Ende liegen Suche, Filter-Knopf und Chip-Zeile ganz im Bild und sind an ihrer Mitte das oberste Element. Der haftende Behälter hat einen deckenden Hintergrund (Deckkraft 1). 8 px unter der Zone liegt eine Zeile der Liste als oberstes Element. Kontowahl und Tabs sind aus dem Bild. Dasselbe gilt mit Fokus in der Suche und halbiertem Viewport (offene Tastatur, wie Invariante 7). Scrollt die Seite gar nicht, meldet die Invariante das, statt still grün zu bleiben. Damit sind die Kriterien 1 bis 4 im Sweep belegt. Kriterium 5 (ab 1024 px unverändert): der Zustand `kassenbuch` bei 1440 px bleibt grün, und die Zone wird ab 1024 px nicht gerendert.
- Gegenbeweis `scripts/layout-invariants.test.mjs`, „[layout] Gegenbeweis Invariante 15: …“. Sechs injizierte Brüche werden jeweils mit dem passenden Messwert gemeldet: Zone ohne `position: sticky` (der Zustand vor dieser Task), Hintergrund 85 % wie die übrigen Leisten, transparenter Hintergrund, Zone, die nur bei offener Tastatur das Bild füllt, haftende Kontowahl, Seite, die nicht scrollt. Ohne CSS ist der Zustand grün. Der Bereich der Ausnahmen im Sweep-Test geht jetzt bis Invariante 15.
- Gegenbeweis am echten Code: die beiden Selektoren `.ledger-handy-filters` aus `styles.css` entfernt, neu gebaut, Zustand gemessen. Rot mit „[data-testid="ledger-search"] input …: nach dem Scrollen -2667 bis -2619, nicht ganz im Bild“, ebenso für Filter-Knopf und Chips. Danach wiederhergestellt. Die erste Fassung mit 85 % Deckkraft ließ die Zeilen lesbar durchscheinen; der Fall steht jetzt als eigener Bruch im Gegenbeweis.

Skizzenvergleich (412 px, Bilder unter `/private/tmp/claude-501/s/801060468797/scratchpad/ledger-zqst5/`, Skizze unter `/private/tmp/claude-501/s/801060468797/scratchpad/skizze-v17/`):
- `bb-oben-412.png` (Seitenanfang ohne Filter) neben `kassenbuch-handy-oben.png`.
- `bb-chips-oben-412.png` (Seitenanfang mit Chip „Zu prüfen“) neben `kassenbuch-handy-chips.png`.
- `bb-gescrollt-ohne-chips-412.png` (ans Ende gescrollt ohne Filter, Suche und Filter-Knopf oben) neben `kassenbuch-handy-gescrollt.png`.
- `bb-gescrollt-chips-412.png` (ans Ende gescrollt mit Chip) und `bb-gescrollt-mitte-chips-412.png` (mitten in der Liste mit Chip, Zeilen laufen deckend unter der Zone) neben `kassenbuch-handy-gescrollt.png`. Die Skizze lässt dort alles wegscrollen; das Haften ist die in der Task genannte Abweichung (§7.3, q-sticky).
- `bb-tastatur-412.png` (Fokus in der Suche, Viewport 412 × 458 als offene Tastatur, darunter drei Zeilen bedienbar): kein Gegenstück in der Skizze.
- `bb-gescrollt-1440.png`: PC unverändert, kein Gegenstück.
Außer dem genannten Haften habe ich nichts an die Skizze angeglichen. Diese Unterschiede bestanden schon vorher und bleiben stehen:
- Der Seitenkopf „Kassenbuch“ bleibt in der Skizze stehen, weil nur `.content` scrollt. In BB scrollt er mit der Seite weg, die Zone haftet deshalb an der Bildkante (siehe „Vom Worker entschieden“).
- Chips sind in BB 48 px hoch (Trefferfläche), in der Skizze 32 px. Das „×“ ist 24 px breit (Kann-Sammlung, ledger-k4n2s).
- Abstände: Kontowahl zu Suche und Suche zu Chips je 12 px (Skizze 10 px). Suchfeld und Filter-Knopf sind 48 px hoch (Skizze 44 px).
- Filter-Symbol: in BB ein Trichter, in der Skizze drei Linien.
- Bei gesetztem Filter hat BB die Summenzeile („49 Buchungen“, Summe) und im Kopf zusätzlich „Abrufen“; BB gilt.
- Die Skizze hat Tagesköpfe und eine Karte je Tag. BB hat seit ledger-t7k2w keine Tagesköpfe und eine durchgehende Karte; BB gilt.

Vom Worker entschieden (für Romans Prüfliste):
- Hintergrund der Zone deckend (`--bg-app`) statt 85 % mit Blur wie bei den übrigen Sticky-Leisten (Budget-Chips, PC-Filterleiste). Mit 85 % war der Text der Zeilen unter Suche und Chips lesbar (erste Aufnahme, danach überschrieben; der Bruch steht im Gegenbeweis). Das Kriterium verlangt „kein Durchscheinen der Zeilen“. Nachher: `bb-gescrollt-mitte-chips-412.png`.
- Die Zone haftet am Handy an der Bildkante (Safe-Area). Der Kopf „Kassenbuch“ mit „Abrufen“ und „Jetzt spiegeln“ scrollt in BB wie bisher weg, er haftet nicht wie in der Skizze. Die Task verlangt nur, dass die Zone haftet; einen haftenden Kopf hat sie nicht verlangt. Bild: `bb-gescrollt-chips-412.png` neben `kassenbuch-handy-gescrollt.png`.

Kann-Sammlung ledger:
- Ohne Konten (`accountField` liefert `Html.none`) zieht `-mt-2` die Zone 8 px nach oben. Das betrifft nur ein leeres Kassenbuch.
- Zwischen 768 und 1023 px (Handy-Form unter der Navigation, `top: var(--nav-height)`) misst der Sweep keine Breite. Das Haften dort ist nur durch dieselbe CSS-Regel wie bei `.ledger-filter-bar` gedeckt.

README_DELTA geprüft mit `npm run check:readme-delta -- --bc ledger --delta <datei>`: Exit 0, „Ganz nachlesen: keine Einträge“.
