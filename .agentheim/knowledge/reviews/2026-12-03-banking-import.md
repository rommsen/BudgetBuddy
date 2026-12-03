# Bestandsreview banking-import, 2026-12-03

Lauf: `/architecture-review banking-import`, Stand `main` 5bc5d611. Erstes Bestandsreview des BC (24 erledigte Tasks).
Agents: review-backend (security, semantik Server), review-frontend (semantik Client), review-tests, review-design.
Code: 149 Dateien aus den Commits der erledigten Tasks (33 Server/Shared, 25 Client, 91 Tests und Skripte).
ADRs: 0002, 0003, 0012, 0040, 0063, 0071, 0075, 0077, 0083, 0086, 0087, 0093, 0098, 0102, 0103, 0105.

Befunde: hoch 3, mittel 24, niedrig 33 (60). Die drei hohen sind am Code nachgelesen und bestätigt.

## G1 Laufende Aufrufe nicht gebunden: Sheet „Abrufen“ hängt, Karte Comdirect startet eine zweite Push-TAN (hoch, 9 Befunde, banking-import)

Task: banking-import-bf3v9

Aufrufe des Sheets und der Karte Comdirect sind nicht an einen Laufzustand gebunden; Doppeltipps und späte Antworten führen zu falschen Zuständen.

- src/Client/Components/Fetch/State.fs:172 | README banking-import **Abrufen** und **Invariante verlorene Antwort** | hoch | Liest „Abrufen“ eine laufende Sitzung (zweites Gerät, Neuladen, Nachlesen), setzt `| _ ->` die Phase auf `FetchIdle` ohne weiterzulesen und das Sheet steht ohne Ende bei „Rufe ab…“; mit derselben Kette nachlesen wie `FetchRecovering`.
- src/Client/Components/Settings/View.fs:521 | standards/frontend/overview.md „Gelerntes“ und ADR 0071 | hoch | „Verbindung testen“ ist bei offener TAN und während `ComdirectConnectionValid = Loading` bedienbar, `TestComdirectConnection` (State.fs:659) hat keinen Wächter, ein zweiter Tipp entwertet die erste Push-TAN; Knopf sperren und im `update` abweisen.
- src/Client/Components/Settings/State.fs:684 | standards/frontend/overview.md „Gelerntes“ | mittel | „TAN bestätigt“ bleibt während `confirmComdirectTan` bedienbar, der zweite Aufruf schreibt einen roten Fehler neben „Verbunden“; bei `Loading` abweisen und sperren.
- src/Client/Components/Settings/State.fs:690 | .claude/rules/elmish-state.md und README **Invariante verlorene Antwort** | mittel | Eine verlorene Antwort von `confirmComdirectTan` erscheint als „Comdirect-Zugangsdaten ungültig“, obwohl die TAN gelungen sein kann; als Verbindungsabbruch mit eigenem Satz melden.
- src/Client/Components/Settings/View.fs:580 | standards/frontend/overview.md „Gelerntes“ und .claude/rules/elmish-state.md | mittel | „Zugangsdaten speichern“ (Comdirect) hat keinen Laufzustand, ein Doppeltipp speichert zweimal und trennt die Bankverbindung zweimal; `RemoteData<unit>` führen und sperren.
- src/Client/Components/Settings/State.fs:455 | Frontend-Review Punkt 3 (Antwort trägt das Ergebnis) | mittel | `ComdirectCredentialsSaved (Ok _)` nimmt die Konto-Id aus der Eingabe beim Eintreffen; die gesendeten `ComdirectSettings` in die Antwort legen.
- src/Client/Components/Settings/State.fs:490 | Frontend-Review Punkt 3 | mittel | `SyncSettingsSaved (Ok _)` setzt `DaysToFetch` aus der Eingabe beim Eintreffen, „Einstellungen speichern“ ist währenddessen nicht gesperrt; gesendeten Wert tragen und sperren.
- src/Client/Components/Settings/Types.fs:122 | .claude/rules/elmish-state.md „Verboten“ (kein Boolean für Async-Zustand) | mittel | `AutoFetchSaving: bool` als Laufzustand der Sync-Karte führen, gemeinsam mit dem Speichern der Tage.
- src/Client/Components/Settings/State.fs:442 | Frontend-Review Punkt 3 | niedrig | Ein Transportfehler beim Speichern erscheint als „Datenbankfehler beim Speichern“ (auch State.fs:129, :90); eigenen Satz für „Antwort fehlt“.

## G2 Bankeinstellungen und Sheet nicht nach DS-Muster: Sync-Karte zeigt immer „Verbunden“ (hoch, 21 Befunde, banking-import)

Task: banking-import-kqj13

Die Karten Comdirect und Sync und das Sheet folgen noch nicht dem Muster der Karte ING (Outline neben der Hauptaktion, zugängliche Felder, eine Farbe je Bedeutung, gleiche Begriffe).

- src/Client/Components/Settings/View.fs:991 | standards/frontend/styleguide.md §2 (Grün = gelungen) | hoch | `sectionHeader "Sync-Einstellungen" true` zeigt immer grün „Verbunden“, auch ohne Bank; Statusanzeige weglassen oder echten Zustand zeigen.
- src/Client/Components/Settings/View.fs:28 | styleguide.md §2 (eine Farbe, eine Bedeutung) | mittel | Ungespeichert: Wort gelb, Punkt rot (Zeile 31); beide dieselbe Rolle.
- src/Client/Components/Fetch/View.fs:23 | styleguide.md §2 und §5 Button | mittel | „Abbrechen“ (TAN) und „Später“ (Ergebnis) als `Button.Secondary` mit Fläche; `Button.Outline`.
- src/Client/Components/Settings/View.fs:632 | styleguide.md §2 und §5 Button | mittel | Bearbeiten Comdirect: „Abbrechen“ als `ghost` getrennt unter Info-Kasten; Paar Outline plus Hauptaktion wie `ingFormButtons`.
- src/Client/Components/Settings/View.fs:1081 | styleguide.md §2 und §5 Button | mittel | Sync-Einstellungen: „Abbrechen“ als `ghost` in eigener Zeile; Paar wie in der Karte ING.
- src/Client/Components/Settings/View.fs:1036 | styleguide.md §7.15 und §4 Touch-Targets | mittel | Schieberegler „Transaktionszeitraum“ am Handy nur 16 bis 20 px hoch; 48 px oder Auswahlfeld mit Stufen.
- src/Client/Components/Settings/View.fs:1026 | styleguide.md §5 Input (`groupFor`) | mittel | Label „Transaktionszeitraum“ ohne `htmlFor`, Regler ohne Id und `aria-label`; verbinden.
- src/Client/Components/Fetch/View.fs:21 | styleguide.md §5 Button / Form | niedrig | Ein einzelner Knopf („Schließen“) steht in der linken Hälfte des Rasters; volle Breite.
- src/Client/Components/Settings/View.fs:1031 | styleguide.md §4 | niedrig | Tageswert mit rohem `text-xl md:text-2xl` ohne `tabular-nums`; `Presets.monoNumber`.
- src/Client/Components/Settings/View.fs:587 | styleguide.md §5 Drift und §3 | niedrig | Blauer Hinweis „Comdirect API“ inline gebaut; DS-Baustein.
- src/Client/Components/Settings/View.fs:597 | styleguide.md §7.15 | niedrig | Link „Comdirect API“ ohne Mindesthöhe am Handy; `min-h-[48px] md:min-h-0` wie Zeile 257.
- src/Client/Components/Settings/View.fs:385 | styleguide.md §8 | niedrig | TAN-Text der Karte weicht vom Sheet ab; denselben Text über `ErrorDisplay.noticeWithLead`.
- src/Client/Components/Settings/View.fs:388 | styleguide.md §8 | niedrig | „TAN bestätigt“ (Karte) gegen „Ich habe bestätigt“ (Sheet); eine Beschriftung.
- src/Client/Components/Settings/View.fs:33 | styleguide.md §8 | niedrig | „Nicht konfiguriert“ neben „Eingerichtet“ und „Nicht eingerichtet“ (ING); einheitlich (hängt an der offenen Frage f03-nicht-eingerichtet).
- src/Client/Components/Settings/View.fs:414 | styleguide.md §8 | niedrig | „Wiederholen“ gegen „Erneut laden“ (Zeile 870); ein Wort.
- src/Client/Components/Settings/View.fs:527 | styleguide.md §2 und §5 `confirmDanger` | niedrig | „Bank trennen“ mit eigenem Rückfrage-Paar; DS-Baustein oder Variante in /styleguide.
- src/Client/Components/Settings/View.fs:659 | styleguide.md §2 (Fokusring) | niedrig | Kopf „ING Verbindung“ unterdrückt mit `focus:outline-none` jede Fokusanzeige; nur `focus:not(:focus-visible)`.
- src/Client/Components/Settings/View.fs:860 | styleguide.md §5 PageHeader „Wann nicht“ | niedrig | „Konten für den Import“ als `span` mit rohem `text-base`; Abschnittstitel über Preset (auch Zeile 805).
- src/Client/Components/Settings/View.fs:799 | styleguide.md §3 | niedrig | `min-h-[48px]` roh; `TouchTargets.minHeight`.
- src/Client/Components/Overview/Types.fs:437 | styleguide.md §8 | niedrig | Hauptknopf bei „ING-Abruf gesperrt“ heißt nur „Öffnen“; Ziel nennen.
- src/Client/Components/Styleguide/View.fs:583 | styleguide.md §5 Drift | niedrig | Galerie zeigt „Rufe ab…“ mit `sheetMessage` ohne Spinner; `sheetMessageBusy`.

## G3 Rohe Ausnahmetexte erreichen Client und Historie (mittel, 5 Befunde, banking-import)

Task: banking-import-c7y43

Der ING-Weg gibt nur feste Sätze nach außen; Comdirect, Sitzung und Einstellungen geben `ex.Message` weiter.

- src/Server/BankImport.fs:494 | CLAUDE.md Security-Fallen und README **Invariante Fehlertexte** | mittel | `failingSessionOnException` schreibt `ex.Message` in Sitzung, `sync_sessions` und Client (Zeile 498, ebenso 730 `start_sync`); festen deutschen Satz mit Typnamen, Meldung ins Server-Log.
- src/Server/Api.fs:213 | CLAUDE.md Security-Fallen und standards/backend/overview.md | mittel | `saveComdirectCredentialsWith` gibt `ex.Message` beim Schreiben verschlüsselter Zugangsdaten an den Client (ebenso `cancel_sync`, Zeile 769); fester Satz wie `IngSettings.storageFailed`.
- src/Server/Ledger/CommandHandlers.fs:1651 | README **Invariante Sitzungsende** | mittel | `WriteFailed ex.Message` geht beim Comdirect-Abruf ungefiltert in Sitzung und Client; nur Anzahl mit „Grund im Server-Log“. Schon in ledger-h7de3 (Fehlertexte in Ereignissen).
- src/Server/BankImport.fs:649 | standards/backend/overview.md Konventionen | niedrig | „Comdirect credentials not configured …“ geht englisch ins Sheet; deutscher Satz.
- src/Server/Api.fs:784 | review-backend Punkt 7 und ADR 0093 Punkt 8 | niedrig | `loadYnabTransactionsOfAccount` verwirft den `YnabError` ohne Logzeile; mit `ynabErrorText` loggen.

## G4 Invarianten der README ohne Test (mittel, 4 Befunde, banking-import)

Task: banking-import-j1jy8

Drei Sätze der README würden bei einem Bruch keinen Test rot machen.

- src/Tests/FetchRunTests.fs:401 | README **Invariante Konto-Id** | mittel | Comdirect ohne Konto-Id (None und „  “) bei eingerichteter ING: „Abrufen“ bucht die ING, Comdirect `BankSkipped NotSetUp`, keine Challenge; automatischer Abruf ebenso.
- src/Tests/BankImportTests.fs:671 | README **Invariante Konto-Id** („Fehlt sie erst nach der TAN …“) | mittel | Konto-Id fehlt nach der TAN, die ING lief ohne Problem: Comdirect trägt den Satz, Sitzung `Completed`.
- src/Tests/FetchRunTests.fs:924 | README **Sync-Sitzung** („in einer Transaktion“) | mittel | Scheitern beim Schreiben in `sync_session_banks` lässt `sync_sessions` unverändert (eigene In-Memory-DB mit Trigger).
- src/Tests/FetchRunTests.fs:312 | test-doctrine.md Punkt 4 und README **Invariante ein Lauf, alle Banken** | niedrig | `runStatusOf`: alle übersprungen ohne Sperre → `Failed noBankAskedText`; eine Bank ohne Problem, eine mit → `Completed`.

## G5 Tote Typen und tautologische Tests rund um Comdirect und Duplikate (mittel, 8 Befunde, banking-import)

Task: banking-import-kksz1

Code ohne Aufrufer und Tests, die keinen Produktionscode laufen lassen.

- src/Shared/Domain.fs:825 | .claude/rules/semantic-messaging.md und CLAUDE.md Security-Fallen | mittel | `ComdirectAuthState` mit `Authenticated of accessToken * refreshToken` hat keinen Aufrufer und liegt im Remoting-Bereich; löschen.
- src/Tests/YnabClientTests.fs:706 | test-doctrine.md Punkt 6 | mittel | Sechs Tests (706, 741, 751, 758, 789, 822) rechnen ihr Ergebnis im Test selbst; löschen, das Verhalten decken DuplicateDetectionTests.fs:520 ff. und BankImportTests.fs:1220/1234.
- src/Tests/ComdirectClientTests.fs:82 | test-doctrine.md Punkt 6 | mittel | „Can decode Challenge from JSON“ kodiert einen anonymen Record; als echten Decoder-Test umschreiben oder löschen.
- src/Tests/ComdirectClientTests.fs:97 | test-doctrine.md Punkt 6 und 19 | niedrig | `Contains "requestId"` ist schon durch `clientRequestId` erfüllt; exakter Vergleich, deutscher Name.
- src/Tests/DuplicateDetectionTests.fs:641 | test-doctrine.md Punkt 6 | niedrig | „countDuplicates counts correctly“ mit `countDuplicates` löschen; ebenso „custom date tolerance“ (489).
- src/Tests/DuplicateDetectionTests.fs:448 | test-doctrine.md Punkt 6 | niedrig | Feldkopie (448) und `List.map` auf leer (426) löschen.
- src/Shared/Domain.fs:923 | .claude/rules/semantic-messaging.md | niedrig | `SyncError.TanTimeout` erzeugt der Server nirgends; streichen oder verdrahten.
- src/Server/DuplicateDetection.fs:177 | .claude/rules/semantic-messaging.md | niedrig | `countDuplicates` ohne Aufrufer, englischer Grund in `PossibleDuplicate` (147) nie gezeigt; löschen bzw. weglassen.

## G6 Zeit und Zustand: Uhr nicht injiziert, Stand als fertiger Text, Sperre ohne Fehlerzustand (mittel, 5 Befunde, banking-import)

Kann-Sammlung banking-import (banking-import-asr13)

- src/Client/Components/Overview/Types.fs:49 | .claude/rules/elmish-state.md | mittel | `IngLoginBlock option` vermischt „nicht gelesen“, „gescheitert“ und „keine Sperre“; `RemoteData<IngLoginBlock option>`, Failure in „Zu tun“ nennen.
- src/Client/Components/Overview/Types.fs:44 | README **Abrufen** (Zeile „Import: ING … · Comdirect …“) | mittel | `ImportStand(s)` speichern den fertigen Text, der altert; Zeitpunkte je Bank und `now` führen, Text in der View bilden.
- src/Server/SyncSessionManager.fs:17 | test-doctrine.md Punkt 17 und .claude/rules/domain-purity.md | niedrig | `DateTime.UtcNow` statt `ImportPorts.Clock`; Zeit als Parameter.
- src/Server/ComdirectClient.fs:521 | test-doctrine.md Punkt 17 | niedrig | `DateTimeOffset.Now`/`UtcNow` (auch 262, 429); `now` durchreichen.
- src/Server/Persistence.fs:835 | .claude/rules/fable-pitfalls.md | niedrig | `rowToSession` parst ohne Kultur und ohne `AdjustToUniversal`; wie `latestFinishedStartedAt` (997).

## G7 Kleinkram (mittel, 8 Befunde, banking-import)

Kann-Sammlung banking-import (banking-import-asr13)

- src/Server/ComdirectClient.fs:448 | CLAUDE.md Laufzeitfallen und README **Invariante Konto-Id** | mittel | Konto-Id ungeprüft und unkodiert im URL-Pfad, `validateComdirectSettings` (Validation.fs:52) prüft sie nicht; Form prüfen und `Uri.EscapeDataString` (auch `sessionIdentifier`, 344, 391).
- src/Server/Ing/IngImport.fs:262 | ADR 0102 Punkt 7 | niedrig | `FetchRequest.AccountId = ""` für die ING; Konto-Id in `comdirectSource` ziehen.
- src/Server/Ing/IngSettings.fs:385 | .claude/rules/query-safety.md „Kein N+1“ | niedrig | `findAccountByYnabAccountId` je Konto; eine Abfrage mit `IN @Ids`.
- src/Client/Components/Settings/Types.fs:180 | .claude/rules/semantic-messaging.md | niedrig | Technische Setter `Update…Input`; nach der Handlung benennen.
- src/Client/State.fs:562 | Frontend-Review Punkt 7 | niedrig | Kommentar nennt das Kassenbuch statt des Durchgehens; nachziehen.
- src/Client/Components/BankConnectionBadge.fs:9 | README **Abrufen** (`/sync` gibt es nicht mehr) | niedrig | Kommentar nennt „SyncFlow“; auf „Einstellungen“ kürzen.
- src/Tests/DuplicateDetectionTests.fs:46 | test-doctrine.md Punkt 19 | niedrig | Rund 45 englische Testnamen; deutsch, Block „Memo With Reference“ nach YnabClientTests.fs.
- src/Tests/BankImportTests.fs:1616 | test-doctrine.md Punkt 19 | niedrig | `test`-CE neben `testCase` (auch IngImportTests.fs:224, :884); einheitlich.

## Nebenbefund des Conductors

Der BC-INDEX `.agentheim/knowledge/contexts/banking-import/INDEX.md` listet unter „ADRs scoped to this BC“ nur ADR 0105, obwohl 0071, 0093, 0102 und 0103 `scope: banking-import` tragen. Für diesen Lauf wurden sie über die Frontmatter gefunden.
