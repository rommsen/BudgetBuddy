---
id: ledger-w3r9d
title: "Ohne YNAB-Ziel ist keine Buchung „noch nicht in YNAB“: Marke, Detailleiste, Zu tun, Zähler und Sperren folgen „wartet auf YNAB“"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-p4n7c]
blocks: []
tags: [etappe-4, ohne-ynab, lesesicht, client]
related_adrs: ["0112", "0106", "0021", "0087"]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 4). „Noch nicht in YNAB“ folgt heute aus `Entry.LinkedToYnab`. Ohne YNAB wäre jede
neue Buchung dauerhaft so markiert, stünde in „Zu tun“, und Betrag, Payee, Split, Übertrag, Löschen und Verwerfen
wären an ihr gesperrt.

## What
- Abgeleiteter Begriff **„wartet auf YNAB“**: nicht verknüpft und YNAB-Ziel aktiv (Entscheidung aus ledger-p4n7c). Er
  ersetzt `not LinkedToYnab` in der Lesesicht und in den Sperren.
- **Server:** `getYnabPushState`, `entriesNotInYnab` (`QueryHandlers.fs` um 638 bis 661) und der Zähler nach dem Abruf
  liefern ohne Ziel nichts. Die Sperren für Betrag und Payee (`payeeLockReason`, `src/Shared/Domain.fs` um 1605;
  `CommandHandlers.fs` um 3679) fragen „wartet auf YNAB“.
- **Client:** Zeilenmarke „nicht in YNAB“, Detailleiste „Noch nicht in YNAB“ mit „Erneut senden“ und der Löschen-Knopf
  (`src/Client/Components/Ledger/View.fs` um 255, 1108, 1367) folgen einem Feld vom Server statt `LinkedToYnab`.
  Sichtbar ändert sich mit YNAB-Ziel nichts.
- Ein neues Feld in einem Record aus `src/Shared/` zieht die Playwright-Fixtures in `scripts/*.test.mjs` im selben
  Schritt mit.

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel und eine nicht verknüpfte Buchung, WHEN Liste, Detail und „Zu tun“ gelesen werden, THEN
      trägt die Buchung keine Marke „nicht in YNAB“, das Detail keine Leiste und kein „Erneut senden“, „Zu tun“ nennt
      sie nicht, der Zähler nach dem Abruf steht auf 0 (Server-Test je Leser, Browser-Test für die Zeile).
- [ ] GIVEN kein YNAB-Ziel, THEN sind Betrag und Payee an einer nicht verknüpften Buchung nicht gesperrt, der
      Löschen-Knopf ist da.
- [ ] GIVEN ein YNAB-Ziel, THEN zeigen Liste, Detail und „Zu tun“ dasselbe wie vor der Task (bestehende Browser-Tests
      grün, Screenshot-Vergleich einer nicht verknüpften Buchung vorher und nachher im Outcome).
- [ ] Im Client liest keine Stelle mehr `LinkedToYnab` für Marke, Leiste, Sperre oder Knopf (`grep` im Outcome).
- [ ] Fixtures in `scripts/*.test.mjs` sind mitgezogen; `npm run test:scripts` grün.
- [ ] README ledger beschreibt „wartet auf YNAB“ und nennt, dass der Fall ohne Ziel bis Punkt 7 keinen Aufrufer hat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06, noch nicht verfeinert. Vor dem Promoten klären: Form des Felds (je Buchung ein Bool „wartet
  auf YNAB“ oder ein Feld am Rahmen der Liste), und ob die Sperren für Split, Übertrag, Löschen und Verwerfen hier
  oder in ledger-t8k2h fallen (dort fallen die Abbrüche der Befehle, hier die Anzeige).
- Teilt mit ledger-t8k2h nur `src/Shared/`; beide können nach ledger-p4n7c in dieselbe Welle.
- Kein neues sichtbares Element; Styleguide nur für den unveränderten Fall mit YNAB-Ziel relevant.
