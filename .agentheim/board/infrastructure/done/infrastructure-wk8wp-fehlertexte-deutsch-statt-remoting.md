---
id: infrastructure-wk8wp
title: "Ohne Verbindung zeigt BB einen englischen Text von Fable.Remoting, bei Serverfehlern den rohen Text der Ausnahme"
status: done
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

## Outcome

Ohne Verbindung steht jetzt überall „keine Verbindung zum Server“, bei einem Serverfehler der Satz mit Kennung. Alle 118 Stellen mit `ex.Message` im Client gehen über `Retry.failureText` (`src/Client/Retry.fs`). `Retry.isNetworkError` und die Wiederholungen sind unverändert.

**Grund eines gescheiterten Aufrufs**
- Die vier Sätze stehen wörtlich wie in der Task. Der rohe Text geht mit `console.warn` in die Browser-Konsole.
- Hinter „<Aktion>: “ steht „keine Verbindung …“ klein. Allein stehend beginnt der Grund groß (`ErrorDisplay.sentenceStart`, dazu Hinweise der Picker, `Feedback.stateHint` und einzelne Zeilen im Kassenbuch, bei Regeln und Steckbriefen).
- Sätze, die nach dem Grund weitergehen, nehmen seinen Punkt weg: Zuweisen, Verschieben, „Minus ausgleichen“, vier Sätze im Sheet „Abrufen“. Pause und Target taten es schon.

**Budget: Abbruch gelb, Ablehnung rot**
- Gelb sind jetzt Zuweisen, Verschieben, Rückgängig, Pause und Target, in der Zeile im Sheet, in der Leiste, an der Zeile von Targets prüfen und im Panel „Anpassen“.
- Die abgelehnte Target-Änderung ist auch bei geschlossenem Tab rot. `feedbackWhereSeen` entfällt, die Frage „sieht man das Formular?“ beantwortet `formSeen`.
- Im Dialog Targets anwenden steht der Abbruch einer Pause gelb (`PreviewPauseLost`, neu `Feedback.rowLost`, auch auf `/styleguide`).

- Anpinnen (Conductor, nach Verifier-FAIL): Ein Abbruch steht gelb als „Ob gespeichert wurde, ist unklar: <Grund>.“, eine Ablehnung rot, im Budget-Panel, im Block und im Sheet „Angepinnt“ (seit dem Review-Lauf `SaveFailure` aus `Budget/Categories.fs`). Zwei Tests in `OverviewPinsTests.fs`, vor dem Fix rot. Danach die 76 Tests „Angepinnt“, `npm run build` und beide Wächter grün, das volle Gate läuft am Endstand.

**Server**
- `Rules.CommandHandlers.storageFailed` schreibt die Ausnahme mit Stack ins Log („[Regeln] <Vorgang> fehlgeschlagen: …“). Der Client bekommt „BB konnte die Regeln nicht speichern. Der Grund steht im Server-Log.“ für `create_rule`, `update_rule`, `restore_rule`, `delete_rule` und `reorder_rules`.
- `getRule` ist weg, samt Fall in `RemotingEndpointNegativeTests.fs`.
- `loadMonthStartHidden` gibt einen festen Satz zurück, die Ausnahme steht im Log. Am Code gesehen: `frameOf` fing den alten Text schon ab, er kam nie beim Client an.
- `rulesErrorToString` und `ynabErrorText` setzen vor `DatabaseError` und `NetworkError` nichts mehr. Sonst stünde „Datenbankfehler bei delete: keine Verbindung zum Server“ und „Netzwerkfehler: Interner Fehler im Server …“.

**`.Message` in `src/Server`, was bleibt**
- `RulesEngine.fs` 147: erklärt Roman sein Muster (Task).
- `BankImport.fs` 674: kein Text einer Ausnahme, `error.Message` ist der feste Satz der Bankquelle.
- Nur Log, nach außen ein fester Satz: `Api.fs`, `UserStore.fs`, `BotApi.fs`, `BankImport.fs` 612, `Ing/*`, `Budgeting/Persistence.fs`, `Budgeting/CommandHandlers.fs`, `Budgeting/Categories.fs`, `Budgeting/QueryHandlers.fs`. Bei „Buchungen ohne Kategorie zählen“ und `Error (string ex)` der Kette im selben Modul loggt der Aufrufer den Grund und meldet `BbMonthUnreadableText`.
- `Ledger/CommandHandlers.fs` 497 (`LedgerWriteFailed`): geht ins Log, nach außen nur die Anzahl (`describeFailure`).
- `Persistence.fs` 196 und 219 (Verschlüsselung): Beim Lesen fällt der Text weg, beim Speichern fängt der Endpoint die Ausnahme und meldet einen festen Satz.
- `ServerConfig.fs` 142 beim Start, `ex.Message.Contains` in Migrationen, die Definition `override this.Message`: kein Weg zum Client.

**Kriterien und Tests**
1. „Der Grund eines gescheiterten Aufrufs auf Deutsch“ (`RetryTests.fs`): acht Fälle mit ganzem Satz, die Teilung der Leiste, der große Anfang, dreizehn Satzbauten mit angehängtem Text ohne doppelten Punkt, die vier von „Minus ausgleichen“ in `BalanceClientTests.fs`. Vor dem Fix 10 von 11 Tests rot, drei der Satzbauten und die in `BalanceClientTests.fs` kamen danach dazu.
2. `[fable]` in `scripts/remoting-roundtrip.test.mjs`: Der echte Server scheitert, die Seite zeigt den Satz mit Kennung. Dazu 502 vom Proxy und eine nicht lesbare Antwort. `ledger-read-retry.test.mjs` prüft „Keine Verbindung zum Server“ bei Status 0.
3. Wächter „Client: kein roher Text einer Ausnahme“ in `StructureGuardTests.fs` mit acht Gegenbeweisen. Einzige erlaubte Stelle ist die Konsole in `Retry.fs`.
4. `BudgetAnswerPlaceTests.fs` prüft den Ton je Ablehnung und Abbruch auf jedem Weg, vor dem Fix 9 von 16 rot. Bestehende Tests mit „Abbruch rot“ sind angepasst.
5. „Scheitert die Datenbank, bekommt der Client nur einen festen Satz“ (`RuleCommandHandlerTests.fs`, fünf Vorgänge) und ein Fall in `BudgetMonthStartTests.fs`. Beide liefen erst nach dem Fix, ihr Rot davor ist nicht belegt.
6. Gate: `VERIFY: PASS (dotnet 7365 grün, node 581 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-wk8wp.gate.log`. Danach keine Datei geändert. Es ist der zweite volle Lauf auf demselben Stand: Im ersten (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-wk8wp.gate-lauf1.log`) lief ein `[fable]`-Test der Regel-API in die Zeitgrenze, weil der Rechner von 18:19:38 bis 18:24:33 schlief (Deckel zu, `pmset -g log`). Einen Lauf davor habe ich abgebrochen, um Tests zu ergänzen. Sweeps nicht gelaufen, sie gehören an den Endstand.

**Bilder** (gemockte Antworten)
- Ohne Verbindung: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/wk8wp-handy-ohne-verbindung.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/wk8wp-pc-ohne-verbindung.png`
- Abbruch im Budget: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/wk8wp-handy-abbruch-budget.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/wk8wp-pc-abbruch-budget.png`

**Vom Worker entschieden** (für die Prüfliste)
- Kategorien verwalten: Ein Abbruch steht gelb als „Ob gespeichert wurde, ist unklar: <Grund>.“, vorher rot „Nicht gespeichert: …“. Die Task nennt die Seite nicht einzeln, „überall gelb“ habe ich auf sie bezogen (`SaveFailure`).
- Leiste Monatserster: Lehnt der Server das Ausblenden ab, ist die Meldung jetzt rot (vorher gelb). Ein Abbruch heißt gelb „Ob das Ausblenden gespeichert ist, ist unklar: …“.
- Sheet „Abrufen“: „Der Abruf brach ab: <Grund>. Bitte neu abrufen.“ statt „Die Verbindung zum Server brach ab (<Grund>). …“. Mit den neuen Gründen wäre der alte Satz doppelt oder bei einem Serverfehler falsch.
- Vorschau Targets anwenden: Bricht „Rückgängig“ ab, heißt die Zeile „Unklar, ob die Pause bei Kleidung aufgehoben ist: …“ statt „Pause bei Kleidung nicht aufgehoben: …“.

**Nicht geändert:** Außerhalb des Budgets bleibt ein Abbruch in der Farbe von heute, etwa im Kassenbuch rot. Beim Muster-Test steht weiter für jeden gescheiterten Aufruf `ruleTestLostText`.

**README:** Delta für infrastructure im Block, dazu `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-wk8wp.delta-budgeting.iter-1.json`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-wk8wp.delta-categorization.iter-1.json` und `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-wk8wp.delta-banking-import.iter-1.json`. Alle vier enden in `check:readme-delta` mit Exit 0, keine Einträge zum Nachlesen, budgeting mit `--hand`, die anderen mit `--also budgeting=<Delta>`, weil `feedbackWhereSeen` nur dort steht. ledger, factsheets, design-system und ynab-sync durchsucht (Http error, Netzfehler, Abbruch, getRule): kein Satz wird falsch, kein Delta. `standards/frontend/styleguide.md` ist im Diff nachgezogen.

Zwei Handänderungen für budgeting, weil der Anker „Rückgängig“ mehrfach vorkommt (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-wk8wp.hand-budgeting.md`):

- ALT: wird rot („Pause bei <Name> nicht aufgehoben:“ mit Grund) mit „Erneut“.
  NEU: wird rot („Pause bei <Name> nicht aufgehoben:“ mit Grund) mit „Erneut“; bricht der Aufruf ab, wird sie gelb („Unklar, ob die Pause bei <Name> aufgehoben ist:“ mit Grund), auch mit „Erneut“ (infrastructure-wk8wp).
- ALT: sonst mit ihrem Namen in der Leiste (`previewPauseAwayText`).
  NEU: sonst mit ihrem Namen in der Leiste (`previewPauseAwayText`), der Abbruch gelb (`previewPauseLostAwayText`), die anderen rot.

**Kann-Sammlung (ledger):** Beim Schreiben im Kassenbuch steht ein Abbruch rot als „Nicht geändert: keine Verbindung zum Server“, obwohl der Ausgang offen ist. Nur Fragen und „Neue Buchung“ behandeln das eigens.
