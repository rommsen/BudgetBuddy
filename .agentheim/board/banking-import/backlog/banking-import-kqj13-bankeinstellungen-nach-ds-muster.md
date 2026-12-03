---
id: banking-import-kqj13
title: "Bankeinstellungen und Sheet nicht nach DS-Muster: Sync-Karte zeigt immer „Verbunden“"
status: backlog
type: bug
context: banking-import
created: 2026-12-03
completed:
depends_on: [banking-import-bf3v9]
blocks: []
tags: [bestandsreview, settings, design-system]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-03, Gruppe G2, von Roman als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`:

### G2 Bankeinstellungen und Sheet nicht nach DS-Muster: Sync-Karte zeigt immer „Verbunden“ (hoch, 21 Befunde, banking-import)

Die Karten Comdirect und Sync und das Sheet folgen noch nicht dem Muster der Karte ING (Outline neben der Hauptaktion, zugängliche Felder, eine Farbe je Bedeutung, gleiche Begriffe).

- src/Client/Components/Settings/View.fs:991 | standards/frontend/styleguide.md §2 (Grün = gelungen) | hoch | `sectionHeader "Sync-Einstellungen" true` zeigt immer grün „Verbunden“, auch ohne Bank; Statusanzeige weglassen oder echten Zustand zeigen.
- src/Client/Components/Settings/View.fs:28 | styleguide.md §2 (eine Farbe, eine Bedeutung) | mittel | Ungespeichert: Wort gelb, Punkt rot (Zeile 31); beide dieselbe Rolle.
- src/Client/Components/Fetch/View.fs:23 | styleguide.md §2 und §5 Button | mittel | „Abbrechen“ (TAN) und „Später“ (Ergebnis) als `Button.Secondary` mit Fläche; `Button.Outline`.
- src/Client/Components/Settings/View.fs:632 | styleguide.md §2 und §5 Button | mittel | Bearbeiten Comdirect: „Abbrechen“ als `ghost` getrennt unter Info-Kasten; Paar Outline plus Hauptaktion wie `ingFormButtons`.
- src/Client/Components/Settings/View.fs:1081 | styleguide.md §2 und §5 Button | mittel | Sync-Einstellungen: „Abbrechen“ als `ghost` in eigener Zeile; Paar wie in der Karte ING.
- src/Client/Components/Settings/View.fs:1036 | styleguide.md §7.15 und §4 Touch-Targets | mittel | Schieberegler „Transaktionszeitraum“ am Handy nur 16 bis 20 px hoch; 48 px oder Auswahlfeld mit Stufen.
- src/Client/Components/Settings/View.fs:1026 | styleguide.md §5 Input (`groupFor`) | mittel | Label „Transaktionszeitraum“ ohne `htmlFor`, Regler ohne Id und `aria-label`; verbinden.
- src/Client/Components/Fetch/View.fs:21 | styleguide.md §5 Button / Form | niedrig | Ein einzelner Knopf („Schließen“) steht in der linken Hälfte des Rasters; volle Breite.
- src/Client/Components/Settings/View.fs:1031 | styleguide.md §4 | niedrig | Tageswert mit rohem `text-xl md:text-2xl` ohne `tabular-nums`; `Presets.monoNumber`.
- src/Client/Components/Settings/View.fs:587 | styleguide.md §5 Drift und §3 | niedrig | Blauer Hinweis „Comdirect API“ inline gebaut; DS-Baustein.
- src/Client/Components/Settings/View.fs:597 | styleguide.md §7.15 | niedrig | Link „Comdirect API“ ohne Mindesthöhe am Handy; `min-h-[48px] md:min-h-0` wie Zeile 257.
- src/Client/Components/Settings/View.fs:385 | styleguide.md §8 | niedrig | TAN-Text der Karte weicht vom Sheet ab; denselben Text über `ErrorDisplay.noticeWithLead`.
- src/Client/Components/Settings/View.fs:388 | styleguide.md §8 | niedrig | „TAN bestätigt“ (Karte) gegen „Ich habe bestätigt“ (Sheet); eine Beschriftung.
- src/Client/Components/Settings/View.fs:33 | styleguide.md §8 | niedrig | „Nicht konfiguriert“ neben „Eingerichtet“ und „Nicht eingerichtet“ (ING); einheitlich (hängt an der offenen Frage f03-nicht-eingerichtet).
- src/Client/Components/Settings/View.fs:414 | styleguide.md §8 | niedrig | „Wiederholen“ gegen „Erneut laden“ (Zeile 870); ein Wort.
- src/Client/Components/Settings/View.fs:527 | styleguide.md §2 und §5 `confirmDanger` | niedrig | „Bank trennen“ mit eigenem Rückfrage-Paar; DS-Baustein oder Variante in /styleguide.
- src/Client/Components/Settings/View.fs:659 | styleguide.md §2 (Fokusring) | niedrig | Kopf „ING Verbindung“ unterdrückt mit `focus:outline-none` jede Fokusanzeige; nur `focus:not(:focus-visible)`.
- src/Client/Components/Settings/View.fs:860 | styleguide.md §5 PageHeader „Wann nicht“ | niedrig | „Konten für den Import“ als `span` mit rohem `text-base`; Abschnittstitel über Preset (auch Zeile 805).
- src/Client/Components/Settings/View.fs:799 | styleguide.md §3 | niedrig | `min-h-[48px]` roh; `TouchTargets.minHeight`.
- src/Client/Components/Overview/Types.fs:437 | styleguide.md §8 | niedrig | Hauptknopf bei „ING-Abruf gesperrt“ heißt nur „Öffnen“; Ziel nennen.
- src/Client/Components/Styleguide/View.fs:583 | styleguide.md §5 Drift | niedrig | Galerie zeigt „Rufe ab…“ mit `sheetMessage` ohne Spinner; `sheetMessageBusy`.

## Acceptance criteria

Vorlage ist die Karte ING (banking-import-n4z2a) mit ihren Bausteinen `ingFormButtons`, `ButtonSize.Pair`, `Input.groupFor`. Entscheidungen Roman 2026-12-03 sind eingearbeitet (siehe Notes).

Statusanzeige der Karten:

- [ ] Die Karte „Sync-Einstellungen“ zeigt im Kopf keinen Verbindungsstatus mehr, nur den Titel. Nach dem Speichern steht weiter „Gespeichert“ (`Feedback.saved`).
- [ ] Die Karten Comdirect und ING zeigen ohne Einrichtung beide gelb „Nicht eingerichtet“ (Text und Punkt in derselben Farbe, `attention`). „Nicht konfiguriert“ kommt im Client nicht mehr vor.
- [ ] Ungespeichert: Wort und Punkt tragen dieselbe Farbe (heute Wort gelb, Punkt rot, View.fs:28/31).

Knöpfe:

- [ ] Bearbeiten Comdirect und Bearbeiten Sync-Einstellungen enden mit dem Paar „Abbrechen“ (Outline) neben der Hauptaktion wie `ingFormButtons`: am PC gleich breit, am Handy (412 px) in einer Zeile, Breite nach Text (wie heute in der Karte ING). Kein „Abbrechen“ als `ghost` in eigener Zeile mehr.
- [ ] Im Sheet „Abrufen“ sind „Abbrechen“ (TAN) und „Später“ (Ergebnis) `Button.Outline`. Ein einzelner Knopf („Schließen“) nimmt die volle Breite ein.
- [ ] „Bank trennen“ mit Rückfrage nutzt den DS-Baustein `confirmDanger` oder eine neue Variante davon, die in `/styleguide` steht.

Feld „Transaktionszeitraum“:

- [ ] Der Schieberegler ist durch ein Auswahlfeld ersetzt (`Input.selectField` bzw. das passende DS-Auswahlfeld, §7.5: fünf Optionen, kein `Segmented`) mit den Stufen 7, 14, 30, 60, 90 Tage, 48 px hoch am Handy, Label über `Input.groupFor` mit dem Feld verbunden.
- [ ] Ist ein Wert gespeichert, der keine Stufe ist (etwa 45), steht er als zusätzliche Option „45 Tage“ im Feld, bis eine Stufe gewählt wird. Die Server-Validierung (1 bis 90) bleibt unverändert. Test im Client-`update` oder in einer reinen Funktion für die Optionen.
- [ ] Der Tageswert in der Lesesicht nutzt `Presets.monoNumber` (tabellarische Ziffern), kein rohes `text-xl md:text-2xl`.

Begriffe und Texte (Styleguide §8):

- [ ] Karte und Sheet nutzen für die TAN denselben Text über `ErrorDisplay.noticeWithLead` und dieselbe Beschriftung des Knopfs: „Ich habe bestätigt“.
- [ ] „Wiederholen“ (View.fs:414) und „Erneut laden“ (View.fs:870) heißen auf der Seite Einstellungen beide „Erneut versuchen“.
- [ ] Der Hauptknopf bei „ING-Abruf gesperrt“ in „Zu tun“ (Overview/Types.fs:437) nennt das Ziel, etwa „Karte ING öffnen“; Wortlaut im Outcome.

Kleinere DS-Treue:

- [ ] Der blaue Hinweis „Comdirect API“ ist ein DS-Baustein (vorhandener oder neue Variante in `/styleguide`), sein Link hat am Handy 48 px Mindesthöhe (`min-h-[48px] md:min-h-0` über `TouchTargets`).
- [ ] Der Kopf „ING Verbindung“ zeigt einen Fokusring bei Tastatur (`focus:not(:focus-visible)` statt `focus:outline-none`).
- [ ] „Konten für den Import“ und der Titel bei View.fs:805 nutzen ein Preset für Abschnittstitel statt `span` mit rohem `text-base`. `min-h-[48px]` (View.fs:799) kommt aus `TouchTargets.minHeight`.
- [ ] Die Galerie in `/styleguide` zeigt „Rufe ab…“ mit `sheetMessageBusy` (Spinner).

Prüfung:

- [ ] Karten Comdirect und Sync bei 412 px und am PC neben der Karte ING verglichen (Screenshots im Outcome), Abweichungen nur die genannten. [human-eye]
- [ ] Der Layout-Sweep (`scripts/layout-states.mjs`) hat Zustände für Bearbeiten Comdirect und Bearbeiten Sync-Einstellungen am Handy, falls sie fehlen; Trefferflächen 48 px und `oneRow` für das Knopfpaar sind darüber geprüft.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-03. Entscheidungen Roman:

- Sync-Karte: kein Status im Kopf.
- Transaktionszeitraum: Auswahl mit Stufen statt Regler.
- „Nicht eingerichtet“ gelb für Comdirect und ING (Prüfliste f03-nicht-eingerichtet). **Begründete Abweichung von der freigegebenen Skizze ING** (`docs/ux/banking-import/skizze-ing/Main.dc.html` zeigt rot): Styleguide §2, Gelb heißt fehlt, Rot heißt Fehler.
- Knopfpaar am Handy ungleich breit in einer Zeile lassen (Prüfliste f03-knoepfe-breite).

Vom Conductor gesetzt, ohne Rückfrage: TAN-Knopf „Ich habe bestätigt“ (Text des Sheets, des häufigeren Wegs), Wiederholen-Knopf „Erneut versuchen“ (Wortlaut im Styleguide).

Hängt an banking-import-bf3v9 (laufende Aufrufe binden): beide ändern dieselben Knöpfe in `Settings/View.fs` und `Settings/State.fs`. bf3v9 setzt Sperren und Laufzustände, diese Task Anordnung, Varianten und Texte.

Offen in der Prüfliste Gruppe 30 und nicht Teil dieser Task: Kontowahl am Handy (Dropdown oder Sheet), ING-Sperre im Sheet rot oder gelb, Größe des Ergebnis-Kopfs, PC-Toast nach 5 s.

Die README banking-import nennt Texte der Karten an mehreren Stellen; Begriffe „Nicht konfiguriert“ und „TAN bestätigt“ im README_DELTA mitziehen.
