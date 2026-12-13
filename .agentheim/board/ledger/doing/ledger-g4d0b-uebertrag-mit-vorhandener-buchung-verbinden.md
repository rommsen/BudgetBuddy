---
id: ledger-g4d0b
title: "Übertrag mit einer vorhandenen Buchung im Zielkonto verbinden, statt eine neue Gegenbuchung anzulegen (nach dem Schalter „ohne YNAB“)"
status: doing
type: feature
context: ledger
created: 2026-12-11
completed:
depends_on: [ynab-sync-f21nv, ledger-xbgv2]
blocks: []
tags: [uebertrag, gegenbuchung, import, ohne-ynab]
related_adrs: ["0113", "0110", "0112", "0114"]
related_research: []
prior_art: [ledger-g6x1m, ledger-n2c7d, ledger-w4r8t, ledger-qvjvs]
---

## Why
Am 11.12. bei d11 (Übertrag 5 € ING nach Comdirect) kamen beide Seiten eines echten Übertrags per Import, je eine
von ING und Comdirect. Roman setzte im Durchgehen auf beiden „Übertrag“. BB legt dabei wie YNAB immer eine neue
Gegenbuchung an und sieht nicht nach, ob die andere Seite schon im Zielkonto steht: Ergebnis zwei Paare, doppelte
Salden. Heute gibt es keinen Weg, zwei vorhandene Buchungen zu einem Paar zu verbinden. Solange YNAB das Ziel ist, geht
es auch nicht: die YNAB-API legt beim Setzen eines Übertrags stets eine neue Gegenbuchung an.

Mit beiden Girokonten im Abruf (Comdirect, ING) passiert das bei jeder Überweisung zwischen den eigenen Konten.

## What
Ohne YNAB-Ziel sucht `setEntryTransfer` vor dem Anlegen einer Gegenbuchung im Kassenbuch-Konto des Ziels eine
**passende Buchung** und verbindet sie automatisch als andere Seite des Paars (ADR 0113), statt eine neue anzulegen.
Gibt es keine, bleibt alles wie heute (neue Gegenbuchung). Roman sieht am Feld, dass verbunden wurde, und kann es mit
Rückgängig lösen. Mit YNAB-Ziel ändert sich nichts.

Entscheidungen Roman (2026-12-13, beim Verfeinern):
- Automatisch verbinden, ohne Rückfrage und ohne neue Wahl im Picker, Bestätigung am Feld mit Rückgängig. Keine Skizze.
- Zeitfenster: die beiden Seiten liegen höchstens 4 Kalendertage auseinander (Überweisung Freitag, Eingang Dienstag).
- Die verbundene Buchung behält ihren Payee (etwa den Satz der Bank). Ihre Kategorie fällt weg.
- Der umgekehrte Fall (Übertrag schon gesetzt, der Import der anderen Seite kommt danach) ist Romans häufigerer Ablauf
  und als ledger-xbgv2 abgeteilt und vorgezogen. xbgv2 baut auch das Lösen eines Paars mit Bankimport
  (`TransferCounterpartUnlinkedInBb`, R1 fürs Aufheben entfällt ohne YNAB-Ziel); diese Task ergänzt nur die Kategorie
  von vor dem Verbinden.

Festgelegt beim Verfeinern (Conductor, aus dem Code und ADR 0113 abgeleitet, Roman kann korrigieren):
- **Passende Buchung**: im Kassenbuch-Konto des Ziels, Betrag genau der Gegenbetrag, Datum höchstens 4 Tage vor oder
  nach der Buchung, nicht gelöscht, nicht zusammengelegt, kein Übertrag (weder Gegenkonto noch Gegenbuchung), nicht
  aufgeteilt, nicht als vielleicht doppelt gehalten oder verworfen, nicht die Buchung selbst. Bei mehreren gewinnt der
  kleinste Abstand im Datum, bei Gleichstand die früher angelegte. Reine Funktion im Domain-Modul, Zeit als Parameter.
- **Seite, an der Roman handelt**: wird ein Übertrag wie heute (`EntryTransferTargetSetInBb` Version 2, Payee
  „Transfer : <Konto>“, `PayeeBeforeTransfer` gemerkt), nur zeigt `CounterpartEntryId` auf die verbundene Buchung.
- **Verbundene Seite**: neues Ereignis `TransferCounterpartLinkedInBb` (Actor `UserInBb`, Version 1, Payload mindestens
  `PartnerEntryId`, `PartnerYnabAccountId`, `PartnerAccountName`, `PreviousCategory`). Danach: `TransferEntryId` zeigt
  auf die handelnde Seite, Gegenkonto gesetzt, keine Kategorie, Payee unverändert, `PayeeBeforeTransfer` = ihr Payee,
  Betrag, Datum, Memo, Prüfvermerk und `Cleared` unverändert. `AwaitsCounterpartLink` bleibt `false`. Die Memo-Folge
  aus „Andere Seite nachführen“ greift beim Verbinden nicht (jede Seite behält ihr Memo), danach wie bei jedem Paar.
- **Lösen**: kommt aus ledger-xbgv2 (`TransferCounterpartUnlinkedInBb`). Hier neu: nach dem Verbinden trägt das Lösen
  der anderen Seite die Kategorie von vor dem Verbinden zurück (aus `PreviousCategory`), und es gilt auch, wenn die
  verbundene Seite kein Bankimport ist (etwa eine Erfassung). Rückgängig nach dem Verbinden geht über diesen Weg.
- **Löschen** bleibt wie heute (F3): es nimmt die andere Seite mit, auch einen Bankimport. Wer falsch verbunden hat,
  löst zuerst.

## Acceptance criteria
- [ ] Ohne YNAB-Ziel: `setEntryTransfer` an einer Buchung, deren Zielkonto genau eine passende Buchung hat, schreibt
      `EntryTransferTargetSetInBb` mit `CounterpartEntryId` = Id der vorhandenen Buchung und an dieser
      `TransferCounterpartLinkedInBb`, im selben Anhängen; es entsteht keine neue Buchung (Anzahl der Buchungen im
      Zielkonto gleich, Saldo des Zielkontos unverändert). Test im CommandHandler gegen die Speicher-Datenbank.
- [ ] Die verbundene Buchung hat danach Gegenkonto und `TransferEntryId` auf die handelnde Seite, keine Kategorie,
      denselben Payee, dasselbe Memo, denselben Prüfvermerk und `Cleared` wie vorher; beide Seiten sind gegenseitig
      `wholeTransferPartner`. Test an `apply` und am Lesemodell (`LedgerEntryView`).
- [ ] Die Auswahl der passenden Buchung ist eine reine Funktion mit Tests für jede Grenze: Abstand 4 Tage trifft, 5 Tage
      nicht (vor und nach); falscher Betrag, gleiches Vorzeichen, gelöscht, zusammengelegt, schon Übertrag (Gegenkonto
      oder Gegenbuchung), aufgeteilt, als vielleicht doppelt gehalten, als doppelt verworfen und die Buchung selbst
      treffen nicht; bei zwei Treffern gewinnt der kleinere Abstand, bei Gleichstand die früher angelegte.
- [ ] Ohne passende Buchung legt `setEntryTransfer` ohne YNAB-Ziel wie heute eine neue Gegenbuchung an
      (`TransferCounterpartAddedInBb`); bestehender Test bleibt grün, ein Test mit einer Buchung knapp außerhalb des
      Zeitfensters belegt es.
- [ ] Mit YNAB-Ziel sucht BB nicht und verbindet nie, auch wenn eine passende Buchung im Zielkonto steht (Test).
- [ ] Ziel wechseln an einer Seite eines verbundenen Paars, dessen andere Seite ein Bankimport ist, lehnt weiter mit
      `transferPartnerBankImportReason` ab (Test).
- [ ] Aufheben an einer Seite eines verbundenen Paars löst die Verbindung (`TransferCounterpartUnlinkedInBb` aus
      ledger-xbgv2), auch wenn die verbundene Seite kein Bankimport ist; sie lebt weiter, ist kein Übertrag mehr, trägt
      ihren Payee und die Kategorie von vor dem Verbinden; die handelnde Seite bekommt die gewählte Kategorie und ihren
      Payee davor. Gilt von beiden Seiten aus (zwei Tests).
- [ ] Löschen an einer Seite eines verbundenen Paars nimmt die andere Seite wie heute mit (F3); Wiederherstellen holt
      beide zurück, verbunden wie vorher (Test).
- [ ] Die Antwort von `setEntryTransfer` sagt dem Client, ob verbunden oder angelegt wurde (mit Datum der verbundenen
      Buchung). Unter der Kategorie steht dann „✓ Mit Buchung vom <dd.MM.> verbunden“ statt „✓ Gegenbuchung angelegt“,
      mit „Rückgängig“ (**Bestätigung am Feld im Detail**, auf der Karte des Durchgehens ebenso, **Kategorie am Feld der
      Karte**). Rückgängig löst die Verbindung und stellt die Kategorie davor wieder her. Literal-Test für beide Sätze
      an der reinen Funktion, die den Satz wählt.
- [ ] Ein neues Pflichtfeld in `src/Shared` zieht die Fixtures in `scripts/*.test.mjs` im selben Schritt mit
      (CLAUDE.md, Laufzeitfalle Fable.Remoting).
- [ ] Historie der verbundenen Buchung: „In BB verbunden: andere Seite eines Übertrags mit <Konto>“ und nach dem Lösen
      „In BB gelöst: der Übertrag mit <Konto> ist aufgehoben“. Literal-Test.
- [ ] Bankvergleich (ADR 0114): verbindet BB zwei Bankimporte, ändert sich der von der Bank bestätigte Saldo keines der
      beiden Konten (Test an der Lesesicht nach dem Verbinden).
- [ ] Am Handy (412 px) und am PC: Übertrag auf einen Comdirect-Import setzen, dessen ING-Seite schon im Kassenbuch
      steht; am Feld steht „✓ Mit Buchung vom … verbunden“, im ING-Konto steht keine zweite Buchung. [human-eye]
- [ ] README ledger: **Übertrag (Paar)**, **Gegenbuchung in BB**, **Andere Seite nachführen** und **Übertrag in BB
      setzen** nennen das Verbinden und Lösen; *ÜbertragZusammengeführt* (v2) unter Key events und
      *ÜbertragZusammenführen* (v2) unter Key commands werden durch das Gebaute ersetzt; ADR 0113 bekommt einen Nachtrag
      (Verbinden beim Setzen, Kategorie beim Lösen zurück). Delta durch
      `npm run check:readme-delta`.

## Notes
- Fall vom 11.12.: ING-Import und Comdirect-Import wurden je mit „Ist neu“ bestätigt (das von Hand erfasste Paar war
  vorher gelöscht), danach je „Übertrag“. Richtig wäre mit dem Paar „Ist doppelt, verwerfen“ gewesen; ohne Paar gibt es
  heute keinen richtigen Weg.
- Gleich nach „Ist neu“ hat YNAB beim Comdirect-Import den Payee „Roman Sachse“ durch „Hetzner“ ersetzt und die Kategorie
  „Server“ gesetzt; das ist YNABs Payee-Zuordnung (`ynab-sync-c7aag`, geschlossen), kein Fehler von BB.
- Code-Orte: `Ledger.Domain.transferPairEvents` (`TransferPairChange` bekommt einen Fall fürs Verbinden und Lösen),
  `wholeTransferPartner`, `isBankImport`, `apply` für `EntryTransferTargetSetInBb` und `EntryTransferTargetClearedInBb`
  (`src/Server/Ledger/Domain.fs`), `transferPartnerBankImportReason` und `setTransferWithoutYnab`
  (`src/Server/Ledger/CommandHandlers.fs`).
- Nicht in dieser Task: Neue Buchung als Übertrag und Übertragszeilen im Split verbinden nicht (sie legen weiter eine
  Gegenbuchung an); ein Hinweis „Gegenseite eines Übertrags?“ schon beim Import (Kann-Sammlung, falls gewünscht).
- Die Seite, an der Roman handelt, bekommt wie heute „Transfer : <Konto>“ als Payee; nur die verbundene Seite behält
  ihren. Sind beide Bankimporte, stehen also verschiedene Payees an den Seiten. Prüflisten-Punkt (b) nach dem Bau.
- Vor dem Schalter „ohne YNAB“ ohne Aufrufer in der Produktion (das README_DELTA sagt das, Prüfung 8).
- Stand nach ledger-xbgv2 samt Review (2026-12-13, Entscheidung Roman): Aufheben löst ohne YNAB-Ziel nur, wenn beide
  Seiten Bankimporte sind; ist nur die andere Seite ein Bankimport (etwa an BBs Gegenbuchung), lehnt es mit R1 ab. Für
  ein Paar, das durch Verbinden entstand, löst Aufheben immer (diese Task), auch wenn eine Seite kein Bankimport ist;
  dafür muss erkennbar sein, dass das Paar verbunden wurde (`TransferCounterpartLinkedInBb`). Die Bestätigung am Feld
  folgt dem neuen Baustein `Feedback.stateNote`/`fieldNote` wie in xbgv2.
