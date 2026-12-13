---
id: ledger-g4d0b
title: "Übertrag mit einer vorhandenen Buchung im Zielkonto verbinden, statt eine neue Gegenbuchung anzulegen (nach dem Schalter „ohne YNAB“)"
status: done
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

## Outcome

Ohne YNAB-Ziel verbindet `setEntryTransfer` jetzt eine passende Buchung im Kassenbuch-Konto des Ziels als andere Seite des Übertrags, statt eine neue Gegenbuchung anzulegen. Am Feld steht dann „✓ Mit Buchung vom <dd.MM.> verbunden“ mit „Rückgängig“, das die Verbindung wieder löst und die Kategorie von davor zurückholt. Gibt es keine passende Buchung, legt BB wie bisher eine Gegenbuchung an. Mit YNAB-Ziel ändert sich nichts. Bis zum Schalter „ohne YNAB“ hat das in der Produktion keinen Aufrufer.

Gebaut:
- Domäne (`src/Server/Ledger/Domain.fs`): reine Auswahl `transferLinkFor` mit `TransferLinkCandidate` und `transferLinkMaxDays` = 4. Gesucht wird im Zielkonto nach genau dem Gegenbetrag (gleiche Währung), höchstens 4 Kalendertage Abstand. Die Buchung darf nicht weggenommen (gelöscht, verworfen, zusammengelegt), kein Übertrag (Gegenkonto oder Gegenbuchung), nicht aufgeteilt, nicht als „doppelt?“ markiert und nicht die Buchung selbst sein. Bei mehreren gewinnt der kleinste Abstand, dann die früher angelegte. `TransferPairChange` hat zwei neue Fälle, `CounterpartLinked` und `CounterpartUnlinked` (das Lösen aus ledger-xbgv2 läuft jetzt auch darüber). Dazu gibt es neue `apply`-Zweige und `linkedPairCategoryOnUnlink`: Das jüngste paarbildende Ereignis einer Seite zeigt, ob das Paar durch Verbinden entstand, und welche Kategorie die gelöste Seite zurückbekommt.
- Ereignisse (`src/Server/Ledger/Events.fs`):
  - Neu ist `TransferCounterpartLinkedInBb` (Version 1, Actor `UserInBb`, Payload `PartnerEntryId`, `PartnerYnabAccountId`, `PartnerAccountName`, `PreviousCategory`), aufgenommen in `categorySettingEventTypes`.
  - `TransferCounterpartUnlinkedInBb` hat das optionale Feld `NewCategory`. Ältere Ereignisse ohne das Feld lesen sich ohne Kategorie, wie `apply` sie damals setzte.
- Befehl (`src/Server/Ledger/CommandHandlers.fs`):
  - `setTransferWithoutYnab` sucht nur an einer Buchung, die noch kein Übertrag ist (`Ledger.Persistence.loadTransferLinkCandidates`). Bei einem Treffer schreibt es `EntryTransferTargetSetInBb` mit `CounterpartEntryId` auf die vorhandene Buchung und `TransferCounterpartLinkedInBb` an ihr, beides in einem Anhängen.
  - `clearTransferWithoutYnab` löst ein verbundenes Paar immer (`linkedPairCategory`), auch ohne Bankimport, und schreibt dabei die Kategorie von vor dem Verbinden zurück. Paare, die nicht durch Verbinden entstanden sind, behandelt es wie nach ledger-xbgv2.
- Antwort: Pflichtfeld `CategoryChangeOutcome.LinkedCounterpartDate` (`src/Shared/Domain.fs`). Mitgezogen sind die Fixture in `scripts/layout-states.mjs` (zwei Antworten) und alle F#-Testdatensätze.
- Client: Die reine Funktion `transferSetNoteText` (`src/Client/Components/Ledger/Types.fs`) wählt den Satz. Er erscheint im Detail (`transferSetNote`) und auf der Karte des Durchgehens. `reviewTransferNoteText` ist dadurch ersetzt. Die Zeile zu `fieldNote` in `standards/frontend/styleguide.md` nennt den neuen Satz.
- Historie: „In BB verbunden: andere Seite eines Übertrags mit <Konto>“. Nach dem Lösen steht der Satz aus ledger-xbgv2, „In BB gelöst: der Übertrag mit <Konto> ist aufgehoben“.

Tests:
- `src/Tests/LedgerTransferLinkTests.fs`:
  - rein: Auswahl je Grenze (4 Tage vor und nach treffen, 5 nicht; Betrag, Vorzeichen, Konto, jede Ausschlussregel, Rangfolge) und `apply` mit gegenseitigem `wholeTransferPartner`;
  - Handler: Verbinden ohne neue Buchung bei gleichem Saldo; Zustand und `LedgerEntryView` der verbundenen Buchung; 5 Tage Abstand legt eine Gegenbuchung an; R1 beim Zielwechsel; Aufheben von beiden Seiten mit der Kategorie von davor; Löschen und Wiederherstellen; Historie; Bankvergleich.
- `src/Tests/LedgerTransferPairTests.fs`: Mit YNAB-Ziel verbindet BB nie.
- `src/Tests/LedgerReviewClientTests.fs` und `src/Tests/LedgerCategoryChangeClientTests.fs`: Literal-Test für beide Sätze, Satz und Rückgängig auf der Karte und im Detail.
- Der bestehende Test „Übertrag setzen: beide Seiten in einem Schritt“ ist unverändert grün.
- TDD-Hinweis: Die Produktion entstand vor den Tests in einem Zug. Jede neue Prüfung hängt an neuen Ereignissen, Feldern oder Funktionen und wäre ohne den Produktionscode nicht kompilierbar oder rot (etwa Aufheben am verbundenen Paar: ohne `linkedPairCategory` nähme BB die andere Seite weg).

Vom Worker entschieden (die Task ließ es offen):
- Aufheben an der verbundenen Seite löst die Seite, an der damals gesetzt wurde. Diese bekommt ihren Payee und ihre Kategorie von vor dem Übertrag zurück (`OldCategory` des Setzens, das sie zum Übertrag machte). Die Regel ist damit auf beiden Seiten gleich: Die gelöste Seite trägt immer, was sie vor dem Paar hatte.
- Ein Paar gilt als verbunden, wenn das jüngste paarbildende Ereignis einer der beiden Seiten `TransferCounterpartLinkedInBb` auf die andere ist. Dafür gibt es kein eigenes Feld im Zustand, der Befehl liest es aus dem Log.
- `TransferCounterpartUnlinkedInBb` bekommt ein optionales Feld statt einer Version 2, weil ein fehlendes Feld genau den alten Zustand ergibt (keine Kategorie).
- Beim Verbinden muss auch die Währung gleich sein.

Nicht geprüft: das Kriterium [human-eye] (412 px und PC mit Testdaten). Prüflisten-Punkt (b) für den Conductor: Die verbundene Seite behält den Payee der Bank, die Seite, an der Roman handelt, heißt „Transfer : <Konto>“. Sind beide Bankimporte, stehen verschiedene Payees an den Seiten (so in der Task festgelegt). Neu ist die Bestätigung „✓ Mit Buchung vom <dd.MM.> verbunden“ am Feld „Kategorie“ (Detail und Karte), eine Skizze gibt es nicht.

Gate: `BB_VERIFY_FULL=1 ./verify.sh` im Worktree ergab `VERIFY: PASS` (dotnet 7264, node 465). `npm run test:sweeps` lief einmal grün (fail 0).

README-Gate: `npm run check:readme-delta -- --bc ledger --delta <datei> --unwired ledger-g4d0b --hand <datei>` endet mit Exit 0 (6 Handänderungen angewendet). Liste „ganz nachlesen“:
- KategorieÄndern: nachgezogen (Handänderung unten).
- ÜbertragSetzen: nachgezogen (Handänderung unten).
- TransferCounterpartLinkedInBb (Key events): nachgezogen, der Eintrag ist neu aus dieser Task.

Handänderungen README ledger:
- ALT: sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).
  NEU: sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7). Ohne YNAB-Ziel kann ein Paar auch aus zwei vorhandenen Buchungen entstehen: steht beim Setzen im Kassenbuch-Konto des Ziels eine passende Buchung, verbindet BB sie als andere Seite statt eine Gegenbuchung anzulegen (**Übertrag in BB setzen**), und Aufheben löst ein so verbundenes Paar immer (ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“).
- ALT: - *ÜbertragZusammengeführt* — zwei Buchungen als eine Bewegung erkannt (v2).
  NEU: - *TransferCounterpartLinkedInBb* (ledger-g4d0b, ADR 0113 Nachtrag ledger-g4d0b; ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“): BB hat beim Setzen eines Übertrags ohne YNAB-Ziel eine vorhandene Buchung im Kassenbuch-Konto des Ziels als andere Seite verbunden (Payload `PartnerEntryId`, `PartnerYnabAccountId`, `PartnerAccountName`, `PreviousCategory`; `apply`: Gegenkonto und Partnerseite, keine Kategorie, `PayeeBeforeTransfer` ist ihr Payee, Betrag, Datum, Memo und Prüfvermerk bleiben). Version 1, Actor `UserInBb`, im selben Anhängen wie `EntryTransferTargetSetInBb` an der Partnerseite. Historien-Satz „In BB verbunden: andere Seite eines Übertrags mit <Konto>“.
- ALT: `OldPayee`, `NewPayee`). Die ersten beiden
  NEU: `OldPayee`, `NewPayee`, dazu `NewCategory` seit ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“: die Kategorie der gelösten Seite, nach dem Verbinden die von davor, ohne das Feld keine). Die ersten beiden
- ALT: - *ÜbertragZusammenführen* (v2).
  NEU: - *ÜbertragVerbinden*: kein eigener Befehl; ohne YNAB-Ziel verbindet `setEntryTransfer` eine passende Buchung im Kassenbuch-Konto des Ziels als andere Seite (**Übertrag in BB setzen**, ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“).
- ALT: dann `EntryTransferTargetClearedInBb` und das Wegnehmen der anderen Seite im selben Anhängen.
  NEU: dann `EntryTransferTargetClearedInBb` und das Wegnehmen der anderen Seite im selben Anhängen. Ohne YNAB-Ziel (ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“) verbindet `setTransferWithoutYnab` an einer Buchung, die noch kein Übertrag ist, eine passende Buchung im Kassenbuch-Konto des Ziels (`transferLinkFor`) statt eine Gegenbuchung anzulegen, die Antwort trägt deren Datum (`LinkedCounterpartDate`). Ist das Paar so entstanden, löst `clearTransferWithoutYnab` es an jeder Seite mit `TransferCounterpartUnlinkedInBb` und der Kategorie von vor dem Verbinden, statt die andere Seite wegzunehmen (ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“).
- ALT: sind beide Seiten Bankimporte, löst er die Verbindung (`TransferCounterpartUnlinkedInBb`, ledger-xbgv2, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“),
  NEU: sind beide Seiten Bankimporte oder ist das Paar durch Verbinden entstanden (ledger-g4d0b, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“, dann mit der Kategorie von vor dem Verbinden an der anderen Seite), löst er die Verbindung (`TransferCounterpartUnlinkedInBb`, ledger-xbgv2, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“),

Nachtrag zu ADR 0113 (bitte als Abschnitt anhängen):

## Nachtrag 2026-12-13 (ledger-g4d0b): Verbinden beim Setzen, Kategorie beim Lösen zurück
Ohne YNAB-Ziel sucht `setEntryTransfer` an einer Buchung, die noch kein Übertrag ist, vor dem Anlegen einer Gegenbuchung im Kassenbuch-Konto des Ziels eine passende Buchung (`Ledger.Domain.transferLinkFor`). Passend heißt: genau der Gegenbetrag, höchstens 4 Kalendertage Abstand, nicht weggenommen oder zusammengelegt, kein Übertrag (weder Gegenkonto noch Gegenbuchung), nicht aufgeteilt, keine Wartemarke „doppelt?“ und nicht die Buchung selbst. Bei mehreren gewinnt der kleinste Abstand, dann die früher angelegte. Gibt es eine, verbindet BB sie als andere Seite: `EntryTransferTargetSetInBb` (Version 2) zeigt mit `CounterpartEntryId` auf sie, und im selben Anhängen steht an ihr das neue Ereignis `TransferCounterpartLinkedInBb` (Version 1, Actor `UserInBb`, Payload `PartnerEntryId`, `PartnerYnabAccountId`, `PartnerAccountName`, `PreviousCategory`). Sie bekommt Gegenkonto und Partnerseite, ihre Kategorie fällt weg. Payee, Betrag, Datum, Memo, Prüfvermerk und `Cleared` bleiben, ihr Payee wird der Payee vor dem Übertrag, und `AwaitsCounterpartLink` bleibt `false`. Beim Verbinden folgt das Memo nicht. Damit gelten I1 und I2, I3 dagegen nicht: Die beiden Seiten dürfen bis zu 4 Tage auseinander liegen. Ohne passende Buchung bleibt es bei `TransferCounterpartAddedInBb`. „Neue Buchung“ als Übertrag und Übertragszeilen im Split verbinden nie. Ein Paar gilt als verbunden, wenn das jüngste paarbildende Ereignis einer der beiden Seiten `TransferCounterpartLinkedInBb` auf die andere ist. Aufheben an einem solchen Paar löst ohne YNAB-Ziel immer, an jeder Seite und auch ohne Bankimport (abweichend vom Stand nach ledger-xbgv2, dort nur bei zwei Bankimporten). `TransferCounterpartUnlinkedInBb` trägt dabei im neuen optionalen Feld `NewCategory` die Kategorie, die die gelöste Seite von vor dem Paar hatte: an der verbundenen Seite `PreviousCategory`, an der Seite, an der damals gesetzt wurde, die `OldCategory` des Setzens. Ältere Ereignisse ohne das Feld lesen sich ohne Kategorie. I7 gilt für das gelöste Paar nicht, weil die andere Seite danach kein Übertrag mehr ist. Ziel wechseln lehnt bei einem Bankimport als anderer Seite weiter ab (R1). Löschen nimmt die andere Seite mit (F3), Wiederherstellen holt beide verbunden zurück. Mit YNAB-Ziel sucht BB nie, weil YNABs API beim Setzen eines Übertrags stets eine neue Gegenbuchung anlegt. In der Produktion hat der Fall ohne Ziel bis zum Schalter „ohne YNAB“ keinen Aufrufer.

Vorschläge für die Kann-Sammlung ledger:
- Der Test „im selben Anhängen“ prüft nur denselben Zeitpunkt beider Ereignisse. Die globale Log-Position steht nicht in `RecordedLedgerEvent`.
- Ein Hinweis „Gegenseite eines Übertrags?“ schon beim Import, falls gewünscht (aus den Notes der Task).
