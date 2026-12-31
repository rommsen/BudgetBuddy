---
id: budgeting-xzcnk
title: "Überzogene Kategorien zusammen decken geht immer, auch wenn Zu verteilen dadurch ins Minus geht oder schon im Minus ist"
status: doing
type: feature
context: budgeting
created: 2026-12-31
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, uebersicht, zu-tun, ueberziehung, client]
related_adrs: [0104]
related_research: []
prior_art: [budgeting-c6t9m, budgeting-hv4t8, budgeting-q8m4z]
---

## Why
Reicht Zu verteilen nicht für alle überzogenen Kategorien, fehlen heute der Eintrag „<n> Kategorien sind überzogen“ in „Zu tun“ und der Knopf „<Betrag> aus Zu verteilen decken“ auf der Budget-Seite. BB sagt nicht, warum. Roman deckt meistens zuerst alles und holt das Geld danach aus anderen Kategorien zurück. Dass Zu verteilen dabei ins Minus geht, ist in Ordnung (Roman, 2026-12-31).

## What
Die Festlegung F4 aus budgeting-hv4t8 („decken“ nur, wenn Zu verteilen die Summe deckt) entfällt, ebenso dieselbe Bedingung in budgeting-c6t9m.

- **Regel:** `Overspent.coverPlan` liefert einen Plan, sobald eine Kategorie der Liste überzogen ist, unabhängig vom Stand von Zu verteilen. Gedeckt wird immer die ganze Summe, kein Teildecken. Übersicht und Erklärung nutzen weiter dieselbe Funktion.
- **„Zu tun“:** Der Eintrag steht ab zwei überzogenen Kategorien immer da, Texte, Platz und Marke wie heute. Bei einer überzogenen Kategorie bleibt es beim einzelnen Eintrag.
- **Erklärung auf der Budget-Seite:** Der Knopf steht im laufenden Monat bei jeder offenen Überziehung einer Kategorie der Liste, auch bei einer einzigen. Die Zeile darunter bleibt „deckt <n> Kategorien, Zu verteilen danach <Betrag>“. Ist der Betrag negativ, steht er mit Minus und in Rot (`error`), der übrige Text bleibt `text-secondary`. Keine Rückfrage vor dem Decken.
- **Rückweg:** Unverändert. Ist Zu verteilen danach im Minus, zeigt „Zu tun“ den vorhandenen Eintrag „Zu verteilen ist im Minus“, der „Minus ausgleichen“ öffnet.
- **Server:** Keine Änderung. `planAssignMany` (`src/Server/Budgeting/Domain.fs`) prüft den Stand von Zu verteilen nicht.

Nicht Teil der Task: der Fehlbetrag-Knopf im Tab Geld (`Moves.missingAction`, „Nur noch … zu verteilen“) und Targets anwenden.

## Acceptance criteria
- [ ] GIVEN Lotto −6,40 € und Geschenke −16,14 €, Zu verteilen 10,00 € THEN steht in „Zu tun“ „2 Kategorien sind überzogen“ mit „22,54 € aus Zu verteilen decken“ direkt vor den beiden einzelnen Einträgen. Dasselbe gilt bei Zu verteilen 0,00 € und −5,00 €.
- [ ] Bei nur einer überzogenen Kategorie fehlt der Sammeleintrag weiterhin, bei jedem Stand von Zu verteilen.
- [ ] In der Erklärung steht mit denselben Zahlen der Knopf „22,54 € aus Zu verteilen decken“, darunter bei 10,00 € „deckt 2 Kategorien, Zu verteilen danach -12,54 €“ und bei −5,00 € „… danach -27,54 €“ (Minuszeichen wie `moneyText`), der Betrag in `error`. Bei 172,54 € steht „150,00 €“ in `text-secondary` wie heute.
- [ ] Ein Druck auf den Knopf schickt genau einen `assignMany` mit `FromToBeBudgeted` und je Kategorie einer Zeile über ihren ganzen Fehlbetrag. „Rückgängig“ nimmt den ganzen Lauf zurück.
- [ ] Nach dem Decken mit 10,00 € fehlen in „Zu tun“ der Sammeleintrag und die einzelnen Einträge, und „Zu verteilen ist im Minus“ mit −12,54 € steht da.
- [ ] Ein Tipp auf den Sammeleintrag öffnet die Erklärung mit Knopf auch dann, wenn Zu verteilen beim frischen Lesen kleiner als die Summe ist.
- [ ] Ohne überzogene Kategorie der Liste (nur gelöschte oder nur Buchungen ohne Kategorie) gibt es weiterhin keinen Knopf.
- [ ] Ein Servertest hält fest, dass `planAssignMany` mit `FromToBeBudgeted` einen Auftrag über mehr als Zu verteilen annimmt (falls noch keiner besteht).
- [ ] Tests, die die alte Regel festhalten, sind auf die neue umgestellt: `OverspentClientTests.fs` („Zu wenig Zu verteilen: kein decken, kein Teildecken“), `OverviewTodoTests.fs` (Bedingung) und `BudgetPageEntryClientTests.fs` (Zu verteilen reicht nicht mehr).
- [ ] Der negative Betrag in der Zeile unter dem Knopf ist eine Variante im DS-Baustein `Explanation` und steht auf der Route `/styleguide`; `standards/frontend/styleguide.md` nennt sie.
- [ ] Kommentare in `Overspent.fs`, `Overview/Types.fs`, `Budget/State.fs` und `OverspentView.fs`, die die alte Bedingung nennen, sind nachgezogen.
- [ ] READMEs: budgeting („Decken aus Zu verteilen“ und der Satz „Reicht Zu verteilen nicht mehr, steht sie mit den Ursachen, ohne den Knopf zum Decken“) und ledger („Zu tun (Übersicht)“), je ein Delta.
- [ ] Screenshots von Übersicht und geöffneter Erklärung mit negativem Rest bei 412 px und 1440 px.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
- Vom Conductor beim Erfassen festgelegt: roter Betrag, keine Rückfrage, der Fehlbetrag-Knopf bleibt außen vor. Den roten Betrag nach dem Bau als Punkt in die Prüfliste.
- Eigene Skizze entfällt: Eintrag, Knopf und Zeile gibt es schon, neu ist nur die Farbe des negativen Betrags.
- Abweichung von der Skizze „Budget-Kopf: Überziehung erklären“: Knopf auch ohne ausreichendes Zu verteilen, auf Romans Wunsch.
- Die alten Tasks bleiben unverändert, sie sind Verlauf.
