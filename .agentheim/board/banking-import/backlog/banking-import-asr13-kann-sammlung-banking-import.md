---
id: banking-import-asr13
title: "Kann-Sammlung banking-import"
status: backlog
type: chore
context: banking-import
created: 2026-11-07
completed:
depends_on: []
blocks: []
tags: [kann-sammlung, tests]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Kann-Sammlung des BC nach der Regel Backlog-Disziplin in CLAUDE.md. Funde ohne Geld-, Daten-, Sicherheits- oder Alltagsfehler stehen hier als Zeile. Sie wird nie automatisch gebaut. Angelegt bei der Fahrplan-Zuordnung vom 2026-11-07 (ADR 0086).

## What
Die aufgenommenen Tickets stehen unten vollständig. Geschnitten und priorisiert wird im Refinement.

## Acceptance criteria
- [ ] Roman hat die Zeilen priorisiert und geschnitten, bevor etwas davon gebaut wird.

## Aus banking-import-d0fey (2026-11-12)
- Die Tabelle `sync_transactions` liest und schreibt niemand mehr; `TransactionStatus` (`ManualCategorized`, `Imported`) ist im Abruf weitgehend tot. Aufräumen samt Migration.
- Der Satz „<n> sichere Duplikate übersprungen“ zählt auch Umsätze, die schon vor BB in YNAB standen; bei jedem Abruf im Zeitraum kommen sie wieder.
- Review-Lauf 2026-11-12: `MatchYnabTransactionId = ""` im Rückfall von `holdOf` ist ein Platzhalter; langfristig sollte die Duplikaterkennung den Treffer selbst mitgeben (Shared-Typ). ledger-r7h2w muss das leere Feld beachten.
- Review-Lauf 2026-11-12: Abbrechen und sofort wieder „Abrufen“, solange `cancelSync` unterwegs ist: das Lesen kann die gerade abgebrochene Sitzung noch mit TAN liefern, „Ich habe bestätigt“ scheitert dann mit „Der Abruf ist nicht mehr offen“ (keine zweite Challenge).
- Review-Lauf 2026-11-12: Wächter ohne erreichbaren Weg (Versionssprünge in `startWith`, `SyncStarted`, `ConfirmTan`, `ReadPlanned`, Vergleich von `ReadsLeft`) bleiben als Absicherung, Mutanten dort bleiben grün.
- banking-import-t4raw (2026-11-12): Die Fälligkeit des automatischen Abrufs zählt jeden gescheiterten Eintrag in `sync_sessions`, auch eine von Hand abgelehnte TAN; `sync_sessions` unterscheidet Bankfehler nicht von anderen. Folge: höchstens ein später automatischer Lauf.
- banking-import-t4raw: Zwischen „Bank trennen“ und dem Block „Automatisch abrufen“ steht keine Trennlinie.
- banking-import-t4raw: Felder über `Input.group` sind nicht per `for` mit ihrer Bezeichnung verbunden (auch das Auswahlfeld „Alle“). Die Felder der Karten Comdirect und ING sind seit banking-import-gc66m verbunden.
- banking-import-t4raw: `[flow:bank-trennen]` reagiert empfindlich auf Layout unter dem Status (Rückfrage fällt nach 3 s zurück, während der Knopf wandert).
- banking-import-t4raw: Die README nennt unter **Wiederaufnahme** „den Hintergrunddienst“ im Singular (gemeint `BankConnectionWorker`), seit `AutoFetchWorker` mehrdeutig.
- Review-Lauf 2026-11-12: Gegenrichtung der Speichersperre in den Einstellungen offen: schaltet jemand „Automatisch abrufen“ um, während das Speichern der Sync-Karte noch unterwegs ist, gehen die geänderten Tage mit dem alten Stand hinaus (Fenster eine Server-Antwort lang; braucht einen Laufzustand für die Sync-Karte).
- Review-Lauf 2026-11-12: `autoFetchErrorText` erkennt Validierungsfehler am String `DatabaseError ("validation", …)`; ein eigener `SettingsError`-Fall für Validierung wäre robuster.
- banking-import-pknvp (2026-11-13): `Shared.Domain.YnabTransaction` geht nicht über Remoting und könnte ein reiner Server-Typ werden; dann fiele das neue Feld `TransferAccountId` aus `src/Shared`.
- Work-Lauf 2026-11-20 (Verifier ledger-s2cg3): `[flow:bank-trennen]` in `scripts/settings-secrets.test.mjs` war unter Last in mehreren Worktrees einmal rot, weil die Navigation unten den Klick auf „Wirklich trennen“ abfängt; allein wiederholt grün. Knopf vor dem Klick in den Blick scrollen oder die Leiste berücksichtigen.
- Work-Lauf 2026-11-20 (banking-import-vwhfm): die Hilfezeile von `Input.group` („Gesetzt. Leer lassen, um den Wert zu behalten“, `text-text-muted/70`) hat 3,23:1 Kontrast; Ausnahme im Sweep-Zustand `einstellungen-fehler` (Invariante 10).
- Work-Lauf 2026-11-20 (banking-import-vwhfm): der Fehler von „Automatisch abrufen“ steht ohne „Nicht gespeichert:“, die drei anderen Felder mit (bewusst unverändert aus banking-import-t4raw).
- Review-Lauf 2026-11-20: `YnabError.Unauthorized "No YNAB token configured"` steht zehnmal wörtlich in `src/Server/Api.fs`; ein gemeinsamer Helfer (Token lesen, fehlt er, fester deutscher Text) wie `storedYnabToken`.
- Review-Lauf 2026-12-02 (banking-import-xhvs8): Testnamen im FinTS-Sidecar sind englische Methodennamen; Doktrin Punkt 19 will einen deutschen fachlichen Satz (Umlaute in Python-Bezeichnern oder deutsche erste Docstring-Zeile für `unittest -v`).
- ~~Work-Lauf 2026-12-02 (banking-import-qtta4): `Shared.Domain.matchesImportId` wird im Server nicht mehr aufgerufen, nur noch in `YnabClientTests`.~~ Erledigt im Review-Lauf nach ynab-sync-h9s8f (gelöscht).
- Work-Lauf 2026-12-02 (banking-import-qtta4): `loadYnabTransactionsForImport` liest über `Persistence.Settings.getSetting`, nicht über den `setting`-Parameter von `liveImportTargetWith` (wie vorher).
- Review-Lauf 2026-12-02 (banking-import-pg8ba): `collect` (`Result list -> Result list`) gibt es dreimal (`src/Server/Ing/Camt052.fs`, `src/Server/Budgeting/EventMigrationProbe.fs`, `src/Server/Budgeting/Persistence.fs`); ein gemeinsamer Helfer.
- Review-Lauf 2026-12-02 (banking-import-pg8ba): `KeyedEntry.Key` in `src/Server/Ing/IngImportKey.fs` ist ein nackter `string`; als `TransactionId` stünde der Fachtyp dort, wo der Schlüssel entsteht.
- Review-Lauf 2026-12-02 (banking-import-jjwms): `validateIngImportAccounts` (`src/Server/Validation.fs`) nutzt nach der Prüfung `List.find` und `.Value`; lesbarer wäre je Wahl ein `Result` und daraus das Ergebnis.
- Review-Lauf 2026-12-02 (banking-import-jjwms): Die IBAN ist in `IngImportAccount`, `IngImportAccountChoice` und `IngBankAccount` ein nackter `string`, jeder Vergleich muss selbst normalisieren; ein Fachtyp `Iban` mit normalisierendem Konstruktor, spätestens mit banking-import-pf5n2.
- Review-Lauf 2026-12-02 (banking-import-jjwms): `ingLivePortsPattern` in `src/Tests/StructureGuardTests.fs` passt als eine Regex auf den ganzen Record; je Feld ein Muster wäre robuster gegen harmlose Umformatierung.
- Review-Lauf 2026-12-02 (banking-import-pf5n2): `saveIngCredentialsWith` läuft nicht hinter dem `IngLoginGate`. Speichert Roman neue Zugangsdaten, während ein ING-Abruf mit den alten läuft und abgelehnt wird, schreibt `recordLoginRejectionWith` die Sperre nach dem Löschen neu; die neuen Zugangsdaten sind dann gesperrt (sichere Richtung, aber verwirrend).
- work-Lauf 2026-12-02 (banking-import-t7adz): `IngFetchBusy` (Verbindungstest parallel zum automatischen Abruf) zählt als gelaufene ING mit Problem. Lief Comdirect nicht, entsteht ein gescheiterter Eintrag, der als jüngster Abruf zählt; Folge höchstens ein Intervall Verzug.
- work-Lauf 2026-12-02 (banking-import-t7adz): `AutoFetchSkip` hat keinen Grund „ING gesperrt“. Sind beide Banken übersprungen, nennt das Ergebnis nur den Grund von Comdirect (liest nur das Log).
- work-Lauf 2026-12-02 (banking-import-t7adz): `liveIngImportTargetWith` ist nur per Strukturwächter belegt; `Resolve` ließe sich mit Fake-Settings per Verhalten prüfen, wie `adapterTests` für Comdirect.
- work-Lauf 2026-12-02 (banking-import-q7vd2): `confirmTan` wartet am Gate, solange ein automatischer Lauf es hält; in dieser Zeit steht die Sitzung weiter bei `AwaitingTan`, eine dann verlorene Antwort zeigt die TAN wieder (selten, Buchungen bleiben richtig).
- work-Lauf 2026-12-02 (banking-import-n4z2a): Die Häkchen „importieren“ in der Karte ING sind native Checkboxen in der Browserfarbe, nicht im Akzent.
- work-Lauf 2026-12-02 (banking-import-n4z2a): Der `[fokus]`-Test der Karte ING (Benutzername zu Passwort am Handy) hat keine Gegenprobe.
- work-Lauf 2026-12-02 (banking-import-n4z2a): Ein gespeichertes Importkonto, das in der neuen Kontenliste der ING fehlt, fällt in „Konten für den Import“ weg und geht beim nächsten „Konten speichern“ verloren (der Server lehnt es ohnehin ab).
- work-Lauf 2026-12-02 (Verifier, banking-import-n4z2a): „Abbrechen“ in der Karte ING ist auch während eines laufenden Speicherns bedienbar; lehnt der Server danach ab, stehen die Fehler in `IngFaults`, sind bei geschlossenem Formular aber nicht sichtbar.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): „Bearbeiten“ einer anderen Karte verwirft die offene Kontenwahl der ING (`StartEditing` setzt `IngPick = None`); Häkchen, Ziele und Stichtage sind ohne Rückfrage weg.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): Scheitert das Neulesen nach „Zugangsdaten speichern“ (`IngSettingsReloaded (Error _)`), bleibt der lokal angenommene Status der Karte ohne Hinweis stehen.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): `IngSettingsReloaded (Ok …)` hat keine Lese-Version; eine späte Antwort könnte die Sperre aus einem danach gestarteten Verbindungstest überschreiben (der FinTS-Test dauert viel länger als `getSettings`).
- Review-Lauf 2026-12-02 (banking-import-n4z2a): Während „Konten speichern“ sind Häkchen und YNAB-Auswahl bedienbar, nur der Stichtag ist gesperrt; ihre Änderung geht nicht mit.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): Läuft ein Verbindungstest und Roman öffnet eine andere Karte, öffnet die Antwort „Konten für den Import“ neben dem fremden Formular.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): Eine eigene `IngMsg`-DU (`Msg.Ing of IngMsg`) ließe den Compiler die Vollständigkeit von `ingStep` prüfen; heute gibt es einen nie erreichten Fall `| _ ->` und die Aufzählung doppelt in `step` und `isNextAction`.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): Die Feldzuordnung der ING-Fehler läuft über den Textanfang der Server-Sätze; eine DU wie `IngCredentialError = UserIdMissing | PinTooShort of int | …` in `validateIngCredentials` machte sie typsicher.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): `Feedback.savedLine` kommt beim Wechsel in „Konten wählen“ schon mit Text in den DOM; viele Screenreader lesen eine so eingehängte Live-Region nicht vor.
- Review-Lauf 2026-12-02 (banking-import-n4z2a): Die Randfarbe eines abgelehnten Felds ist nur im Sweep-Zustand `einstellungen-ing-fehler` geprüft; als Invariante im Sweep (Feld mit `input-invalid-edge` hat einen Rand in der Farbe seines Fehlertexts) gälte sie für jedes Fehlerfeld.
- work-Lauf 2026-12-03 (banking-import-kxjj1): Die Übersicht liest für die Sperre der ING `getSettings` ein zweites Mal neben dem Lesen der Wurzel beim Start; ein gemeinsamer Stand spart einen Aufruf.
- work-Lauf 2026-12-03 (banking-import-kxjj1): `PC_WIDTH` des Layout-Sweeps ist 1440; die 1280-px-Bilder für den Skizzenvergleich entstehen nur mit einem einmaligen Skript.
- work-Lauf 2026-12-03 (Verifier, banking-import-kxjj1): Scheitert das Laden der Einstellungen nach „ING-Abruf gesperrt“, bleibt `RevealIngCard` gesetzt, bis sie einmal laden, und die Karte rollt dann verspätet ins Bild.
- Review-Lauf 2026-12-03 (banking-import-kxjj1): Bleibt die rote Leiste stehen und läuft danach ein neuer Abruf bei offenem Sheet, öffnet „Ansehen“ das neue Ergebnis statt dem gemeldeten (Abgleich über die Sitzungs-Id, `ShowFetchResult of SyncSessionId`).
- Review-Lauf 2026-12-03 (banking-import-kxjj1): Die Ergebniszeilen von `Card.sheetResult` sind zwei lose Spans; als `dl`/`dt`/`dd` oder mit `aria-label` je Zeile („ING: nicht abgerufen“) bekämen sie für den Screenreader eine Struktur.
- Review-Lauf 2026-12-03 (banking-import-kxjj1): `fetchSubtitle` im Client spiegelt die Bedingung „eingerichtet“ des Servers (`ingIsSetUpWith`, Comdirect-Zugangsdaten und Konto-Id); eine gemeinsame Funktion in `src/Shared` gäbe es nur einmal.
- Bestandsreview 2026-12-03 (G6, `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`): Zeit und Zustand. Die Sperre der ING in der Übersicht als `RemoteData` statt `option`, die Import-Zeile aus Zeitpunkten je Bank statt aus fertigem Text, die Uhr in `SyncSessionManager` und `ComdirectClient` als Parameter, `rowToSession` parst UTC wie `latestFinishedStartedAt` (5 Befunde).
- Bestandsreview 2026-12-03 (G7, `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`): Kleinkram. `FetchRequest.AccountId` aus dem quellneutralen Record ziehen, N+1 in `mirroredYnabAccountsWith`, Setter-Namen `Update…Input`, zwei veraltete Kommentare, englische Testnamen in `DuplicateDetectionTests`, `test`-CE neben `testCase` (7 Befunde; die Konto-Id im URL-Pfad ist seit banking-import-w70sb kodiert).
- Review-Lauf 2026-12-03 (banking-import-c7y43): `loadYnabTransactionsOfAccount` in `src/Server/Api.fs` ruft `ynabTransactionsOrLogged`; getestet ist nur die Hilfsfunktion, ein Rückbau auf `| Error _ -> return None` bliebe grün. Belegen, wenn die Stelle ohnehin angefasst wird.
- Review-Lauf 2026-12-03 (banking-import-c7y43): Ein gescheitertes Speichern der Comdirect- oder ING-Zugangsdaten zeigt „Datenbankfehler beim Speichern: Die …-Zugangsdaten ließen sich nicht lesen oder speichern. …“ (`Settings/State.fs` ~29), die Aussage steht doppelt; den festen Satz ohne Vorsatz zeigen.
- Review-Lauf 2026-12-03 (Fix der Welle 1, banking-import-bf3v9): „Wirklich trennen“ (`ConfirmBankDisconnect`) ist nicht gesperrt, solange ein Verbindungstest oder eine TAN-Bestätigung läuft; gelingt das Trennen, setzt `BankDisconnectFinished (Ok)` `ComdirectConnectionValid` auf `NotAsked` und gibt „Verbindung testen“ frei, obwohl der erste Test noch läuft. Die Aufzählung in `SettingsComdirectLockTests.fs` lässt das Trennen deshalb nur am Anfang beginnen.
- work-Lauf 2026-12-03 (banking-import-gjm4f): Scheitert das Nachlesen einer laufenden Sitzung (`runningSessionReadFailedMessage`) bei geschlossenem Sheet, springt „Abrufen“ weiter auf; die Task regelte nur den Fall „Sitzung verschwunden“.
- work-Lauf 2026-12-05 (banking-import-sw1zc): `DuplicateDetectionDetails` heißen weiter `ReferenceFoundInYnab` und `ImportIdFoundInYnab`, beim Urteil gegen das Kassenbuch gelten sie für dessen Treffer. Umbenennen erst mit banking-import-rw1j5.
- work-Lauf 2026-12-05 (banking-import-sw1zc): Für die Durchsicht im Januar gibt es keine Leseabfrage auf `import_duplicate_comparisons`, der Conductor liest die Tabelle per sqlite direkt.
- work-Lauf 2026-12-05 (banking-import-sw1zc, Verifier): Der Struktur-Wächter `ingFetchRunWirings` akzeptiert jetzt jedes `Name = …` vor `LoadYnabTransactions`; der Wert ist nur über das Verhalten in `DuplicateShadowTests` geprüft.
- Review-Lauf 2026-12-05 (banking-import-sw1zc, review-backend): `DuplicateCandidate` liegt in `src/Server/Ledger/Persistence.fs`, die reine Regel (`detectDuplicateInLedger`, `compareDuplicateVerdicts`) rechnet darauf, samt dem Bool `LinkedToYnab`. Verschieben in ein Ledger-Domänenmodul vor der Persistence (`Ledger/Persistence.fs` kompiliert vor `DuplicateDetection.fs`). Vor banking-import-rw1j5 erledigen, weil dann die Buchungsentscheidung darauf läuft.
- Review-Lauf 2026-12-05 (banking-import-sw1zc, review-backend): `compareDuplicateVerdicts` rechnet das YNAB-Urteil ein zweites Mal (`detectDuplicateWithMatch`), `markDuplicates` hat es schon. Beide nutzen `defaultConfig`. Den Treffer aus `markDuplicates` mitführen, dann kann die Schattenprüfung nie vom Urteil abweichen, nach dem gebucht wurde.
- Review-Lauf 2026-12-05 (banking-import-sw1zc, review-backend): `loadDuplicateCandidatesOn` vergleicht `substr(le.date, 1, 10) >= @fromDay`; `le.date >= @fromDay` ergäbe auf ISO-Text dasselbe und könnte den Datumsindex nutzen.
- Review-Lauf 2026-12-05 (banking-import-sw1zc): Kommt mit banking-import-rw1j5 ein Lesepfad für `import_duplicate_comparisons`, braucht er einen Decoder, der bei unbekanntem Urteil oder unbekannter Klasse scheitert statt still zu ersetzen.
- work-Lauf 2026-12-09 (banking-import-xg30v): Der Saldoabruf (`getAccountBalances`) schickt keine Paging-Parameter. Bei sehr vielen Konten fehlte das Importkonto vielleicht auf der ersten Seite, dann gäbe es still keinen Saldo (nur eine Log-Zeile).
- work-Lauf 2026-12-09 (banking-import-hgnck): `BankImport.bookFetched` hat keinen Aufrufer in der Produktion mehr, nur `BankImportTests`; Tests auf `bookFetchedWithBalance` umstellen und die Funktion löschen.
- Review-Lauf 2026-12-09 (banking-import-hgnck, review-backend): `IngImport.balanceOfAnswer` macht aus `IngBalanceAnswer` einen Text (`Result<Money, string>`), passend zur Comdirect-Signatur. Braucht ein Leser später den Fall (etwa eine Anzeige „Saldo nicht geliefert“), wäre ein kleiner Fehlertyp besser.
- work-Lauf 2026-12-11 (banking-import-xmn6m): Der Satz zu 429 („In einer Minute noch einmal abrufen.“) erscheint auch beim Verbindungstest in den Einstellungen (dort passte „noch einmal testen“ besser) und als Feldfehler bei der TAN-Bestätigung (`Api.fs`, Feld „tan“).
- work-Lauf 2026-12-11 (banking-import-xmn6m): Bleibt 429 trotz Wiederholung häufig, würden größere Umsatzseiten (`paging-count`) die Zahl der Anfragen senken. Ändert das Datenende-Verhalten von `getTransactionsWith` (banking-import-v8n3k).
- work-Lauf 2026-12-11 (banking-import-rw1j5): `DuplicateDetection.detectDuplicate` und die YNAB-Matcher (`matchesByReference`, `matchesByImportId`, `matchesByDateAmountPayee`, `matchesTransferByDateAmount`, `matchesPossibly`) samt ihren Tests in `DuplicateDetectionTests` haben in der Produktion keinen Aufrufer mehr. Entfernen, die Payee- und Toleranzfälle vorher auf `detectDuplicateInLedger` übertragen.
- work-Lauf 2026-12-11 (banking-import-rw1j5): `DuplicateDetectionDetails.ReferenceFoundInYnab` und `ImportIdFoundInYnab` gelten jetzt für den Kassenbuch-Treffer, der Name führt in die Irre (Shared-Typ, Remoting-Fixtures mitziehen).
- Review-Lauf 2026-12-11 (banking-import-rw1j5, review-backend): Die Unterabfrage „gültige `ynab`-Verknüpfung, nicht abgelöst“ steht wortgleich in `loadDuplicateCandidatesOn` und `loadIngBookedEntriesOn` (`Ledger/Persistence.fs`). Als gemeinsame SQL-Konstante führen, mit Eintrag in `sqlAllowList`.
- Review-Lauf 2026-12-11 (banking-import-rw1j5, review-backend): `holdOf` schreibt `MatchYnabTransactionId = ""`, wenn der Treffer nicht mit YNAB verknüpft ist. Seit rw1j5 ist das der Normalfall; ein Feld `string option` bräuchte eine neue Schema-Version des Payloads von `EntryHeldAsPossibleDuplicate`.
- Review-Lauf 2026-12-11 (banking-import-rw1j5, review-tests): `OrderIdMatcherTests` hat englische Testnamen (Doktrin Punkt 19), Bestand.
- Review-Lauf 2026-12-11 (banking-import-m7b3z, review-backend): Mit YNAB-Ziel und fehlendem Import-Konto meldet `importTargetOfAccountWith` weiter `importNotConfiguredText` („Token, Budget und Import-Konto“), obwohl dort nur das Konto fehlt; `importAccountMissingText` passte in beiden Fällen (AC6 hielt den Fall mit Ziel bewusst unverändert).

## Aus Bestandsreview 2026-12-12 (`.agentheim/knowledge/reviews/2026-12-12-banking-import.md`)
- G6 Testbestand: Der Auslöser des Spiegels im Abruf ist ungetestet (`BankImportTests.fs:268`, Probe mit `TriggerMirror = ignore`; Invariante Duplikatprüfung, ADR 0110 Punkt 4). Dazu Tests auf die tote YNAB-Fassung der Duplikatprüfung samt Code (`DuplicateDetection.fs:46`, `DuplicateDetectionTests.fs:91`), `AmountTolerancePercent` ohne Leser, doppelte Sperrfälle in `BankConnectionTests.fs:681/685`, Konstantentests, Rückbau-Wächter für `import_duplicate_comparisons`, Testnamen deutsch, ungruppiertes `testSequenced`, ungenutzte Fixtures, YNAB-Test in `BankConnectionTests.fs:530` an der falschen Heimat. Alle 14 Befunde im Bericht unter G6.
- G7 Kleinkram: `Fetch.init` ohne Cmd, `BankConnectionBadge.hintFor` ohne Aufrufer, „Sync“ im Kommentar zu `VisibilityChanged`, rohe Klassen in `Fetch/View.fs:53`, N+1 in `mirroredYnabAccountsWith`. Alle 5 Befunde im Bericht unter G7.

## Aus Review-Lauf 2026-12-13 (banking-import-t76d4, -zm271, -gc66m, -w70sb, -fw53m)
- review-backend: Ohne `BUDGETBUDDY_ENCRYPTION_KEY` verschlüsselt `saveComdirectCredentialsWith` mit dem Maschinen-Fallback, der Startlauf (`livePlainSettingEncryptionPorts`) lehnt ihn ab; nach einem Hostnamenwechsel liest `getSetting` die Kennung still als `None`. Produktion setzt den Schlüssel (`compose.yaml`). Vorschlag: beim Speichern ohne konfigurierten Schlüssel `SettingsError.EncryptionFailed`.
- review-backend: `BankPort.ownErrorSentences` unterscheidet BBs eigene Sätze per String-Gleichheit; ein eigener Fall in `ComdirectError` (`Refused of BbReason`) ließe den Compiler die Vollständigkeit prüfen.
- review-backend: Der Comdirect-Decoder schreibt „Umsatz ohne Währung“ einmal je Umsatz; eine Zeile je Seite mit Anzahl wäre ruhiger.
- review-frontend: Comdirect leert nach gelungenem Speichern alle Eingaben, ING nur die unveränderten (`clearIfSent`); beide Karten auf eine Regel bringen.
- review-frontend: `HeldDuplicateTexts.NoticeBadge` ist in beiden Zweigen gleich; streichen oder begründen. `ComdirectTestAnswerLost`/`IngTestAnswerLost` tragen einen Grund, den kein Zweig liest.
- review-frontend: Ohne `for` sind in den Einstellungen noch das YNAB-Token, das Auswahlfeld der Sync-Einstellungen und das YNAB-Ziel der ING-Kontenwahl.
- review-design: Die Felder der ING-Karte tragen bei der Ersteinrichtung keine Pflichtmarke, die der Comdirect-Karte schon (`Required = not isSet`); angleichen, wenn der Server die Felder verlangt.
- review-design: Gesperrtes „Konten speichern“ ohne Grund am Knopf (am Handy liegt der rote Stichtag evtl. außerhalb des Bildes); Muster `Form.missingFieldsHint`. Mehrere Stichtag-Felder heißen für den Screenreader gleich; Konto per `aria-describedby` anhängen.
- review-design: `cardHeadWith` trägt den Titel mit rohen Klassen (`text-sm font-semibold font-display`) statt Tokens.
- review-tests: Die Label-Prüfung der Comdirect-Felder steckt im Flow-Test `[flow:zugangsdaten-speichern]`; als Sweep-Invariante „jedes sichtbare Eingabefeld hat einen zugänglichen Namen“ wäre sie allgemein.
- Review-Lauf 2026-12-19 (banking-import-g8j9q, review-backend): `collect` in `src/Server/Ing/Mt535.fs` ist eine Kopie aus `src/Server/Ing/Camt052.fs` (ähnlich in `Budgeting/EventMigrationProbe.fs` und `Budgeting/Persistence.fs`); ein gemeinsamer `Result`-Helfer der ING-Leser.
- Review-Lauf 2026-12-19 (banking-import-g8j9q, review-backend): `positionOf` in `src/Server/Ing/Mt535.fs` ist fünf Ebenen tief verschachtelt; ISIN und Stückzahl als eigene Funktionen (`isinOf`, `quantityOf`) mit `Result.bind` verbinden, wie `readEntry` im CAMT-Leser.
- Review-Lauf 2026-12-19 (ynab-sync-km6rx, review-design): Der Ergebnissatz des Abrufen-Sheets (`Fetch/Types.fs`, `resultSentence`) kann noch „n noch nicht in YNAB, sie stehen unter Zu tun.“ sagen; den Eintrag in „Zu tun“ gibt es seit ynab-sync-km6rx nicht mehr. Ohne YNAB-Ziel bleibt die Zahl in der Produktion 0; der Zweig fällt mit banking-import-h71zn oder ledger-cmd1j.
- Review-Lauf 2026-12-20 (banking-import-h71zn, review-tests und review-backend): Die reinen Memo-Fälle von `buildMemoWithReference` stehen doppelt, in `src/Tests/DuplicateDetectionTests.fs` (Z. 87 bis 197, englische Namen) und in `src/Tests/ImportPreparationTests.fs`; dort hingehören sie, in DuplicateDetectionTests bleibt nur der Rundlauf Memo → `extractReference` → `detectDuplicateInLedger`. Der ING-Fall in `ImportPreparationTests.fs` erwartet `truncateMemo` aus derselben Funktion statt eines Literals. `Server.Api.importTargetWith` hat nur noch Testaufrufer (`LedgerCashBookingTests`), fällt mit ynab-sync-h9s8f.
- Work-Lauf 2026-12-20 (ynab-sync-h9s8f, Worker): `liveResolveTargetOfAccountWith` und `liveIngImportTargetWith` tragen den Parameter `setting`, der seit ynab-sync-h9s8f nichts mehr liest (`_setting`); mit den Struktur-Wächtermustern entfernen.
- Review-Lauf 2026-12-20 (ynab-sync-h9s8f, review-backend): `Api.importTargetOfAccountWith` liefert weiter `YnabAccountId * LedgerAccount`, die einzige Produktionsstelle wirft die Id weg; `importTargetWith` (ohne Aufrufer in der Produktion) streichen, Tests in `LedgerCashBookingTests.fs` (210, 257) auf `liveResolveTargetWith` umstellen, Rückgabe auf `LedgerAccount` verengen.
