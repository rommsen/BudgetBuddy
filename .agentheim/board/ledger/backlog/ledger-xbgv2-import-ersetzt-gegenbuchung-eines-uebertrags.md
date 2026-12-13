---
id: ledger-xbgv2
title: "„Ist die andere Seite“: ein als „doppelt?“ gehaltener Import tritt an die Stelle der Gegenbuchung, die BB für einen Übertrag angelegt hat (ohne YNAB-Ziel)"
status: backlog
type: feature
context: ledger
created: 2026-12-13
completed:
depends_on: [ledger-g4d0b]
blocks: []
tags: [uebertrag, gegenbuchung, import, ohne-ynab, duplikat]
related_adrs: ["0113", "0093", "0110", "0114"]
related_research: []
prior_art: [ledger-g6x1m, ledger-n2c7d, ledger-r7h2w]
---

## Why
Abgeteilt aus ledger-g4d0b (Entscheidung Roman 2026-12-13: „In diese Task“, als eigene Task geschnitten, weil es ein
zweiter Weg mit eigener Oberfläche ist). Der umgekehrte Fall: Roman setzt den Übertrag an der Comdirect-Seite, BB legt
die Gegenbuchung im ING-Konto an. Zwei Tage später kommt der ING-Import derselben Überweisung. Die Duplikatprüfung hält
ihn heute als „doppelt?“ („Im Kassenbuch steht ein Übertrag mit gleichem Betrag am …“). Verwirft Roman ihn, bleibt BBs
ungeprüfte Gegenbuchung stehen, und im Bankvergleich (ADR 0114) zählt der Betrag als „noch nicht bei der Bank“, bis
Roman sie von Hand prüft. Richtig wäre: der Import ist die andere Seite, BBs Gegenbuchung fällt weg.

## What
An einer als vielleicht doppelt gehaltenen Buchung, deren Treffer (`MatchEntryId` aus `EntryHeldAsPossibleDuplicate`)
eine lebende **Gegenbuchung in BB** ist, gibt es ohne YNAB-Ziel neben „Ist neu“ und „Als doppelt verworfen“ die
Entscheidung **„Ist die andere Seite“**. Sie macht den Import zur anderen Seite des Übertrags und nimmt BBs Gegenbuchung
weg, im selben Anhängen. Rückgängig stellt den Stand davor her.

Festgelegt beim Verfeinern (Conductor, Roman kann korrigieren):
- **Bedingung**: ohne YNAB-Ziel; die Buchung wartet auf die Duplikat-Entscheidung (`isAwaitingDuplicateDecision`); der
  Treffer ist eine von BB angelegte Gegenbuchung (Entstehung `TransferCounterpartAddedInBb`, kein Bankimport), lebt,
  ist ganzer Partner einer lebenden Buchung (`wholeTransferPartner`), liegt im selben Kassenbuch-Konto und hat denselben
  Betrag. Sonst fehlt die Entscheidung; der Server lehnt sie mit einem konkreten Satz ab.
- **Ereignisse** (Actor `UserInBb`, Version 1, Namen nach Wahl des Workers im Stil der vorhandenen):
  am Import eine Entscheidung „als andere Seite übernommen“ (beendet das Warten wie „Ist neu“, setzt Gegenkonto und
  `TransferEntryId` auf die Partnerseite, keine Kategorie, Payee unverändert wie in ledger-g4d0b); an BBs Gegenbuchung
  `TransferCounterpartRemovedInBb` mit neuem Grund (ersetzt durch den Import); an der Partnerseite ein Ereignis, das
  `TransferEntryId` auf den Import umhängt.
- Der Import behält Betrag, Datum, Payee, Memo, Prüfvermerk und `Cleared` (von der Bank). Memo und Prüfvermerk von BBs
  Gegenbuchung gehen nicht über.
- Danach verhält sich das Paar wie ein verbundenes aus ledger-g4d0b (Aufheben löst, Ziel wechseln lehnt mit R1 ab).
- **Oberfläche**: dieselben Plätze wie „Ist neu“ und „Als doppelt verworfen“ (gelbe Leiste im Detail, Duplikat-Karte
  im Durchgehen), gleicher Baustein wie „Ist neu“; die Bestätigung kommt wie bei „Ist neu“ (Regel R3), Satz
  „Andere Seite des Übertrags“ mit „Rückgängig“. Keine Skizze: eine dritte Entscheidung im vorhandenen Muster.

## Acceptance criteria
- [ ] Ohne YNAB-Ziel: die Entscheidung an einem gehaltenen Import, dessen Treffer eine lebende Gegenbuchung in BB ist,
      schreibt die drei Ereignisse im selben Anhängen; danach wartet der Import nicht mehr, ist ganzer Partner der
      Partnerseite (beidseitig `wholeTransferPartner`), BBs Gegenbuchung ist weggenommen. Saldo des Kontos sinkt nicht
      doppelt: er ist danach gleich dem Saldo vor dem Abruf. Test im CommandHandler gegen die Speicher-Datenbank.
- [ ] Ablehnung ohne Ereignis, mit konkretem Satz, wenn: mit YNAB-Ziel; Buchung wartet nicht (schon entschieden oder nie
      gehalten); Treffer fehlt, ist gelöscht, ist ein Bankimport, ist keine Gegenbuchung in BB, hat keinen lebenden
      Partner, liegt in anderem Konto oder hat anderen Betrag. Ein Test je Fall.
- [ ] Rückgängig stellt den Stand davor her: der Import wartet wieder als „doppelt?“, BBs Gegenbuchung lebt und ist
      wieder Partner der Partnerseite (Test).
- [ ] Bankvergleich (ADR 0114): nach der Entscheidung zählt der Betrag im bestätigten Saldo des Kontos (der Import ist
      von der Bank), „noch nicht bei der Bank“ enthält ihn nicht mehr (Test an der Lesesicht).
- [ ] Das Lesemodell sagt je gehaltener Buchung, ob die Entscheidung frei ist (Pflichtfeld in `src/Shared`, Fixtures in
      `scripts/*.test.mjs` im selben Schritt). Ohne Bedingung zeigt der Client nur „Ist neu“ und „Als doppelt verworfen“.
- [ ] Im Detail (gelbe Leiste) und auf der Duplikat-Karte des Durchgehens steht „Ist die andere Seite“ neben den beiden
      anderen Entscheidungen, wenn frei; die Bestätigung nennt „Andere Seite des Übertrags“ mit „Rückgängig“.
      Literal-Test für Knopf- und Bestätigungstext.
- [ ] Historie: am Import „In BB als andere Seite des Übertrags mit <Konto> übernommen“, an BBs Gegenbuchung „In BB
      weggenommen: ersetzt durch den Import der Bank“. Literal-Test.
- [ ] Am Handy (412 px) und am PC: Übertrag an einer Comdirect-Buchung setzen, dann den ING-Import derselben Überweisung
      abrufen lassen (Testdaten), „Ist die andere Seite“ wählen; im ING-Konto steht danach nur der Import. [human-eye]
- [ ] README ledger: **Unsicheres Duplikat („doppelt?“)**, **Gegenbuchung in BB** und **Durchgehen** nennen die dritte
      Entscheidung; neue Ereignisse unter Key events; Nachtrag in ADR 0113. Delta durch `npm run check:readme-delta`.

## Notes
- Vor dem Schalter „ohne YNAB“ ohne Aufrufer in der Produktion (README_DELTA sagt das, Prüfung 8).
- Treffer und Grund kommen aus der Duplikatprüfung gegen das Kassenbuch (README banking-import **Duplikatprüfung gegen
  das Kassenbuch**, ADR 0110); sie bleibt unverändert.
- Mit „Als doppelt verworfen“ bleibt der heutige Weg erhalten.
