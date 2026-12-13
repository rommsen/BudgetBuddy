---
id: ledger-xbgv2
title: "Der Import der anderen Seite ersetzt beim Abruf die Gegenbuchung, die BB für einen Übertrag angelegt hat, statt als „doppelt?“ zu warten; Rückgängig auf der Karte und im Detail (ohne YNAB-Ziel)"
status: done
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

## Outcome

Ohne YNAB-Ziel ersetzt der Abruf (Comdirect, ING) jetzt die offene Gegenbuchung, die BB beim Setzen eines Übertrags angelegt hat, durch den Import der anderen Seite, statt ihn als „doppelt?“ festzuhalten. In der Produktion hat das bis zum Schalter „ohne YNAB“ keinen Aufrufer. Rückgängig gibt es auf der Karte im Durchgehen und im Detail. Aufheben an einer Seite, deren andere Seite ein Bankimport ist, löst ohne YNAB-Ziel die Verbindung, statt abzulehnen.

Gebaut:
- Domäne (`src/Server/Ledger/Domain.fs`): Treffer-Funktion `counterpartFor` / `assignCounterpartTakeovers` mit `CounterpartCandidate` und `isOpenCounterpart` (rein, 4 Kalendertage, kleinster Abstand, dann früher angelegt, jede Gegenbuchung höchstens einmal), Planung `counterpartTakeoverEvents`, Rückgängig-Regel `counterpartTakeoverUndo`, `counterpartTakeoverRevokedEvents`, `transferDuplicateReason` (der Übertrags-Satz der Wartemarke, jetzt an einer Stelle). Neue `apply`-Zweige.
- Ereignisse (`src/Server/Ledger/Events.fs`): `EntryTookOverTransferCounterpartOnImport`, `TransferCounterpartReplacedOnImport`, `CounterpartTakeoverRevokedInBb` (ein Ereignis an allen drei Buchungen), `TransferCounterpartUnlinkedInBb`, alle Version 1, dazu der Grund `ReplacedByImport` an `TransferCounterpartRemovedInBb`. Die beiden ersten tragen den Actor des Imports.
- Abruf: `pushBankImports` (`src/Server/Ledger/CommandHandlers.fs`) holt ohne Push unter der Schreib-Sperre die Kandidaten (`Ledger.Persistence.loadCounterpartCandidates`) und schreibt beim Treffer die Entstehung ohne Regel-Schritte, mit dem Payee der Bank, plus die drei Ereignisse in einem Anhängen; Ausgang `ReplacedTransferCounterpart`. `ImportCandidate.MayReplaceCounterpart` ist bei einer Wartemarke aus der Prüfung der Quelle („Bei der ING geändert?“) aus (`BankImport.candidatesOf`). `BankImport.countsOf` zählt den Ausgang als neu gebucht, ohne Regel, Bestellnummer und „ohne Kategorie“.
- Rückgängig: `revokeCounterpartTakeover`, API `revokeCounterpartTakeover` (`src/Shared/Api.fs`, `src/Server/Api.fs`), Zeile in `RemotingEndpointNegativeTests`.
- Lösen: `clearTransferWithoutYnab` schreibt bei einer anderen Seite, die ein Bankimport ist, `EntryTransferTargetClearedInBb` an der handelnden Seite und `TransferCounterpartUnlinkedInBb` an der anderen. Ziel wechseln lehnt weiter mit `transferPartnerBankImportReason` ab.
- Lesemodell: Pflichtfeld `LedgerEntryView.ReplacedCounterpartDate` (`src/Shared/Domain.fs`), gefüllt aus dem Log (`Ledger.Persistence.loadOpenCounterpartTakeovers`, `ReadModel.withReplacedCounterpart`), solange das Ersetzen das jüngste Ereignis am Import und das Umhängen das jüngste an der Partnerseite ist. Fixtures in `scripts/ledger-filter-bar.mjs` und `scripts/ledger-status-column.mjs` und alle F#-Testdatensätze im selben Schritt nachgezogen. Neuer Löschgrund `RemovedReplacedByImport` („durch Import ersetzt“), Spalte `removal_reason` = „counterpart_replaced_by_import“.
- Client: `counterpartTakeoverHint` (rein, `src/Client/Components/Ledger/Types.fs`), auf der Karte `ReviewCard.caption` plus `ReviewCard.fieldLink` „Rückgängig“ unter dem Feld „Kategorie“, im Detail eine Zeile mit `Feedback.fieldNote` unter der Kategorie; Nachrichten `StartRevokeCounterpartTakeover` und `CounterpartTakeoverRevoked` (im Durchgehen liest die Karte neu und wird zur Duplikat-Karte, außerhalb meldet ein Toast „Gegenbuchung zurückgeholt, die Buchung wartet als „doppelt?““).
- Historie (`QueryHandlers.ReadModel.describe`): „Beim Abruf als andere Seite des Übertrags mit <Konto> übernommen“, „Beim Abruf: die andere Seite des Übertrags ist jetzt der Import der Bank“, „Weggenommen: ersetzt durch den Import der Bank“, „In BB zurückgenommen: der Import der Bank ersetzt die Gegenbuchung nicht mehr“ (an allen drei), „In BB gelöst: der Übertrag mit <Konto> ist aufgehoben“.

Tests: `src/Tests/LedgerCounterpartTakeoverTests.fs` (Treffer-Grenzen rein, Rückgängig mit Ablehnung, Lösen von beiden Seiten, R1 beim Zielwechsel, Bankvergleich, Lesemodell, Historie), `src/Tests/BankImportTests.fs` (Comdirect-Abruf ersetzt, zwei Umsätze auf dieselbe Gegenbuchung, mit YNAB-Ziel kein Ersetzen), `src/Tests/IngImportTests.fs` (ING-Abruf ersetzt), `src/Tests/LedgerReviewClientTests.fs` (Literal-Test für Satz und Link, Duplikat-Karte nach Rückgängig), gemeinsame Testdaten in `src/Tests/CounterpartTakeoverFixture.fs`. Angepasst, weil sich das Verhalten bewusst ändert: der R1-Test in `src/Tests/LedgerTransferPairWithoutYnabTests.fs` prüft nur noch Ziel wechseln (Aufheben löst jetzt), `src/Tests/LedgerReviewQueueTests.fs` baut für `CounterpartTakeoverRevokedInBb` ein gültiges Beispiel, `src/Tests/LedgerEntryRemovalTests.fs` kennt den neuen Löschgrund, `src/Tests/RemotingEndpointNegativeTests.fs` hat die Zeile für den neuen Endpunkt. TDD-Hinweis: die Produktion entstand vor den Tests in einem Zug; jede neue Prüfung hängt an neuen Ereignissen oder Feldern und wäre ohne den Produktionscode nicht kompilierbar oder rot.

Vom Worker entschieden (Task ließ es offen):
- Das Ersetzen läuft in `pushBankImports` unter der Schreib-Sperre, nicht in `planImport`: so kann zwischen Prüfen und Schreiben kein Befehl die Gegenbuchung ändern. Die Wartemarke der Duplikatprüfung bleibt am Kandidaten als Rückfall, sie wird beim Treffer nicht geschrieben.
- „Rückgängig frei“ steht nicht als Feld im Zustand, sondern wird aus dem Log gelesen (jüngstes Ereignis am Import und an der Partnerseite). Jede spätere Handlung an einer der beiden Seiten, auch „Geprüft“, schließt Rückgängig.
- Neuer Löschgrund „durch Import ersetzt“ statt „gelöscht“ für die ersetzte Gegenbuchung.
- Ein Rückgängig ohne laufende Sperre im Client: ein zweiter Klick vor dem Neulesen bekommt die Ablehnung des Servers als Toast.

Nicht geprüft: das Kriterium [human-eye] (Handy 412 px und PC mit Testdaten). Prüflisten-Punkt (b) für den Conductor: Hinweis „Andere Seite des Übertrags, ersetzt die Gegenbuchung vom <dd.MM.>“ mit Textlink „Rückgängig“ auf der Karte im Durchgehen unter dem Feld „Kategorie“ (Muster wie „Aufteilen“) und als Zeile unter der Kategorie im Detail, keine Skizze vorhanden.

Gate: `./verify.sh` im Worktree `VERIFY: PASS` (dotnet 7237, node 465). Der Lauf davor war rot nur in `LedgerMonthSumsTests` („Der Saldo zum Monatsende zählt alle Konten …“), allein grün, schon als flaky in der Kann-Sammlung ledger vermerkt; danach unverändert neu gestartet.

README-Gate: `npm run check:readme-delta` für ledger und banking-import mit `--unwired ledger-xbgv2`, für ledger mit `--hand`, beide Exit 0. Liste „ganz nachlesen“: KategorieÄndern nachgezogen (Handänderung unten), ÜbertragSetzen passt (Zielwechsel lehnt weiter mit R1 ab), EntryDeletedInBb passt, EntryConfirmedAsNewInBb passt, EntryMergedIntoOtherObservedInYnab (Key events und Ereignisse) passt, EntryDeletionObservedInYnab passt.

Handänderungen README ledger:
- ALT: ohne Verknüpfungszwang und ohne PUT, R1 wie oben, ein Übertrag
  NEU: ohne Verknüpfungszwang und ohne PUT, statt R1 löst er bei einer anderen Seite, die ein Bankimport ist, die Verbindung (`TransferCounterpartUnlinkedInBb`, ledger-xbgv2, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“), ein Übertrag
- ALT: `Reason` (`PartnerDeleted` | `PartnerDiscarded` | `TransferCleared`)
  NEU: `Reason` (`PartnerDeleted` | `PartnerDiscarded` | `TransferCleared` | `ReplacedByImport`, der letzte seit ledger-xbgv2, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“)

Nachtrag zu ADR 0113 (bitte als Abschnitt anhängen):

## Nachtrag 2026-12-13 (ledger-xbgv2): der Import ersetzt die Gegenbuchung beim Abruf
Ohne YNAB-Ziel prüft der Abruf (Comdirect, ING) in `pushBankImports` unter der Schreib-Sperre jeden neuen Umsatz gegen die offenen Gegenbuchungen im Kassenbuch-Konto des Ziels, bevor eine Wartemarke der Duplikatprüfung geschrieben wird. Offen ist eine Gegenbuchung, deren erstes Ereignis `TransferCounterpartAddedInBb` ist, die kein Bankimport ist, lebt und ganzer Partner einer lebenden Buchung ist (`wholeTransferPartner`; die Gegenbuchung einer Split-Zeile ist es nie). Treffer: gleiches Konto, genau gleicher Betrag, höchstens 4 Kalendertage Abstand; bei mehreren der kleinste Abstand, dann die früher angelegte; treffen zwei Umsätze eines Abrufs dieselbe, ersetzt der erste. Eine Wartemarke „Bei der ING geändert?“ schließt das Ersetzen aus. Im selben Anhängen nach der Entstehung des Imports (ohne Regel-Schritte, Payee der Bank) stehen `EntryTookOverTransferCounterpartOnImport` am Import, `TransferCounterpartRemovedInBb` mit dem neuen Grund `ReplacedByImport` an der Gegenbuchung und `TransferCounterpartReplacedOnImport` an der Partnerseite, mit dem Actor des Imports. Damit gilt I1 weiter: der Import ist die eine lebende andere Seite. Rückgängig (Actor `UserInBb`) schreibt `CounterpartTakeoverRevokedInBb` an allen drei Buchungen und am Import `EntryHeldAsPossibleDuplicate` mit der Gegenbuchung als Treffer; es geht nur, solange das Ersetzen das jüngste Ereignis am Import und das Umhängen das jüngste an der Partnerseite ist. Abweichend von Punkt 6 lehnt Aufheben ohne YNAB-Ziel nicht mehr ab, wenn die andere Seite ein Bankimport ist: BB löst die Verbindung (`TransferCounterpartUnlinkedInBb`, die andere Seite bleibt als normale Buchung ohne Kategorie mit ihrem Payee stehen), statt sie wegzunehmen; I7 gilt für diesen Fall nicht, weil die andere Seite danach kein Übertrag mehr ist. Ziel wechseln lehnt weiter ab (R1), Löschen bleibt wie in F3. Mit YNAB-Ziel ändert sich nichts. In der Produktion hat der Fall ohne Ziel bis zum Schalter „ohne YNAB“ keinen Aufrufer.

Vorschläge für die Kann-Sammlung ledger:
- Rückgängig am Hinweis ohne Sperre während des Aufrufs: ein Doppelklick bekommt die Ablehnung als roten Toast.
- Gegenbuchung einer Übertragszeile im Split wird beim Abruf nicht ersetzt (wartet weiter als „doppelt?“), falls es im Alltag vorkommt.

README_DELTA für banking-import (separat zu integrieren, das Format kennt nur das eigene BC-README; geprüft mit `npm run check:readme-delta -- --bc banking-import --delta <datei> --unwired ledger-xbgv2`, Exit 0):

```json
[
 {
  "document": "README.md",
  "section": "Ubiquitous language",
  "ops": [
   {
    "op": "replace",
    "anchor": "Duplikatprüfung gegen das Kassenbuch",
    "expected": "- **Duplikatprüfung gegen das Kassenbuch** (ADR 0110, banking-import-sw1zc, umgestiegen mit banking-import-rw1j5 am 11.12.2026): Jeder Abruf (Comdirect, ING Girokonto, ING Extra-Konto) urteilt vor dem Buchen über jeden neuen Umsatz allein gegen das Kassenbuch (`detectDuplicateInLedger`, Stufen und Rangfolge: Reference im Memo, nur Comdirect, dann `import_id`, dann Betrag, Tag ±1 und Payee). Kandidaten sind die Buchungen des Kassenbuch-Kontos des Ziels mit Datum ab heute minus (`DaysToFetch` + 7), die im Kontostand zählen: nicht gelöscht oder verworfen, nicht zusammengelegt; wartende, nicht mit YNAB verknüpfte und in BB erfasste zählen mit (`Ledger.Persistence.loadDuplicateCandidates`, eine Abfrage je Ziel und Lauf, mit heutigem Stand, Kategorie, außer bei einer Split-Buchung, `import_id`-Verknüpfungen und `ynab`-Verknüpfung). Als Übertrag gilt dort jede Buchung mit Gegenkonto oder Gegenbuchung. Ein unsicheres Duplikat wartet mit der Buchung, die das Urteil trägt, als Treffer (`holdOf`): `MatchEntryId` ist immer diese Buchung, `MatchYnabTransactionId` ihre YNAB-Id oder leer, der Schnappschuss `Match` (Tag, Betrag, Payee, Kategorie) ihr heutiger Stand. Grund: „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am <dd.MM.yyyy> bei <Payee>.“, ohne Payee „… bei ohne Payee.“, bei einem Übertrag „Im Kassenbuch steht ein Übertrag mit gleichem Betrag am <dd.MM.yyyy>.“; schon geschriebene Wartemarken behalten ihren alten Satz („In YNAB steht eine Buchung …“). „Bei der ING geändert?“ (**Invariante geändert bei der ING**) geht diesem Treffer vor. Die frühere Schattenprüfung neben YNAB (Vergleichszeilen, Log-Zeile mit Zahlen) ist ausgebaut.",
    "body": "- **Duplikatprüfung gegen das Kassenbuch** (ADR 0110, banking-import-sw1zc, umgestiegen mit banking-import-rw1j5 am 11.12.2026): Jeder Abruf (Comdirect, ING Girokonto, ING Extra-Konto) urteilt vor dem Buchen über jeden neuen Umsatz allein gegen das Kassenbuch (`detectDuplicateInLedger`, Stufen und Rangfolge: Reference im Memo, nur Comdirect, dann `import_id`, dann Betrag, Tag ±1 und Payee). Kandidaten sind die Buchungen des Kassenbuch-Kontos des Ziels mit Datum ab heute minus (`DaysToFetch` + 7), die im Kontostand zählen: nicht gelöscht oder verworfen, nicht zusammengelegt; wartende, nicht mit YNAB verknüpfte und in BB erfasste zählen mit (`Ledger.Persistence.loadDuplicateCandidates`, eine Abfrage je Ziel und Lauf, mit heutigem Stand, Kategorie, außer bei einer Split-Buchung, `import_id`-Verknüpfungen und `ynab`-Verknüpfung). Als Übertrag gilt dort jede Buchung mit Gegenkonto oder Gegenbuchung. Ein unsicheres Duplikat wartet mit der Buchung, die das Urteil trägt, als Treffer (`holdOf`): `MatchEntryId` ist immer diese Buchung, `MatchYnabTransactionId` ihre YNAB-Id oder leer, der Schnappschuss `Match` (Tag, Betrag, Payee, Kategorie) ihr heutiger Stand. Grund: „Im Kassenbuch steht schon eine Buchung mit gleichem Betrag am <dd.MM.yyyy> bei <Payee>.“, ohne Payee „… bei ohne Payee.“, bei einem Übertrag „Im Kassenbuch steht ein Übertrag mit gleichem Betrag am <dd.MM.yyyy>.“; schon geschriebene Wartemarken behalten ihren alten Satz („In YNAB steht eine Buchung …“). „Bei der ING geändert?“ (**Invariante geändert bei der ING**) geht diesem Treffer vor. Die frühere Schattenprüfung neben YNAB (Vergleichszeilen, Log-Zeile mit Zahlen) ist ausgebaut. Ohne YNAB-Ziel geht ihr das Ersetzen einer offenen Gegenbuchung vor: trifft ein neuer Umsatz eine Gegenbuchung, die BB für einen Übertrag im Konto des Ziels angelegt hat (gleicher Betrag, höchstens 4 Tage Abstand), bucht `pushBankImports` ihn als andere Seite des Übertrags statt mit Wartemarke, und das Ergebnis zählt ihn als neu gebucht (README ledger **Import ersetzt Gegenbuchung**, ledger-xbgv2, ohne Aufrufer in der Produktion bis zum Schalter „ohne YNAB“)."
   }
  ]
 }
]
```
