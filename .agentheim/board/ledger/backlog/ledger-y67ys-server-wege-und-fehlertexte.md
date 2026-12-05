---
id: ledger-y67ys
title: "„Geprüft“ für eine Auswahl: nicht verknüpfte Buchung wie im Einzelweg geprüft, mit Hinweis „Prüfvermerk nicht in YNAB“"
status: backlog
type: bug
context: ledger
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [bestandsreview, pruefvermerk, sammelaktion, server]
related_adrs: [0050]
related_research: []
prior_art: [ledger-nhwrt]
---

## Why
Bestandsreview ledger vom 2026-12-05, Gruppe G3. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md`:

### G3 Server: „Geprüft“ per Sammelaktion ohne Ereignis, englische und rohe Fehlertexte, vier Rundungen für Milliunits (mittel, 8 Befunde, ledger)
Die Fehlertexte berühren ledger-h7de3 (Fehlertexte in Ereignissen), die dort genannten Stellen sind hier nicht wiederholt.

- src/Server/Ledger/CommandHandlers.fs:2128 | ADR 0050 Punkt 12 | mittel | `changeReviewMarkBatch` zählt eine nicht verknüpfte Buchung als gescheitert, ohne Ereignis; der Einzelweg (`sendReviewMark`) und die anderen Sammelwege (`setEntryCategoryBatch`, `changeFlagBatch`) schreiben das Ereignis und `EntryReviewMarkWriteBackFailed`. Angleichen.

## Acceptance criteria

Entschieden von Roman am 2026-12-05: geprüft mit Hinweis, wie im Einzelweg (ADR 0050 Punkt 12).

- [ ] „Geprüft“ für eine Auswahl mit einer nicht mit YNAB verknüpften Buchung schreibt für diese Buchung `EntryReviewMarkChangedInBb` (Alt und Neu) und danach `EntryReviewMarkWriteBackFailed` mit dem Grund „noch nicht in YNAB verknüpft“ (`reviewMarkNotLinkedReason`), wie `setReviewMark`.
- [ ] Die Buchung steht danach in BB als geprüft: In der Lese-Sicht ist `NeedsReview = false`, sie zählt nicht mehr in „Zu prüfen“, `ReviewMarkWriteBackFailure` trägt den Grund, die Zeile zeigt „Prüfvermerk nicht in YNAB“.
- [ ] Die Antwort führt sie in `Changed` mit ihrem Vorzustand und `WriteBack = ReviewMarkSendFailed "noch nicht in YNAB verknüpft"`, `FailedCount` zählt sie nicht. Die Meldung zählt sie damit unter „n nicht an YNAB gesendet“ im Ton Warnung. `reviewBatchFeedback` im Client bleibt unverändert, „Rückgängig“ schließt die Buchung ein.
- [ ] Der Sammel-PATCH enthält nur verknüpfte Buchungen. Ist keine geänderte Buchung verknüpft, geht kein PATCH hinaus, die Ereignisse werden trotzdem geschrieben.
- [ ] `restoreReviewMarkBatch` setzt bei einer nicht verknüpften Buchung den Vorzustand in BB zurück (`EntryReviewMarkChangedInBb`) und schreibt erneut `EntryReviewMarkWriteBackFailed` mit demselben Grund, wie `restoreReviewMark`.
- [ ] Unverändert: In YNAB gelöschte und unbekannte Buchungen zählen in `FailedCount` ohne Ereignis, wartende Duplikate in `HeldCount`, Ziel gleich Ist in `UnchangedCount` ohne Ereignis. Ein gescheiterter PATCH gibt allen verknüpften Buchungen darin den Grund.
- [ ] Regressionstests auf der Handler-Ebene in `src/Tests/LedgerReviewMarkBatchTests.fs` (Sammel-Push über den vorhandenen Probe-Zähler), vor dem Fix rot, der Kommentar nennt den Bug:
  - Der Test um Zeile 223 („eine nicht mit YNAB verknüpfte Buchung scheitert ohne Ereignis“) wird zum Kaputt-Szenario: Auswahl aus einer unverknüpften und einer verknüpften Buchung. Erwartet für die unverknüpfte `[ CashExpenseAdded; EntryReviewMarkChangedInBb; EntryReviewMarkWriteBackFailed ]` mit dem Grund, `FailedCount = 0`, `Changed` mit `ReviewMarkSendFailed`, ein PATCH mit genau einem Eintrag.
  - Nur unverknüpfte Buchungen: kein Aufruf am Probe-Push, Ereignisse geschrieben.
  - Lese-Sicht nach dem Befehl: `NeedsReview = false`, `ReviewMarkWriteBackFailure = Some "noch nicht in YNAB verknüpft"`.
  - Sammel-Rückgängig über eine unverknüpfte Buchung.
  - Intakt: Eine gelöschte Buchung bleibt `FailedCount` ohne Ereignis (vorhandener Test bleibt grün).
- [ ] Gegenprobe im Outcome: Mit dem alten Zweig (`| None -> failed <- failed + 1`) werden die neuen Tests rot.
- [ ] Keine Änderung an Records in `src/Shared/`.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: Der Befund am Code auf `main` nachgelesen, er gilt und ist für Roman sichtbar. Die übrigen Befunde der Gruppe sind abgespalten: sechs zu Fehlertexten und Nachkommastellen in ledger-nt03p (Server-Grenze: deutsche und feste Fehlertexte), der Befund zu den vier Umrechnungen nach Milliunits als Zeile in der Kann-Sammlung ledger-k4n2s (für jeden Betrag mit höchstens drei Nachkommastellen liefern alle vier dasselbe, kein Cent geht verloren).

Was heute passiert:

- `changeReviewMarkBatch` (`CommandHandlers.fs` um 2101 bis 2190): Bei einer Buchung ohne Verknüpfung steht `failed <- failed + 1` vor jedem Ereignis. Die Buchung bekommt weder `EntryReviewMarkChangedInBb` noch `EntryReviewMarkWriteBackFailed` und bleibt in BB ungeprüft. Die Meldung nennt „n geprüft, 1 nicht in YNAB“, die Zeile bleibt „Zu prüfen“ ohne Hinweis, „Rückgängig“ erfasst sie nicht.
- Einzelweg (`changeReviewMark`, `sendReviewMark` um 1919) und die anderen Sammelwege (`setEntryCategoryBatch`, `changeFlagBatch`) schreiben das Änderungsereignis und danach den Fehlschlag.
- Die Abweichung war Absicht in ledger-nhwrt, ohne Nachtrag zu ADR 0050. Betroffen sind Buchungen mit „Noch nicht in YNAB“ (Push gescheitert, Import noch nicht gesendet).

Für den Worker:

- Muster wie `changeFlagBatch`: `BatchCandidate.YnabTransactionId` wird `string option`, die Prüfung auf Verknüpfung wandert hinter `appendAndApply` der Änderungsereignisse. PATCH nur bei nicht leerer Liste.
- Den Doc-Kommentar über `changeReviewMarkBatch` anpassen.
- Ein offener früherer Fehlschlag wird durch das neue Änderungsereignis zurückgesetzt (ADR 0050 Punkt 8), ohne Sonderfall.
- Die Meldung bleibt, wie sie ist (entschieden beim Verfeinern: kein eigener Zähler „noch nicht in YNAB“, das bräuchte einen neuen Typ in Shared). „n nicht in YNAB“ zählt danach nur noch gelöschte Buchungen, wie bei „Lena fragen“.
- README_DELTA ledger: **PrüfvermerkFürAuswahlSetzen**, der Satz „in YNAB gelöschte oder nicht verknüpfte Buchungen scheitern ohne Ereignis (`FailedCount`)“ wird ersetzt. Prüfung 7 beachten.
- Kein ADR nötig, die Task stellt ADR 0050 Punkt 12 wieder her.
- Überschneidung mit ledger-nt03p nur in `CommandHandlers.fs` (dort Zeile 1793), weit getrennt. Kann parallel laufen. Mit ledger-h7de3 keine Überschneidung.
