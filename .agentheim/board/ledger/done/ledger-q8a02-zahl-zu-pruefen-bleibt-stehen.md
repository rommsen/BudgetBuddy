---
id: ledger-q8a02
title: "Zahl „zu prüfen“ in der Seitenleiste und „n durchgehen“ im Kopf bleiben nach dem Prüfen stehen"
status: done
type: bug
context: ledger
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [kassenbuch, uebersicht, client]
related_adrs: []
related_research: []
prior_art: [ledger-etfe2]
---

## Why
Prüft Roman im Kassenbuch auf einem einzelnen Konto (Taste G, Wisch, Stapel), bleiben die Zahl an „Übersicht“ und „n durchgehen“ im Kopf auf dem alten Wert, bis er die Übersicht betritt. Ist alles geprüft, steht dort weiter „5 durchgehen“. In „Alle im Budget“ stimmt der Kopf, die Seitenleiste nicht.

## What
Nach jeder gelungenen Änderung, die den Prüfstand berührt, lädt die Wurzel die Zahl neu, auch wenn die Übersicht nicht offen ist. Heute setzt sie nur `RecentLoaded` (`Overview/State.fs`), und `overviewCmd` (`src/Client/State.fs`) schickt nur bei `CurrentPage = Overview` und kennt den Prüfvermerk nicht. `headerReviewCount` (`Ledger/View.fs`) nimmt im Einzelkonto diese Zahl.

## Acceptance criteria
- [ ] GIVEN ein einzelnes Konto WHEN Roman eine Buchung prüft (Taste, Wisch, Stapel) THEN stimmen Seitenleiste und Kopf danach, ohne die Seite zu wechseln.
- [ ] Dasselbe nach „Rückgängig“, Löschen, Verwerfen und Anlegen.
- [ ] Eine gescheiterte Änderung lässt die Zahl stehen.
- [ ] Mehrere Prüfungen kurz hintereinander enden auf dem richtigen Wert (eine alte Antwort überschreibt keine neuere).
- [ ] Regressionstest am `update` der Wurzel, vor dem Fix rot. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt. Reine Anzeige, kein Geld und keine Daten falsch.

## Outcome

`changesReviewStand` in `src/Client/Components/Ledger/State.fs` sagt je Antwort, ob sie die Zahl der zu prüfenden Buchungen geändert haben kann. Dann schickt die Wurzel (`overviewCmd` in `src/Client/State.fs`) das vorhandene `CountsNeeded` der Übersicht, auf jeder Seite. Es liest genau die Abfrage, aus der Seitenleiste und Kopf ihre Zahl nehmen.

**Welche Antworten zählen**
- Prüfvermerk einzeln, per Wisch, „Passt“ im Durchgehen und für die Auswahl, je mit „Rückgängig“.
- Anlegen, Verwerfen, Löschen, Wiederherstellen, „Ist neu“, Dublette verwerfen und zurückholen, Gegenbuchung zurückholen.
- Übertrag setzen, wechseln und lösen (auch über die Kategorie) und Aufteilung, je mit „Rückgängig“, wenn sich etwas geändert hat. Der Server legt Gegenbuchungen als `Uncleared` an, sie zählen als „zu prüfen“ (`transferPairEvents`).
- Nicht: Kategorie ohne Übertrag, Memo, Betrag, Payee, Rückfrage. Sie ändern den Prüfstand auf dem Server nicht.

**Alte Antworten und Flackern.** Die Übersicht nummeriert ihre Anfragen schon (`RecentRequest`), eine überholte Antwort fällt weg. Bis zur neuen Antwort bleibt die alte Zahl stehen. Auf der offenen Übersicht geht entweder das ganze Neuladen hinaus (Anlegen, Verwerfen, Rückfrage wie bisher) oder nur die Zahl, nie beides.

**Gegen das Vergessen.** Die Tabelle `changeAnswers` in `src/Tests/LedgerChangeFollowUpsTests.fs` hat eine Spalte `ReviewStand`. Eine neue Nachricht mit `Result` macht den vorhandenen Abgleich rot, bis sie eingeordnet ist.

**Entschieden, weil die Task es offen ließ**
- Ein Prüfvermerk, der auf dem Server nichts ändert, liest die Zahl trotzdem neu: dann hat ein anderes Gerät geprüft, und die Zahl hier ist alt.
- Geht beim Anlegen im Kassenbuch nur die Antwort verloren, bleibt die Zahl stehen wie bei jeder gescheiterten Änderung. Liste und Kontostände laden dort wie bisher.

**Tests:** 40 Fälle in „Kassenbuch: Zahl zu prüfen in Seitenleiste und Kopf“, am `update` der Wurzel. Vor dem Fix 24 rot: je zählender Antwort „expected 1, actual 0“, die offene Übersicht, und zwei Prüfungen hintereinander (erwartet 3, war 4, weil beide Anfragen dieselbe Nummer trugen). Die Fälle für gescheiterte und unveränderte Antworten waren vorher schon grün und sichern die Grenze ab. Im Browser habe ich die Änderung nicht eigens angesehen.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-q8a02.gate.log`, `VERIFY: PASS` (dotnet 7329, node 567). Danach keine Datei geändert. Einen ersten Lauf habe ich kurz nach dem Start abgebrochen, um den Kommentar an `CountsNeeded` nachzuziehen. Sweeps liefen nicht.

**README:** Delta ledger geprüft, Exit 0, keine Einträge zum Nachlesen. Kein anderer BC betroffen.
