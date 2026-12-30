---
id: ledger-v8ejy
title: "Kassenbuch, Sammelaktionen, „Neue Buchung“ und Entscheidungen im Durchgehen: Ein Abbruch ist gelb und „unklar“, danach liest BB neu"
status: doing
type: bug
context: ledger
created: 2026-12-30
completed:
depends_on: [design-system-001, ledger-y73w7]
blocks: []
tags: [rueckmeldung, detail]
related_adrs: [0098]
related_research: []
prior_art: [ledger-g6jy5, ledger-h5d5q, infrastructure-wk8wp]
---

## Why
Zweiter Teil von `ledger-y73w7` (Farben bei Fehlern an einer einzelnen Buchung): Auch hier steht ein Abbruch heute rot als „Nicht …“, obwohl
die Änderung angekommen sein kann. Bei Sammelaktionen wiegt das schwerer, weil es viele Buchungen betrifft.

## Stand im Code (2026-12-30)
- `ReviewMarkBatchDone`, `CategoryBatchDone` und ihr „Rückgängig“ melden jeden Fehler rot und lesen danach nichts neu. Die Sammelaktion zu
  Rückfragen macht es schon richtig (`questionBatchFailedFeedback`, danach `RefreshEntries`).
- Das „Rückgängig“ der Kategorie sendet je vorheriger Kategorie einen Aufruf nacheinander. Bricht einer ab, gelten heute alle als
  gescheitert, auch die schon geschriebenen.
- „Neue Buchung“ lädt nach einem Fehlschlag Liste und Kontostände neu, zeigt den Grund aber rot (`ServerErrors`).

## What
Mit dem gemeinsamen Typ aus `ledger-y73w7`:
1. **Sammelaktionen** „Geprüft“ und „Kategorie setzen“, jeweils samt „Rückgängig“: Ein Abbruch ergibt Gelb, „Ob die Buchungen geprüft
   sind, ist unklar: <Grund>.“ und entsprechend, ohne Zahl. Danach lädt BB dasselbe nach wie nach einem Erfolg. Die Auswahl bleibt.
2. **„Rückgängig“ der Kategorie:** Die Ergebnisse der Aufrufe vor dem Abbruch bleiben erhalten und werden eingetragen. Nach dem Abbruch sendet
   BB die übrigen nicht mehr.
3. **„Neue Buchung“:** Ein Abbruch steht gelb im Formular, „Ob die Buchung angelegt ist, ist unklar: <Grund>.“ Das Formular bleibt
   offen. Ein zweiter Versuch bucht nicht doppelt (Formular-Id aus `ledger-h5d5q`).
4. **Durchgehen:** „Passt, weiter“, „Ist neu“, „Verwerfen“, dessen „Rückgängig“ und das Aufheben einer übernommenen Gegenbuchung zeigen einen
   Abbruch gelb, wo heute der Fehler steht, mit „Erneut“, wo es das heute gibt. Die Karte bleibt stehen, BB liest die Buchung neu.
   Eine offene Eingabe hält die Karte weiter fest.

Ablehnungen bleiben rot mit den heutigen Texten.

## Acceptance criteria
- [ ] Je Aktion aus Punkt 1, 3 und 4: `Ok (Error …)` ergibt Rot, eine Ausnahme Gelb mit „unklar“. Tests vor der Änderung rot.
- [ ] Nach dem Abbruch einer Sammelaktion lädt die Liste neu, bei Kategorien auch die Beträge der Kategorien. Die Auswahl steht noch.
- [ ] Bricht beim „Rückgängig“ der Kategorie der zweite von drei Aufrufen ab, ist der erste eingetragen, der dritte wird nicht gesendet, die Meldung ist gelb.
- [ ] Kam „Neue Buchung“ trotz Abbruch an, steht die Buchung nach dem Neuladen in der Liste, und ein zweites „Buchung anlegen“ legt keine weitere an.
- [ ] Kam „Passt, weiter“ trotz Abbruch an, zeigt die Karte nach dem Neulesen eine geprüfte Buchung, und „Passt, weiter“ führt zur nächsten Karte.
- [ ] Ein offener Entwurf auf der Karte bleibt nach dem Abbruch und nach dem Neulesen erhalten.
- [ ] Der Struktur-Wächter aus `ledger-y73w7` gilt auch für diese Aktionen.
- [ ] Bei 412 px verdeckt die gelbe Zeile in „Neue Buchung“ und auf der Karte keinen Knopf.

## Notes
- Keine Skizze, Farben und Satzbau wie in `ledger-y73w7`.
- `ledger-nhaa2` (sechs kleine Änderungen im Kassenbuch) ändert den Text „Diese Buchung steht schon im Kassenbuch.“. Nicht in derselben Welle bauen.
