# ynab-sync

## Purpose
Vermittelt in **beide Richtungen** zwischen Kassenbuch (`ledger`) und YNAB (seit ADR 0012,
2026-09-06). **Push:** kategorisierte Transaktionen und BB-geführte Entscheidungen nach
YNAB, mit Respekt vor YNABs eigenem Import-ID-Dedup. **Spiegel:** YNABs Zustand (Konten,
Buchungen, Änderungen) laufend ins Kassenbuch holen, damit es vollständig bleibt, solange
YNAB Eingabeort ist. Stellt außerdem YNAB-Strukturen (Budgets/Accounts/Categories/Payees)
zum Auswählen bereit. Die Spiegel-*Mechanik* (Delta, Intervall, Rate-Limit) lebt hier; das
Spiegel-*Ergebnis* und die Abweichung gehören dem `ledger`.

## Classification
**core** — ohne sauberen, dedup-sicheren Push wäre das Tool wertlos. Zugleich
**Conformist** gegenüber der YNAB-API: BB ordnet sich YNABs Datenmodell unter.

## Actors
- **Roman** — stößt den Push an, wählt Ziel-Budget/Account.
- **YNAB** — externes Upstream/Downstream-System (über Personal Access Token).

## Ubiquitous language
- **ImportId** — BBs Dedup-Schlüssel, aus der TransactionId erzeugt (fester Prefix); YNAB
  nutzt ihn, um wiederholte Importe derselben Buchung zu erkennen. Die **Brücke** zwischen
  BBs Vor-Import-Dedup (`banking-import`) und YNABs eigenem Dedup.
- **YnabImportStatus** — Ergebnis des Push-Versuchs: `NotAttempted | YnabImported |
  RejectedByYnab`. Streng zu trennen vom `DuplicateStatus` (Vor-Import) im banking-import.
- **YnabRejectionReason** — warum YNAB ablehnte: `DuplicateImportId | UnknownRejection`.
- **YnabTransaction** — die an YNAB gesendete/gespiegelte Buchung (Amount als Integer-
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
  Fall `Uncategorized` — er entsteht ausschließlich beim Lesen aus YNAB (Spiegel), BBs
  eigener Split-Editor erzeugt ihn nie. Die Transfer-Zeile speichert das **Ziel-Konto**,
  nicht eine Payee-Id (ADR 0006, ergänzt durch ADR 0019).
- **Transfer-Zeile** — eine `ToTransfer`-Split-Zeile: eine Konto-Verschiebung (z.B.
  Barabhebung) ohne Budget-Wirkung. Beim Push als Subtransaction mit `payee_id`
  serialisiert, **ohne** `category_id`-Key (YNAB-Conformist).
- **Cashback-Split** — der häufigste Fall (~80%): eine Buchung in 1 Kategorie-Zeile
  (echter Einkauf) + 1 Transfer-Zeile (Barabhebung, nimmt den Rest auf). Gebaut über
  **`buildCashbackSplit`** (`splitRemainder` berechnet den Rest), validiert durch `mkSplits`.
- **Payee / PayeeOverride** — der an YNAB gemeldete Zahlungsempfänger; optional überschrieben.
- **Transfer-Payee** — YNABs auto-erzeugte "Transfer : <Konto>"-Payee. Ein Transfer wird
  bei YNAB **ausschließlich** über deren `payee_id` kodiert (kein `transfer_account_id`).
  BB spiegelt Payees nicht; die `YnabAccountId → payee_id`-Auflösung passiert **beim Push**
  (einmal pro Batch via `GET /payees`, Join auf `TransferAccountId`). Fehlt die
  Transfer-Payee fürs Ziel-Konto, wird die Transaktion `RejectedByYnab (UnknownRejection)`
  und aus dem Request-Body ausgeschlossen (ADR 0006). *Für Split-Transfer-Zeilen
  implementiert (Push-Fundament, ynab-001); Review-UI offen (ynab-002).*
- **YnabBudget / YnabAccount / YnabCategory / YnabPayee** — gespiegelte YNAB-Strukturen
  zur Auswahl. `YnabAccount` trägt `OnBudget`/`Closed` (aus YNABs `on_budget`/`closed`),
  damit der Transfer-Ziel-Picker auf **offene On-Budget-Konten** filtern kann.
- **Transfer-Ziel-Filter** — die Auswahl für eine `ToTransfer`-Split-Zeile bietet nur
  **offene On-Budget-Konten** (`openOnBudgetAccounts` in `src/Shared/Domain.fs`). Reine
  Scope-Begrenzung (Roman, ynab-002): jedes YNAB-Konto trägt eh eine auto-erzeugte
  Transfer-Payee, der Filter schließt nichts technisch Notwendiges aus; die Push-Zeit-
  Auflösung (ADR 0006) bleibt der Backstop. Default-Transfer-Ziel des Cashback-Shortcuts
  ist das konfigurierte **Quick-Add-Konto** (`ynab_quickadd_account_id`, ADR 0004),
  im Picker überschreibbar.
- **ManualTransaction (Quick Add)** — manuell erfasste Buchung (z.B. Bar-Ausgabe), direkt
  und synchron nach YNAB gepusht. Bewusst **ohne ImportId** (kollidiert nie mit dem
  Import-Dedup) und auf das eigene **Quick-Add-Konto** statt des Bank-Import-Kontos
  (ADR 0004). Payee optional. Scope-Herkunft: ADR 0003 (Phase-0-Experiment).
- **Quick-Add-Konto** — konfigurierbares Ziel-Konto für manuelle Einträge
  (`ynab_quickadd_account_id`), strikt getrennt vom Standard-/Import-Konto.
- **Quick-Add-Vorlage (Template)** — eine wiederverwendbare, aus den jüngsten Buchungen
  des Quick-Add-Kontos destillierte Vorlage (`QuickAddTemplate`, `src/Shared/Domain.fs`).
  Dedup-Schlüssel **Payee + Betrag + Kategorie**: wiederkehrende Bar-Buchungen kollabieren
  zu *einer* Vorlage; bis zu 5 verschiedene erscheinen (most-recent-first). Trägt **kein
  Datum** — eine vorausgefüllte Vorlage ist immer auf *heute* datiert, nie auf das
  Original-Datum. Nur *kategorisierte* Buchungen werden Vorlagen (schließt Transfers/Splits
  aus). Quelle ist der bestehende `getAccountTransactions`-Read (kein neuer YNAB-Pfad);
  die Dedup/Projektion ist pur (`recentQuickAddTemplates`). Tippen füllt das
  Quick-Add-Formular vor — gebucht wird nichts automatisch (ynab-t4n8p).
- **Beobachtung (`YnabObservation`)** — der Contract, den `ynab-sync` an das Kassenbuch
  abgibt (ADR 0014): eine gesehene YNAB-Buchung als reine Daten — YNAB-Transaction-Id,
  Konto, ImportId, Datum, Betrag, Payee-Name, Memo, Kategorie **mit Namen**, Split-Zeilen,
  Cleared, `transfer_account_id`, `transfer_transaction_id` und `deleted`. Kein
  Ereignis-Vokabular: ob eine Beobachtung eine Änderung ist, entscheidet der `ledger`.
  Typen und Decoder in `src/Server/YnabObservations.fs`.
- **server_knowledge** — YNABs Delta-Marke. Der Spiegel schickt sie als
  `last_knowledge_of_server` mit (`getTransactionsDelta`) und merkt sich die Marke der
  Antwort je Budget; ohne Marke ist es die Erstbefüllung (Vollabruf). Ein Lauf kostet zwei
  Requests. Die bestehenden `since_date`-Abrufe (Duplikat-Erkennung, Quick-Add-Vorlagen)
  bleiben davon unberührt.
- **Unkategorisierte Split-Zeile** — eine Subtransaction ohne `category_id` und ohne
  `transfer_account_id`. Beim Lesen kommt sie als `SplitTarget.Uncategorized` an und zählt
  beim Betrag voll mit; beim Push wird sie als Subtransaction mit `amount` (und `memo`)
  ohne `category_id` und ohne `payee_id` serialisiert. BBs eigener Split-Editor erzeugt sie
  nie — der Arm ist defensiv (ADR 0019, ergänzt ADR 0006).
- **Transfer-Payee im Lesepfad** — YNAB nennt die Payee einer Übertrags-Zeile
  "Transfer : <Konto>". Der Spiegel schneidet das Präfix ab, damit die Transfer-Split-Zeile
  den **Kontonamen** trägt, wie `SplitTarget.ToTransfer` ihn verlangt.
- **Ladefehler** (ynab-sync-k3vq8, seit banking-import-d0fey nur Quick Add): Scheitert das Laden der Quick-Add-Kategorien, erscheint der Fehlertext als Toast, nur auf der Seite Quick Add und nicht, solange derselbe Text noch sichtbar ist (`shouldShowLoadFailure`). Die Kategorien laden auch im Hintergrund auf anderen Seiten, dort bleibt ihr Fehler still. Das Split-Sheet im Import, die Konten im Import und die wartende Barabhebungs-Zeile sind mit dem Sync-Ablauf entfallen (ADR 0093).
- **Gegenbuchung beim Übertrags-Push** (ledger-g6x1m, ADR 0113, ADR 0112 Punkt 5): ein PUT oder POST mit Übertrags-Payee geht nur für die Seite hinaus, an der Roman in BB handelt; die andere Seite legt YNAB selbst an (Gegenbetrag, Datum und Memo der Quelle, Payee „Transfer : <Konto>“, `uncleared`, `approved`, ohne Flag und ohne `import_id`, Probelauf ledger-q5p0v). BB hat sie im Kassenbuch schon angelegt und pusht sie nie; der Spiegel verknüpft YNABs Gegenbuchung über `transfer_transaction_id` mit ihr (Stufe „Gegenbuchung aus BB“ im `ledger`). Ein Zielwechsel per PUT verschiebt die andere Seite in YNAB mit derselben Id ins neue Konto, Aufheben (PUT mit `category_id`) und DELETE nehmen sie mit; BB schickt an die andere Seite keinen zweiten Aufruf (YNAB antwortet 404). Ein Memo-PUT an einer Seite ändert in YNAB beide Seiten.
- **Ohne YNAB (Schalter)** (ynab-sync-t62zr, ynab-sync-f21nv, Etappe 4 Punkt 7, ADR 0112 Nachtrag 2026-12-11): die Einstellung `without_ynab_since` (Zeitpunkt des Umschaltens in UTC, Zustand nach ADR 0083) in `settings`; jeder Wert, der nicht leer ist, gilt als gesetzt, und nichts setzt sie zurück. Sie ist der dritte Wert der einen Entscheidung **YNAB-Ziel** (`YnabTarget.explain`, mit Grund, gelesen über `YnabTarget.resolveWith` und `YnabTarget.readWith`): ist sie gesetzt, gibt es kein Ziel, egal was in Token und Budget steht. Gesetzt wird sie nur über **Umschalten auf „ohne YNAB“** (`leaveYnab`); in der Produktion ist sie gesetzt, sobald Roman dort bestätigt hat. Gesetzt, ruft keine Stelle YNAB: der Spiegel (`Ledger.CommandHandlers.mirrorYnabBudgetWith`) startet keinen Lauf und meldet „BB läuft ohne YNAB.“ ohne Lauf-Status, „Erneut senden“ (`Api.retryPushToYnabWith`) antwortet mit demselben Satz ohne Push und Spiegel, Budget-Liste und Budget-Details der Einstellungen (`Api.withYnabToken`) und „Verbindung testen“ (`Api.testYnabConnectionWith`) antworten mit dem Satz, „Token speichern“ (`Api.saveYnabTokenWith`) antwortet mit dem Satz ohne YNAB-Aufruf und speichert nichts, die Übernahme im Hintergrund, die YNAB-Referenz und der Anker stehen still (`TakeoverOutcome.WithoutYnab`, keine Log-Zeile, neue Prüfung nach 6 Stunden). Budget-Seite, Kategorien, Import-Ziel, Bob und die Schreibwege des Kassenbuchs lesen dasselbe Ziel und verhalten sich wie ohne YNAB-Ziel. Ohne den Schalter bleibt jede Stelle wie vorher. Der Token bleibt gespeichert und wird mit dem Schalter nur nicht mehr gelesen.
- **Umschalten auf „ohne YNAB“** (ynab-sync-f21nv, Etappe 4 Punkt 7, Teil 2, ADR 0112 Nachtrag 2026-12-11): der Knopf „Ohne YNAB weiter“ unten in der Karte „YNAB Verbindung“ der Einstellungen im Lesemodus (`Button.Danger`, wie „Bank trennen“), mit der Rückfrage „Ohne YNAB weiter?“ im Fluss der Karte (`BottomSheet.confirmDanger`, wie „Bank trennen?“ der Karte Comdirect); Bestätigen schließt sie, und der Knopf trägt den Lauf. Endpoint `SettingsApi.leaveYnab` mit dem Schalter „mit letztem Abgleich“ (`Api.leaveYnabApiWith`, Ablauf in `LeaveYnab.leaveYnabWith` unter der eigenen Sperre `LeaveYnabGuard`: zwei gleichzeitige Aufrufe ergeben einen Lauf). Läuft BB schon ohne YNAB, ändert sich nichts, und das Ergebnis (`LeaveYnabResult`) ist `AlreadyWithoutYnab` mit dem ersten Zeitpunkt, nach einem Umschalten `SwitchedToWithoutYnab` mit Zeitpunkt und den aktiv gebliebenen. Sonst geht mit letztem Abgleich zuerst ein Spiegel-Lauf über `mirrorYnabBudget`, den Weg von „Jetzt spiegeln“. Scheitert er (Fehler `LeaveYnabError.LastMirrorFailed`), ist nichts geändert, die Karte zeigt rot „Letzter Abgleich mit YNAB gescheitert, nicht umgeschaltet: <Grund>“, und der Knopf heißt „Ohne letzten Abgleich umschalten“ mit der Rückfrage „Ohne letzten Abgleich umschalten?“ (Knopf „Umschalten“); dieser Lauf geht ohne Spiegel und deaktiviert nach dem letzten gelungenen Spiegel-Lauf. Scheitert etwas anderes (`NotSwitched`: Liste nicht lesbar, Schreiben gescheitert), steht der Grund rot in der Karte, und der Knopf bleibt „Ohne YNAB weiter“. Geht die Antwort verloren, steht gelb „Die Antwort des Servers fehlt. Lade die Seite neu, um zu sehen, ob umgeschaltet ist.“, der Knopf bleibt, und die Einstellungen werden still neu gelesen. Während des Laufs sind „Bearbeiten“ und „Verbindung testen“ der Karte gesperrt. Dann prüft BB unter der Sperre der Kategorie-Befehle jede in YNAB ausgeblendete Kategorie und Gruppe der Kategorienliste, die in BB noch aktiv ist (ohne in YNAB gelöschte, ohne die interne Gruppe und „Credit Card Payments“, `Categories.leaveYnabInListWith`), mit den Prüfungen der Seite Kategorien. Lehnt die Prüfung ab (Geld, kein Stand des laufenden Monats, künftige Monate nicht lesbar), bleibt sie aktiv und steht mit Name und Grund im Ergebnis (`StayedActive`). In einer Transaktion unter der Schreib-Sperre des Spiegels deaktiviert BB danach die übrigen, setzt YNABs Merkmal „ausgeblendet“ in der Kategorienliste überall auf 0 und `without_ynab_since` auf den Zeitpunkt; scheitert ein Schreiben, ist nichts davon geschrieben. Weil der Spiegel dann nicht mehr läuft und ein schon laufender Spiegel-Lauf vor seinem Schreiben in die Kategorienliste in derselben Transaktion `without_ynab_since` prüft und dann nichts schreibt (`CategoryList.upsertUnlessWithoutYnabOn`), schreibt niemand das Merkmal wieder: Seite Kategorien, Picker, Budget-Seite und Bob filtern nach ihm nichts mehr, die ausgeblendeten Kategorien stehen dort als in BB deaktiviert oder, mit Geld, als aktiv. Danach steht dort die Karte „Konten“ (**Oberfläche ohne YNAB**, ynab-sync-hvgyk) und zeigt als Status (`role="status"`) „Ohne YNAB seit <Tag>“ (Berliner Kalender, direkt nach dem Umschalten aus dem Ergebnis, sonst aus `AppSettingsView.WithoutYnabSince`) ohne Knopf und direkt nach dem Umschalten „Aktiv geblieben:“ mit je einer Zeile „<Name>: <Grund>“; die Einstellungen werden still neu gelesen, die Seite übernimmt davon nur `WithoutYnabSince`. Einen Rückweg gibt es nicht.
- **Oberfläche ohne YNAB** (ynab-sync-hvgyk, Etappe 4 Punkt 7, ADR 0106): Der Client liest „ohne YNAB“ aus den Einstellungen, die der Root ohnehin lädt (`Settings.Types.withoutYnabOf` auf `AppSettingsView.WithoutYnabSince`), und gibt den Wert nach jeder Nachricht der Einstellungen an Kassenbuch und Budget weiter (Feld `WithoutYnab` in beiden Modellen, `State.withWithoutYnabFromSettings`); die Abruf-Karte bekommt ihn in der View, die Übersicht über das Kassenbuch („Neue Buchung“). Solange die Einstellungen laden, fehlen oder nicht lesbar sind, gilt „mit YNAB“. Mit gesetztem Schalter: In den Einstellungen steht statt „YNAB Verbindung“ die Karte „Konten“ (`topCardOf`) mit den Auswahlfeldern „Konto für den Import“ und „Konto für Neue Buchung“, die beim Ändern speichern (die Konten kommen aus dem Kassenbuch über `getBudgetAccounts`, gespeichert wird weiter die YNAB-Konto-Id), und „Ohne YNAB seit <Tag>“; Token, Budget, „Bearbeiten“, „Verbindung testen“ und der Link zu YNAB fehlen. Die Karte ING nennt das Zielkonto „Konto“ (`ingTargetWords`) und unter den Konten nur „Buchungen vor dem Stichtag holt BB nicht.“, die Karte Lena „Die Flag-Farbe für „Lena fragen““. Im Kassenbuch fehlt „Jetzt spiegeln“ (`headerActionsFor`), ein alter Spiegel-Stand startet keinen Lauf im Hintergrund, und die Kopfzeile nennt keinen Spiegel-Stand; das Sheet „Betrag“ sagt nur „Bei einer importierten Buchung bleibt die Bank-Referenz erhalten.“, der Toast nach dem Verwerfen außerhalb des Durchgehens „Verworfen“, und ein offener Ersatz heißt im Detail und in den Ablehnungen des Servers „Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht.“ (`replacementPendingReasonFor`, der Server liest den Schalter je Befehl). Die Abruf-Karte sagt „1 unsicheres wartet auf dich“ ohne „nach YNAB“. Im Budget fehlen Menüpunkt und Dialog „Targets nach YNAB schreiben“, „Targets anwenden“ zeigt beim Schreiben „Wird angewendet ...“, ein Monat ohne sichtbare Kategorie „Für diesen Monat gibt es keine sichtbaren Kategorien.“; die Historie nennt im Leertext keine Änderungen aus YNAB und zeigt die Filter „In YNAB zugewiesen“ und „Aus YNAB übernommen“ nur, wenn die geladene Historie Einträge dieser Art hat (`runFiltersFor`); das Kategorien-Formular zeigt keine Hinweise zur Übertragung nach YNAB, die Schalter „Aktiv“ enden ohne „Nur in BB, YNAB bleibt unverändert.“, unter einer deaktivierten Zeile steht kein Satz. Ohne YNAB-Ziel (in der Produktion nach dem Umschalten) sagt der Server bei einem Betrag neben dem Raster „Der Betrag für <Kategorie> hat mehr als zwei Nachkommastellen, deshalb wird nichts verschoben.“ (oder „geändert“, `Domain.offGridText`) und bei „Neue Buchung“ auf einem Konto nur in BB „Auf einem Konto, das nur in BB steht, erfasst BB noch nicht.“ (`bookingAccountBbOwnedText`); die ING-Validierung nennt mit gesetztem Schalter „Konto“ statt „YNAB-Konto“ und ohne Kassenbuch-Konto „zum Konto gibt es kein Kassenbuch-Konto.“ ohne den Hinweis auf „Jetzt spiegeln“. Immer, auch mit YNAB, heißen die Sätze zu fehlendem oder ungültigem Import- und Quick-Add-Konto „… in den Einstellungen …“ ohne „unter YNAB“, und `NoBbMonthText` endet mit „Es gibt keinen Anker vor ihm.“. Was nur vor dem Umschalten entstehen konnte (Fehlschläge beim Zurückschreiben, „noch nicht in YNAB“, Herkunft aus YNAB in Historien), bleibt stehen. Ohne den Schalter bleiben alle Texte und Knöpfe wie vorher.

## Aggregates
- **YnabTransaction** — Invariante: gültige ImportId; bei Splits Summe == Amount und ≥2 Teile.
- **YnabImportBatch** (implizit) — ein Push-Vorgang; trackt pro Transaktion den YnabImportStatus.

## Key events
- *TransactionImportedToYnab* — Push erfolgreich.
- *YnabImportRejected* — YNAB lehnte ab (mit YnabRejectionReason).

## Key commands
- *PushToYnab* (Batch kategorisierter SyncTransactions).
- *RefreshYnabStructures* (Budgets/Accounts/Categories/Payees laden).
- *AddManualTransaction* (Quick Add: einzelne manuelle Buchung aufs Quick-Add-Konto).
- *MirrorYnabBudget* (Spiegel-Lauf: Konten- und Transaktions-Abruf, Beobachtungen ans
  Kassenbuch; in v1 manuell ausgelöst).
- *LeaveYnab* (`SettingsApi.leaveYnab`, ynab-sync-f21nv): Umschalten auf „ohne YNAB“, mit oder ohne letzten Spiegel-Lauf (siehe **Umschalten auf „ohne YNAB“**).

## Relationships with other contexts
- **Downstream of:** `ledger` für den Push (ADR 0021): gepusht wird, was vorher ins
  Kassenbuch geschrieben wurde. Die kategorisierten SyncTransactions kommen weiter aus
  `categorization`.
- **Conformist zu:** YNAB-API (Datenmodell, Dedup, Cleared-/Transfer-Semantik).
- **Shared kernel:** ImportId teilt sich der Context konzeptionell mit `banking-import`s
  Duplikat-Erkennung.
- Voller Kontext-Überblick: `../../context-map.md`.

## Szenarien und Tests

- **Bug-Tasks:** mindestens ein „kaputt“- und ein „intakt“-Szenario als Akzeptanzkriterium (GIVEN/WHEN/THEN). Der Regressionstest zum kaputt-Szenario ist vor dem Fix rot.
- **Fachliches Verhalten** (Zustandswechsel, Grenzen, Berechtigungen, was an den Client geht) steht in den ACs als Szenario; jedes Szenario hat einen Test. Einfache Fakten-ACs (Datei existiert, Zahl im Outcome) brauchen keins.
- **Maßstab für Tests:** `.claude/rules/test-doctrine.md` (Heimat-Ebene, Pflichtliste, kein Test für Tautologien).

## Test command

`./verify.sh` im Repo-Wurzelverzeichnis. Läuft dotnet build, Expecto über die Tests.dll, npm run build, guard:classes, guard:tokens und test:scripts; grün nur bei der Schlusszeile `VERIFY: PASS` und Exit 0. Bei `VERIFY: FAIL` stehen die roten Schritte und die Namen der roten Tests am Ende der Ausgabe.

## Open questions
- **Spiegel-Mechanik** — *gelöst (ADR 0014, ynab-czk34; umgesetzt in ledger-m8r2v):*
  Delta-Sync über `server_knowledge` auf dem budgetweiten Transaktions-Endpoint, Konten je
  Lauf vollständig statt als Delta (ADR 0018), 429 bricht den Lauf ab. Ausgelöst wird in v1
  nur manuell; das Frische-Kriterium (Seitenaufruf/Vordergrund, nach jedem Push) ist
  Folge-Task.
- **Transfer-Payee Modell** — *gelöst (ADR 0006, ynab-001):* Transfer-Zeile speichert das
  Ziel-Konto, `payee_id` erst beim Push aufgelöst.
- **Split UI** — *gelöst (ynab-002):* Push-Fundament (ynab-001) + Review-UI stehen. Das
  Split-Form-Sheet bietet einen Ein-Tipp-Cashback-Shortcut (Transfer + Kategorie-„Rest"-Zeile,
  nur der Transfer-Betrag wird getippt) und einen generischen N-Zeilen-Editor; Validierung/
  Rest-Vorschau über die geteilten Domain-Helper (`mkSplits`/`splitRemainder`). Sheet-Stacking
  nach ADR 0005 §4 (Picker als `.layer-2` über dem Form-Sheet).
- Rate-Limit-Handling bei größeren Batches (YNAB ~200 req/h)?
