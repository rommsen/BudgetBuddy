# ynab-sync

## Purpose
**Stillgelegt seit ynab-sync-h9s8f (ADR 0119).** Bis Dezember 2026 vermittelte der Kontext in **beide Richtungen** zwischen Kassenbuch (`ledger`) und YNAB (seit ADR 0012, 2026-09-06): **Push** BB-geführter Entscheidungen nach YNAB (aus dem Kassenbuch bis ledger-cmd1j, aus dem Bank-Import bis banking-import-h71zn, aus dem Budget bis budgeting-tehy1) und **Spiegel** von YNABs Zustand ins Kassenbuch (bis ledger-wy10y, seit dem 14.12.2026 lief er nicht mehr). Mit ynab-sync-h9s8f sind der YNAB-Client (`src/Server/YnabClient.fs`), die Entscheidung YNAB-Ziel (`src/Server/YnabTarget.fs`), die Live-Tests gegen YNAB und `scripts/test-ynab.fsx` gelöscht; kein Code ruft YNAB, `NetworkCallGuardTests` meldet jeden Host von YNAB im Quelltext. Es bleiben gespeicherte Ereignisse mit YNAB-Herkunft (im `ledger` und im `budgeting` lesbar und anwendbar), Typ-, Tabellen- und Einstellungsnamen mit `Ynab` (ADR 0119 Punkt 7) und die geteilten Split-Typen in `src/Shared/Domain.fs`. Die Begriffe unten beschreiben, was bis dahin galt, soweit nicht anders gesagt.

## Classification
**stillgelegt** seit ynab-sync-h9s8f (ADR 0119). Bis dahin **core** (ohne sauberen, dedup-sicheren Push war das Tool wertlos; seit ledger-cmd1j pushte BB keine Buchung mehr) und **Conformist** gegenüber der YNAB-API: BB ordnete sich YNABs Datenmodell unter.

## Actors
- **Roman** — stieß bis ledger-cmd1j den Push an und wählte bis ynab-sync-km6rx Ziel-Budget/Account; heute entscheidet er in BB, keine Buchung geht nach YNAB (ADR 0119).
- **YNAB** — bis ADR 0119 externes Upstream/Downstream-System über Personal Access Token; ein Token liegt seit ynab-sync-km6rx nicht mehr in den Einstellungen, seit ynab-sync-h9s8f ruft kein Code YNAB.

## Ubiquitous language
- **ImportId** — BBs Dedup-Schlüssel, aus der TransactionId erzeugt (fester Prefix); bis banking-import-h71zn nutzte YNAB ihn, um wiederholte Importe derselben Buchung zu erkennen (die **Brücke** zwischen BBs Vor-Import-Dedup in `banking-import` und YNABs eigenem Dedup); seitdem geht er nur ins Kassenbuch (`import_id`-Verknüpfung).
- **YnabImportStatus** — historisch: das Ergebnis des Import-Pushs (`NotAttempted | YnabImported | RejectedByYnab`), streng getrennt vom `DuplicateStatus` (Vor-Import) im banking-import; Typ und Push entfielen bis banking-import-h71zn.
- **YnabRejectionReason** — historisch: warum YNAB eine Buchung des Import-Pushs ablehnte (`DuplicateImportId | UnknownRejection`); entfallen mit dem Import-Push bis banking-import-h71zn.
- **YnabTransaction** — die bis ledger-cmd1j an YNAB gesendete und bis ledger-wy10y gespiegelte Buchung (Amount als Integer-
  Milliunits, Date, Payee, Memo, CategoryId, ImportId).
- **Splits / TransactionSplit** — Aufteilung einer Buchung in mehrere Zeilen
  (`{ Target; Amount; Memo }`); Splits müssen ≥2 sein, eine Währung teilen und in
  vorzeichenrichtiger Summe dem Transaktionsbetrag entsprechen. Erzwungen durch den
  geteilten Smart-Constructor **`mkSplits`** (`src/Shared/Domain.fs`), der
  `Result<_, SplitError>` (`TooFewLines | SumMismatch | CurrencyMismatch`) liefert —
  Client und Server prüfen damit gleich (ADR 0006).
- **SplitTarget** — das Ziel einer Split-Zeile als DU: `ToCategory (Kategorie) |
  ToTransfer (Ziel-Konto) | Uncategorized`. "Kategorie *und* Transfer" bleibt auf Typebene
  unrepräsentierbar: eine Zeile trägt nie beides. "Keins" ist seit ADR 0019 der benannte
  Fall `Uncategorized` — er entstand ausschließlich beim Lesen aus YNAB (Spiegel, bis ledger-wy10y), BBs
  eigener Split-Editor erzeugt ihn nie. Die Transfer-Zeile speichert das **Ziel-Konto**,
  nicht eine Payee-Id (ADR 0006, ergänzt durch ADR 0019); seit ledger-pjqs6 ist das das Kassenbuch-Konto (`ToTransfer of LedgerAccountId * string`, ADR 0118 Punkt 6).
- **Transfer-Zeile** — eine `ToTransfer`-Split-Zeile: eine Konto-Verschiebung (z.B.
  Barabhebung) ohne Budget-Wirkung. Beim Push ging sie bis ledger-cmd1j als Subtransaction mit `payee_id`
  hinaus, **ohne** `category_id`-Key (YNAB-Conformist); der Encoder in `YnabClient` ist mit ynab-sync-h9s8f gelöscht.
- **Cashback-Split** — der häufigste Fall (~80%): eine Buchung in 1 Kategorie-Zeile
  (echter Einkauf) + 1 Transfer-Zeile (Barabhebung, nimmt den Rest auf). Im Split-Editor
  des Kassenbuchs erfasst (`splitRemainder` berechnet den Rest), validiert durch `mkSplits`; den Baustein
  `buildCashbackSplit` gibt es seit ledger-t7ghn nicht mehr.
- **Payee / PayeeOverride** — der bis ledger-cmd1j an YNAB gemeldete Zahlungsempfänger; optional überschrieben.
- **Transfer-Payee** — YNABs auto-erzeugte "Transfer : <Konto>"-Payee. Ein Transfer wurde bei YNAB **ausschließlich** über deren `payee_id` kodiert (kein `transfer_account_id`). BB spiegelte Payees nie; die `YnabAccountId → payee_id`-Auflösung passierte bis ledger-cmd1j **beim Push** eines Splits oder einer Neuanlage (Join auf `TransferAccountId`, README ledger **Kontenwahl (aus dem Kassenbuch)**); seitdem fragt das Kassenbuch keine Payees mehr ab, `transferPayeeByAccount` und `resolveSplits` sind mit `YnabClient` in ynab-sync-h9s8f gelöscht. Den Batch-Weg des Comdirect-Imports (einmal pro Batch via `GET /payees`, eine Buchung ohne Transfer-Payee `RejectedByYnab (UnknownRejection)` und aus dem Request-Body ausgeschlossen, ADR 0006) gibt es seit banking-import-h71zn nicht mehr. *Für Split-Transfer-Zeilen
  bis ledger-cmd1j genutzt (Push-Fundament, ynab-001).*
- **YnabBudget / YnabAccount / YnabCategory / YnabPayee** — bis ledger-wy10y gespiegelte YNAB-Strukturen zur Auswahl; `YnabBudget` und `YnabPayee` sind mit ynab-sync-h9s8f gelöscht. `YnabAccount` und `YnabCategory` bleiben als Typen der Auswahl (der Name bleibt, ADR 0119 Punkt 7) und kommen aus dem Kassenbuch und aus BBs Kategorienliste; `YnabAccount` trägt `OnBudget`/`Closed` (die Einstellungen lesen `getBudgetAccounts`); das Kassenbuch wählt Übertragsziele seit ledger-fb961 überall aus der Sicht „Übertragsziele“ (`TransferTargetView`, die Split-Zeile seit ledger-pjqs6).
- **Transfer-Ziel-Filter** — die Auswahl für eine `ToTransfer`-Split-Zeile bietet nur
  **offene On-Budget-Konten**: seit ledger-pjqs6 aus der Sicht „Übertragsziele“ (`getTransferTargets`, gefiltert im Server in `Ledger.QueryHandlers.ReadModel.transferTargetsOf`: offen, im Budget, erst die gespiegelten, seit ledger-zhcmq dahinter die BB-eigenen). Seit ledger-fb961 wählen auch der Übertrag im Detail und „Neue Buchung“ aus dieser Sicht; `openOnBudgetAccounts` in `src/Shared/Domain.fs` ist entfallen. Reine
  Scope-Begrenzung (Roman, ynab-002): jedes YNAB-Konto trug eh eine auto-erzeugte Transfer-Payee, der Filter schloss nichts technisch Notwendiges aus; die Push-Zeit-
  Auflösung (ADR 0006) war bis ledger-cmd1j der Backstop. Default-Transfer-Ziel des Cashback-Shortcuts
  ist das konfigurierte **Quick-Add-Konto** (`ynab_quickadd_account_id`, ADR 0004; gefunden über die `YnabAccountId` des Eintrags der Sicht, die Zeile trägt dessen Kassenbuch-Konto),
  im Picker überschreibbar.
- **ManualTransaction (Quick Add)** — manuell erfasste Buchung (z.B. Bar-Ausgabe), bis ledger-cmd1j direkt
  und synchron nach YNAB gepusht; seitdem steht eine erfasste Buchung nur im Kassenbuch (`Ledger.CommandHandlers.cashBookingInput`). Der Typ `ManualTransactionRequest` bleibt für die Prüfung von „Neue Buchung“ (`Validation.validateManualTransaction`), `buildManualTransactionBody` ist mit `YnabClient` in ynab-sync-h9s8f gelöscht. Bewusst **ohne ImportId** (kollidiert nie mit dem
  Import-Dedup) und auf das eigene **Quick-Add-Konto** statt des Bank-Import-Kontos
  (ADR 0004). Payee optional. Scope-Herkunft: ADR 0003 (Phase-0-Experiment).
- **Quick-Add-Konto** — konfigurierbares Ziel-Konto für manuelle Einträge
  (`ynab_quickadd_account_id`), strikt getrennt vom Standard-/Import-Konto.
- **Quick-Add-Vorlage (Template)** — historisch: die Vorlage der früheren Seite Quick Add (`QuickAddTemplate`, aus YNABs Buchungen des Quick-Add-Kontos über `getAccountTransactions`, `recentQuickAddTemplates`, ynab-t4n8p); Seite, Typ und Abruf gibt es nicht mehr (ledger-ea70s). Die Zuletzt-Chips von „Neue Buchung“ kommen aus dem Kassenbuch: die letzten Buchungen je Konto, gleiche nach Konto, Payee, Ziel, Betrag und Richtung zusammengefasst (`Shared.Domain.recentBookingTemplates` in `Ledger.QueryHandlers.bookingDefaultsOf`).
- **Beobachtung (`YnabObservation`)** — bis ledger-wy10y der Contract, den `ynab-sync` an das Kassenbuch
  abgab (ADR 0014): eine gesehene YNAB-Buchung als reine Daten — YNAB-Transaction-Id,
  Konto, ImportId, Datum, Betrag, Payee-Name, Memo, Kategorie **mit Namen**, Split-Zeilen,
  Cleared, `transfer_account_id`, `transfer_transaction_id` und `deleted`. Kein
  Ereignis-Vokabular: ob eine Beobachtung eine Änderung war, entschied der `ledger`.
  Typen und Decoder in `src/Server/YnabObservations.fs` sind mit ledger-wy10y gelöscht (ADR 0119).
- **server_knowledge** — YNABs Delta-Marke. Der Spiegel schickte sie bis ledger-wy10y als
  `last_knowledge_of_server` mit (`getTransactionsDelta`) und merkte sich die Marke der
  Antwort je Budget; ohne Marke war es die Erstbefüllung (Vollabruf). Abrufe und Marke sind mit ledger-wy10y entfallen (die gespeicherten Einstellungen `ledger_mirror_last_run`, `ledger_mirror_server_knowledge_*` und `ledger_mirror_full_read_generation_*` bleiben ungenutzt stehen, ADR 0119 Punkt 3). Weitere `since_date`-Abrufe gibt es nicht mehr: die Duplikaterkennung gegen YNAB entfiel mit banking-import-rw1j5, ihr Code mit banking-import-h71zn, und die Vorlagen von „Neue Buchung“ (früher Quick Add) kommen aus dem Kassenbuch (`recentBookingTemplates`).
- **Unkategorisierte Split-Zeile** — eine Subtransaction ohne `category_id` und ohne
  `transfer_account_id`. Beim Lesen kam sie bis ledger-wy10y als `SplitTarget.Uncategorized` an und zählt
  beim Betrag voll mit; beim Push ging sie bis ledger-cmd1j als Subtransaction mit `amount` (und `memo`)
  ohne `category_id` und ohne `payee_id` hinaus (der Encoder ist mit ynab-sync-h9s8f gelöscht). BBs eigener Split-Editor erzeugt sie
  nie — der Arm ist defensiv (ADR 0019, ergänzt ADR 0006).
- **Transfer-Payee im Lesepfad** — YNAB nannte die Payee einer Übertrags-Zeile
  "Transfer : <Konto>". Der Spiegel schnitt bis ledger-wy10y das Präfix ab, damit die Transfer-Split-Zeile
  den **Kontonamen** trägt, wie `SplitTarget.ToTransfer` ihn verlangt.
- **Ladefehler** (ynab-sync-k3vq8, entfallen mit der Seite Quick Add in ledger-ea70s): Scheiterte das Laden der Quick-Add-Kategorien, erschien der Fehlertext als Toast, nur auf der Seite Quick Add und nicht, solange derselbe Text noch sichtbar war (`shouldShowLoadFailure`). Das Split-Sheet im Import, die Konten im Import und die wartende Barabhebungs-Zeile entfielen schon mit dem Sync-Ablauf (ADR 0093).
- **Gegenbuchung beim Übertrags-Push** (ledger-g6x1m, ADR 0113, ADR 0112 Punkt 5): bis ledger-cmd1j ging ein PUT oder POST mit Übertrags-Payee nur für die Seite hinaus, an der Roman in BB handelte; die andere Seite legte YNAB selbst an (Gegenbetrag, Datum und Memo der Quelle, Payee „Transfer : <Konto>“, `uncleared`, `approved`, ohne Flag und ohne `import_id`, Probelauf ledger-q5p0v). BB legt sie im Kassenbuch selbst an und pushte sie nie; bis ledger-wy10y verknüpfte der Spiegel YNABs Gegenbuchung über `transfer_transaction_id` mit ihr (Stufe „Gegenbuchung aus BB“ im `ledger`). Ein Zielwechsel per PUT verschob die andere Seite in YNAB mit derselben Id ins neue Konto, Aufheben (PUT mit `category_id`) und DELETE nahmen sie mit; BB schickte an die andere Seite keinen zweiten Aufruf (YNAB antwortete 404). Ein Memo-PUT an einer Seite änderte in YNAB beide Seiten. Seit ledger-cmd1j geht aus dem Kassenbuch kein Aufruf mehr nach YNAB (ADR 0119).
- **Ohne YNAB (Schalter)** (ynab-sync-t62zr, ynab-sync-km6rx, ynab-sync-h9s8f, ADR 0112 Nachtrag 2026-12-11, ADR 0119): historisch. Die Einstellung `without_ynab_since` (Zeitpunkt des Umschaltens in UTC, Zustand nach ADR 0083) in `settings` setzte das Umschalten in den Einstellungen am 14.12.2026; seit ynab-sync-km6rx schrieb sie keine Stelle mehr, bis ynab-sync-h9s8f las sie der Server noch. Sie war der dritte Wert der einen Entscheidung **YNAB-Ziel** (`YnabTarget.explain`, mit Grund, gelesen über `YnabTarget.resolveWith` und `YnabTarget.readWith`): war sie gesetzt, gab es kein Ziel, und keine Stelle rief YNAB. Bis budgeting-tehy1 standen deshalb die Übernahme im Hintergrund, die YNAB-Referenz und der Anker still (`TakeoverOutcome.WithoutYnab`); bis ledger-cmd1j antwortete „Erneut senden“ (`Api.retryPushToYnabWith`) mit „BB läuft ohne YNAB.“ ohne Push, bis ledger-wy10y startete der Spiegel (`Ledger.CommandHandlers.mirrorYnabBudgetWith`) keinen Lauf, und bis ynab-sync-h9s8f las das Import-Ziel das YNAB-Ziel für einen Satz, den die Produktion nicht erreichte. Mit ynab-sync-h9s8f sind `src/Server/YnabTarget.fs` und der YNAB-Client gelöscht, kein Weg liest das YNAB-Ziel. Der Serverstart löscht `without_ynab_since` einmal hinter der Marke `remove-without-ynab-since` in der Tabelle `settings_migrations` (`Persistence.Settings.removeWithoutYnabSinceOn`, aufgerufen über `removeStoredWithoutYnabSince` in `Program.fs`), YNAB-Token und Standard-Budget davor schon hinter der Marke `remove-ynab-token-and-budget` (`Persistence.Settings.removeYnabSecretsOn`, ynab-sync-km6rx, ADR 0119 Punkt 4); ein weiterer Start ändert jeweils nichts.
- **Umschalten auf „ohne YNAB“** (ynab-sync-f21nv, entfallen mit ynab-sync-km6rx, ADR 0119): Knopf, Rückfrage und Endpoint gibt es nicht mehr; die Produktion hat am 14.12.2026 umgeschaltet. Was das Umschalten damals geschrieben hat, bleibt: die in YNAB ausgeblendeten Kategorien und Gruppen stehen in BB als deaktiviert oder, mit Geld, als aktiv, YNABs Merkmal „ausgeblendet“ steht in der Kategorienliste überall auf 0, und `without_ynab_since` trug den Zeitpunkt, bis der Serverstart sie mit ynab-sync-h9s8f löschte. Bis ledger-wy10y prüfte ein Spiegel-Lauf vor seinem Schreiben in die Kategorienliste in derselben Transaktion `without_ynab_since` und schrieb dann nichts (`CategoryList.upsertUnlessWithoutYnabOn`); seitdem schreibt kein Lauf mehr, niemand schreibt das Merkmal wieder.
- **Oberfläche ohne YNAB** (ynab-sync-hvgyk, ynab-sync-km6rx, ADR 0119): Client und `src/Shared` kennen keinen Schalter „ohne YNAB“, jede Seite zeigt den Stand ohne YNAB. In den Einstellungen steht oben immer die Karte „Konten“ mit den Auswahlfeldern „Konto für den Comdirect-Import“ und „Konto für Neue Buchung“, die beim Ändern speichern (`BookingSettingsApi.setDefaultAccount`, `BookingSettingsApi.setQuickAddAccount`); die Konten lädt die Seite beim Lesen der Einstellungen aus dem Kassenbuch (`getBudgetAccounts`), gespeichert wird weiter die YNAB-Konto-Id (ADR 0118 Punkt 3), und `AppSettingsView` nennt beide auch ohne jedes Secret (`DefaultAccountId`, `QuickAddAccountId`). Die Optionen der Kategorie-Picker kommen über `BookingSettingsApi.getCategories` aus BBs Kategorienliste. Eine Karte „YNAB Verbindung“, Token, Budget, „Verbindung testen“ und eine Zeile „Ohne YNAB seit …“ gibt es nicht. Die Karte ING nennt das Zielkonto „Konto“ (`ingTargetWords`) und unter den Konten nur „Buchungen vor dem Stichtag holt BB nicht.“ Eine Karte für die Flag-Farbe von Lena gibt es seit ledger-p2hd0 nicht mehr. Das Kassenbuch hat kein „Jetzt spiegeln“ (`headerActionsFor`), fragt keinen Spiegel-Stand und stößt keinen Spiegel-Lauf an (den es seit ledger-wy10y nicht mehr gibt); die Kopfzeile nennt Konto und Saldo, am Handy „Abgerufen …“. Das Sheet „Betrag“ sagt nur „Bei einer importierten Buchung bleibt die Bank-Referenz erhalten.“, der Toast nach dem Verwerfen außerhalb des Durchgehens „Verworfen“. Ein offener Ersatz hieß im Detail bis ledger-cmd1j „Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht.“ (in den Ablehnungen des Servers `replacementPendingReasonFor`, der den Schalter je Befehl las); seitdem sperrt ein offener Ersatz nichts mehr, Satz und Funktion sind entfallen (ADR 0119). Die Abruf-Karte sagt „1 vielleicht doppelt, wartet auf dich“ ohne „nach YNAB“. Die Übersicht hat in „Zu tun“ keinen Eintrag „Buchung nicht in YNAB“; den Endpoint `getEntriesNotInYnab` gibt es seit ledger-cmd1j nicht mehr. Im Budget steht im Kopf der Knopf „Kategorien verwalten“ statt eines Menüs ⋮, Menüpunkt und Dialog „Targets nach YNAB schreiben“ gibt es nicht, „Targets anwenden“ zeigt beim Schreiben „Wird angewendet …“, ein Monat ohne sichtbare Kategorie „Für diesen Monat gibt es keine sichtbaren Kategorien.“, und an einem pausierten Target steht kein „In YNAB nicht gesnoozt“; die Historie nennt im Leertext keine Änderungen aus YNAB und zeigt die Filter „In YNAB zugewiesen“ und „Aus YNAB übernommen“ nur, wenn die geladene Historie Einträge dieser Art hat (`runFiltersFor`); das Kategorien-Formular zeigt keine Hinweise zur Übertragung nach YNAB, die Schalter „Aktiv“ enden ohne „Nur in BB, YNAB bleibt unverändert.“, unter einer deaktivierten Zeile steht kein Satz. Bei einem Betrag neben dem Raster sagt der Server (seit budgeting-tehy1 gibt es nur diesen Satz) „Der Betrag für <Kategorie> hat mehr als zwei Nachkommastellen, deshalb wird nichts verschoben.“ (oder „geändert“, `Domain.offGridText`); „Neue Buchung“ auf einem offenen Konto nur in BB lehnte er von ledger-cmd1j bis ledger-fb961 mit einem eigenen Satz ab; seit ledger-fb961 nimmt der Server sie an, seit ledger-zhcmq bietet die Konto-Auswahl von „Neue Buchung“ solche Konten an; die ING-Validierung nennt seit banking-import-h71zn immer „Konto“ (der Parameter `withoutYnab` von `validateIngImportAccounts` entfiel) und ohne Kassenbuch-Konto „zum Konto gibt es kein Kassenbuch-Konto.“ ohne den Hinweis auf „Jetzt spiegeln“. Die Sätze zu fehlendem oder ungültigem Import- und Quick-Add-Konto heißen „… in den Einstellungen …“ ohne „unter YNAB“, und `NoBbMonthText` endet mit „Es gibt keinen Anker vor ihm.“. Was nur vor dem 14.12.2026 entstehen konnte, bleibt im Budget stehen (Fehlschläge beim Zurückschreiben und Herkunft aus YNAB in Historien; die Markierung „noch nicht in YNAB“ gibt es seit budgeting-tehy1 nicht mehr); das Kassenbuch zeigt seit ledger-cmd1j keine alten Fehlschläge, kein „nicht in YNAB“ und kein „wartet auf YNAB“ mehr (ADR 0119), seine Historie nennt die alten Ereignisse weiter.

## Aggregates
- **YnabTransaction** — historisch (bis ledger-cmd1j, der Typ ist mit ynab-sync-h9s8f gelöscht): Invariante: gültige ImportId; bei Splits Summe == Amount und ≥2 Teile.
- **YnabImportBatch** (implizit) — ein Push-Vorgang des Bank-Imports, entfallen mit banking-import-h71zn (historisch).

## Key events
- *TransactionImportedToYnab* — Push erfolgreich (historisch, den Push des Bank-Imports gibt es seit banking-import-h71zn nicht mehr).
- *YnabImportRejected* — YNAB lehnte eine Buchung des Import-Pushs ab (historisch, mit YnabRejectionReason; mit dem Push des Bank-Imports entfallen seit banking-import-h71zn).

## Key commands
- *PushToYnab* (Batch kategorisierter SyncTransactions): entfallen mit banking-import-h71zn (`sendPrepared` ist gelöscht, der Abruf bucht nur ins Kassenbuch).
- *RefreshYnabStructures* (Budgets/Accounts/Categories/Payees laden): entfallen, die Abrufe mit ledger-wy10y und ynab-sync-km6rx, der YNAB-Client mit ynab-sync-h9s8f.
- *AddManualTransaction* (Quick Add: einzelne manuelle Buchung aufs Quick-Add-Konto, nach YNAB gepusht): entfallen, die Seite Quick Add mit ledger-ea70s, der Push einer erfassten Buchung mit ledger-cmd1j (ADR 0119). „Neue Buchung“ und Bob buchen nur ins Kassenbuch.
- *MirrorYnabBudget* (Spiegel-Lauf: Konten- und Transaktions-Abruf, Beobachtungen ans
  Kassenbuch): entfallen mit ledger-wy10y samt `getTransactionsDelta`, `getAccountsDelta` und `getMirroredCategories` (ADR 0119).
- *LeaveYnab* (ynab-sync-f21nv): entfallen mit ynab-sync-km6rx, Endpoint und Knopf gibt es nicht mehr (siehe **Umschalten auf „ohne YNAB“**).

## Relationships with other contexts
- **Downstream of:** `ledger` für den Push (ADR 0021): gepusht wurde bis ledger-cmd1j, was vorher ins
  Kassenbuch geschrieben wurde; seitdem pusht das Kassenbuch nichts mehr (ADR 0119). Kategorisierte SyncTransactions aus `categorization` gehen seit banking-import-h71zn nicht mehr nach YNAB.
- **Conformist zu:** YNAB-API (Datenmodell, Dedup, Cleared-/Transfer-Semantik), bis ynab-sync-h9s8f (ADR 0119).
- **Shared kernel:** historisch: die ImportId teilte sich der Context bis banking-import-h71zn konzeptionell mit `banking-import`s Duplikat-Erkennung; seitdem geht sie nicht mehr nach YNAB.
- Voller Kontext-Überblick: `../../context-map.md`.

## Szenarien und Tests

- **Bug-Tasks:** mindestens ein „kaputt“- und ein „intakt“-Szenario als Akzeptanzkriterium (GIVEN/WHEN/THEN). Der Regressionstest zum kaputt-Szenario ist vor dem Fix rot.
- **Fachliches Verhalten** (Zustandswechsel, Grenzen, Berechtigungen, was an den Client geht) steht in den ACs als Szenario; jedes Szenario hat einen Test. Einfache Fakten-ACs (Datei existiert, Zahl im Outcome) brauchen keins.
- **Maßstab für Tests:** `.claude/rules/test-doctrine.md` (Heimat-Ebene, Pflichtliste, kein Test für Tautologien).

## Test command

`./verify.sh` im Repo-Wurzelverzeichnis. Läuft dotnet build, Expecto über die Tests.dll, npm run build, guard:classes, guard:tokens und test:scripts; grün nur bei der Schlusszeile `VERIFY: PASS` und Exit 0. Bei `VERIFY: FAIL` stehen die roten Schritte und die Namen der roten Tests am Ende der Ausgabe.

## Open questions
- **Spiegel-Mechanik** — *gelöst (ADR 0014, ynab-czk34; umgesetzt in ledger-m8r2v), entfernt mit ledger-wy10y (ADR 0119):*
  Delta-Sync über `server_knowledge` auf dem budgetweiten Transaktions-Endpoint, Konten je
  Lauf vollständig statt als Delta (ADR 0018), 429 brach den Lauf ab.
- **Transfer-Payee Modell** — *gelöst (ADR 0006, ynab-001):* Transfer-Zeile speichert das
  Ziel-Konto, `payee_id` erst beim Push aufgelöst (bis ledger-cmd1j).
- **Split UI** — *gelöst (ynab-002):* Die Review-UI steht, das Push-Fundament (ynab-001) ist mit ledger-cmd1j entfallen. Das
  Split-Form-Sheet bietet einen Ein-Tipp-Cashback-Shortcut (Transfer + Kategorie-„Rest"-Zeile,
  nur der Transfer-Betrag wird getippt) und einen generischen N-Zeilen-Editor; Validierung/
  Rest-Vorschau über die geteilten Domain-Helper (`mkSplits`/`splitRemainder`). Sheet-Stacking
  nach ADR 0005 §4 (Picker als `.layer-2` über dem Form-Sheet).
- ~~Rate-Limit-Handling bei größeren Batches (YNAB ~200 req/h)?~~ Gegenstandslos seit ynab-sync-h9s8f (ADR 0119).
