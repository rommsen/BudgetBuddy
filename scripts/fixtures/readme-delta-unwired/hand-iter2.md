## Outcome

Gekürzter Auszug aus dem OUTCOME von ledger-s2f8v Iteration 2 (Handänderungen), Fixture für
scripts/readme-delta-check.test.mjs.

Von Hand:

`## Ubiquitous language`, **Übertrag (Paar)**:
- ALT: die Gegenbuchung einer Split-Zeile gehört nicht dazu, Übertragszeilen im Split folgen mit ledger-s2f8v.
  NEU: die Gegenbuchung einer Split-Zeile gehört nicht dazu, sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).

`## Ubiquitous language`, **Andere Seite nachführen**:
- ALT: an der Gegenbuchung einer Übertragszeile im Split Ziel wechseln und Aufheben mit `splitTransferWithoutYnabReason`, der Betrag mit `amountTransferUnlinkedReason`;
  NEU: an der Gegenbuchung einer Übertragszeile im Split Ziel wechseln und Aufheben mit „Diese Gegenbuchung gehört zu einer Aufteilung. Ziel und Betrag ändern sich über die Aufteilung der Ursprungsbuchung.“ (`splitCounterpartTransferReason`, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), der Betrag mit `amountSplitCounterpartReason`;

`## Key commands`, *KategorieÄndern*:
- ALT: die Gegenbuchung einer Übertragszeile im Split mit `splitTransferWithoutYnabReason`,
  NEU: die Gegenbuchung einer Übertragszeile im Split mit `splitCounterpartTransferReason` (ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7),
