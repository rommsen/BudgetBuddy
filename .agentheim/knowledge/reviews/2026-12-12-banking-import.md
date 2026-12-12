# Bestandsreview banking-import, 2026-12-12

Lauf: `/architecture-review banking-import`, Stand `main` c9b903a8. Zweites Bestandsreview des BC (36 erledigte Tasks, das erste am 2026-12-03).
Agents: review-backend (security, semantik Server), review-frontend (semantik Client), review-tests, review-design.
Code: Die Liste aus den Commits der erledigten Tasks hat 160 Dateien, darunter viele Ledger- und DS-Dateien, die nur am Rand berührt wurden. Geprüft wurde eine Kernliste von 55 Pfaden (Bankverbindung, Comdirect, ING/FinTS, Duplikatprüfung, Abruf-Sheet, Karten Comdirect und ING, die zugehörigen Tests); in geteilten Dateien (`Api.fs`, `Shared/*.fs`, `Ledger/Persistence.fs`) nur die Teile zum Import.
ADRs: 0002, 0012, 0071, 0075, 0077, 0083, 0087, 0093, 0098, 0102, 0105, 0106, 0110, 0111, 0112.

Befunde: hoch 4, mittel 21, niedrig 32 (57). Die vier hohen sind am Code nachgelesen und bestätigt. Den Befund zu den Kartendaten in `ComdirectDecoderTests.fs` hat review-tests als mittel gemeldet; er ist auf hoch gesetzt, weil das Repo öffentlich ist (CLAUDE.md, Security-Fallen).
Befunde, die schon in der Kann-Sammlung banking-import-asr13 stehen, tragen den Verweis „(asr13)“ und werden nicht neu vorgeschlagen.

## G1 Daten aus der Bank und Zugangsdaten: Kartennummer im öffentlichen Repo, Comdirect-Kennung unverschlüsselt (hoch, 3 Befunde, banking-import)

Task: banking-import-t76d4

Echte Buchungsdaten im Test und Zugangsdaten, die schwächer geschützt sind als bei der ING.

- src/Tests/ComdirectDecoderTests.fs:196 | CLAUDE.md Security-Fallen (keine Kontodaten oder echten Buchungen in Tests, Repo öffentlich) | hoch | Die Memos in Zeile 196 und 200 tragen ein maskiertes Kartennummer-Fragment (erste sechs und letzte vier Ziffern), eine Händler-Telefonnummer und genaue Tage; durch erfundene Werte mit derselben Form ersetzen und klären, ob die Git-Historie bereinigt werden soll.
- src/Server/Api.fs:220 | standards/backend/overview.md Konventionen (Comdirect-Zugangsdaten liegen verschlüsselt); README „ING-Einstellungen“ (Kennung verschlüsselt) | mittel | `comdirect_username` und `comdirect_client_id` (Zeile 218) mit `encrypted = true` speichern wie die ING-Kennung.
- src/Tests/ComdirectIntegrationTests.fs:126 | .claude/rules/test-doctrine.md Punkt 12 (nie mit echten Schlüsseln und falschem Passwort anmelden) | mittel | Den Fall „handles invalid credentials gracefully“ löschen, `ComdirectHttpTests.fs` deckt 400 und 401 gegen die Fake-Bank (asr13).

## G2 Karten Comdirect und ING: Stand nach Speichern falsch, verlorene Antworten rot statt gelb (hoch, 9 Befunde, banking-import)

Task: banking-import-fw53m

Nach Aktionen in den Einstellungen liest der Client den Stand der Bankverbindung oder der ING nicht nach, und eine fehlende Antwort erscheint als roter technischer Fehler.

- src/Client/Components/Settings/State.fs:516 | README banking-import, Invariante Abbruch (geänderte Zugangsdaten trennen die Verbindung) | hoch | `ComdirectCredentialsSaved (_, Ok _)` lädt den Stand nicht neu, die Karte zeigt weiter „Verbunden“, obwohl der Server getrennt hat (`Api.fs:216`); im Ok-Zweig `LoadBankStatus` mitschicken.
- src/Client/State.fs:610 | README banking-import, Karte Comdirect: Laufzustände | mittel | Nach `FetchFinished` und `TanRequired` aus „Abrufen“ liest der Root den Stand der Einstellungen nicht neu; steht die Seite auf Einstellungen, `SettingsMsg LoadBankStatus` mitschicken.
- src/Client/Components/Settings/State.fs:734 | README banking-import, Invariante verlorene Antwort (gelb `SettingsNote.Uncertain`) | mittel | Eine verlorene Antwort von `testComdirectConnection` wird rot „Verbindungstest gescheitert: <ex.Message>“, obwohl eine Push-TAN laufen kann; eigene Nachricht mit gelbem Satz wie `ComdirectTanAnswerLost`.
- src/Client/Components/Settings/State.fs:290 | README banking-import, Invariante verlorene Antwort | mittel | Verlorene Antwort von `saveIngCredentials` erscheint als `DatabaseError`; `SaveFailure.AnswerMissing` mit `saveAnswerMissingText` nutzen.
- src/Client/Components/Settings/State.fs:358 | README banking-import, Invariante verlorene Antwort | mittel | Dasselbe für `saveIngImportAccounts`.
- src/Client/Components/Settings/State.fs:324 | README banking-import, Invariante verlorene Antwort und Sperre nach Anmeldeablehnung | mittel | Verlorene Antwort von `testIngConnection` wird rot mit technischem Text, die ING-Sicht wird nicht neu gelesen; gelber Satz und danach `reloadIngCmd`, damit eine Sperre sichtbar wird.
- src/Client/Components/Settings/State.fs:294 | standards/frontend/overview.md Gelerntes (späte Antworten), Vorbild `ComdirectCredentialsSaved of ComdirectSettings * …` | mittel | `IngCredentialsSaved (Ok ())` urteilt über die Eingabe beim Eintreffen und leert sie; die gesendeten `IngCredentials` in der Antwort tragen.
- src/Server/Api.fs:2211 | .claude/rules/semantic-messaging.md (keine Logik inline in `Api.fs`); standards/backend/overview.md (konkrete Meldungen) | mittel | `confirmComdirectTan` meldet jeden Fehler, auch Netzfehler, als „Comdirect-Zugangsdaten ungültig“; in eine `*With`-Funktion ziehen und nur `TanRejected`/`InvalidCredentials` als ungültig melden.
- src/Client/Components/Settings/Types.fs:548 | .claude/rules/elmish-state.md (Antwort-Nachrichten tragen das Ergebnis als Result) | niedrig | `bankDisconnectNote` erkennt die fehlende Antwort am Textvergleich; eigener Fall wie `LeaveFailure.AnswerMissing` (asr13).

## G3 Karte ING, Stichtag und Formularfelder: falsches Datum wird still verworfen (hoch, 10 Befunde, banking-import)

Task: banking-import-gc66m

Das Feld „Ab (Stichtag)“ zeigt keinen Fehlerzustand, und die Felder beider Karten sind uneinheitlich beschriftet.

- src/Client/Components/Settings/View.fs:1064 | standards/frontend/styleguide.md §2 Datumsfeld (Fehlerzustand mit „Datum als TT.MM.JJJJ“) | hoch | `Invalid = false` steht fest und `InvalidDate` wird verworfen (Zeile 1063), gespeichert wird still der alte Stichtag; ungültigen Text im Entwurf halten, `Invalid` setzen und „Konten speichern“ sperren.
- src/Client/Components/Settings/View.fs:1056 | standards/frontend/styleguide.md §5 Input (`groupFor` mit `htmlFor`) | mittel | „Ab (Stichtag)“ hat keinen zugänglichen Namen; `Id` und `groupFor` durchreichen oder `aria-label` am Textfeld.
- src/Client/Components/Settings/View.fs:815 | standards/frontend/styleguide.md §5 Input (`groupFor`) | mittel | Die fünf Felder der Comdirect-Karte (815 bis 838) haben kein `htmlFor`; auf `Input.groupFor` mit `Id` umstellen wie in der ING-Karte (asr13).
- src/Client/Components/Settings/View.fs:991 | standards/frontend/styleguide.md §8 (Konsistente Begriffe, Knapp) | mittel | ING sagt „gesetzt“ nur im Platzhalter (auch 1005, 1012), Comdirect als bleibenden Hilfetext (Zeile 88); beide Karten auf den Hilfetext mit einem Wortlaut bringen.
- src/Client/Components/Settings/View.fs:1125 | standards/frontend/styleguide.md §8 (Konsistente Begriffe) | niedrig | ING zeigt ein fehlendes Geheimnis als „–“, Comdirect als „—“ (`secretStatus`, Zeile 80); `secretStatus` in beiden Karten nutzen.
- src/Client/Components/Settings/View.fs:760 | standards/frontend/styleguide.md §8 (Direkt & ehrlich) | niedrig | Die Zeile „Authentifizierung“ zeigt „—“ wie „nicht gesetzt“; „OAuth2 + Push-TAN“ als Wert zeigen oder die Zeile streichen.
- src/Client/Components/Settings/View.fs:740 | standards/frontend/styleguide.md §8 (Deutsch) | niedrig | „Comdirect Verbindung“ und „ING Verbindung“ (auch 924, 1183, `aria-label`) mit Bindestrich schreiben.
- src/Client/Components/Settings/View.fs:923 | standards/frontend/styleguide.md §3 Reihenfolge der Wahl | niedrig | Der Kopf der ING-Karte baut `cardHead` (29 bis 43) mit rohen Klassen nach; `cardHead` erweitern und wiederverwenden.
- src/Client/Components/Settings/View.fs:1199 | standards/frontend/styleguide.md §3 Reihenfolge der Wahl | niedrig | „ING-Abruf auf diesem Server nicht eingerichtet.“ mit rohen Klassen; Tokens nehmen.
- src/Client/Components/BankConnectionBadge.fs:59 | standards/frontend/styleguide.md §2 (Gelb: braucht dich, mit Wort), ADR 0087 Punkt 3 | niedrig | „Nicht verbunden“ steht grau, obwohl der automatische Abruf Comdirect dann still überspringt; `Badge.warning` erwägen oder im Styleguide begründen.

## G4 Ergebnis von „Abrufen“: „Nichts Neues“ trotz nicht abgerufener Bank, uneinheitliche Wörter (hoch, 8 Befunde, banking-import)

Task: banking-import-zm271

Kopf und Satz des Ergebnisses sprechen für alle Banken, auch wenn eine nicht abgerufen wurde, und dieselben Zustände heißen und färben sich je Seite anders.

- src/Client/Components/Fetch/Types.fs:266 | standards/frontend/styleguide.md §8 (Direkt & ehrlich) | hoch | Bei 0 neuen Buchungen steht „Nichts Neues“ und „Seit dem letzten Abruf gibt es keine neuen Umsätze.“ (253, 267), auch wenn eine Bank `BankLineFailed` hat; Kopf und Satz auf die erfolgreichen Banken beschränken. Berührt banking-import-h6m2w (Satz der Bank in der Meldung), dort geht es um die Meldung bei geschlossenem Sheet.
- src/Client/Components/Fetch/Types.fs:169 | standards/frontend/styleguide.md §2 (eine Farbe, eine Bedeutung), ADR 0087 Punkt 3 | mittel | Die ING-Sperre steht im Ergebnis rot „nicht abgerufen“, in der Karte ING gelb „Gesperrt“ (Settings/Types.fs:654); eine Rolle auf beiden Seiten.
- src/Client/Components/Ledger/View.fs:534 | standards/frontend/styleguide.md §8 (Konsistente Begriffe) | mittel | Das unsichere Duplikat heißt „doppelt?“, „Vielleicht doppelt.“ (1081), „Möglicherweise doppelt“ (1086) und „unsicheres … wartet auf dich“ (Fetch/Types.fs:286); Kurz- und Langform festlegen.
- src/Server/BankImport.fs:670 | README banking-import, Invariante Fehlertexte (nach außen nur ein fester Satz) | mittel | `describeFailure` gibt bei `BookingFailed` `ex.Message` aus `Ledger/CommandHandlers.fs:1838` an Sitzung und Client; wie `IngImport.ingAccountFailureText` nur Anzahl und „Grund im Server-Log“.
- src/Server/BankPort.fs:43 | standards/backend/overview.md Konventionen (konkrete Meldungen auf Deutsch) | mittel | Englische Sätze aus `knownComdirectCodeMessage`, `comdirectErrorToString`, `ComdirectClient.fs:450/453`, `ComdirectAuthSession.fs:191/223` gehen an Sitzung, Sheet und Einstellungen; feste deutsche Sätze (asr13).
- src/Client/Components/Fetch/View.fs:84 | standards/frontend/styleguide.md §7.13 (Fehler mit „Erneut“) | niedrig | Der Fehlerzustand bietet nur „Schließen“; „Erneut abrufen“ anbieten, wenn der Fehler nicht an einer TAN hängt.
- src/Client/Components/BankConnectionBadge.fs:29 | BC-README banking-import, **Abrufen** (die Seite Sync gibt es nicht mehr) | niedrig | „Nächster Sync ohne TAN“ und „braucht eine TAN“ in „Abruf“ ändern, Kommentar in Zeile 9 („SyncFlow“) mitziehen.
- src/Client/Components/Fetch/Types.fs:6 | BC-README banking-import, Abruf ohne YNAB-Ziel | niedrig | Kommentar „bucht … ins Kassenbuch und nach YNAB“ in „und mit YNAB-Ziel nach YNAB“ ändern.

## G5 Abruf im Server: Sitzungsende nach Trennen fehlt in der Historie, Fehlernamen und stille Defaults (mittel, 8 Befunde, banking-import)

Task: banking-import-w70sb

Ein Trennen bei offener TAN schreibt das Ende der Sitzung nicht fort, und Fehlerfälle und Einstellungen werden still umgedeutet.

- src/Server/BankImport.fs:887 | README banking-import, Invariante Sitzungsende und Invariante Trennen | mittel | `disconnectBankWith` setzt die Sitzung nur im Speicher auf `Failed`, ohne `Sessions.RecordChanged`; der Eintrag bleibt in `sync_sessions` offen und fehlt in `latestFinishedStartedAt`, wie in `cancelRunWith` fortschreiben.
- src/Server/BankImport.fs:669 | .claude/rules/semantic-messaging.md (Namen nach Absicht und Fachbegriff) | niedrig | `TargetUnavailable` und `BookingFailed` werden zu `YnabImportFailed`, jede Ausnahme zu `DatabaseError` (626, 860); Fälle nach Fachbegriff einführen.
- src/Server/Api.fs:118 | .claude/rules/query-safety.md (kein stiller Default in Konvertern) | niedrig | Unlesbares `sync_days_to_fetch` wird still 30, `sync_auto_fetch_enabled` (120) still „an“; Log-Zeile wie bei `autoFetchIntervalFromStored`.
- src/Server/ComdirectClient.fs:139 | .claude/rules/query-safety.md (kein stiller Default); README Anticorruption layer Comdirect | niedrig | Fehlendes `amount.unit` wird still „EUR“; als Pflicht lesen oder den Umsatz als unlesbar melden.
- src/Server/Api.fs:957 | standards/backend/overview.md (Validierung an der API-Grenze) | niedrig | `getSyncHistory` reicht `count` ungeprüft an `LIMIT`, negativ liefert alles; an der Grenze begrenzen.
- src/Server/Api.fs:41 | .claude/rules/semantic-messaging.md (nicht verdrahtet wird gelöscht) | niedrig | `syncErrorToString` und `combineErrors` (37) ohne Aufrufer löschen (asr13).
- src/Server/Api.fs:285 | standards/backend/overview.md (vorhandene Helfer nutzen) | niedrig | Die Comdirect-Zugangsdaten werden ein drittes Mal mit eigenen String-Schlüsseln gelesen; Schlüssel als Konstanten wie in `IngSettings.fs` bündeln.
- src/Server/ComdirectClient.fs:536 | standards/backend/overview.md (Validierung an der API-Grenze); `Validation.fs:45` | niedrig | Die Konto-Id geht ungeprüft per `sprintf` in den URL-Pfad; `Uri.EscapeDataString` oder Formatprüfung beim Speichern (asr13).

## G6 Testbestand: Spiegel-Auslöser ungetestet, Tests auf toter YNAB-Duplikatlogik (mittel, 14 Befunde, banking-import)

Kann-Sammlung: banking-import-asr13

Eine README-Invariante hat keinen Test, und Tests prüfen Code ohne Aufrufer oder dasselbe doppelt.

- src/Tests/BankImportTests.fs:268 | README banking-import, Invariante Duplikatprüfung (vor der Prüfung kein Spiegel-Lauf, ADR 0110 Punkt 4); test-doctrine.md Punkt 3 | mittel | Die Probe setzt `TriggerMirror = ignore`; Aufrufe mit `CandidateReads` in Reihenfolge mitschreiben und prüfen: kein Auslöser vor dem Lesen, genau einer nach dem Push mit YNAB-Ziel.
- src/Tests/DuplicateDetectionTests.fs:91 | test-doctrine.md Punkt 6 und Punkt 2 | mittel | Gruppen zur YNAB-Fassung `detectDuplicate` und Matcher (91, 131, 200, 282, 353, 455, 513 bis 547) prüfen Code ohne Aufrufer in der Produktion; mit dem Code löschen (asr13).
- src/Server/DuplicateDetection.fs:46 | .claude/rules/semantic-messaging.md (nicht verdrahtet wird gelöscht) | niedrig | YNAB-Fassung (46 bis 142) samt Tests entfernen (asr13).
- src/Server/DuplicateDetection.fs:38 | .claude/rules/domain-purity.md (Konfiguration, die auch gilt) | niedrig | `AmountTolerancePercent` wird nie gelesen; Feld entfernen.
- src/Shared/Domain.fs:223 | README banking-import „DuplicateDetectionDetails“, ADR 0110 Punkt 3 | niedrig | `ReferenceFoundInYnab`, `ImportIdFoundInYnab` (225) tragen Kassenbuch-Treffer; neutral benennen (asr13).
- src/Tests/BankConnectionTests.fs:685 | test-doctrine.md Punkt 20 und Punkt 2 | mittel | Die Sperrfälle 681 und 685 prüft schon die Aufzählung in `SettingsComdirectLockTests.fs:250`; beide löschen.
- src/Tests/LedgerHeldDuplicateClientTests.fs:70 | test-doctrine.md Punkt 6 (kein Test für Konstanten) | niedrig | Zeilen 70 und 71 vergleichen Konstanten mit ihrem Literal; streichen.
- src/Tests/DuplicateCandidateTests.fs:172 | test-doctrine.md Punkt 7 und Punkt 6 | niedrig | Test auf die verwaiste Tabelle `import_duplicate_comparisons` löschen.
- src/Tests/IngImportTests.fs:1186 | test-doctrine.md Punkt 19 | niedrig | Name „auch vor einem Treffer in YNAB“ in „… im Kassenbuch“ ändern.
- src/Tests/BankConnectionTests.fs:530 | test-doctrine.md Punkt 1 (Heimat) | niedrig | „YNAB-Verbindung testen ohne gespeicherten Token“ gehört zu ynab-sync; verschieben.
- src/Tests/SyncStartOrderTests.fs:274 | test-doctrine.md Punkt 16 | niedrig | Ungruppiertes `testSequenced` durch eine Gruppe aus `TestGroups` ersetzen.
- src/Tests/OrderIdMatcherTests.fs:63 | test-doctrine.md Punkt 19 | niedrig | Testnamen (65 bis 249) als deutsche Sätze (asr13).
- src/Tests/DuplicateDetectionTests.fs:46 | test-doctrine.md Punkt 19 | niedrig | Namen in „Reference Extraction“ (46 bis 79) und „Memo With Reference“ (387 bis 491) deutsch.
- src/Tests/ComdirectClientTests.fs:14 | test-doctrine.md Punkt 19 und Punkt 6 | niedrig | Ungenutzte Fixtures (14 bis 65) löschen, Listennamen (81, 94) deutsch.

## G7 Kleinkram (mittel, 5 Befunde, banking-import)

Kann-Sammlung: banking-import-asr13

- src/Client/Components/Fetch/Types.fs:78 | .claude/rules/elmish-state.md Verboten (`init()` ohne Cmd) | mittel | `init () : Model * Cmd<Msg>` mit `Cmd.none`, Aufruf im Root anpassen.
- src/Client/Components/BankConnectionBadge.fs:46 | standards/frontend/overview.md (keine toten Teile) | niedrig | `hintFor` hat nur einen Testaufrufer; verwenden oder samt Test entfernen.
- src/Client/State.fs:693 | BC-README banking-import, **Abrufen** | niedrig | „Sync“ aus dem Kommentar zu `VisibilityChanged` streichen.
- src/Client/Components/Fetch/View.fs:53 | standards/frontend/styleguide.md §3 Reihenfolge der Wahl | niedrig | „text-sm text-text-secondary“ durch Tokens ersetzen.
- src/Server/Ing/IngSettings.fs:381 | .claude/rules/query-safety.md (kein N+1) | niedrig | `mirroredYnabAccountsWith` fragt je Konto einzeln; `IN @Ids` (asr13).
