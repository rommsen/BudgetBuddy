---
id: ledger-h5d5q
title: "Buchung anlegen und aufteilen: falsches Datum, 1 Cent Abweichung und doppeltes Absenden kommen still durch"
status: backlog
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Gruppe G2 aus dem Bestandsreview ledger vom 2026-12-22, von Roman zur Task gewählt.

## What
Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`, Gruppe G2.

- src/Client/Components/Ledger/View.fs:5094 | standards/frontend/styleguide.md §2 „Datumsfeld“ | hoch | In „Neue Buchung“ die ungültige und die leere Datumseingabe im `CaptureState` halten, rot zeigen und „Buchung anlegen“ mit Feldfehler ablehnen.
  Heute verwirft `OnChange` sie. Die Buchung bekommt das alte Datum (meist heute), im Feld steht ein anderer Text.
- src/Shared/Domain.fs:173 (Toleranz 149, auch src/Server/Ledger/CommandHandlers.fs:1582) | ADR 0006 Punkt 4 | hoch | Beim Speichern einer Aufteilung die Summe genau verlangen, mit kaputt- und intakt-Test.
  Eine Aufteilung darf heute um 1 Cent danebenliegen, der Cent fehlt dann im Budget. Der Replay prüft mit derselben Funktion (Ledger/Domain.fs:558): die strengere Regel nur beim Schreiben anwenden, sonst werden gespeicherte Ereignisse unlesbar.
- src/Server/Ledger/CommandHandlers.fs:1233 (Vertrag src/Shared/Domain.fs:1292, Id aus src/Server/Api.fs:384) | ADR 0084 Punkt 8 und ADR 0066 als Muster | mittel | `LedgerBookingRequest` eine Id je Formular geben und bei vorhandener Buchung diese zurückgeben.
  Geht die Antwort verloren, bucht ein zweiter Tipp doppelt.
- src/Server/BotApi.fs:39 | src/Server/Validation.fs:881 (Regel nur auf einem von zwei Schreibwegen) | mittel | In `botTargetOf` auch ein geschlossenes Konto und das Import-Konto ablehnen.

Entscheidung Roman, 2026-12-22 (Frage aus dem Komplexitäts-Review): Die Sperre für Aufteilungen mit `import_id` aus YNAB fällt weg (`foreignImportIdChangeReason`, src/Server/Ledger/CommandHandlers.fs:1643 und 1876, Lesepfad 1663). Solche Buchungen lassen sich wieder ändern und aufheben. ADR 0058 (Split-Schreibweg nach YNAB) Punkt 2 braucht dafür einen Nachtrag.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-22, raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Die Task ist bewusst groß, kleiner geschnitten wird beim Verfeinern.
