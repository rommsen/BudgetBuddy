---
id: ledger-nt03p
title: "Server-Grenze: deutsche und feste Fehlertexte bei Neue Buchung, Einstellungen und Bob, höchstens zwei Nachkommastellen bei Neue Buchung"
status: backlog
type: chore
context: ledger
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [bestandsreview, server, fehlertexte, bot]
related_adrs: [0066, 0092, 0097]
related_research: []
prior_art: []
---

## Why
Bestandsreview ledger vom 2026-12-05, Gruppe G3. Abgespalten aus ledger-y67ys beim Verfeinern. „Neue Buchung“ zeigt englische Serverfehler, die Einstellungen zeigen rohe Ausnahmetexte, Bob bekommt bei einer Ausnahme ein leeres 500.

## What
Sechs Befunde in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md` (Gruppe G3):

- src/Server/Validation.fs:263 | standards/backend/overview.md „Konventionen“ (konkrete Meldungen auf Deutsch) | mittel | `validateManualTransaction` liefert englische Sätze („Amount must be greater than zero“, „Date cannot be in the future“, „Date is too far in the past“, „Amount is unreasonably large“), die „Neue Buchung“ als Serverfehler zeigt. Deutsche Sätze, etwa die `Amount*Text`-Konstanten aus Zeile 676.
- src/Server/Api.fs:638 | standards/backend/overview.md „Konventionen“, Kommentar `remotingErrorResult` Api.fs:2122 (infrastructure-vp308) | mittel | `setDefaultBudget`, `setDefaultAccount`, `setQuickAddAccount` (638, 647, 656) und `saveLenaFlagColor` (301) geben rohen `ex.Message` an den Client. Fester deutscher Satz, die Ausnahme ins Log.
- src/Server/Validation.fs:260 | standards/backend/overview.md „Konventionen“ (Validierung an der API-Grenze) | niedrig | „Neue Buchung“ prüft nicht auf höchstens zwei Nachkommastellen, anders als `validateAmountChange` (Zeile 696) und Bob (Zeile 570). Ergänzen und mit den übrigen Fehlern sammeln.
- src/Server/Api.fs:321 | .claude/rules/test-doctrine.md Punkt 14, Vorbild `comdirectCredentialsStorageFailedText` Api.fs:177 | niedrig | `saveYnabToken` gibt beim Speichern `ex.Message` an den Client. Fester Satz wie beim Comdirect-Weg.
- src/Server/Ledger/CommandHandlers.fs:1793 | CLAUDE.md „Sprache“ (echte Umlaute) | niedrig | „Kein Standard-Budget gewaehlt“ geht von „Jetzt spiegeln“ an den Client. „gewählt“.
- src/Server/BotApi.fs:325 | ADR 0097 Gründe (alle Bot-Antworten als JSON über `respond`/`errorBody`) | niedrig | `previewHandler` und `categoriesHandler` fangen keine Ausnahme; in der Produktion kommt ein leeres 500 statt JSON. Wie im `commitHandler` mit festem Satz und Log-Zeile antworten.

## Acceptance criteria

Neue Buchung (`src/Server/Validation.fs`, `src/Server/Api.fs`):

- [ ] `validateManualTransaction` liefert nur noch deutsche Sätze und sammelt alle Fehler:
  - Betrag kleiner oder gleich 0: „Der Betrag muss größer als 0 sein, die Richtung steht in Ausgabe oder Einnahme.“
  - Betrag über `MaxEntryAmount`: „Der Betrag ist zu groß.“ (1.000.000,00 geht, 1.000.000,01 wird abgelehnt)
  - mehr als zwei Nachkommastellen: „Der Betrag hat höchstens zwei Nachkommastellen.“ (12,34 geht, 12,345 und 0,001 werden abgelehnt)
  - Datum nach dem heutigen Berliner Tag: „Das Datum liegt in der Zukunft.“ (heute geht, morgen wird abgelehnt)
  - Datum vor heute minus fünf Jahre: „Das Datum liegt mehr als fünf Jahre zurück.“ (genau fünf Jahre geht, ein Tag mehr wird abgelehnt)
- [ ] „Neue Buchung“ zeigt die Sätze des Servers über „Buchung anlegen“, verbunden mit einem Leerzeichen wie bei `setEntrySplitsWithAmount`. Beispiel: „Der Betrag ist zu groß. Das Datum liegt in der Zukunft.“

Einstellungen (`src/Server/Api.fs`):

- [ ] `setDefaultBudget`, `setDefaultAccount` und `setQuickAddAccount` antworten bei einer Ausnahme mit `YnabError.LocalWriteFailed "Datenbankfehler, der Grund steht im Server-Log."`. Die Seite zeigt „Nicht gespeichert: Datenbankfehler, der Grund steht im Server-Log.“ Die Ausnahme steht samt Stack im Server-Log, ihr Text nie in der Antwort.
- [ ] `saveLenaFlagColor` und `saveYnabToken` antworten bei einer Ausnahme beim Speichern mit `SettingsError.DatabaseError (<op wie heute>, "Der Grund steht im Server-Log.")`. Die Seite zeigt „Nicht gespeichert: Datenbankfehler beim Speichern: Der Grund steht im Server-Log.“ Die Ausnahme geht ins Log.

Spiegel und Bob:

- [ ] „Jetzt spiegeln“ ohne Standard-Budget meldet „Kein Standard-Budget gewählt“.
- [ ] Eine Ausnahme in `POST /bot/transactions/preview` ergibt 500 als JSON (`respond`/`errorBody`) mit Code `preview_failed` und der Meldung „Die Vorschau ist fehlgeschlagen, es wurde nichts gebucht. Eine neue Vorschau ist sicher.“ Im Vorschau-Speicher bleibt nichts liegen. Ins Log geht „[Bot] Vorschau fehlgeschlagen:“ mit der Ausnahme.
- [ ] Eine Ausnahme in `GET /bot/categories` ergibt 500 als JSON mit Code `categories_failed` und der Meldung „Die Kategorien ließen sich nicht laden. Ein erneuter Aufruf ist sicher.“, die Log-Zeile entsprechend. Der Text der Ausnahme steht in keiner der beiden Antworten. `docs/bot-api.md` nennt beide Fälle. Die Bob-Grenzen (ADR 0068, 0097) bleiben unverändert.

Tests, jeder vor dem Fix rot, der Kommentar nennt den Bug:

- [ ] Validation-Ebene (`src/Tests/ManualTransactionTests.fs`, `src/Tests/LedgerBookingCaptureTests.fs`): Die englischen Erwartungen prüfen jetzt die deutschen Konstanten. Neu nach Doktrin Punkt 4: 12,34 gültig, 12,345 abgelehnt, 1.000.000,00 gültig, 1.000.000,01 abgelehnt, zu viele Nachkommastellen zusammen mit einem Datumsfehler gesammelt.
- [ ] API-Adapter `addLedgerBookingWith`: der deutsche Satz, ein Fall mit zwei Fehlern prüft die Trennung durch Leerzeichen, kein Ereignis.
- [ ] API-Adapter für die Einstellungen: `setDefaultBudget`, `setDefaultAccount`, `setQuickAddAccount`, `saveLenaFlagColor` und `saveYnabToken` hinter `*With` mit einem werfenden `setSetting`-Port (Vorbild `saveComdirectCredentialsWith`). Die Antwort ist der feste Satz. Für `saveYnabToken` wirft der Port eine Ausnahme, deren Text das Token enthält, und die Antwort enthält es nicht (Doktrin Punkt 14). Jede Stelle, die einen Live-Port anschließt (Felder von `settingsApi`), steht im Outcome und ist per Verhalten oder Strukturwächter belegt (Doktrin Punkt 3).
- [ ] `src/Tests/BotApiTests.fs`: Vorschau mit einem werfenden Ziel-Port und Kategorien mit einem werfenden Lade-Port. Geprüft werden Status 500, Content-Type JSON, Code und dass der Text der Ausnahme nicht im Rumpf steht.
- [ ] Für „gewählt“ gibt es keinen eigenen Test (Doktrin Punkt 6, Konstante), das Outcome sagt das.
- [ ] Kein Record in `src/Shared/` ändert sich (`LocalWriteFailed` und `DatabaseError` gibt es schon). Ändert sich doch einer, werden die Fixtures in `scripts/*.test.mjs` im selben Schritt nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: abgespalten aus ledger-y67ys („Geprüft“ für eine Auswahl bei nicht verknüpfter Buchung). Alle sechs Befunde am Code auf `main` nachgelesen, sie gelten. Keine Frage an Roman offen.

Was den Nutzer heute erreicht:

- Aus `validateManualTransaction` (einziger Aufrufer `validateLedgerBooking`, „Neue Buchung“) erreichen „Amount is unreasonably large“ (der Client lässt neun Vorkommastellen zu), „Date cannot be in the future“ und „Date is too far in the past“ (das `DateField` sperrt keinen Tag) den Nutzer über „Buchung anlegen“. „Amount must be greater than zero“ fängt der Client vorher ab.
- Zwei Nachkommastellen: Der Client lässt höchstens zwei zu, mehr geht nur über einen direkten Aufruf von `/api`. Dann stünde im Kassenbuch etwa 12,3455 und YNAB bekäme 12346 Milliunits.
- Einstellungen: Die Seite zeigt heute „Nicht gespeichert: Netzwerkfehler: Failed to save default budget: …“, englisch, roh und falsch eingeordnet.
- Bob: `Program.fs` hängt die Fehlerseite nur in Development ein, in der Produktion kommt bei einer Ausnahme in Vorschau oder Kategorien ein leeres 500.

Für den Worker:

- Die Konstanten `Amount*Text` und `MaxEntryAmount` stehen in `Validation.fs` nach `validateManualTransaction`. In F# müssen sie davor stehen: in einen gemeinsamen Abschnitt „Beträge“ nach oben ziehen oder `validateManualTransaction` nach unten.
- Die Sätze aus `validateLength` haben keinen Punkt am Ende. Bei der Trennung durch Leerzeichen liest sich das Zusammentreffen mit Payee oder Memo etwas holprig. Das wird hingenommen, `validateLength` gilt für viele Wege.
- Bei `saveYnabToken` braucht der `*With` auch `getBudgets` als Port, weil der Weg vor dem Speichern YNAB aufruft.
- Die Log-Zeile schreibt die ganze Ausnahme (`{ex}`), wie `remotingErrorResult`.
- Keinen neuen Fall in `SettingsError` oder `YnabError` anlegen.
- Nicht in dieser Task: der rohe Text „Spiegel-Lauf abgebrochen“ und Bobs „Token ungültig“ ohne Einrichtung, beides steht in ledger-h7de3 (Fehlertexte in Ereignissen).
- Überschneidung mit ledger-h7de3 in `Api.fs`, `BotApi.fs` und `CommandHandlers.fs`, jeweils an anderen Stellen. Nicht in derselben Welle bauen.
- Überschneidung mit der Bob-Task zu deaktivierten Kategorien in `BotApi.fs` (Vorschau- und Kategorien-Handler): nicht in derselben Welle, oder diese Task zuerst.
- README_DELTA ledger: **Buchung erfassen (Neue Buchung)** (der Server prüft höchstens zwei Nachkommastellen und meldet auf Deutsch), **Bot-Schnittstelle** bzw. **Bot-Vorschau** (500 `preview_failed` und `categories_failed` als JSON). Für die Einstellungen prüfen, ob die README von infrastructure oder banking-import Speicherfehler beschreibt.
- Kein ADR nötig. Die zwei neuen Fehler-Codes für Bob sind Fehlerantworten, keine Grenze.

Nicht gebaut, Zeile in der Kann-Sammlung ledger-k4n2s: die vier Umrechnungen Euro nach Milliunits. Sie liefern für jeden Betrag mit höchstens drei Nachkommastellen dasselbe, mit der Prüfung auf zwei Nachkommastellen ist der einzige offene Weg zu.
