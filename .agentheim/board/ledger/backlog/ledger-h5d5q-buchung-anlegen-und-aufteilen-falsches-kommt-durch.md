---
id: ledger-h5d5q
title: "„Neue Buchung“: ungültiges Datum und doppeltes Absenden kommen still durch, Bob bucht auf gesperrte Konten"
status: backlog
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: [design-system-001-styleguide, ledger-t7ghn]
blocks: []
tags: [client, kassenbuch, bot, bestandsreview]
related_adrs: [0066, 0068, 0084]
related_research: []
prior_art: [ledger-at63w, ledger-p2pgd, ledger-hhgab, banking-import-gc66m]
---

## Why
Gruppe G2 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`), Teil „Buchung anlegen“. Der Teil „Aufteilung“ ist eine eigene Task (ledger-p507t).

## What
### 1. Datum
`src/Client/Components/Ledger/View.fs:5094` verwirft eine ungültige oder leere Eingabe. Im Feld steht dann etwa „31.02.2026“, gebucht wird das alte Datum (meist heute). Künftig hält das Formular die Eingabe, zeigt sie rot mit Hinweis, und „Buchung anlegen“ lehnt mit einem Fehler am Feld ab. Muster ist das Datumsfeld in der Karte ING (banking-import-gc66m).

### 2. Doppeltes Absenden
Geht am Handy die Antwort verloren, bleibt das Formular offen, und ein zweiter Tipp bucht noch einmal (`src/Server/Ledger/CommandHandlers.fs:1233`). Künftig trägt `LedgerBookingRequest` eine Id, die das Formular beim Öffnen bekommt und bis zum Erfolg behält. Der Server nimmt sie als Id der Buchung. Gibt es sie schon, lehnt er ab: „Diese Buchung steht schon im Kassenbuch.“ Er vergleicht keine Inhalte, damit auch eine nach dem Fehler geänderte Eingabe keine zweite Buchung anlegt. Nach jedem Fehlschlag lädt der Client Liste und Kontostände nach, damit eine doch angelegte Buchung zu sehen ist.

### 3. Bobs Zielkonto
`botTargetOf` (`src/Server/BotApi.fs:39`) lehnt auch ein geschlossenes Konto und das Import-Konto ab, mit denselben Sätzen wie „Neue Buchung“ (`bookingAccountClosedText`, `bookingImportAccountText`). Die Grenzen aus ADR 0068 (Bobs Tagesgrenze) bleiben unverändert.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: Mit ungültigem und mit leerem Datum schickt „Buchung anlegen“ nichts ab, der Fehler steht am Datumsfeld, die Eingabe bleibt stehen.
- [ ] Das Feld trägt bei ungültiger Eingabe roten Rand, Hinweis und `aria-invalid` (Styleguide §2 „Datumsfeld“), gleich in Panel, Dialog und Sheet. „Heute“ und „Gestern“ ersetzen auch eine ungültige Eingabe.
- [ ] Eine ungültige Datumseingabe zählt als angefangene Eingabe (`Capture.inputStarted`). Test.
- [ ] Regressionstest, vor dem Fix rot: Derselbe Aufruf zweimal legt eine Buchung an, bei einem Übertrag samt genau einer Gegenbuchung. Der zweite endet mit „Diese Buchung steht schon im Kassenbuch.“ Ebenso mit geändertem Betrag und gleicher Id.
- [ ] Zwei nacheinander geöffnete Formulare haben verschiedene Ids, auch mit gleichen Werten entstehen zwei Buchungen. Test.
- [ ] Das neue Feld ist optional, ein Aufruf ohne Id bucht wie heute. Die Fixtures in `scripts/` sind angepasst.
- [ ] Nach einem Fehlschlag lädt der Client Liste und Kontostände nach. Test.
- [ ] Bobs Vorschau lehnt geschlossenes Konto und Import-Konto ab, ohne eine Vorschau anzulegen. Je ein Test, vor dem Fix rot.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`). Sichtbare UI-Änderung, also dazu einmal die Sweeps.

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Die Id entsteht in einem Effekt oder kommt als Parameter, nicht in `update`. Fehlertext und roter Rand nutzen den vorhandenen Baustein `DateField`, keine neue Skizze.
