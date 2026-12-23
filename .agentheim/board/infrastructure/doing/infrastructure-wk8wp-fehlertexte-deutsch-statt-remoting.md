---
id: infrastructure-wk8wp
title: "Ohne Verbindung zeigt BB einen englischen Text von Fable.Remoting, bei Serverfehlern den rohen Text der Ausnahme"
status: doing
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
1. Eine Funktion neben `Retry.isNetworkError` (`src/Client/Retry.fs`) macht aus einer Ausnahme den Satz für Roman:
   - Status 0: „keine Verbindung zum Server“ (so steht es schon in `ruleTestLostText`), am Satzanfang groß.
   - Anderer Status mit deutschem Satz im Rumpf (`Propagate` in `Api.fs`, mit Kennung): dieser Satz.
   - Anderer Status ohne lesbaren Rumpf (etwa 502 vom Proxy): „Der Server antwortet mit Fehler <Status>“.
   - Jede andere Ausnahme (etwa eine nicht lesbare Antwort nach einem Deploy): „Die Antwort des Servers ließ sich nicht lesen. BB neu laden.“
   Der Satz endet ohne Punkt, wenn der Aufrufer einen anhängt („… ist unklar: {message}. Der Stand wird gleich neu gelesen.“). Der rohe Text geht in die Browser-Konsole. Alle 118 Stellen mit `ex.Message` in 15 Client-Dateien gehen darüber (54 davon in `Ledger/State.fs`).
2. Im Budget ist ein unklarer Ausgang nach einem Abbruch überall gelb (`LineWarning`). Heute sind Zuweisen, Verschieben, Pause und Target rot, Ausgleichen, „decken“ und Targets anwenden gelb.
3. `RulesError.DatabaseError`: fester deutscher Satz an den Client, Ausnahme ins Server-Log. Betroffen sind `delete_rule` und `reorder_rules` in `src/Server/Api.fs` und `create_rule`, `update_rule`, `restore_rule` in `src/Server/Rules/CommandHandlers.fs`. `getRule` hat keinen Aufrufer im Client und entfällt, samt Fall in `RemotingEndpointNegativeTests.fs`.
4. Derselbe Fehler an einer weiteren Stelle: `loadMonthStartHidden` (`Budgeting/QueryHandlers.fs`) hängt den Text der Ausnahme an seinen Satz. Fester Satz, Ausnahme ins Log. Der Worker sucht `.Message` in `src/Server` nach weiteren Wegen zum Client und nennt jede Stelle, die bleibt, mit Grund (`RulesEngine` bleibt: Der Text erklärt Roman sein Muster).

## Acceptance criteria
- [ ] Je Fall aus Punkt 1 ein Test mit dem ganzen Satz, dazu einer je Satzbau mit angehängtem Text (kein doppelter Punkt).
- [ ] Ein Test mit `[fable]` belegt am echten Fable.Remoting-Client, dass der Rumpf eines 500 als Satz mit Kennung ankommt.
- [ ] Kein `ex.Message` geht im Client noch direkt in einen sichtbaren Text. Ein Wächter mit Gegenbeweis hält das fest.
- [ ] Abbruch im Budget: überall gelb, Ablehnung überall rot.
- [ ] Ein Fehler der Datenbank in den Regel-Endpunkten steht mit Stack im Server-Log und erreicht den Client nur als fester Satz.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Stand nach budgeting-nv1td (Ablehnung geht beim Verlassen verloren) samt Review:
- Außerhalb des Panels steht oben die Aktion, darunter Kategorie und Grund (`namedLine` in `Budget/State.fs` setzt den Namen an das erste „: “). Jeder Satz mit Grund behält deshalb die Form „<Aktion>: <Grund>“, der Grund selbst beginnt nicht mit einem Punkt.
- Eine Ablehnung des Targets ist heute rot bei offenem Tab Target, sonst gelb. Mit „Ablehnung überall rot“ fällt der Unterschied weg, dann vereinfacht sich `feedbackWhereSeen`. In `BudgetAnswerPlaceTests.fs` wird `RefusedTone` dort `Some ToastError`, der Ton des Abbruchs gelb.
- `ApplyLostText` und `ruleTestLostText` haben schon einen festen deutschen Grund.

Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Aus der Backlog-Triage vom selben Tag, nicht im Browser nachgestellt. Berührt fast alle Client-Komponenten, deshalb allein in einer Welle.

## Verifier note (iteration 1)
FAIL: Der Pin-Knopf im Budget-Panel zeigte einen Abbruch rot als „Nicht gespeichert: …“ (Kriterium 4), weil `PinsSaved` Abbruch und Ablehnung nicht unterschied. Dazu passten zwei README-Sätze und ein Kommentar nicht. Vom Conductor behoben: `PinFault` trennt beide, der Abbruch steht gelb im Budget-Panel, im Block und im Sheet „Angepinnt“. Zwei Tests, vor dem Fix rot.
