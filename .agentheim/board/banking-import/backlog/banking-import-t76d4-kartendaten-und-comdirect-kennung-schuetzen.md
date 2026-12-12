---
id: banking-import-t76d4
title: "Daten aus der Bank und Zugangsdaten schützen: Kartennummer aus dem öffentlichen Repo, Comdirect-Kennung verschlüsselt"
status: backlog
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [captured, bestandsreview]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G1 (Daten aus der Bank und Zugangsdaten: Kartennummer im öffentlichen Repo, Comdirect-Kennung unverschlüsselt (hoch, 3 Befunde, banking-import)). Echte Buchungsdaten im Test und Zugangsdaten, die schwächer geschützt sind als bei der ING.

## What
Alle Befunde der Gruppe G1 aus `.agentheim/knowledge/reviews/2026-12-12-banking-import.md` beheben. Befunde mit „(asr13)“ stehen auch in der Kann-Sammlung banking-import-asr13 und werden dort mit dieser Task gestrichen.

- src/Tests/ComdirectDecoderTests.fs:196 | CLAUDE.md Security-Fallen (keine Kontodaten oder echten Buchungen in Tests, Repo öffentlich) | hoch | Die Memos in Zeile 196 und 200 tragen ein maskiertes Kartennummer-Fragment (erste sechs und letzte vier Ziffern), eine Händler-Telefonnummer und genaue Tage; durch erfundene Werte mit derselben Form ersetzen. Die Git-Historie bleibt, wie sie ist (Entscheidung Roman, 2026-12-12).
- src/Server/Api.fs:220 | standards/backend/overview.md Konventionen (Comdirect-Zugangsdaten liegen verschlüsselt); README „ING-Einstellungen“ (Kennung verschlüsselt) | mittel | `comdirect_username` und `comdirect_client_id` (Zeile 218) mit `encrypted = true` speichern wie die ING-Kennung.
- src/Tests/ComdirectIntegrationTests.fs:126 | .claude/rules/test-doctrine.md Punkt 12 (nie mit echten Schlüsseln und falschem Passwort anmelden) | mittel | Den Fall „handles invalid credentials gracefully“ löschen, `ComdirectHttpTests.fs` deckt 400 und 401 gegen die Fake-Bank (asr13).

## Acceptance criteria
- [ ] Im Refinement festzulegen.

## Notes
Angelegt per `quick-capture` am 2026-12-12 aus `/architecture-review banking-import`, roh und unverfeinert. Bewusst groß; kleiner geschnitten wird im Refinement (`agentheim:modeling`), wenn Roman das will. Bericht: `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`.

**Entscheidung Roman, 2026-12-12: Die Git-Historie wird nicht umgeschrieben.** Das Fragment kam mit `78549e5a` (19.05.2026) ins Repo, das seit damals öffentlich ist. Ein Umschreiben würde rund 2400 Commit-Hashes ändern, die Hash-Verweise in Board, Protokoll und CLAUDE.md brechen und den Deploy-Remote betreffen; die PR-Refs auf GitHub und schon gezogene Kopien erreicht es nicht. Bereinigt wird nur der heutige Stand. Vorschlag fürs Refinement: ein Wächter, der maskierte Kartennummern (Form `\d{4} \d{2}XX XXXX \d{4}`) in `src/` und `.agentheim/` findet.
