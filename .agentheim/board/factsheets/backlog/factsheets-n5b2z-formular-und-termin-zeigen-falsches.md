---
id: factsheets-n5b2z
title: "Steckbrief-Formular und Termin zeigen Falsches oder verstecken Fehler"
status: backlog
type: bug
context: factsheets
created: 2026-12-17
completed:
depends_on: []
blocks: []
tags: [captured, bestandsreview]
related_adrs: []
related_research: []
prior_art: []
---

## Why
G2 aus dem Bestandsreview factsheets vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-factsheets.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Stört im Alltag beim Befüllen der Steckbriefe.

## What
- src/Client/Components/Factsheets/View.fs:706 (Value 701-704) | standards/frontend/styleguide.md §2 „Datumsfeld“ | hoch | `Invalid` aus `form.RunsUntil = InvalidDate _` ableiten wie in den Einstellungen.
  Ein gelöschtes Zeichen in einem gültigen „läuft bis“ leert das ganze Feld, im Formular bleibt die ungültige Eingabe. „Speichern“ meldet dann ein falsches Datum an einem leeren Feld. Mit Fehler steht der Hinweis doppelt.
- src/Client/Components/Factsheets/View.fs:638-641 (Text 857) | README factsheets „Kosten und Rhythmus“ | hoch | Das Target auch für Kategorien ohne Steckbrief liefern (`CategoryWithoutFactsheet`) oder den Satz weglassen.
  Beim ersten Steckbrief einer Kategorie steht dort immer „Kategorie ohne Target“, auch wenn sie eines hat.
- src/Client/Components/Factsheets/State.fs:201 (dazu 207-208, 224; Anzeige View.fs:860) | standards/frontend/styleguide.md §7.13 Platz 2, §5 `Viewport.focusAndReveal` | hoch | Nach einer Ablehnung das erste Feld mit Fehler ins Bild holen, allgemeine Meldungen beim Speichern-Knopf zeigen.
  Am Handy steht „Speichern“ fest im Kopf, Fehler stehen am Feld oder ganz unten. Liegt die Stelle außerhalb des Bilds, passiert nach dem Tippen sichtbar nichts. Am Gerät ungeprüft.
- src/Client/Components/Factsheets/Types.fs:168-170 | README factsheets „Frühester Kündigungstermin“ | mittel | „sonst verlängert bis“ mit `Shared.Factsheets.periodEnd` vom gespeicherten Datum aus rechnen.
  Läuft bis 31.01., Verlängerung ein Monat: Für die Periode bis 28.02. steht „sonst verlängert bis 28.03.“, die Terminregel nennt den 31.03. Betroffen sind nur Enden am 29. bis 31.
- src/Server/Validation.fs:1158 | README factsheets, Aggregat Steckbrief | niedrig | Zwischen unbekannter und nicht anheftbarer Kategorie trennen wie `validateNoFactsheetNeeded`.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-17, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Bugfix nur mit Regressionstest, der vor dem Fix rot ist (Test-Doktrin).
