# categorization

## Purpose
Ordnet geholten Transaktionen automatisch Kategorien aus BBs Kategorienliste zu (die Ids stammen aus der Zeit mit YNAB) — über eine Regel-Engine,
die im Vorbeigehen wächst — und propagiert Amazon-Order-IDs über Buchungen hinweg, um
Sammelfälle schneller entscheidbar zu machen.

## Classification
**core** — das regelbasierte Matching war BudgetBuddys direkte Antwort auf YNABs schwaches Payee-basiertes Auto-Matching und kategorisiert seit ADR 0119 allein.

## Actors
- **Roman** — kategorisiert manuell, wo keine Regel greift, und erzeugt Regeln direkt aus
  dem Zuweisungs-Dialog.
- **Regel-Engine** — wendet Regeln nach Priorität an.

## Ubiquitous language
- **Rule** — Auto-Kategorisierungs-Regel: Pattern, **PatternType**, **TargetField**,
  CategoryId, Priority, optionaler **PayeeOverride**, Enabled.
- **PatternType** — wie das Pattern matcht: `Contains | Exact | Regex`.
- **TargetField** — worauf das Pattern matcht: `Combined | Memo | Payee`.
- **Priority**: Reihenfolge der Regel-Anwendung; die erste passende Regel gewinnt. Höhere Zahl steht vorn. Bei gleicher Priority gewinnt die zuerst gespeicherte Regel (`ORDER BY priority DESC, rowid ASC`). Die Priority neuer Regeln vergibt der Server: niedrigste vorhandene minus 1, ohne Regel 0, auch 0 oder negativ (`Persistence.Rules.priorityBelow`, `NewRule` trägt keine). Eine neue Regel steht damit am Ende und wird nach allen älteren geprüft, aus „Neue Regel“ auf der Seite „Regeln“ wie aus „Regel anlegen“ an der Buchung (categorization-m47g8, Roman 2026-11-14). Die Pfeile auf der Seite „Regeln“ (`reorderRules`) und „Rückgängig“ nach dem Löschen (`restoreRule`) vergeben allen Regeln die Priority neu, von oben gezählt.
- **PayeeOverride**: überschreibt den Payee der gebuchten Buchung unabhängig von der Kategorie (bis banking-import-h71zn der an YNAB gemeldete). Eine Regeländerung (`RuleChange`) sagt mit `PayeeOverrideChange` ausdrücklich, was geschieht: behalten, setzen oder entfernen. Die Oberfläche hat dafür kein Feld mehr (categorization-n3sxw): das Formular schickt `Keep`, eine Regel mit Override behält ihn; Engine und Speicherung bleiben.
- **AutoCategorized** — TransactionStatus, wenn eine Regel automatisch gegriffen hat.
  Ohne Regel und ohne Sonderfall (**NeedsAttention**) bleibt er `Pending`.
- **Order-ID-Matching** — beim Abruf übernimmt eine neue Amazon-Buchung ohne Kategorie die Kategorie der jüngsten Kassenbuch-Buchung mit gleicher Order-ID aus den Kandidaten der Duplikatprüfung (`buildOrderIdMap` über `DuplicateCandidate`; bis banking-import-rw1j5 aus YNAB) (`OrderIdMatcher.applySuggestions`, `SuggestedByOrderId`, `OrderIdSuggestion`). Eine Kategorie-Id aus der Historie, die keine Guid ist, überspringt den Eintrag, statt den Abruf abzubrechen (categorization-hz6vj, in banking-import-d0fey). Die Weitergabe an Buchungen derselben Bestellnummer innerhalb eines Imports entfiel mit der Prüfsitzung (ADR 0093).
- **NeedsAttention** — TransactionStatus für Sammel-/Sonderfälle (Amazon, PayPal), die
  Romans Blick brauchen.
- **ExternalLink** — Label+Url, z.B. zur Amazon-Bestellung, als Entscheidungshilfe.
- **Review-Spur (`ReviewSteps`)**: die geordnete Liste von `ReviewStep`s einer
  SyncTransaction, ältester Schritt zuerst. Jeder Schritt ist ein vollständiger
  Schnappschuss (Kategorie, Splits, PayeeOverride) mit Zeitpunkt `At` und Herkunft `By`
  (`ReviewActor`: `ByRule` mit Regel-Id/-Name, `ByUser`, oder `ByOrderIdMatch` mit der
  Amazon-Order-ID). Eine Wiederholung mit unverändertem Stand erzeugt keinen neuen
  Eintrag. Trägt fest, wie eine Buchung durch Regel-Vorschlag und Romans Korrektur
  gelaufen ist, bevor die Kassenbuch-Buchung beim Buchen des Abrufs entsteht (ADR 0021); `ledger-qvt84` liest die Spur dort (`recordImportPush`) und übersetzt sie in
  `EntryCategorizedByRule`/`EntryRecategorized`-Ereignisse mit den Original-Zeitpunkten
  (categorization-gdrx8). Seit dem Abruf mit Buchen (ADR 0093) hängen zwei Schreibpfade
  einen Schritt an, beide zur Abrufzeit:
  - `RulesEngine.classifyTransactions`: `ByRule`, beim Regel-Treffer.
  - `OrderIdMatcher.applySuggestions`: `ByOrderIdMatch orderId`, Kategorie aus der
    Kassenbuch-Historie derselben Bestellung (bis banking-import-rw1j5 aus YNAB); eigener Urheber, weil weder Regel noch Roman diese
    Buchung entschieden haben.
  Romans Entscheidungen fallen danach im Kassenbuch (Ereignisse der Entscheidungs-Familie).
- **Available** — das Verfügbar einer Kategorie im laufenden Monat nach Berliner Kalender, als `Money option` (None = keine Zahl zeigen). Seit budgeting-h5n8x ist es BBs Zahl wie auf der Budget-Seite (`QueryHandlers.pickerFiguresWith`: nach dem Ankermonat aus BBs Kette ab dem Anker, bis einschließlich des Ankermonats mit dem Vortrag aus dem gespeicherten YNAB-Stand; BBs Soll, Aktivität aus dem Kassenbuch): eine in BB erfasste Buchung zählt sofort. Gibt es für den laufenden Monat weder Kette noch Stand oder sind sie nicht lesbar, tragen alle Kategorien `None`. Im Kategorie-Picker rechtsbündig und farbcodiert (grün >0 / rot <0 / neutral =0) hinter dem Namen, damit "passt diese Buchung hier rein" am Zuweisungspunkt entscheidbar ist. So frisch wie der letzte Kategorien-Load, kein Live-Refresh pro Zeile. „Inflow: Ready to Assign“ zeigt BBs Zu verteilen des Monats, dieselbe Zahl wie die Budget-Seite (ADR 0011).
- **Muster-Test**: prüft ein Muster gegen einen Text, ohne eine Regel zu speichern (`testRule`). Drei getrennte Ausgänge: passt, passt nicht, kein Urteil. Kein Urteil gibt es bei ungültigem Muster (nennt den Grund) und bei Netzfehler (eigene Meldung), beides ist nie „passt nicht“. Im Formular aus einer Buchung steht direkt unter dem Feld „Muster“ zusätzlich eine Zeile für genau diese Buchung: „Greift auf diese Buchung“ oder „Greift nicht auf diese Buchung“, mit denselben Fehlertexten; ein Fehler beim Speichern zum Muster steht an ihrer Stelle. Ist „Regel aktiv“ aus, trägt das Urteil den Zusatz „, Regel ist aus“ und „greift“ ist dann neutral statt grün; der Schalter fragt den Server nicht. Sie prüft beim Öffnen, nach jeder Änderung an Muster, Wenn oder Suchen in und nach einem Fehler bei erneutem „Regel anlegen“ an derselben Buchung (`testRuleOnEntry`); während einer Prüfung steht das letzte Urteil gedämpft, „Wird geprüft…“ nur ohne eines. Payee und Memo der Buchung gehen getrennt hinein und werden je `TargetField` gelesen wie beim Import (`RulesEngine.patternMatchesEntry` über `classify`). Eine Antwort zählt nur, solange sie zur Eingabe passt. Ohne Muster und bei einer Buchung ohne Payee und Memo entfällt die Zeile, auf der Seite „Regeln“ gibt es sie nicht. Das Feld „Muster testen“ bleibt leer, Speichern hängt nicht vom Urteil ab (categorization-enp54).
- **Seite „Regeln“**: der Ort der Regeln, eine Unterseite des Kassenbuchs (`#/ledger/rules`, der alte Pfad `#/rules` führt dorthin; categorization-eap1c, ADR 0087 Nachtrag 2026-12-24, vorher ein Tab). Der Knopf „Regeln“ im Kopf des Kassenbuchs öffnet sie, bei einem gewählten Wertpapierkonto fehlt er. Ihr Kopf trägt „Zurück“ ins Kassenbuch, den Untertitel „N Regeln, M aktiv“ und ab 768 px „+ Neue Regel“, am Handy steht der Knopf unter der Liste. Die Liste nach Priority mit Pfeilen; eine Regel öffnet am PC (ab 1024 px) im Panel, am Handy im Sheet. Felder: Name (leer heißt Muster), Wenn (`PatternType`), Suchen in (`TargetField`), Muster, Kategorie, „Regel aktiv“ (auch beim Anlegen, vorbelegt an, `NewRule.Enabled`), Muster-Test. Export, Import und Neu laden gibt es nicht mehr (categorization-n3sxw).
- **Regel wiederherstellen** (`restoreRule`, `RuleRestore`): „Rückgängig“ an der Zeile „gelöscht“ legt die gelöschte Regel mit allen Feldern (auch PayeeOverride und Enabled) an ihrer alten Stelle wieder an. Einfügen und neue Priorities laufen in einer Transaktion, die Antwort ist die ganze Liste, danach leuchtet die Regel kurz. Scheitert der Aufruf, fehlt die Regel, und die Zeile wird rot mit Grund und „Erneut“ (categorization-t6j00).
- **Rückmeldung auf der Seite „Regeln“** (Regel R3, ADR 0098, categorization-t6j00): kein Toast, auf keiner Breite. Eine gelöschte Regel hinterlässt an ihrer Stelle die **Zeile „gelöscht“** (`Model.Removed`, `Feedback.removedRowIn`): „wird gelöscht …“, solange `deleteRule` läuft, dann „gelöscht“ mit „Rückgängig“, „wird wiederhergestellt …“, gescheitert rot „nicht wiederhergestellt“ mit Grund und „Erneut“. Sie trägt keine Nummer, die Regeln danach rücken auf; es gibt höchstens eine. Eine gespeicherte, angelegte oder wiederhergestellte Regel leuchtet kurz (`Model.Flashed`). Ein **Fehler an einer Regel** (`Model.Fault`: „Nicht gelöscht: …“, „Nicht gespeichert: …“, „Reihenfolge nicht gespeichert: …“) steht rot unter ihr, fehlt sie in der Liste, darüber. Zeile und Fehler verschwinden mit der **nächsten Aktion** (`isNextAction`: Regel wählen, „Neue Regel“, Pfeil, Löschen, „Regel anlegen“ aus einer Buchung, Seite verlassen), ohne Zeitlimit. Scheitert das Neuladen bei stehender Liste, steht über ihr der Hinweis „Regeln nicht neu geladen“ mit „Neu laden“, bis ein Laden klappt. An den Meldungsplatz der Seite (`ShowFeedback`) gehen nur „Regel angelegt“ mit dem Namen aus einer Buchung, „Regel nicht angelegt“ bei geschlossenem Formular und „Regel nicht wiederhergestellt“, wenn die Zeile schon weg ist.
- **Kategorie einer Regel** (budgeting-h5n8x, ADR 0111 Punkt 5): Anlegen und Ändern einer Regel schlagen den Namen der Kategorie in BBs Kategorienliste nach (Context `budgeting`, `CategoryList.selectableCategories`, `RuleCommands.categoryListSource`), ohne Token, Budget und YNAB-Aufruf. Gültig ist eine Kategorie, die ein Picker anbieten könnte: Art `Normal` oder „Inflow: Ready to Assign“, nicht in YNAB gelöscht und nicht in einer in YNAB gelöschten Gruppe; in YNAB ausgeblendete und in BB deaktivierte bleiben gültig, damit sich eine bestehende Regel weiter ändern lässt. Jede andere Id, auch „Uncategorized“, lehnt BB mit `CategoryNotFound` ab, eine nicht lesbare Liste mit `CategoryLookupFailed` "Kategorienliste nicht lesbar.". Ändern fragt die Liste nur, wenn sich die Kategorie wirklich ändert. Wiederherstellen fragt sie nie. Eine direkt in YNAB angelegte oder umbenannte Kategorie kannte die Liste bis ledger-wy10y erst nach dem nächsten Spiegel-Lauf; seitdem kennt sie sie nicht.
- **Fehler der Datenbank** (infrastructure-wk8wp): Scheitert beim Anlegen, Ändern, Löschen, Sortieren oder Wiederherstellen einer Regel das Schreiben in die Datenbank, bekommt der Client `RulesError.DatabaseError` mit dem festen Satz „BB konnte die Regeln nicht speichern. Der Grund steht im Server-Log.“ (`Rules.CommandHandlers.storageFailed`); die Ausnahme steht mit Stack als „[Regeln] <Vorgang> fehlgeschlagen: …“ im Server-Log. Bricht der Aufruf ab, steht im Client an derselben Stelle der Grund aus `Retry.failureText` („keine Verbindung zum Server“). `rulesErrorToString` gibt den Satz ohne Vorsatz aus.
- **Prüftext einer Regel** (`RulesEngine.getMatchText`, categorization-sr0zs): der Text einer Buchung, gegen den ein Muster läuft, je **TargetField** der Payee, das Memo oder beide mit einem Leerzeichen dazwischen. Mehrfacher Leerraum zählt als ein Leerzeichen, im Text wie im Muster bei `Contains` und `Exact`, am Rand fällt er weg (ein „Enthält“-Muster mit Leerzeichen am Ende trifft also auch ohne es); ein Regex-Muster bleibt, wie es ist. Abruf (Comdirect und ING), „Greift auf diese Buchung“, **Muster-Test** und Regel-Angebot (`ruleCategoryFor`) prüfen denselben Text. Die drei Prüfungen ohne Abruf lassen dafür den Zusatz `, Ref: <Reference>` am Ende des Memos weg (`DuplicateDetection.withoutReference` in `entryProbe`), den das Kassenbuch-Memo einer Comdirect-Buchung trägt und den der Abruf noch nicht kennt; ein `Ref:` weiter vorn gehört zum Text der Bank und bleibt. Grenzen: Der Abruf sieht das ganze Memo, das gespeicherte ist auf 300 Zeichen gekürzt. Buchungen von vor categorization-sr0zs tragen im Memo noch Zeilennummern der Comdirect, ein Muster in normaler Schreibweise kann dort „Greift nicht“ melden und künftige Umsätze trotzdem treffen.

## Aggregates
- **Rule** — eine Regel; Invariante: gültiges Pattern (bei Regex kompilierbar), eindeutige
  Identität, sinnvolle Priority.
- **RuleSet** (implizit) — die nach Priority geordnete Menge angewandter Regeln.

## Key events
- *TransactionCategorized* — einer Transaktion wurde eine Kategorie zugeordnet (auto/manuell).
- *RuleCreated* / *RuleUpdated* — eine Regel entstand oder änderte sich.
- *OrderIdCategorySuggested* — eine Kategorie wurde via Order-ID vorgeschlagen.

## Key commands
- *ApplyRules* auf eine Menge BankTransactions.
- *CreateRule* (oft direkt aus dem Zuweisungs-Dialog).
- *RestoreRule*: eine gelöschte Regel an ihrer Stelle wieder anlegen („Rückgängig“ auf der Seite „Regeln“).

## Relationships with other contexts
- **Downstream of:** `banking-import` — erhält geholte BankTransactions.
- **Upstream of:** `ledger` (beim Abruf mit Buchen, ADR 0021 und ADR 0093). Die
  SyncTransaction trägt ihre Review-Spur (`ReviewSteps`, categorization-gdrx8) vom Abruf bis
  zum Buchen; `recordImportPush` übersetzt sie in eine Ereignisfolge im Kassenbuch (einen Push nach YNAB gibt es seit banking-import-h71zn nicht mehr).
- Voller Kontext-Überblick: `../../context-map.md`.

## Szenarien und Tests

- **Bug-Tasks:** mindestens ein „kaputt“- und ein „intakt“-Szenario als Akzeptanzkriterium (GIVEN/WHEN/THEN). Der Regressionstest zum kaputt-Szenario ist vor dem Fix rot.
- **Fachliches Verhalten** (Zustandswechsel, Grenzen, Berechtigungen, was an den Client geht) steht in den ACs als Szenario; jedes Szenario hat einen Test. Einfache Fakten-ACs (Datei existiert, Zahl im Outcome) brauchen keins.
- **Maßstab für Tests:** `.claude/rules/test-doctrine.md` (Heimat-Ebene, Pflichtliste, kein Test für Tautologien).

## Test command

`./verify.sh` im Repo-Wurzelverzeichnis. Läuft dotnet build, Expecto über die Tests.dll, npm run build, guard:classes, guard:tokens und test:scripts; grün nur bei der Schlusszeile `VERIFY: PASS` und Exit 0. Bei `VERIFY: FAIL` stehen die roten Schritte und die Namen der roten Tests am Ende der Ausgabe.

## Open questions
- Sollen Regeln versionierbar/auditierbar sein, oder reicht das aktuelle CRUD-Modell?
- Order-ID-Matching nur Amazon, oder verallgemeinerbar auf andere Merchant-IDs?
