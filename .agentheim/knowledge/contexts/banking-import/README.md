# banking-import

## Purpose
Holt Transaktionen aus Bankquellen (Comdirect via OAuth + Push-TAN; perspektivisch ING)
und beurteilt **vor** dem Push, ob eine Transaktion ein Duplikat ist. Übersetzt rohe
Bank-JSON in das saubere interne Modell.

## Classification
**core** — der zuverlässige Comdirect-Import (den YNAB selbst nicht gut hinbekommt) ist
ein Hauptgrund, warum BudgetBuddy existiert.

## Actors
- **Roman** — löst einen Sync aus, bestätigt die Push-TAN auf dem Handy.
- **Comdirect** — externe Datenquelle (Anticorruption Layer übersetzt ihre JSON).

## Ubiquitous language
- **BankTransaction** — eine roh geholte Buchung: Id, BookingDate, Amount, Payee (optional),
  Memo, **Reference** (Comdirect-Dedup-Schlüssel), RawData (Original-JSON).
- **Reference** — der von Comdirect mitgelieferte Schlüssel, der eine Buchung über
  wiederholte Abrufe hinweg identifiziert.
- **DuplicateStatus** — BBs *Vor-Import*-Urteil gegen die YNAB-Buchungen des Import-Kontos: `NotDuplicate | PossibleDuplicate | ConfirmedDuplicate`, jeweils mit **DuplicateDetectionDetails**. `ConfirmedDuplicate` (Reference des Schemas, `ReferenceOf`, im YNAB-Memo oder `import_id` in YNAB gefunden) heißt **sicheres Duplikat** und wird übersprungen, `PossibleDuplicate` (Betrag, Tag ±1 und ähnlicher Payee, bei einem Übertrag in YNAB mit `transfer_account_id` nur Betrag und Tag ±1, ADR 0093 Nachtrag, banking-import-pknvp) heißt **unsicheres Duplikat** und wartet im Kassenbuch (ADR 0093 Punkt 2 und 3).
- **DuplicateDetectionDetails** — Belege fürs Urteil: FuzzyMatch auf Amount/Date/Payee,
  ob die ImportId oder Reference bereits in YNAB gefunden wurde.
- **Push-TAN** — Comdirects Zwei-Faktor-Bestätigung; während eines Sync wird auf sie
  gewartet (`AwaitingTan`).
- **Refresh-Urteil** (`RefreshFailure`): Ergebnis eines gescheiterten Token-Refresh. `ReloginRequired` (400, 401, jedes andere 4xx außer 429) verlangt eine neue TAN, `RetryLater` (Status 0, 429, 5xx, nicht lesbare Antwort) lässt die Verbindung stehen.
- **Beobachtungssonde**: Testfall hinter `RUN_INTEGRATION_TESTS` und `COMDIRECT_PROBE` (1, 2 oder 3, nur als Prozess-Variable), der die Trageweite der Session mit einer echten TAN misst. Nur dort darf ein Testlauf eine TAN auslösen.
- **Bankverbindung** (`BankConnectionState`): reiner Zustandsautomat `Disconnected | ChallengePending | Connected` in `src/Server/BankConnection.fs`. Eine offene Push-TAN ist `ChallengePending` und gibt keine Daten frei, Daten fließen nur aus `Connected`.
- **Tick**: ein Schritt des Hintergrunddiensts (`tick ports now`). Erneuert fällige Tokens etwa 60 s vor Ablauf und tut sonst nichts.
- **Verlust**: Übergang von `Connected` nach `Disconnected` ohne Handlung von Roman (Refresh-Urteil `ReloginRequired` oder 401/403 auch nach Refresh), dazu eine gescheiterte Wiederaufnahme mit unbrauchbarem gespeichertem Wert. Wird einmal gemeldet. Gescheiterte TAN, Trennen und geänderte Zugangsdaten sind kein Verlust.
- **Verbindungstest** (`ComdirectConnectionTest`): Ergebnis von `testComdirectConnection`. `BankConnectionActive` heißt, die Verbindung lebt und die erste Umsatzseite der konfigurierten Konto-Id war lesbar, es ist keine TAN nötig. Ohne Konto-Id gibt es bei `Connected` eine konkrete Meldung, keinen Bankzugriff und keine Challenge. Bankfehler und fehlende Konto-Id meldet er als `SettingsError.ComdirectConnectionTestFailed`, das ist kein Urteil über die Zugangsdaten. `TanChallengeStarted` trägt die Challenge-Id, es wartet eine Push-TAN.
- **Bank-Port** (`BankPort`): schmaler Record aus Funktionswerten in `src/Server/BankPort.fs` (Wiederaufnahme, Status, Auth starten, Auth abschließen, Umsätze, Meldung eines Bankfehlers `DescribeError`). Nur Comdirect implementiert ihn, die `Comdirect*`-Typen bleiben; er ist der Comdirect-Verbindungsport für `startSync`, `confirmTan`, Wiederaufnahme und Takt (ADR 0102 Punkt 7). `BankLinkStatus` kennt `BankReady` und `BankAuthRequired`, eine offene Challenge zählt als `BankAuthRequired`. `StartAuth` nimmt eine Bedingung, die direkt vor der Anmeldung bei gehaltenem Bank-Gate geprüft wird. Im selben Modul liegt der Comdirect-Adapter für den **Abruf mit Buchen**: `comdirectFetch` macht aus `FetchTransactions` die quellneutrale Abruffunktion, ein Bankfehler wird dort zu `SourceFetchError` mit `Message` (`comdirectErrorToString`) und `LogDetail` (`bankErrorLogDetail`, Status und Code).
- **Sync-Start** (`SyncStart`): Antwort von `startSync`. `Fetched` trägt die beendete Sitzung mit den Zahlen des Abrufs, `TanRequired` heißt, eine Push-TAN wartet. `confirmTan` liefert die beendete Sitzung. Der Server entscheidet, der Client folgt.
- **Abruf mit Buchen** (`fetchAndBook`, `src/Server/BankImport.fs`, ADR 0093, quellneutral seit ADR 0102 Punkt 7): die eine Stelle für den Abruf, gerufen von `startSync` bei `Connected`, von `confirmTan` und vom automatischen Abruf (`runAutoFetchWith`). `fetchAndBook` bekommt eine Quelle (`ImportSource`): die Abruffunktion `FetchRequest -> Async<Result<BankTransaction list, SourceFetchError>>`, das **Importschema** und das **Importziel**; Comdirect ist `comdirectSource` (Abruf über die konfigurierte Konto-Id mit `comdirectFetch`, `comdirectScheme`, Ziel `ImportPorts.Target`). Ein gescheiterter Abruf ist `BankFetchFailed` mit der fertigen Meldung und dem Log-Detail des Adapters. Das Buchen (`bookFetched`): Regeln (`classifyTransactions`), YNAB-Buchungen des Ziels, Abgleich mit dem Kassenbuch über die `import_id` des Schemas (`knownImports`), Duplikaterkennung, Order-ID-Vorschlag, dann je neuer Buchung Kassenbuch zuerst, Push, Verknüpfung (`pushBankImports` über den Port `BookImports`, ADR 0021). Jede neue Buchung steht danach als „zu prüfen“ im Kassenbuch und in YNAB, eine Prüfsitzung gibt es nicht.
- **Nachlesen** (`StartRecovery`): Der Client liest nach verlorener Antwort von `startSync` oder `confirmTan` den Serverzustand neu. Eine Kette, Pause 3 s, Frist 40 Pausen (2 Minuten). Eine beendete Sitzung, die schon vor dem Start da war, ist kein Ergebnis.
- **Gespeicherter Wert** (`StoredConnection`, Settings-Schlüssel `comdirect_bank_connection`): verschlüsselter JSON-Wert aus Tokens, `RequestInfo`, Session-Id und `SessionIdentifier`, gelesen und geschrieben über `ConnectionStore` in `src/Server/BankConnectionStore.fs`. Die Zugangsdaten bleiben in den Einstellungen. Ohne gesetzten `BUDGETBUDDY_ENCRYPTION_KEY` wird nichts geschrieben und ein vorhandener Wert gilt als unlesbar, die Verbindung lebt dann nur im Speicher.
- **Wiederaufnahme**: Versuch, aus dem gespeicherten Wert per Refresh wieder `Connected` zu werden. Der Hintergrunddienst macht ihn einmal nach dem Start, `startSync` und der Verbindungstest (`awaitResumeWith`) bei `Disconnected` vor der Entscheidung über die TAN. Gelingt er, ist keine TAN nötig. `ReloginRequired` oder ein unbrauchbarer Wert löschen den Wert und lassen `Disconnected`. `RetryLater` lässt den Wert und `Connected` stehen, der nächste Versuch folgt nach 60 s, unabhängig von der Restlaufzeit des Access-Tokens.
- **Stand der Bankverbindung** (`BankConnectionStatus`): Anzeigewert aus `getBankConnectionStatus`, `BankDisconnected | BankChallengePending | BankConnected`. Trägt nur den Fall, nie Tokens. Gelesen wird ohne Bankzugriff, ohne `Gate` und ohne Wiederaufnahme, direkt nach einem Neustart zeigt er deshalb kurz `BankDisconnected`. Gesetzte Zugangsdaten heißen in den Einstellungen "Eingerichtet", "Verbunden" steht nur für `BankConnected`.
- **Sync-Sitzung** (`SyncSession`, ADR 0093 Punkt 10): trägt nur Push-TAN und Abruf. Ablauf `AwaitingBankAuth` / `AwaitingTan` → `FetchingTransactions` → `ImportingToYnab` → `Completed` oder `Failed`. Sie trägt den Auslöser (`SyncTrigger`: `Manual` für „Abrufen“, `Scheduled` für den automatischen Abruf) und die **Zahlen des Abrufs** (`FetchCounts`: neu, per Regel, aus Bestellnummer, ohne Kategorie, sichere Duplikate übersprungen, wartend, nicht in YNAB) und steht als Zustand in `sync_sessions` (ADR 0083 Abschnitt 8). „Neu“ zählt jede neu gebuchte Buchung, auch die wartenden.
- **Abrufen** (Sheet, `src/Client/Components/Fetch/`, Prototyp Version 17 Sheet `import`): „Abrufen“ öffnet am Handy ein `BottomSheet`, ab 1024 px einen Dialog über der aktuellen Seite. Zustände TAN, „Rufe ab…“, Ergebnis („<n> neue Buchungen“ mit dem Satz aus `resultSentence`, Teile mit 0 entfallen), „Nichts Neues“ und Fehler. „Jetzt durchgehen“ öffnet das **Durchgehen** (ledger-v6s7c), bei „Nichts Neues“ steht nur „Schließen“. Nach jedem Abruf laden Zu tun, Zähler, die Zeile „Comdirect · Import <Stand>“ und eine offene Kassenbuch-Liste neu. Die Seite Sync (`/sync`) gibt es nicht mehr. War das Sheet (am PC der Dialog) beim Ende des Abrufs zu, geht das Ergebnis an den Meldungsplatz der Seite (`resultMessage`): „✓ Abgerufen“, darunter der Titel, ohne neue Buchung, aber mit Umsätzen in der Zukunft „Nichts Neues, <n> folgt/folgen später“; am Handy in der Leiste, am PC als Toast. Ein gescheitertes Abbrechen meldet dort rot „Nicht abgebrochen“ mit dem Grund, ohne „Erneut“ (die Sitzung ist im Modell verworfen, ein neuer Abruf liest sie wieder).
- **Umsatz mit Datum in der Zukunft** (Review-Lauf 2026-11-12): ein Umsatz nach dem Berliner Tag wird beim Abruf nicht gebucht, auch kein unsicheres Duplikat; er zählt als `FetchCounts.FutureDated` und das Ergebnis nennt ihn („<n> mit Datum in der Zukunft folgt/folgen beim nächsten Abruf.“). Ein erneuter Abruf sendet eine schon gebuchte, unverknüpfte Buchung mit BBs Stand aus dem Kassenbuch (`importResendRequest`); ein in BB gesetzter Übertrag geht stattdessen über „Erneut senden“. Ein unsicheres Duplikat wartet auch, wenn der Treffer nicht mehr gefunden wird (Schnappschuss aus der Erkennung). Ein zweiter Start am Gate übernimmt nur eine danach begonnene Sitzung und behält deren Fehlertyp.
- **Automatisch abrufen** (banking-import-t4raw, ADR 0093 Punkt 9): Schalter `SyncSettings.AutoFetchEnabled` (Vorgabe an) und Intervall `AutoFetchIntervalMinutes` (Vorgabe 360, erlaubt 60 bis 1440, Auswahlfeld „Alle“ mit den Stufen 1, 2, 3, 4, 6, 8, 12 und 24 Stunden) in der Karte Comdirect, gespeichert über `saveSyncSettings` als Zustand in `settings`. Der eigene Hintergrunddienst `AutoFetchWorker` (nur in `Program.fs`, Takt eine Minute) ruft `runAutoFetchWith` in `src/Server/BankImport.fs`. **Fällig** (`isAutoFetchDue`, rein) ist ein Lauf, wenn der Schalter an ist und seit dem Beginn des jüngsten Abrufs in `sync_sessions` (beendet oder gescheitert, von Hand oder automatisch, `latestFinishedStartedAt`) das Intervall vergangen ist; ohne Eintrag sofort. Ein fälliger Lauf bei `Connected` ruft `fetchAndBook` und bucht direkt, seine Sitzung (`Trigger = Scheduled`) steht nur in der Historie, die Sitzung im Speicher bleibt unberührt. Übersprungen (`Disconnected`, `ChallengePending`, Gate belegt, keine Konto-Id) schreibt er nichts und bleibt fällig.
- **Speichern von „Automatisch abrufen“** (Review-Lauf 2026-11-12): Eine Ablehnung des Servers setzt Schalter und Intervall auf den gespeicherten Stand zurück, die Meldung steht am Element, das gespeichert hat. Solange gespeichert wird, ist „Einstellungen speichern“ der Sync-Karte gesperrt. Ein gespeichertes Intervall außerhalb von 60 bis 1440 Minuten zieht `loadAppSettingsFrom` beim Laden auf die Grenze, ein unlesbares gilt als 360, beides mit einer Zeile im Server-Log ohne Secrets.
- **Rückmeldung der Einstellungen** (banking-import-vwhfm, Regel R3, ADR 0098): Die Seite Einstellungen hat auf keiner Breite einen Toast. Es steht höchstens eine Rückmeldung (`Model.Feedback`, Platz `FeedbackPlace`), bis zur nächsten Aktion (`isNextAction`, auch `LoadSettings` beim Öffnen der Seite). Ein gespeichertes Formular (Token, Zugangsdaten, Sync-Zeitraum, Lena-Farbe) schließt, im Kopf der Karte steht „✓ Gespeichert“ statt der Statusanzeige, die geänderte Zeile leuchtet. Ein Feld, das selbst speichert (Standard-Budget, Standard-Konto, Quick-Add-Konto, Schalter und „Alle“ von „Automatisch abrufen“), zeigt „✓ Gespeichert“ oder rot „Nicht gespeichert: <Grund>“ darunter (bei „Automatisch abrufen“ der Grund allein). Fehler eines Formulars stehen rot am Feld, bei den Zugangsdaten über „Zugangsdaten speichern“ (der Server nennt kein Feld). Verbindungstest und TAN: das Gelingen zeigt die Plakette „Verbunden“, die Zeile Bankverbindung leuchtet, ein Fehler steht rot im Block Bankverbindung, in Lesen und Bearbeiten.
- **FinTS-Sidecar** (banking-import-xhvs8, ADR 0102 Punkt 2): Container `fints-sidecar/` mit python-fints 5.0.1, zustandslos, ein Aufruf ist ein Dialog und genau ein Anmeldeversuch. Bankziel (URL und BLZ der ING) fest in `bank.py`, Produktnummer nur aus `FINTS_PRODUCT_ID` (fehlt sie: Bank-Endpunkte 503, `/health` meldet „Produktnummer fehlt.“). `POST /v1/accounts` liefert die Konten der UPD (`iban`, `accountNumber`, `productName`, `operations`), `POST /v1/statements` die CAMT.052-Dokumente (camt.052.001.02, Base64, unverändert) und `accountFound`. Rückmeldungen als Code und Text in `dialog` (Aufbau, Synchronisierung, Ende; eine abgelehnte Anmeldung steht hier) und `order` (Geschäftsvorfälle, etwa 3010 und 3997). Status 200, wenn die Bank geantwortet hat, auch bei Ablehnung; 400 bei ungültiger Anfrage, unbekannte Felder wie `url` oder `blz` eingeschlossen, nur Problem-Codes im Rumpf; 502 `bank-unreachable` oder `bank-dialog-failed` (nur Codes). Der Vertrag liegt als Beispiel-JSON unter `fints-sidecar/contract/`. Tests: `npm run test:fints-sidecar` (Stufe `test` im `Dockerfile`, läuft nicht in `./verify.sh`).
- **Importschema** (`ImportScheme`, ADR 0102 Punkt 7): wie eine Quelle ihre Buchungen kennzeichnet. `ImportIdOf` bildet die `import_id` aus der `TransactionId` (Kassenbuch-Abgleich, Duplikaterkennung über `matchesByImportId`, Push), `MemoOf` das Memo an YNAB, `ReferenceOf` die Reference, die die Duplikaterkennung im YNAB-Memo (`, Ref:`) sucht (`None`: kein Abgleich übers Memo), `OriginOf` die Herkunft im Kassenbuch (`ImportOrigin`, bestimmt das Entstehungs-Ereignis und den Actor von Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag; die Review-Schritte behalten ihren Actor). `comdirectScheme`: `generateImportId`, Memo mit `, Ref: <Reference>`, Abgleich über `Some reference`, `FromComdirect reference`.
- **Importziel** (`ImportTarget`, ADR 0102 Punkt 7): wohin ein Abruf bucht, je Quelle und Konto ein eigenes Ziel. Es trägt die YNAB-Buchungen seines eigenen Kontos (`LoadYnabTransactions`, die Duplikaterkennung sieht nur sie) und, erst danach gefragt, Kassenbuch-Konto, YNAB-Konto und Push (`Resolve`, `ResolvedTarget`); „YNAB nicht erreichbar“ geht damit einem fehlenden Ziel vor. Live baut `Server.Api.liveImportTargetWith` das Ziel zu einem Settings-Schlüssel des YNAB-Kontos, Token und Budget sind gemeinsam; Comdirect bindet `ynab_default_account_id` (`Ledger.QueryHandlers.importAccountSettingKey`).

## Aggregates
- **BankTransaction** — unveränderliche Repräsentation einer geholten Buchung; Reference
  ist innerhalb einer Quelle eindeutig.
- **ComdirectAuthSession** — hält die Bankverbindung des Servers und serialisiert per Semaphor jeden Refresh und Bankzugriff (ADR 0071 Punkt 3).
- **Invariante Fehlertexte:** Comdirect-Fehler tragen Status und `error`-Code, nie den Antwortrumpf. Das gilt auch für Decoder-Meldungen, weil Thoth darin den gelesenen Wert zitiert.
- **Invariante Challenge:** Nur eine Handlung von Roman (Sync-Start, Verbindungstest) startet eine Challenge oder einen Passwort-Login. Tick, Hintergrunddienst und Neustart tun das nie, auch nicht bei `Disconnected`.
- **Invariante Abbruch:** `cancelSync` verwirft nur `ChallengePending`, eine aktive Verbindung bleibt stehen. Er wartet nicht auf den Abruf: Er löscht zuerst die Sitzung, ab dann verfällt ein laufendes Ergebnis, und es startet keine neue Challenge mehr. Eine Challenge, die schon unterwegs ist oder offen liegt, wird verworfen, bei belegtem Bank-Gate im Hintergrund, sobald es frei wird. `ChallengePending` bleibt ohne Sitzung nicht liegen. Ein Verbindungstest bei `Connected` liest genau eine Umsatzseite der konfigurierten Konto-Id ohne Challenge. Geänderte Zugangsdaten (nicht die Konto-Id) trennen die Verbindung.
- **Invariante Sync-Start:** Bei `Connected` startet `startSync` keine Challenge. Stirbt die Verbindung im Abruf, startet der Server genau eine, außer der Sync wurde abgebrochen. Ein anderer Bankfehler bei lebender Verbindung startet keine.
- **Invariante Konto-Id:** An die Bank geht nie eine leere Konto-Id. Fehlt sie, endet `startSync` vor Sitzung und Challenge mit `TransactionFetchFailed` und derselben Meldung wie der Verbindungstest. Fehlt sie erst nach der TAN, scheitert die Sitzung ohne Abruf.
- **Invariante ein Abruf zur Zeit:** `ImportPorts.Gate` umschließt Abruf und Buchen. `startSync`, `confirmTan` und `disconnectBank` laufen nacheinander. Ein zweiter Start während eines Abrufs wartet am Gate und bekommt dessen Ergebnis (beendete Sitzung, TAN-Schritt oder Fehler), die Bank wird einmal gefragt. Der automatische Abruf wartet nicht: hält ein anderer das Gate, überspringt er; „Abrufen“ dagegen wartet auf einen laufenden automatischen Lauf und findet dessen Buchungen danach im Kassenbuch.
- **Invariante Sitzungsende:** Eine Ausnahme in `startSync` nach `StartNew` oder in `confirmTan` markiert die Sitzung als gescheitert, sie bleibt nie in `FetchingTransactions` oder `ImportingToYnab` stehen. Scheitert das Kassenbuch-Schreiben (`summarizeLedgerWriteFailures`), endet die Sitzung `Failed` mit Meldung. Jedes Ende steht in `sync_sessions`. Eine Ausnahme vor `StartNew` lässt eine ältere Sitzung unberührt.
- **Invariante Umsatzabruf:** Das Blättern endet immer. Eine vollständig im Zeitraum liegende Seite ohne neue Reference, die kürzer ist als die erste Seite, gilt als Datenende: Sie fällt weg, der Abruf liefert `Ok` mit den bisher gesammelten Buchungen. Ist eine solche Seite nicht kürzer oder sind es mehr als 100 Seiten, endet der Abruf mit `InvalidResponse`, nie mit einem still unvollständigen Ergebnis. Das ist keine Ablehnung, die Bankverbindung bleibt, es entsteht kein Verlust und keine Challenge.
- **Invariante Importschlüssel:** `TransactionId` ist die Comdirect-Reference, `import_id` ist `BB:` plus Reference ohne Bindestriche (`comdirectScheme.ImportIdOf`, `generateImportId`). Ein Regressionstest mit festen Werten hält das fest (`src/Tests/ComdirectHttpTests.fs`, dazu der Comdirect-Fall in `prepareTransactions` in `src/Tests/YnabClientTests.fs`), weil jede Änderung gebuchte Umsätze doppelt nach YNAB bringt. Jede Quelle bildet ihre `import_id` über ihr eigenes Schema (**Importschema**); die Comdirect-Form bleibt.
- **Invariante verlorene Antwort:** Geht die Antwort von `startSync` oder `confirmTan` auf dem Transportweg verloren, liest der Client nur den Serverzustand neu (`getCurrentSession`) und startet nie selbst neu. Eine beendete neue Sitzung ist das Ergebnis, eine wartende TAN wird wieder gezeigt. Liegt keine neue Sitzung vor oder läuft die Frist ab, bleibt ein Fehler sichtbar. Ein neuer Start entsteht nur durch Romans Klick.
- **Invariante gespeicherter Wert:** Er spiegelt die aktive Verbindung. Er wird nach TAN und Refresh geschrieben, bevor das neue Token in Verwendung geht, und gelöscht bei Verlust, Trennen, geänderten Zugangsdaten und neuer Challenge. Eine gescheiterte Anmeldung, ein Sync-Abbruch und das Verwerfen einer Challenge löschen ihn nicht. Bei geänderten Zugangsdaten wird zuerst getrennt und gelöscht, erst dann werden sie geschrieben. Er erscheint nie im Client, in Logs oder Fehlermeldungen. Scheitert das Speichern, läuft die Verbindung im Speicher weiter. Beleg: Verhalten und Reihenfolge sind gegen Fake-Ports und In-Memory-SQLite getestet, die Anschlüsse des laufenden Servers per Strukturwächter in `src/Tests/StructureGuardTests.fs`. Der Gate-Lauf hat keinen `BUDGETBUDDY_ENCRYPTION_KEY`, Speichern mit Schlüssel läuft dort nie gegen den echten Speicher. Gegen Comdirect lief nichts.
- **Invariante Klick nach Neustart:** Ein liegender Wert kostet keine TAN, solange sein Refresh gelingt. `startSync` und der Verbindungstest warten auf die Wiederaufnahme, bevor sie über die TAN entscheiden. Eine eigene Frist gibt es nicht: Hängt die Bank, begrenzt der `HttpClient`-Timeout (100 s) die Wartezeit, `cancelSync` wartet nicht mit. Nach `RetryLater` gilt weiter `Connected`, ein Abruffehler führt dann zu einem sichtbaren Fehler und zu keiner Challenge.
- **Invariante Trennen:** `disconnectBank` läuft nach einem laufenden Start oder einer TAN-Bestätigung (`disconnectBankWith`, `ImportPorts.Gate`), kein `ReportLoss`. Es löscht zuerst den gespeicherten Wert und setzt erst danach `Disconnected`. Scheitert das Löschen, kommt der Fehler an (`SyncError.DatabaseError ("disconnect_bank", ...)`, nur mit Typnamen), Zustand und Sitzung bleiben unverändert, auch `ChallengePending`, und ein zweites Trennen ist möglich. Nach gelungenem Trennen endet eine Sitzung in `AwaitingBankAuth` oder `AwaitingTan` als `Failed`, `confirmTan` scheitert danach. Eine beendete Sitzung bleibt beendet, ihre Buchungen stehen im Kassenbuch.
- **Invariante YNAB-Abgleich:** Liefert das Lesen der YNAB-Buchungen nichts (`LoadYnabTransactions` = `None`), bucht der Abruf nichts und endet `Failed` mit „YNAB ist nicht erreichbar, es wurde nichts gebucht.“ (ADR 0093 Punkt 8).
- **Invariante wiederholter Abruf** (ADR 0093 Punkt 7): Vor der YNAB-Erkennung entscheidet die reine Funktion `Ledger.Domain.knownImportDecision` über eine Buchung, deren `import_id` das Kassenbuch kennt: wartend oder verworfen (gelöscht, ohne je verknüpft gewesen zu sein) wird übersprungen, kein Ereignis, kein Push; verknüpft gilt als schon importiert; unverknüpft (Push gescheitert oder Ausgang unbekannt) wird erneut gesendet, ohne Duplikaterkennung, die feste `import_id` hält YNAB von einer zweiten Buchung ab. Keine Reference entsteht zweimal.
- **Invariante automatischer Abruf:** Er startet nie eine Challenge und nie einen Passwort-Login. Ohne `Connected` überspringt er ohne Bankzugriff. Stirbt die Verbindung im Abruf, endet er `Failed` ohne Challenge (anders als `startSync`). Ein Bankfehler und ein fehlender YNAB-Abgleich enden `Failed` mit Meldung und ohne Buchung, ein gescheitertes Kassenbuch-Schreiben endet `Failed` mit Meldung; ein Bankfehler steht mit Status und Code im Log. Der Eintrag zählt als jüngster Abruf, der nächste Versuch folgt nach dem Intervall.

## Key events
- *TransactionsFetched* — neue BankTransactions liegen vor.
- *DuplicateDetected* — eine Transaktion wurde als (möglicher/bestätigter) Duplikat erkannt.

## Key commands
- *FetchTransactions* (für einen Zeitraum / DaysToFetch).
- *AnalyzeDuplicates* gegen bereits bekannte/importierte Buchungen.

## Relationships with other contexts
- **Upstream of:** `categorization` — gibt geholte, dedup-beurteilte BankTransactions weiter.
- **Anticorruption layer zu:** Comdirect (rohe JSON → BankTransaction).
- Voller Kontext-Überblick: `../../context-map.md`.

## Szenarien und Tests

- **Bug-Tasks:** mindestens ein „kaputt“- und ein „intakt“-Szenario als Akzeptanzkriterium (GIVEN/WHEN/THEN). Der Regressionstest zum kaputt-Szenario ist vor dem Fix rot.
- **Fachliches Verhalten** (Zustandswechsel, Grenzen, Berechtigungen, was an den Client geht) steht in den ACs als Szenario; jedes Szenario hat einen Test. Einfache Fakten-ACs (Datei existiert, Zahl im Outcome) brauchen keins.
- **Maßstab für Tests:** `.claude/rules/test-doctrine.md` (Heimat-Ebene, Pflichtliste, kein Test für Tautologien).

## Test command

`./verify.sh` im Repo-Wurzelverzeichnis. Läuft dotnet build, Expecto über die Tests.dll, npm run build, guard:classes, guard:tokens und test:scripts; grün nur bei der Schlusszeile `VERIFY: PASS` und Exit 0. Bei `VERIFY: FAIL` stehen die roten Schritte und die Namen der roten Tests am Ende der Ausgabe.

## Live-Befund comdirect-Session (2026-10-30, `banking-import-p5mcp`)

Ein Lauf mit genau einer Push-TAN, Protokoll der Beobachtungssonde. Einzelne Messung, kein Dauerbetrieb.

- **Trageweite:** 3 h 07 min nur per Refresh, 20 erfolgreiche Refreshs ohne weitere TAN. Beendet wurde die Session absichtlich. Eine Maximaldauer ist nicht aufgetreten, über 3 h hinaus ist sie unbekannt.
- **Access-Token:** `expires_in` 597 bis 598 s, nach jedem Refresh wieder gleich hoch.
- **Refresh-Token:** nach 15 min noch gültig, nach 20 min abgelehnt, also lebt es länger als 15 und höchstens 20 min. Ein abgelaufenes Access-Token verhindert den Refresh nicht.
- **Fehlerform bei Ablauf:** HTTP 401 mit `invalid_token`, wird als `ReloginRequired` eingestuft.
- **Session-ID:** `RequestInfo` blieb unverändert gültig, Umsätze kamen auch über 2 h nach der TAN.
- **Wiederaufnahme:** Ein neuer Prozess setzte aus der verschlüsselten Datei fort, ohne TAN. Der Stolperstein aus comdirect-api-simple Issue #16 trat nicht auf.
- **Umsatzabruf:** erfolgreich 2 h 01 min und 2 h 31 min nach der TAN. Davor fehlt die Messung, weil die Sonde bis dahin am Kontenabruf hing.
- **Kontenabruf:** `getAccounts` lieferte in allen sechs Runden 404. Die Ursache blieb offen, weil der Code jeden Fehlschlag als 404 meldete. Der Abruf ist seit `banking-import-v8n3k` entfernt, der Verbindungstest liest stattdessen die erste Umsatzseite (ADR 0071, Nachtrag 2026-11-01).
- **Offen, falsche Konto-Id:** Nicht gemessen, wie Comdirect auf eine fremde Konto-Id antwortet. Bei 401 oder 403 endet auch der Verbindungstest nach dem Refresh in einem Verlust (`banking-import-m4xrt`).

## Live-Befund ING per FinTS (2026-11-20 und 2026-11-21, `banking-import-y7m4r`)

Vier Läufe mit python-fints 5.0.1 und einer mit libfintx 1.4.0, eigene Produktnummer, Wegwerf-Sonden außerhalb des Repos.
Nur Struktur und Zählungen.

- **Produktnummer:** Die ING nimmt sie an (0020 „Angemeldet.“). Laut DK-Schreiben übernimmt jedes Institut neue Nummern
  zu einem eigenen Zeitpunkt; die ING hatte sie zwei Tage nach der Zuteilung schon.
- **Anmeldung:** Einschritt-Verfahren 999 ohne TAN, obwohl die ING mit 3920 nur Verfahren 900 nennt. Kein Geschäftsvorfall
  zum Lesen verlangt eine TAN (HIPINS: HKKAZ, HKCAZ, HKSAL, HKWPD, HKSPA mit „N“). PIN laut HIPINS 5 bis 64 Zeichen.
- **BPD (Version 9):** HIKAZS 5, HISALS 5, HIWPDS 5 und 6, **HICAZS 1 mit camt.052.001.02** (die Recherche kannte 2024 nur
  MT940), dazu Zahlungs- und Dauerauftragssegmente, HITANS 1.
- **Konten (UPD):** neun Konten in drei Gruppen aus Girokonto, Extra-Konto und Direkt-Depot. Girokonten und Extra-Konten
  erlauben HKKAZ, HKCAZ und HKSAL, die Depots nur HKWPD. Der Kontotyp in HIUPD ist leer, unterscheiden lässt sich nur über
  die Produktbezeichnung.
- **Rückschau:** Girokonten bis zu 86 Tage, mit 3010 „Nur die Umsatzanzeige der letzten 90 Tage ist möglich“.
  Extra-Konten lieferten bei 730 angefragten Tagen 379 bis 382 Tage ohne 3010, also etwa ein Jahr.
- **MT940:** Keine Bankreferenz nach `//`, Kundenreferenz immer `NONREF`. `:86:` strukturiert mit Geschäftsvorfallcode und
  Unterfeldern `?00` bis `?33`, darin `SVWZ+`, auf einem Extra-Konto auch `MREF+` und `CRED+`; nie `EREF+` oder `KREF+`.
  Umlaute (ä, ü, Ü) kommen unverändert in Latin1, außerhalb des SWIFT-Zeichensatzes.
- **CAMT:** gleiche Buchungen wie MT940, alle `BOOK`. Jede Buchung hat eine `AcctSvcrRef`, aber sie ist sechsstellig und je
  Konto nur vier verschiedene Werte, also eine Art Vorgangscode und kein Schlüssel je Buchung. Kein `EndToEndId`, kein
  `NtryRef`.
- **Dedup-Schlüssel:** Die ING liefert keine Referenz je Buchung, weder in MT940 noch in CAMT. Bleibt der Inhalt (Konto,
  Buchungstag, Valuta, Betrag, Richtung, Text aus `:86:`). Inhaltsgleiche Buchungen gab es in keinem Konto. Zwei Abrufe im
  Abstand von 19 Stunden waren gleich: 192 Buchungen in sechs Konten, MT940 und CAMT, Inhalt für Inhalt und in derselben
  Reihenfolge. Dazwischen kam keine neue Buchung dazu; ob der Text einer frisch gebuchten Buchung später noch wechselt, ist
  damit nicht beobachtet.
- **Vormerkungen:** keine (kein MT942-Teil, CAMT nur `BOOK`).
- **Saldo:** HKSAL liefert ihn für Girokonten und Extra-Konten ohne TAN.
- **Depot:** HKWPD liefert Bestände ohne TAN (MT535), je Position ISIN, Name, Kurs, Stückzahl, Gesamtwert und Einstandskurs,
  ohne Bewertungsdatum. libfintx hat keine Methode für HKWPD.
- **python-fints 5.0.1:** alles ohne Eingriff, auch die Maskierung von Sonderzeichen im Passwort.
- **libfintx 1.4.0:** maskiert die PIN nicht. `?`, `+`, `:`, `'` und `@` gehen roh in HNSHA (an einem Dummy-Server belegt),
  die ING sähe ein falsches Passwort, und Fehlversuche können den Zugang sperren. Mit selbst maskierter PIN liefen Anmeldung, Saldo,
  MT940 und CAMT, Zahlen gleich wie bei python-fints, Umlaute richtig. `UserIdEscaped` maskiert `@` nicht. Teilweise
  ausgeführte Aufträge (3010 neben 3997) meldet libfintx als `IsSuccess = false`, obwohl die Daten da sind.

## Open questions
- **ING** als zweite Quelle: eigener Adapter oder Generalisierung des Comdirect-Musters?
- **Bank-Source-Port**: durch ADR 0071 Punkt 5 beantwortet (siehe **Bank-Port**). Offen bleibt der ING-Adapter.
