---
id: banking-import-kqj13
title: "Bankeinstellungen und Sheet nicht nach DS-Muster: Sync-Karte zeigt immer „Verbunden“"
status: backlog
type: bug
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [bestandsreview, captured]
related_adrs: []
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
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-03, raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Die Befunde zu „Nicht konfiguriert“ hängen an Romans offener Frage f03-nicht-eingerichtet in der Prüfliste (Gruppe 30).
