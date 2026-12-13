---
id: ledger-xbgv2
title: "Der Import der anderen Seite ersetzt beim Abruf die Gegenbuchung, die BB für einen Übertrag angelegt hat, statt als „doppelt?“ zu warten; Rückgängig auf der Karte und im Detail (ohne YNAB-Ziel)"
status: doing
type: feature
context: ledger
created: 2026-12-13
completed:
depends_on: [ynab-sync-f21nv]
blocks: [ledger-g4d0b]
tags: [uebertrag, gegenbuchung, import, ohne-ynab, duplikat, durchgehen]
related_adrs: ["0113", "0093", "0110", "0114"]
related_research: []
prior_art: [ledger-g6x1m, ledger-n2c7d, ledger-r7h2w, banking-import-rw1j5]
---

## Why
Romans häufigster Ablauf bei einer Überweisung zwischen den eigenen Konten (Roman, 2026-12-13): die ING-Buchung kommt
zuerst. Roman setzt im Durchgehen „Übertrag → Comdirect“, BB legt die Gegenbuchung im Comdirect-Konto an (richtig, der
Saldo stimmt sofort). Ein, zwei Tage später kommt der Comdirect-Import derselben Überweisung. Heute hält die
Duplikatprüfung ihn als „doppelt?“ („Im Kassenbuch steht ein Übertrag mit gleichem Betrag am …“). Verwirft Roman ihn,
bleibt BBs ungeprüfte Gegenbuchung stehen, und im Bankvergleich (ADR 0114) zählt der Betrag als „noch nicht bei der
Bank“. „Ist neu“ verdoppelt den Saldo. Richtig ist: der Import ist die andere Seite, BBs Gegenbuchung fällt weg, ohne
dass Roman etwas tun muss.

Abgeteilt aus ledger-g4d0b; auf Romans Wunsch (2026-12-13) vor g4d0b gezogen, ohne Abhängigkeit, und automatisch statt
per Knopf.

## What
Ohne YNAB-Ziel prüft der Abruf (Comdirect, ING) jeden neuen Umsatz vor der Duplikatprüfung gegen die **offenen
Gegenbuchungen** im Kassenbuch-Konto des Ziels. Trifft er eine, bucht er den Umsatz als andere Seite des Übertrags und
nimmt BBs Gegenbuchung weg, im selben Anhängen; er wartet nicht als „doppelt?“. Roman sieht es im Durchgehen an der
Karte und kann es dort und im Detail rückgängig machen.

Entscheidungen Roman (2026-12-13):
- Automatisch beim Abruf ersetzen, kein Knopf „Ist die andere Seite“.
- Zeitfenster bis 4 Kalendertage (wie ledger-g4d0b).
- Im Durchgehen ist die Buchung schon als Übertrag zu sehen, mit Hinweis und Rückgängig auf der Karte.

Festgelegt beim Verfeinern (Conductor, Roman kann korrigieren):
- **Offene Gegenbuchung**: von BB angelegt (Entstehung `TransferCounterpartAddedInBb`, kein Bankimport, keine
  Gegenbuchung einer Split-Zeile), lebt, ist ganzer Partner einer lebenden Buchung (`wholeTransferPartner`). Treffer:
  dasselbe Kassenbuch-Konto, Betrag genau gleich, Datum höchstens 4 Tage vor oder nach dem Umsatz. Bei mehreren gewinnt
  der kleinste Abstand, bei Gleichstand die früher angelegte. Treffen zwei Umsätze eines Abrufs dieselbe Gegenbuchung,
  ersetzt der erste, der zweite läuft durch die normale Duplikatprüfung. Reine Funktion, Zeit als Parameter.
- **Ereignisse**: der Umsatz wird wie heute gebucht (Erstbeobachtung des Imports), danach statt `EntryHeldAsPossibleDuplicate`:
  am Umsatz ein neues Ereignis „als andere Seite eines Übertrags übernommen“ (Gegenkonto, `TransferEntryId` auf die
  Partnerseite, keine Kategorie, Payee der Bank bleibt, Payload mit der Id der ersetzten Gegenbuchung); an BBs
  Gegenbuchung `TransferCounterpartRemovedInBb` mit neuem Grund (ersetzt durch den Import); an der Partnerseite ein
  Ereignis, das `TransferEntryId` auf den Umsatz umhängt. Actor der Actor des Imports (`ComdirectImport` bzw. der der
  ING). Namen im Stil der vorhandenen, nach Wahl des Workers.
- Der Umsatz behält Betrag, Datum, Payee, Memo und `Cleared` (von der Bank) und ist ungeprüft wie jeder Import, er
  steht also im Durchgehen. Memo und Prüfvermerk der Gegenbuchung gehen nicht über. Kategorie-Regeln wenden sich auf
  ihn nicht an (ein Übertrag hat keine Kategorie).
- **Rückgängig** (Actor `UserInBb`): BBs Gegenbuchung lebt wieder und ist Partner der Partnerseite, der Umsatz ist kein
  Übertrag mehr und wartet als „doppelt?“ mit der Gegenbuchung als Treffer (dann wie heute „Ist neu“ oder „Als doppelt
  verworfen“). Nur solange am Umsatz und an der Partnerseite seit dem Ersetzen nichts geändert wurde; sonst lehnt der
  Server mit konkretem Satz ab.
- **Lösen eines Paars mit Bankimport** (gebraucht, weil nach dem Ersetzen oft beide Seiten Bankimporte sind und R1 das
  Aufheben dann an beiden Seiten sperrt): Aufheben (eine Kategorie wählen) an einer Seite, deren andere Seite ein
  Bankimport ist, nimmt sie ohne YNAB-Ziel nicht mehr weg, sondern löst die Verbindung: neues Ereignis
  `TransferCounterpartUnlinkedInBb` an der anderen Seite, sie wird eine normale Buchung mit ihrem Payee, ohne Kategorie
  (ledger-g4d0b ergänzt die Kategorie von vor dem Verbinden). Die R1-Ablehnung fürs Aufheben entfällt ohne YNAB-Ziel,
  für Ziel wechseln bleibt sie. Löschen bleibt wie heute (F3).
- **Karte im Durchgehen**: das Feld „Kategorie“ zeigt „→ <Konto>“ wie bei jedem Übertrag; darunter ein Hinweis
  „Andere Seite des Übertrags, ersetzt die Gegenbuchung vom <dd.MM.>“ mit Textlink „Rückgängig“ (Stil wie
  `ReviewCard.fieldLink`). Im Detail steht derselbe Hinweis als Zeile unter der Kategorie mit „Rückgängig“. Nach
  Rückgängig zeigt die Karte die Duplikat-Karte („doppelt?“). Keine Skizze vorhanden: Hinweis und Link im vorhandenen
  Muster der Karte, Prüflisten-Punkt (b) nach dem Bau.
- **Ergebnis des Abrufs**: ein ersetzter Umsatz zählt als neu gebucht, nicht als „Vielleicht doppelt“.

## Acceptance criteria
- [ ] Ohne YNAB-Ziel: ein Comdirect-Abruf mit einem Umsatz, der eine offene Gegenbuchung im Comdirect-Konto trifft,
      schreibt nach der Erstbeobachtung die drei Ereignisse im selben Anhängen und kein `EntryHeldAsPossibleDuplicate`;
      danach sind Umsatz und Partnerseite gegenseitig `wholeTransferPartner`, BBs Gegenbuchung ist weggenommen, der
      Saldo des Comdirect-Kontos ist derselbe wie vor dem Abruf. Test gegen die Speicher-Datenbank; derselbe Test für
      einen ING-Abruf.
- [ ] Die Treffer-Funktion ist rein und hat Tests für jede Grenze: Abstand 4 Tage trifft, 5 nicht (vor und nach);
      anderer Betrag, anderes Konto, gelöschte Gegenbuchung, Gegenbuchung ohne lebenden Partner, Gegenbuchung einer
      Split-Zeile und eine Buchung, die kein von BB angelegte Gegenbuchung ist (Bankimport, Erfassung), treffen nicht;
      bei zwei Treffern gewinnt der kleinere Abstand, bei Gleichstand die früher angelegte; zwei Umsätze auf dieselbe
      Gegenbuchung: der erste ersetzt, der zweite wird als „doppelt?“ gehalten.
- [ ] Mit YNAB-Ziel ersetzt der Abruf nie, der Umsatz läuft wie heute durch die Duplikatprüfung (Test).
- [ ] Der ersetzte Umsatz behält Payee, Memo, `Cleared` und ist ungeprüft; keine Regel setzt eine Kategorie (Test).
- [ ] Bankvergleich (ADR 0114): nach dem Ersetzen zählt der Betrag im bestätigten Saldo, „noch nicht bei der Bank“
      enthält ihn nicht mehr (Test an der Lesesicht).
- [ ] Ergebnis des Abrufs: der ersetzte Umsatz zählt als neu gebucht, nicht unter „Vielleicht doppelt“ (Test an den
      Zählern).
- [ ] Rückgängig stellt den Stand davor her: Gegenbuchung lebt und ist Partner, Umsatz kein Übertrag und wartet als
      „doppelt?“ mit der Gegenbuchung als Treffer (Test). Nach einer Änderung an Umsatz oder Partnerseite lehnt
      Rückgängig ohne Ereignis mit konkretem Satz ab (Test).
- [ ] Aufheben an einer Seite, deren andere Seite ein Bankimport ist, löst ohne YNAB-Ziel die Verbindung
      (`TransferCounterpartUnlinkedInBb`): die andere Seite lebt, ist kein Übertrag, trägt ihren Payee; die handelnde
      Seite bekommt die gewählte Kategorie. Von beiden Seiten aus (zwei Tests). Ziel wechseln lehnt weiter mit
      `transferPartnerBankImportReason` ab (Test).
- [ ] Das Lesemodell trägt je Buchung, ob sie eine Gegenbuchung ersetzt hat und deren Datum, solange Rückgängig frei
      ist (Pflichtfeld in `src/Shared`, Fixtures in `scripts/*.test.mjs` im selben Schritt).
- [ ] Karte im Durchgehen und Detail zeigen „Andere Seite des Übertrags, ersetzt die Gegenbuchung vom <dd.MM.>“ mit
      „Rückgängig“; nach Rückgängig steht die Duplikat-Karte. Literal-Test an der reinen Funktion für Satz und Link.
- [ ] Historie: am Umsatz „Beim Abruf als andere Seite des Übertrags mit <Konto> übernommen“, an der Gegenbuchung
      „Weggenommen: ersetzt durch den Import der Bank“, nach Rückgängig „In BB zurückgenommen: …“ an beiden;
      nach dem Lösen „In BB gelöst: der Übertrag mit <Konto> ist aufgehoben“. Literal-Test.
- [ ] Am Handy (412 px) und am PC, mit Testdaten: ING-Umsatz als Übertrag → Comdirect setzen, dann den Comdirect-Umsatz
      abrufen; im Comdirect-Konto steht danach nur der Import, die Karte im Durchgehen zeigt „→ ING“ und den Hinweis mit
      „Rückgängig“. [human-eye]
- [ ] README ledger (**Unsicheres Duplikat („doppelt?“)**, **Gegenbuchung in BB**, **Andere Seite nachführen**,
      **Durchgehen**, Key events) und README banking-import (**Duplikatprüfung gegen das Kassenbuch**) nennen das
      Ersetzen; Nachtrag in ADR 0113 (Ersetzen beim Abruf, Lösen statt Wegnehmen bei Bankimport, R1 fürs Aufheben ohne
      YNAB-Ziel entfällt). Deltas durch `npm run check:readme-delta` für beide BCs.

## Notes
- Vor dem Schalter „ohne YNAB“ ohne Aufrufer in der Produktion (README_DELTA sagt das, Prüfung 8).
- Code-Orte: Duplikatprüfung gegen das Kassenbuch (`detectDuplicateInLedger`, README banking-import, ADR 0110),
  `Ledger.Domain.transferPairEvents`, `wholeTransferPartner`, `isBankImport` (`src/Server/Ledger/Domain.fs`),
  `transferPartnerBankImportReason` (`src/Server/Ledger/CommandHandlers.fs`), `ReviewCard` im Client.
- Gegenbuchungen einer Übertragszeile im Split ersetzt der Abruf nicht (sie folgen der Aufteilung); ein solcher Umsatz
  wartet weiter als „doppelt?“. Kann-Zeile, falls es im Alltag vorkommt.
- Liegt der Import mehr als 4 Tage neben der Gegenbuchung, bleibt der heutige Weg („doppelt?“, verwerfen).
