---
id: infrastructure-wk8wp
title: "Ohne Verbindung zeigt BB einen englischen Text von Fable.Remoting, bei Serverfehlern den rohen Text der Ausnahme"
status: backlog
type: bug
context: infrastructure
created: 2026-12-23
completed:
depends_on: [budgeting-nv1td]
blocks: []
tags: [fehlertexte, client, remoting, regeln]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Hat das Handy kein Netz oder ist Tailscale aus, steht auf jeder Seite „Http error (0) from server occured while making request to …“. Bei Status 500 kommt derselbe englische Satz statt des deutschen Satzes mit Kennung aus dem Rumpf. Die Regel-Endpunkte schicken dazu den Text der Datenbank-Ausnahme an den Client und schreiben sie nicht ins Server-Log.

## What
1. Eine Funktion neben `Retry.isNetworkError` (`src/Client/Retry.fs`) macht aus einer Ausnahme den Satz für Roman. Alle 118 Stellen mit `ex.Message` in 15 Client-Dateien gehen darüber.
2. Im Budget ist ein unklarer Ausgang nach einem Abbruch überall gelb (`LineWarning`). Heute sind Zuweisen, Verschieben, Pause und Target rot, Ausgleichen, „decken“ und Targets anwenden gelb.
3. `RulesError.DatabaseError`: fester deutscher Satz an den Client, Ausnahme ins Server-Log. Betroffen sind `delete_rule` und `reorder_rules` in `src/Server/Api.fs` und `create_rule`, `update_rule`, `restore_rule` in `src/Server/Rules/CommandHandlers.fs`. `getRule` hat keinen Aufrufer im Client und entfällt.

## Acceptance criteria
- [ ] Status 0 ergibt „Keine Verbindung zum Server“ (Wortlaut nach Styleguide §8), Status 500 einen deutschen Satz, mit Kennung, wenn der Server eine liefert.
- [ ] Kein `ex.Message` geht im Client noch direkt in einen sichtbaren Text. Ein Wächter mit Gegenbeweis hält das fest.
- [ ] Abbruch im Budget: überall gelb, Ablehnung überall rot.
- [ ] Ein Fehler der Datenbank in den Regel-Endpunkten steht mit Stack im Server-Log und erreicht den Client nur als fester Satz.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt. Berührt fast alle Client-Komponenten, deshalb allein in einer Welle.
