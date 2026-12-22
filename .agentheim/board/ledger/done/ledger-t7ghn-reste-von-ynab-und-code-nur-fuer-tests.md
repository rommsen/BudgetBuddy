---
id: ledger-t7ghn
title: "Kassenbuch: Reste von YNAB und Code, den nur Tests rufen, streichen"
status: done
type: refactor
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: [ledger-etfe2, ledger-h5d5q, ledger-p507t]
tags: [kassenbuch, rueckbau, bestandsreview]
related_adrs: [0119, 0066]
related_research: []
prior_art: [ledger-cmd1j, ledger-wy10y]
---

## Why
Gruppe G5 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`). Der Server meldet seit ADR 0119 (YNAB aus dem Code) nie mehr einen Sendeausgang außer „nicht gesendet“. Der Client trägt trotzdem je Befehl einen Zweig, der nie läuft. Die Task kommt zuerst, weil die drei anderen am Kassenbuch-Client danach kleiner werden.

## What
### 1. Sendeausgänge
Aus `src/Shared/Domain.fs` entfallen die Typen `ReviewMarkWriteBack`, `PushToYnabWriteBack`, `FlagWriteBack`, `MemoWriteBack`, `PayeeWriteBack`, `AmountWriteBack` und `CategoryWriteBack`, ihre Felder in den Antworten und `LedgerBookingCreated.PushFailure`. „Ist neu“ (`confirmEntryIsNew`) antwortet mit `unit`. Im Client entfallen die Zweige zu `…SendFailed` und `PushToYnabFailed` samt den Helfern und Texten, die nur sie nutzen (`LastNotInYnab`, `reviewFieldNotInYnab`, `notInYnabDetailNote`, `restoredNotInYnabNoteFor`, der Parameter `sendFailure`).

### 2. Ohne Aufrufer in der Produktion
Samt ihren Tests entfallen: Endpunkt und Abfrage `getLedgerEntriesForAccount`, Nachricht `RemoveSearch`, `reviewMarkActionFor`, `SplitEditor.isBalanced`, `buildCashbackSplit`, `Shared.Domain.ledgerBalance`, `Api.importTargetWith`, `Validation.splitErrorText`, `validateTargetRetry`, `parseApplicationId`. Vor dem Löschen je Name die Suche nach Aufrufern wiederholen.

### Nicht Teil dieser Task
- Decoder, Ereignistypen und Historientexte gespeicherter YNAB-Ereignisse bleiben.
- `pushed_to_ynab` und `push_error` in Bobs Antwort bleiben (Vertrag, ADR 0066 Bot-Schnittstelle).
- Die alten Fehlschlag-Felder an der Buchung (`…WriteBackFailure`) bleiben, die Frage dazu ist offen (Kann-Sammlung ledger).

## Acceptance criteria
- [ ] Keiner der unter 1 genannten Typen und keiner ihrer Fälle kommt noch in `src/` vor (Suche im Outcome), außer in Ereignissen und Decodern.
- [ ] Keiner der unter 2 genannten Namen kommt noch in `src/` vor.
- [ ] Prüfte ein gelöschter Test eine Regel, die in der Produktion gilt, liegt sie jetzt am Produktionsweg: Import-Konto über `liveImportTargetWith`, Währung ohne Buchungen und exakte Dezimalsumme über `ledgerBalancesByAccount` oder `sumMoney`. Der Outcome nennt je gelöschtem Test den Ersatz oder „keine Regel“.
- [ ] Gespeicherte YNAB-Ereignisse bleiben lesbar, die Tests dazu sind unverändert grün.
- [ ] Sichtbares Verhalten bleibt gleich: Die Texte der Bestätigungen und „Rückgängig“ ändern sich nicht.
- [ ] Fixtures in `scripts/*.mjs` sind im selben Schritt angepasst.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`).

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Remoting: Ein noch offener alter Client kann die Antworten nach dem Deploy nicht lesen, bis er neu lädt. Beim Deploy nennen.

## Outcome

Die Antworten der Kassenbuch-Befehle tragen kein Sendeergebnis mehr, der Client hat keinen Zweig mehr dafür, und der Code ohne Aufrufer in der Produktion ist weg (70 Dateien, rund 500 Zeilen neu, 1280 gelöscht). Texte der Bestätigungen und „Rückgängig“ sind unverändert.

**Abschnitt 1.** `src/Shared/Domain.fs`: die sieben Typen, ihre Felder und `LedgerBookingCreated.PushFailure` entfallen; `confirmEntryIsNew` antwortet mit `unit`. Client (`Components/Ledger/Types.fs`, `State.fs`): Zweige, `LastNotInYnab`, `reviewFieldNotInYnab`, `notInYnabDetailNote`, `restoredNotInYnabNoteFor`, Parameter `sendFailure`, dazu die nur dort genutzten Titel „… nicht in YNAB“, `reviewMarkNotInYnabFeedback`, `categoryBatchSendFailures`, `flagBatchSendFailures`. `restoredReport` und `reviewFieldRestored` sind in ihre Aufrufer aufgegangen.

**Abschnitt 2.** Alle zehn Namen samt Tests sind weg, Aufrufer vorher je Name gesucht: nur Tests. `importTargetOfAccountWith` liefert jetzt nur noch das Kassenbuch-Konto, die YNAB-Id im Ergebnis las danach niemand mehr.

**Suche:** `grep -rnE` mit Wortgrenzen über alle Typen, Fälle und Helfer aus 1 in `src/**/*.fs`: 0 Treffer. Über die Namen aus 2 in `src` und `scripts`: 0 Treffer. Ereignisse, Decoder, Historientexte, `pushed_to_ynab`/`push_error` und die `…WriteBackFailure`-Felder sind nicht geändert, `LedgerPushReplayTests`, `LedgerPushFailureTests`, `LedgerOldWriteBackStateTests` und `LedgerYnabMergeTests` sind ohne Änderung grün.

**Gelöschte Tests und Ersatz**
- `ledgerBalance`, Summe und Gelöschte: `ledgerBalancesByAccount gruppiert je Konto und schliesst Geloeschte aus`.
- `ledgerBalance`, Währung ohne Buchungen: `sumMoney ohne Betraege …`, jetzt mit Vorgabe CHF, damit der Test eine feste Währung merkt.
- `ledgerBalance`, exakte Dezimalsumme: neu `sumMoney summiert exakt, ohne Gleitkomma-Drift`.
- `importTargetWith` (sieben Testfälle): bleiben, laufen über `liveImportTargetWith(…).Resolve`.
- `RemoveSearch` leert Filter und Feld, und die Regression ledger-ct3cx (wartende Eingabe holt die Suche nicht zurück): `'Alle Filter löschen' leert die Eingabefelder, wartende Such- und Betragseingaben setzen nichts`.
- `getLedgerEntriesForAccount`: je Leser-Liste entfällt der Eintrag, dieselbe Aussage steht dort für `getLedgerEntriesPage`, `getLedgerEntry` und `getReviewQueue`. `LedgerSplitReadTests` liest über `getLedgerEntry`, `LedgerLinkedPairDiscardMemoTests` über `getLedgerEntriesPage`. Zeile der Endpoint-Negativtabelle: keine Regel.
- `reviewMarkActionFor`: keine Regel, der Prüf-Knopf ist in `LedgerDetailOrderTests` geprüft.
- `isBalanced`: die zwei Zusicherungen prüfen jetzt `remainder = 0`.
- `buildCashbackSplit` (zwei), `splitErrorText` (drei), `validateTargetRetry`, `parseApplicationId`: keine Regel, kein Produktionsweg.
- Sieben Testfälle nur für „nicht in YNAB“ (Neue Buchung, Kategorie unverändert, Kategorie im Durchgehen, Sammel-Kategorie, Sammel-Flag, Wisch-Rückgängig, Sammel-Rückgängig) und die entsprechenden Zusicherungen in weiteren Tests: keine Regel, der Fall existiert nicht mehr.

**Gegenprobe** (drei Mutanten in einem Build, danach zurückgesetzt): ohne `SearchVersion + 1` in `clearAllFilters` wird der Filter-Test rot; `sumMoney` mit `float32` und fester Vorgabewährung macht die Summen-Tests rot; ein fester Comdirect-Schlüssel in `liveResolveTargetWith` macht `das Import-Ziel liest das YNAB-Konto unter dem Schlüssel, den die Quelle nennt` rot.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t7ghn.gate.log`, `VERIFY: PASS` (dotnet 6877, node 550). Es war der zweite Lauf. Der erste war rot (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t7ghn.gate-1-rot.log`): `[scroll] Panel: 30 Buchungen bei 700 px …` in `scripts/budget-page.test.mjs` lief nach 30 s in den Timeout. Derselbe Build bestand die Datei danach dreimal, zwischen den Läufen ist keine Datei geändert. Vermutete Ursache ist die Last (Load um 50, zweiter Worker), bewiesen ist das nicht.

**Offen für den Conductor:** Die Sweeps liefen nicht. `scripts/layout-states.mjs` ist geändert (Antwort-Fixtures), diese Fixtures prüft nur `npm run test:sweeps`. Beim Deploy nennen: ein noch offener alter Client kann die Antworten nicht lesen, bis er neu lädt.

**README:** Das Delta ist leer, alle Änderungen stehen als Handänderungen unten (Teilsätze in langen Bullets und Bullets ohne fetten Kopf). `check:readme-delta` mit `--hand`: Exit 0, 33 Paare, „Ganz nachlesen“ leer. `src/Server/Api.fs` (Import-Ziel) und `Validation.fs` gehören auch zu banking-import und budgeting; deren READMEs nennen keinen der gelöschten Namen, kein Delta nötig.

Kann: `ReviewMarkBatchChange` und `ReviewMarkRestoreItem` sowie `FlagBatchChange` und `FlagRestoreItem` haben jetzt dieselben Felder und ließen sich je zu einem Typ zusammenlegen.

### Handänderungen README ledger

- ALT: `getLedgerEntriesForAccount` — die Buchungen eines Kontos, neueste zuerst, auf
  NEU: Die Abfrage aller Buchungen eines Kontos auf einmal ist mit ledger-t7ghn
- ALT: einmal geladen. Bleibt bestehen, bis nichts mehr auf sie zeigt (ledger-b1xwe);
  NEU: entfallen, weil nur noch Tests sie riefen;
- ALT: dem sichtbaren Ausschnitt. `ledgerBalance` (Buchungsliste eines geladenen
  NEU: dem sichtbaren Ausschnitt. Summiert wird exakt in `decimal` über
- ALT: Kontos) bleibt daneben bestehen und rechnet dasselbe, nur aus bereits geladenen
  NEU: `Shared.Domain.sumMoney`, nie per SQL-`SUM`
- ALT: Buchungen statt aus einer eigenen Abfrage.
  NEU: (ADR 0017).
- ALT: (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v), Antwort `CategoryNotSent`; kein Verknüpfungszwang
  NEU: (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v); kein Verknüpfungszwang
- ALT: seit ledger-cmd1j geht nichts mehr nach YNAB (ADR 0119), das Ergebnis ist immer `FlagNotSent`.
  NEU: seit ledger-cmd1j geht nichts mehr nach YNAB (ADR 0119), die Antwort nennt nur Vorzustand und Änderung (ledger-t7ghn).
- ALT: seit ledger-cmd1j geht nichts mehr nach YNAB, das Ergebnis ist immer `MemoNotSent` (ADR 0119).
  NEU: seit ledger-cmd1j geht nichts mehr nach YNAB (ADR 0119).
- ALT: nur in BB (`setTransferInLedger`, `WriteBack` immer `CategoryNotSent`);
  NEU: nur in BB (`setTransferInLedger`);
- ALT: seit ledger-cmd1j ist `LedgerBookingCreated.PushFailure` immer `None` (ADR 0119).
  NEU: seitdem gibt es keinen Push (ADR 0119), und `LedgerBookingCreated` nennt nur Buchung und Konto (ledger-t7ghn).
- ALT: nur in BB (`PayeeWriteBack` immer `PayeeNotSent`);
  NEU: nur in BB;
- ALT: danach ist sie eine gewöhnliche Buchung; die Antwort ist immer `WrittenInBbOnly`.
  NEU: danach ist sie eine gewöhnliche Buchung; die Antwort ist `Ok ()` oder der Grund der Ablehnung.
- ALT: darunter die Zeile der letzten Aktion ohne Knopf, wenn sie eine Warnung oder ein Fehler war.
  NEU: darunter die Zeile der letzten Aktion ohne Knopf, wenn sie ein Fehler war.
- ALT: Filter entfernen (`RemoveSearch`, `RemoveAmountFilter`, „Filter löschen“
  NEU: Filter entfernen (`RemoveAmountFilter`, „Filter löschen“
- ALT: `RemoveSearch` und `ClearAllFilters` heben `SearchVersion`
  NEU: `ClearAllFilters` hebt `SearchVersion`
- ALT: gab es bis ledger-cmd1j (der Server liefert seitdem nur `ReviewMarkNotSent`, ADR 0119).
  NEU: gab es bis ledger-cmd1j (ADR 0119).
- ALT: der Server liefert seitdem kein Ergebnis, das sie auslöst.
  NEU: seit ledger-t7ghn tragen die Antworten kein Sendeergebnis mehr, und der Client hat keinen Zweig dafür.
- ALT: und antwortet mit der vorhandenen Variante `…NotSent` bzw. `WrittenInBbOnly`, die Befehle für eine Auswahl ebenso je Buchung.
  NEU: die Befehle für eine Auswahl ebenso je Buchung; ein Sendeergebnis trägt die Antwort seit ledger-t7ghn nicht mehr.
- ALT: Die Antwort `ReviewMarkOutcome` trägt den Vorzustand für Rückgängig, `WriteBack` ist immer `ReviewMarkNotSent`.
  NEU: Die Antwort `ReviewMarkOutcome` trägt den Vorzustand für Rückgängig und ob sich etwas geändert hat.
- ALT: alle in einem Schreiben; jede meldet `ReviewMarkNotSent`.
  NEU: alle in einem Schreiben.
- ALT: `EntryRecategorized` per `appendAndApply`, `WriteBack` ist immer `CategoryNotSent`.
  NEU: `EntryRecategorized` per `appendAndApply`.
- ALT: an jeder der beiden Seiten eines Übertrags, `CategoryNotSent`.
  NEU: an jeder der beiden Seiten eines Übertrags.
- ALT: beim Aufheben mit `NewCategory`), `CategoryNotSent`.
  NEU: beim Aufheben mit `NewCategory`).
- ALT: alle in einem Schreiben, jede mit `CategoryNotSent`.
  NEU: alle in einem Schreiben.
- ALT: Unter der Schreib-Sperre `EntryFlagChangedInBb`, `WriteBack` ist immer `FlagNotSent`;
  NEU: Unter der Schreib-Sperre `EntryFlagChangedInBb`;
- ALT: alle in einem Schreiben unter der Schreib-Sperre, jede mit `FlagNotSent`;
  NEU: alle in einem Schreiben unter der Schreib-Sperre;
- ALT: (`Changed` mit Vorzustand und Ergebnis je Buchung,
  NEU: (`Changed` mit dem Vorzustand je Buchung,
- ALT: Kein PUT, kein Fehlschlag, `CategoryNotSent`.
  NEU: Kein PUT, kein Fehlschlag.
- ALT: Schreibt nur in BB (`PushFailure` ist immer `None`);
  NEU: Schreibt nur in BB;
- ALT: (beim Split danach `EntryRecategorized`), `AmountNotSent`;
  NEU: (beim Split danach `EntryRecategorized`);
- ALT: `EntryPayeeChangedInBb`, `PayeeWriteBack` ist immer `PayeeNotSent`.
  NEU: `EntryPayeeChangedInBb`.
- ALT: Guid -> Async<Result<PushToYnabWriteBack, string>>`.
  NEU: Guid -> Async<Result<unit, string>>`.
- ALT: nur `EntryConfirmedAsNewInBb`, Ok nennt immer `WrittenInBbOnly` (in der Produktion seit dem 14.12.2026, ynab-sync-f21nv; seit
  NEU: nur `EntryConfirmedAsNewInBb` (in der Produktion seit dem 14.12.2026, ynab-sync-f21nv; seit
