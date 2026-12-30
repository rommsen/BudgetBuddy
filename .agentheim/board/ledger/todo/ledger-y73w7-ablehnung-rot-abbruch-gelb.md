---
id: ledger-y73w7
title: "Kassenbuch: Eine Ablehnung ist überall rot, ein Verbindungsabbruch gelb und „unklar“ mit neu gelesener Buchung"
status: todo
type: bug
context: ledger
created: 2026-12-30
completed:
depends_on: [design-system-001]
blocks: []
tags: [rueckmeldung, detail]
related_adrs: [0098]
related_research: []
prior_art: [ledger-cmd1j, infrastructure-wk8wp]
---

## Why
Dieselbe Farbe soll in Kassenbuch und Budget dasselbe heißen (Roman, Prüfliste, 2026-12-30: Punkte `w20-cmd1j-gelb-oder-rot` und
`w27-wk8wp-kassenbuch-farbe`). Heute ist es im Kassenbuch zweimal verkehrt:
- Lehnt BB eine Änderung ab, zeigt das neu geöffnete Detail eine gelbe Leiste (`noticeView` in `Ledger/View.fs`), obwohl es ein Fehler ist.
- Bricht die Verbindung ab, steht rot „Nicht geändert: …“, obwohl offen ist, ob die Änderung ankam.

## What
1. **Ablehnung:** Die Leiste im Detail und der Hinweis an der Zeile sind rot, wenn der Befehl abgelehnt wurde (Kategorie, Memo, Betrag,
   Prüfvermerk, Frage). `Detail.notice` bekommt dafür einen roten Ton, mit Eintrag im Styleguide.
2. **Abbruch:** Kategorie, Übertrag, Memo, Betrag, Payee, Aufteilung, Prüfvermerk, Löschen, Wiederherstellen und deren „Rückgängig“
   zeigen Gelb mit „Ob … geändert wurde, ist unklar: keine Verbindung zum Server. Die Buchung wird gleich neu gelesen.“ Danach liest BB die
   Buchung neu. Das gilt am Feld, in der Leiste, im Toast und bei Sammelaktionen.
3. Vorbild ist das Budget: `CallFailure` (`CallRefused`, `CallBroken`) in `Budget/Balance.fs`. Einen gemeinsamen Typ nutzen, keinen
   zweiten danebenstellen.

Gelb bleiben „doppelt?“ (`PossibleDuplicateNotice`), „Liste nicht mehr aktuell“ und die verlorene Antwort bei Fragen
(`QuestionAnswerLost`), die schon heute so arbeitet.

## Acceptance criteria
- [ ] Je Befehl aus Punkt 2: Eine Ablehnung ergibt Rot, ein Abbruch Gelb mit „unklar“, belegt durch Tests, die vor der Änderung rot sind.
- [ ] Nach einem Abbruch wird die Buchung neu gelesen. Kam die Änderung an, zeigt das Detail den neuen Wert und keinen Fehler mehr.
- [ ] Scheitert auch das Neulesen, bleibt der gelbe Hinweis stehen und behauptet keinen Stand.
- [ ] Ein offener Entwurf (Memo, Betrag, Payee, Aufteilung) bleibt bei Ablehnung und Abbruch erhalten.
- [ ] Das neu geöffnete Detail zeigt eine Ablehnung in Rot, einen Abbruch in Gelb. „doppelt?“ bleibt gelb.
- [ ] `/styleguide` zeigt `Detail.notice` im roten Ton, `standards/frontend/styleguide.md` nennt die Regel für beide Bereiche.
- [ ] Eine Sammelaktion mit Abbruch nennt keine Zahl geänderter Buchungen und liest die Liste neu.

## Notes
Keine Skizze: Farben und Satzbau kommen aus dem Budget. Der genaue Wortlaut je Befehl steht im OUTCOME.
