---
id: ledger-g6jy5
title: "„Fragen an dich“ in der Übersicht, eine nach der anderen"
status: done
type: feature
context: ledger
created: 2026-12-22
completed:
depends_on: [ledger-p2hd0]
blocks: []
tags: [frontend, multi-user, uebersicht, durchgehen]
related_adrs: [0086, 0087]
related_research: []
prior_art: [ledger-v6s7c, ledger-s1weh]
---

## Why
Lena soll ihre Fragen ohne Filter finden.

## What
Eintrag „n Fragen an dich“ in „Zu tun“ statt „Rückfragen an Lena offen“ (`Client/Components/Overview/Types.fs:384`). Ein Tipp öffnet die vorhandene Durchgehen-Karte mit eigener Schlange, Hauptknopf „Erledigt“. Kein zweiter Karten-Baustein.

Texte und Aufbau nach der Skizze: Der Eintrag heißt „n Fragen an dich“ und steht zuerst in „Zu tun“. Eigene offene Fragen an andere stehen als „n Fragen an <Name> offen“ am Ende.

## Acceptance criteria
- [ ] GIVEN zwei offene Fragen an mich THEN zeigt die Übersicht „2 Fragen an dich“; der andere Nutzer sieht seine eigene Zahl; bei null fehlt der Eintrag.
- [ ] Ein Tipp öffnet die älteste Frage; „Erledigt“ führt zur nächsten, nach der letzten steht das Ende.
- [ ] Kategorie und Memo lassen sich auf der Karte ändern, die Frage bleibt dabei offen. „Erledigt“ setzt keinen Prüfvermerk.
- [ ] Gelöschte und zurückgehaltene Buchungen stehen nicht in der Schlange.
- [ ] Das normale Durchgehen verhält sich wie vorher.
- [ ] `npm run skizze:vergleich -- ledger-g6jy5` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Die Karte behält Payee ändern, Vorschläge, Aufteilen, Regel anlegen und Details; neu ist das Feld Memo. Der Wechsel zwischen Feldern schließt die Tastatur bei 412 px nicht.
- [ ] „<Fragender> fragen“ gibt die Frage zurück und zeigt die nächste, „Später“ lässt sie offen. Wischen: rechts „Erledigt“, links „Später“.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Entscheidungen Roman, 2026-12-22: Nutzer ohne Login, Rechte und Passwort. Nur zuweisen, ohne Fragetext und Antwort. Nachricht 5 Minuten nach der letzten Frage, nur Name und Zahl. Skizzen vor dem Bau.

Skizze von Roman freigegeben am 2026-12-22. Skizzen: `design/skizzen/ledger-g6jy5/` (`uebersicht`, `fragen`).

Dateien: `Shared/Api.fs`, `Server/Api.fs`, `Server/Ledger/{QueryHandlers,Persistence}.fs`, `Client/Components/Overview/*`, `Client/Components/Ledger/{Types,State,View}.fs`, `Client/{State,Types}.fs`, `scripts/durchgehen.test.mjs`.

## Outcome

Die Übersicht zeigt „n Fragen an dich“ zuerst in „Zu tun“, eigene offene Fragen an andere stehen als „n Fragen an <Name> offen“ am Ende. „Ansehen“ öffnet die Seite „Fragen an dich“ (`#/fragen`): dieselbe Karte wie das Durchgehen mit eigener Schlange, älteste Frage zuerst, Hauptknopf „Erledigt, weiter“ ohne Prüfvermerk.

**Wo**
- Server: ein Endpoint `getOpenQuestionEntries` (`src/Shared/Api.fs`, `src/Server/Api.fs`, `src/Server/Ledger/{QueryHandlers,Persistence}.fs`) für Übersicht und Schlange, ohne gelöschte und wartende Buchungen. Zahl und Schlange kommen damit aus derselben Quelle.
- Client: `ReviewSession.Kind` (`ReviewWalk` oder `QuestionWalk`) in `src/Client/Components/Ledger/{Types,State,View}.fs`, dort `settleQuestionWalk` für alles nach einer Antwort. Übersicht in `Components/Overview`, Route in `src/Client/{Types,State,View}.fs`.
- Bausteine: `ReviewCard.askedBy`, `ReviewCard.optionalField`, `ConfirmWord` am Wisch, `CategoryPicker.popoverRevealed`. Kein zweiter Karten-Baustein. Styleguide (Seite und `standards/frontend/styleguide.md`) nachgezogen.

**Belege**
- Gate: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g6jy5.gate.log`, `VERIFY: PASS` (dotnet 7135 grün, 4 übersprungen mit „requires .env“, node 558 grün). Ein erster Lauf war rot (`ledger-g6jy5.gate-1-rot.log`): Die neue Route fehlte in `KNOWN_ROUTES` von `scripts/screenshot-route.mjs`, nachgetragen. Danach keine Datei im Worktree geändert. Sweeps nicht gelaufen (sichtbare UI-Änderung, nach dem Review-Lauf fällig).
- `npm run skizze:vergleich -- ledger-g6jy5`: Exit 0, keine Unterschiede. `vergleich.mjs` trägt eine Ausnahme für die Höhe der Karte (Abweichung 1) und nimmt den Knöpfen die Klassen `disabled:`, die `Button.view` immer trägt und die Skizze nicht zeigt.
- Alle Reihenfolgen von „Erledigt“, „Später“, Rückfrage, „Rückgängig“, „Erneut“, Antworten, verlorenen Antworten und verspätetem Neulesen: `src/Tests/LedgerQuestionWalkTests.fs`, Tiefe 7 gegen einen kleinen Server als Orakel. Tiefe 8 lief beim Bau einmal und fand einen Fehler (offene Frage ging nach verlorener Antwort auf „Rückgängig“ verloren), behoben und als eigener Fall getestet.
- Sechs Mutanten in `State.fs` und `Types.fs`: fünf rot, einer („Neulesen überspringt die Karte während Rückgängig“) überlebte. Dafür gibt es jetzt einen Fall; gegen den Mutanten ist er nicht noch einmal gelaufen.
- Die Tests entstanden zusammen mit dem Code, nicht davor.
- Das normale Durchgehen: `LedgerReviewClientTests`, `LedgerReviewSplitClientTests` und die fünf vorhandenen Fälle in `scripts/durchgehen.test.mjs` laufen unverändert grün, kein Fall abgeschwächt.
- Browser: Happy Path am Handy, Höhe der Seite bei 320, 412, 1024 und 1440 px, Fokus im Memo (drei Fälle in `scripts/durchgehen.test.mjs`).
- Bilder (erfundene Daten, 412, 1024 und 1440 px): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g6jy5-shots/`.

**Abweichungen von der Skizze**
1. Am PC steht unter dem Hauptknopf die Tastenleiste, die Karte ist dadurch 85 px niedriger. Grund: BB hat die Leiste beim Durchgehen heute, die Skizze zeigt sie nicht und streicht sie nicht. In `vergleich.mjs` als `ausnahmen` eingetragen.
2. Am PC fehlt der Satz „Wischen: …“, die Zeile ist dort leer wie beim Durchgehen. Grund: Mit der Maus wird nicht gewischt. Der Vergleich prüft keine Texte.

**Entscheidungen, die Skizze und Task offenließen**
1. „Erledigt, weiter“ wartet auf die Antwort wie „Passt, weiter“, „Roman fragen“ geht sofort weiter wie „Lena fragen“ beim Durchgehen. Scheitert es, kommt die Karte zurück.
2. Ende: „Keine Frage mehr offen“ in Grün oder „Noch 1 Frage offen“ neutral, wenn mit „Später“ etwas liegen blieb, darunter „3 Fragen durchgegangen.“. Solange die letzte Antwort fehlt, steht „Einen Moment“. Grund: Das Ende soll keine offene Frage verschweigen.
3. „Eigene“ Fragen an andere sind die, die der Nutzer dieses Geräts gestellt hat. Fragt Max Lena, sieht Roman das nicht in „Zu tun“. Kennt BB den Nutzer nicht, zählt jede offene Frage.
4. Der Eintrag „n Fragen an <Name> offen“ führt weiter zum Filter „An <Name>“. Der zeigt alle Fragen an diesen Nutzer in Konten im Budget; ab drei Nutzern oder bei Konten außerhalb kann die Zahl abweichen.
5. Bei einer Frage steht „Von Roman · heute 20:14“ ohne „zuletzt“, mehrere Fragende stehen als „Von Max und Roman“.
6. Scheitert das erste Laden der Fragen, steht in „Zu tun“ der Fehler mit „Erneut versuchen“, auch wenn anderes zu tun wäre. Grund: Sonst fehlten die Fragen still. Ein späteres Scheitern behält den letzten Stand.
7. Das Memo öffnet als Sheet, am PC als Dialog, mit dem Editor aus „Details“. Das Ergebnis steht in der Zeile unter dem Hauptknopf mit „Rückgängig“, kein Toast.
8. Tastatur bei 412 px: Jedes Feld der Karte öffnet sein eigenes Sheet, zwei Eingabefelder stehen nie zugleich da. Einen direkten Wechsel mit offener Tastatur gibt es deshalb nicht. Getestet ist, dass das Memo den Fokus beim Speichern und nach einer Ablehnung behält; zwischen Memo und Kategorie geht die Tastatur mit dem Sheet zu.
9. „Erledigt“ in „Details“ lässt das Detail stehen. Nach dem Schließen oder über den Hauptknopf geht es weiter.
10. Die Auswahl der Kategorie liegt am PC in der Karte, die dort selbst scrollt, und rückt sich ins Bild. Bei 1024 × 768 verdeckt sie das Feld „Kategorie“.
11. Die Bestätigung nach „Erledigt“ heißt „Frage erledigt · <Payee> · Rückgängig“ wie beim Durchgehen.
12. Die Marke vor beiden Einträgen ist die Umriss-Flagge der Skizze (16 px), vorher war sie gefüllt.

**Tests geändert**
- `OverviewTodoTests`: Der Fall „Offene Fragen ohne Namen“ (Bug aus dem Review zu ledger-p2hd0: ohne Nutzerliste zeigte die Übersicht „Alles erledigt“) ist durch „Scheitern die offenen Fragen …“ und „Kennt BB den Nutzer des Geräts nicht …“ ersetzt. Der alte Weg ist weg: Die Namen kommen jetzt mit den Fragen, die Nutzerliste spielt dafür keine Rolle mehr.
- Kein neuer Zustand im Layout-Sweep, die Obergrenze von 66 ist erreicht. Die Höhe der Seite prüft der Browser-Fall oben.

**README-Deltas**, alle Exit 0, geprüft im Haupt-Repo gegen `main` (abf35938). Im Worktree endet die Prüfung für ledger und infrastructure mit Exit 1, weil dort noch die README vor ledger-g47hp liegt.
- ledger: Block `README_DELTA`, mit `--hand` (Paar unten) und `--keep "QuestionCounts" --keep "An dich"`. Grund: Beide Begriffe stehen noch richtig beim Filter des Kassenbuchs, die Übersicht nutzt sie nicht mehr.
- design-system: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g6jy5.delta-design-system.iter-1.json`
- infrastructure: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g6jy5.delta-infrastructure.iter-1.json`
- budgeting: nur eine Handänderung, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-g6jy5.hand-budgeting.md` (nach dem Verifier-FAIL in Iteration 1: „Fragen an dich“ steht über „Zu verteilen ist im Minus“)
- Ganz nachlesen (ledger): WartendeVerwerfen passt, `EntryFlagChangedInBb` passt, `ValuationRecorded` passt.

**Handänderungen ledger-README**
- ALT: gedachte Formen: „Fragen an dich“ in der Übersicht kommt mit ledger-g6jy5, eine Nachricht über ntfy meldet neue Fragen seit
  NEU: gedachte Formen: „Fragen an dich“ in der Übersicht gibt es seit ledger-g6jy5, eine Nachricht über ntfy meldet neue Fragen seit

**Für den Conductor**
- `main` enthält inzwischen ledger-g47hp (Nachricht über ntfy). Die README-Deltas sind gegen diesen Stand geprüft, das Gate lief auf dem Stand davor (6516ec8d). Beim Zusammenführen gibt es nach einer Probe einen Textkonflikt: die Import-Zeile aus `./user-fixture.mjs` in `scripts/layout-states.mjs`, richtig sind beide Namen, `LENA_ID` und `notifications`.
- Die Nachricht über ntfy öffnet heute die Adresse aus `BB_PUBLIC_URL`. Ob sie direkt auf `#/fragen` führen soll, steht in keiner der beiden Tasks.

### Nach dem Review-Lauf (2026-12-23)

- Behoben: Eine veraltete Liste des Kassenbuchs verdeckte die Frage, „Erledigt, weiter“ sendete dann nichts. Eine offene Eingabe (Memo, Payee) hält die Karte jetzt fest.
- Neue Texte: „Frage ist erledigt“ und „Frage geht an <Name>“ als Sperrgrund, „Keine Frage gefunden“ am Ende, wenn BB die Nutzer nicht laden konnte.
