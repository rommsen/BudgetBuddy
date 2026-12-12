---
id: ledger-k2p9w
title: "„Gelöscht“ nach Ursache benennen: Grund der Löschung im Zustand, je Ursache eigenes Wort in Marke, Sperrtext und Detailleiste, neutral statt rot, „in YNAB gelöscht“ nur bis zum Umschalten"
status: done
type: refactor
context: ledger
created: 2026-12-10
completed:
depends_on: []
blocks: [ynab-sync-hvgyk]
tags: [server, client, shared, kassenbuch, bestandsreview, ohne-ynab, microcopy]
related_adrs: [0092, 0112, 0083, 0013, 0048]
related_research: []
prior_art: []
---

## Why
G2 aus dem Bestandsreview ledger vom 2026-12-10 (`.agentheim/knowledge/reviews/2026-12-10-ledger.md`), höchste
Schwere mittel. Ein Feld mit YNAB-Namen trägt jede Art von „zählt nicht mehr“, und die Liste zeigt dafür einen roten
Fehlertext. Für in BB gelöschte, verworfene und zusammengelegte Buchungen ist er falsch, ohne YNAB (ab dem
2. Februar 2027, Etappe 4) für jede Löschung. Als Ticket beim Backlog-Grooming 2026-12-10 (Roman).
Nimmt Kann-Sammlung ledger-k4n2s Nr. 99 ganz und Nr. 62 zum Teil mit (Entscheidung Roman, 2026-12-12).

## What
Heute setzen sieben Ursachen dasselbe `Entry.DeletedInYnab = true` (`src/Server/Ledger/Domain.fs`, `apply`):

| Ereignis | Ursache | heute aus Feldern ablesbar |
|---|---|---|
| `EntryDeletionObservedInYnab` | Spiegel hat die Löschung in YNAB gesehen | nein |
| `EntryMergedIntoOtherObservedInYnab` | in YNAB zusammengelegt | ja (`MergedIntoEntryId`) |
| `EntryDeletedInBb` | in BB gelöscht (ADR 0092) | nein (nur über das Log, `pendingDeletionIn`) |
| `EntryDiscardedInBb` | Erfassung verworfen („Rückgängig“) | nein |
| `EntryDiscardedAsDuplicateInBb` | als doppelt verworfen | ja (`isDiscardedAsDuplicate`) |
| `TransferCounterpartRemovedInBb` mit `PartnerDeleted` / `PartnerDiscarded` / `TransferCleared` | Gegenbuchung mit weggenommen | nein |

Rückgängig machen `EntryRestoredInBb`, `EntryDiscardRevokedInBb` und `TransferCounterpartRestoredInBb`.

**Entscheidungen Roman (2026-12-12):**
1. BB kennt den Grund je Ursache und zeigt das passende Wort (statt nur umzubenennen).
2. Der Spiegel-Fall heißt „in YNAB gelöscht“, bis Roman „Ohne YNAB weiter“ gedrückt hat (`without_ynab_since`
   gesetzt). Danach heißt er „gelöscht“, auch bei alten Buchungen.
3. Marke, Papierkorb und Detailleiste werden neutral für alle Ursachen (Styleguide §8: Rot nur für Fehler).
4. Kann-Zeile 99 (Sperrtexte bei zusammengelegten Buchungen) geht hier ganz auf. Von Kann-Zeile 62 nur der Teil
   „als doppelt verworfen“ als eigener Grund; der Duplikat-Zustand als eigener Typ (wartet, bestätigt, verworfen)
   bleibt in der Kann-Sammlung.

**Modell (Server):** `Entry.DeletedInYnab: bool` wird `Entry.Removal: EntryRemoval option` (Name nach Bedeutung, der
Worker darf ihn schärfen). Der DU trägt die Ursache: in BB gelöscht, verworfen, als doppelt verworfen, zusammengelegt,
in YNAB gelöscht, Gegenbuchung weggenommen mit dem `TransferCounterpartRemovalReason`. `apply` setzt ihn aus dem
jeweiligen Ereignis, die Rücknahmen setzen ihn auf `None`. Keine neue Ereignisart, keine neue Ereignis-Version
(ADR 0013: das Log bleibt). `isDiscardedAsDuplicate` liest den Grund statt `PossibleDuplicate.IsSome && DeletedInYnab`.

**Speicher:** Die Spalte `ledger_entries.deleted_in_ynab` heißt nach ihrer Bedeutung (etwa `removed`, per
`ALTER TABLE … RENAME COLUMN`), dazu eine Spalte für den Grund. Der Grund wird einmalig aus dem Log nachgetragen, nur
wenn die Spalte gerade neu angelegt wurde, nach dem Muster von `backfillTransferAccountId` (ADR 0048 Punkt 5). Die
SQL-Filter auf „zählt nicht“ (Persistence.fs, rund 20 Stellen) lesen die umbenannte Spalte. Die Kategorien
(`budget_category_list_*.deleted_in_ynab`, `CategoryList`, `Categories`) sind ein anderes Konzept und bleiben, wie sie
sind.

**Lesesicht (Shared):** `LedgerEntryView.DeletedInYnab` wird ein Grund in Shared (DU), den der Server schon
übersetzt: nach dem Umschalten liefert er für den Spiegel-Fall „gelöscht“, nie „in YNAB gelöscht“. Der Client braucht
dafür keinen Schalter. `LedgerBalanceInput.DeletedInYnab`, `BankComparisonInput.DeletedInYnab` (nur Server) und
`CategorySkipReason.SkipDeletedInYnab` heißen nach Bedeutung. Die Fixtures in `scripts/*.mjs` ziehen im selben Schritt
mit (`layout-states.mjs` 367, 917; `ledger-memo.test.mjs` 44; `ledger-review-mark.test.mjs` 52, 58;
`ledger-filter-bar.mjs` 45, 74; `ledger-category-change.test.mjs` 71; `ledger-status-column.mjs` 70, 131, 132, 139).

**Wörter je Ursache** (Marke klein, Satzanfang groß):

| Grund | Marke / Wort | Server-Ablehnung |
|---|---|---|
| in BB gelöscht | gelöscht | „Die Buchung ist gelöscht“ |
| verworfen | verworfen | „Die Buchung ist verworfen“ |
| als doppelt verworfen | als doppelt verworfen | „Die Buchung ist als doppelt verworfen“ |
| zusammengelegt | zusammengelegt | „Die Buchung ist mit einer anderen zusammengelegt“ |
| in YNAB gelöscht, vor dem Umschalten | in YNAB gelöscht | „Die Buchung ist in YNAB gelöscht“ |
| in YNAB gelöscht, nach dem Umschalten | gelöscht | „Die Buchung ist gelöscht“ |
| Gegenbuchung, Partner gelöscht / verworfen | wie der Partner: gelöscht / verworfen | wie der Partner |
| Gegenbuchung, Übertrag aufgehoben | Übertrag aufgehoben | „Der Übertrag ist aufgehoben“ |

Die Sperrgründe im Client bilden „<Wort>, <Feld> lässt sich nicht ändern“, etwa „Verworfen, das Memo lässt sich nicht
ändern“ und „Zusammengelegt, die Buchung lässt sich nicht aufteilen“. Eine Funktion je Seite (Shared oder Client)
liefert das Wort, keine verstreuten Literale.

**Betroffene Stellen** (Bestandsaufnahme 2026-12-12, Zeilen auf `main` 7336f0b9):
- Server `Ledger/CommandHandlers.fs`: „Die Buchung ist in YNAB gelöscht“ in 1409, 2150, 2222, 3761, 4003, 4664, 5221,
  5307, 5445, 5499, als `SkipDeletedInYnab` 2570 und als `discardDeletedText` 3347; `amountDeletedReason` 4313 („In
  YNAB gelöscht, der Betrag …“). `entryDeleteDeletedText` 3051 („Die Buchung ist schon gelöscht“) und
  `entryRestoreNotDeletedInBbText` 4728 prüfen, ob sie zum Grund passen.
- Shared `Domain.fs`: `payeeDeletedReason` 1627.
- Client `Ledger/Types.fs`: `lenaDeletedReason` 814, `memoDeletedReason` 942, `CategoryLockedDeleted` 1228, Split 1688,
  Toast-Grund 2640.
- Client `Ledger/View.fs`: `deletedCountText` 155 („davon {k} in YNAB gelöscht“ wird „davon {k} gelöscht“, weil
  gemischt), `deletedBadge` 239, `deletedStatusIcon` 287-297 (Farbe und `aria-label`), Detailleiste 1102-1108 und
  Badge 1261.
- `Money.transactionDeleted` (DesignSystem/Money.fs 364-368): `ListRoles.primarySize` und `font-medium` statt
  `text-sm md:text-base font-semibold`.
- Styleguide-Route `src/Client/Components/Styleguide/View.fs` (710, 2956-2957, 3020, 3051, 3054, 3072, 3146): Muster und
  Beschriftungen nachziehen.

**Fehler nebenbei:** Die Detailleiste sucht den Zeitpunkt in der Historie über eine Zeile, die mit „In YNAB gelöscht“
beginnt (View.fs 1102). Nach einer Löschung in BB findet sie nichts und zeigt den Satz ohne Zeit.

**Nicht in dieser Task:** die Historie-Sätze im Detail („In YNAB gelöscht“, „In BB verworfen (Rückgängig), in YNAB
gelöscht“, QueryHandlers.fs 457, 496) und alle übrigen YNAB-Texte (ynab-sync-hvgyk); der Filter „Gelöschte zeigen“
(`IncludeDeleted`) behält Name und Text; `categoryReplacementTitle` (Types.fs 619, Split-Ersatz, anderes Konzept).

## Acceptance criteria
- [ ] `Entry` trägt statt `DeletedInYnab` den Grund der Löschung; `apply` setzt ihn für jedes Ereignis der Tabelle oben
      und nimmt ihn bei den drei Rücknahmen zurück. Ein Domänentest je Ereignis belegt den Grund.
- [ ] `isDiscardedAsDuplicate` liest den Grund; Verhalten von „Ist doppelt“, „Ist neu“ und `knownImportDecision`
      unverändert (bestehende Tests grün).
- [ ] Die Spalte heißt nach ihrer Bedeutung, der Grund steht in einer eigenen Spalte. Ein Persistenztest legt eine
      Datenbank im alten Schema mit Buchungen jeder Ursache an, startet die Migration und findet danach je Buchung den
      Grund, den das Replay ergibt (Replay gleich `ledger_entries`, wie die bestehende Migrationsprobe).
- [ ] Kein Bezeichner `DeletedInYnab` mehr im Kassenbuch (Server, Shared, Client, Tests, `scripts/`); die Kategorien
      behalten ihren. Belegt per `grep` im Outcome.
- [ ] `LedgerEntryView` liefert den Grund; vor dem Umschalten ist der Spiegel-Fall „in YNAB gelöscht“, mit gesetztem
      `without_ynab_since` „gelöscht“. Test am QueryHandler für beide Fälle.
- [ ] Jede Server-Ablehnung, die heute „Die Buchung ist in YNAB gelöscht“ oder „In YNAB gelöscht, der Betrag …“ sagt,
      nennt das Wort der Ursache nach der Tabelle, auch nach dem Umschalten. Ein Test je Satzform, für den
      Spiegel-Fall beide Schalterstände; mindestens eine Ablehnung je Ursache.
- [ ] Die Sperrgründe im Client (Flag, Memo, Kategorie, Payee, Betrag, Aufteilen) nennen das Wort der Ursache; für eine
      zusammengelegte Buchung „Zusammengelegt, …“ (Kann-Zeile 99). Client-Tests in `src/Tests`.
- [ ] Handy-Zeile: die Marke zeigt das Wort der Ursache in einer neutralen Badge-Variante aus dem DS
      (`Badge.neutralSmall` oder gleichwertig, nachgeschlagen in `standards/frontend/styleguide.md` §8, nicht
      erfunden). PC: der Papierkorb ist gedämpft statt rot, `title` und `aria-label` nennen das Wort.
- [ ] Die Detailleiste nennt das Wort neutral und den Zeitpunkt der Löschung für jede Ursache, auch nach einer Löschung
      in BB. Regressionstest, vor dem Fix rot (Test-Doktrin).
- [ ] Der Zähler über der Liste heißt „{n} Buchungen, davon {k} gelöscht“.
- [ ] `Money.transactionDeleted` nutzt `ListRoles.primarySize` und `font-medium`; der Layout-Sweep bleibt grün.
- [ ] Die Styleguide-Route zeigt die neuen Marken (mindestens gelöscht, verworfen, zusammengelegt) statt „in YNAB
      gelöscht“ als einziges Muster.
- [ ] Die Playwright-Fixtures sind nachgezogen, `npm run test:scripts` grün, `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Liste am Handy (412 px) und am PC mit je einer gelöschten, verworfenen und zusammengelegten Buchung: die Marken
      wirken ruhig und lesen sich nicht als Fehler. [human-eye]

## Notes
- Bei der Integration in der Kann-Sammlung ledger-k4n2s Zeile 99 als erledigt streichen und Zeile 62 auf den Rest
  kürzen (Duplikat-Zustand als eigener Typ).
- Fable.Remoting: das umbenannte Feld in `LedgerEntryView` bricht Fixtures und ältere Clients erst zur Laufzeit
  (CLAUDE.md). Fixtures im selben Schritt.
- Dapper: die neue Grund-Spalte ist ein Optionsfeld; `string option` ist registriert, ein anderer Optionstyp braucht
  einen eigenen `OptionHandler`.
- Woher der Server den Schalter für die Übersetzung liest: dieselbe Einstellung `without_ynab_since`, die
  `YnabTarget.resolveWith` liest (ADR 0112, Nachtrag ynab-sync-t62zr). Die Übersetzung ist eine reine Funktion mit dem
  Schalter als Parameter.
- Prüfliste nach dem Bau: Marke und Detailleiste je Ursache bei 412 px und am PC.

## Verifier note (iteration 1)

**REASONS:**
- Kriterium „Die Detailleiste nennt das Wort neutral und den Zeitpunkt der Löschung für jede Ursache, auch nach einer Löschung in BB. Regressionstest, vor dem Fix rot“: kein Test deckt den Fix in der Produktion. Der Fix liegt auf dem Server (`ReadModel.historyLinesOf` in `src/Server/Ledger/QueryHandlers.fs` faltet das Log mit `apply` und setzt `LedgerHistoryLine.Removes`, `getEntryHistory` ruft es auf). Kein Test ruft `historyLinesOf` auf oder prüft `Removes` vom Server (`grep historyLinesOf src/Tests`: 0 Treffer). Die Regressionstests in `src/Tests/LedgerDetailTests.fs` (ab 372) setzen `Removes = true` von Hand und prüfen nur `removedAtOf` im Client. Fiele `getEntryHistory` auf `List.map (ReadModel.toHistoryLine false)` zurück oder markierte `historyLinesOf` das falsche Ereignis, blieben alle Tests grün, und die Produktion zeigte die Leiste für jede Ursache ohne Zeit. „Für jede Ursache“ (in BB gelöscht, verworfen, als doppelt verworfen, zusammengelegt, vom Spiegel gesehen, Gegenbuchung weggenommen, dazu „spätere Lösch-Beobachtung des Spiegels verschiebt den Zeitpunkt nicht“ und „Wiederherstellen, dann neu löschen“) hat keinen Server-Test.
- Klein, für sich nicht blockierend: `src/Server/Ledger/CommandHandlers.fs` 2571-2572 in `categoryNotChangeable` hat denselben Zweig zweimal (`if not (List.isEmpty entry.Splits) then Some SkipSplit` und `elif not (List.isEmpty entry.Splits) then Some SkipSplit`). Der zweite läuft nie.
- Vorher geprüft (für den nächsten Worker): README-Delta-Gate mit `--hand` Exit 0 (20 Paare). `./verify.sh` bis Expecto grün (7093, 0 rot, 18 Integrationstests übersprungen), bei `npm run build` abgebrochen. Sweeps nicht gelaufen. Keine `.agentheim/`-Pfade, `DeletedInYnab` aus Shared, Client, Server/Ledger und scripts weg, Fixtures nachgezogen, Umbenennung und Nachtrag in richtiger Reihenfolge samt Migrationstest gegen das Replay.

**SUGGESTED_FIX:** Server-Test für `ReadModel.historyLinesOf` (oder `getEntryHistory` gegen die In-Memory-DB): je Ursache der Tabelle hat genau das Ereignis, das die Buchung wegnimmt, `Removes = true`; eine spätere `EntryDeletionObservedInYnab` nach Löschen oder Verwerfen in BB ist nicht markiert; nach Wiederherstellen und neuem Löschen ist das neuere Ereignis markiert. Den doppelten `SkipSplit`-Zweig in `categoryNotChangeable` bereinigen.

**ITERATION_HINT:** likely-fixable

## Outcome

Eine Buchung, die nicht mehr zählt, trägt jetzt den Grund statt eines Merkmals mit YNAB-Namen, und jede Stelle nennt das Wort der Ursache.

- Modell: `Entry.Removal: EntryRemoval option` (`DeletedInBb`, `DiscardedInBb`, `DiscardedAsDuplicateInBb`, `MergedIntoOtherInYnab`, `DeletionObservedInYnab`, `CounterpartRemovedInBb of TransferCounterpartRemovalReason`) in `src/Server/Ledger/Domain.fs`. `apply` setzt ihn je Ereignis, die drei Rücknahmen setzen `None`, eine spätere Lösch-Beobachtung des Spiegels lässt einen gesetzten Grund stehen. `isDiscardedAsDuplicate` liest den Grund. Keine neue Ereignisart, keine neue Version. `removalShown withoutYnab` übersetzt in `Shared.Domain.EntryRemovalView`, `removedRefusal` liefert den Ablehnungssatz.
- Speicher (`src/Server/Ledger/Persistence.fs`): `deleted_in_ynab` wird beim Start zu `removed` umbenannt (`RENAME COLUMN`, nur wenn die alte Spalte da ist), dazu `removal_reason TEXT NULL`; beim Anlegen dieser Spalte faltet `backfillRemovalReason` das Log mit `apply` und trägt den Grund nach (Muster `backfillTransferAccountId`). Alle SQL-Filter lesen `removed`. Die Kategorien behalten `deleted_in_ynab`/`DeletedInYnab`.
- Lesesicht: `LedgerEntryView.Removal: EntryRemovalView option`, vom Server mit dem Schalter benannt (`ReadModel.toEntryView ynabTargetActive withoutYnab …`, ebenso `withAmountLock`, `withImportIdLock`, die vier Abfragen). `Server.Api` liest den Schalter je Anfrage über `withoutYnabNow ()` (`YnabTarget.withoutYnabWith Persistence.Settings.getSetting`); der Strukturwächter `ledgerReadWirings` in `src/Tests/StructureGuardTests.fs` prüft die Verdrahtung der vier Endpoints samt Gegenbeweisen (fester Schalter, fremde Einstellungen, ohne die Hilfe). `LedgerBalanceInput.Removed`, `BankComparisonInput.Removed`, `CategorySkipReason.SkipRemoved of EntryRemovalView`.
- Ablehnungen (`src/Server/Ledger/CommandHandlers.fs`): alle Sätze „Die Buchung ist in YNAB gelöscht“ laufen über `refuseRemoved` (liest den Schalter über `Core.Settings.getSetting`), `discardDeletedText` ist entfallen, `amountDeletedReason` wird `amountRemovedReason`, `payeeDeletedReason` wird `Shared.Domain.payeeRemovedReason`. Geprüft: `entryDeleteDeletedText` („Die Buchung ist schon gelöscht“) passte nicht für verworfene oder zusammengelegte Buchungen, `deleteEntry` lehnt jetzt mit dem Wort ab; der Satz bleibt nur für die schon weggenommene Aufteilung einer Gegenbuchung (`groupRefusal`). `entryRestoreNotDeletedInBbText` passt und bleibt. Eine als doppelt verworfene Buchung lehnt weiter zuerst mit der Wartesperre ab (ADR 0093 Punkt 6), ihr Wort steht in `duplicateAlreadyDiscardedText` und im Sperrgrund des Betrags. Der Server-Grund für Aufteilen bleibt in der Satzform „Die Buchung ist <Wort>“. In `categoryNotChangeable` ist der doppelte `SkipSplit`-Zweig aus Iteration 1 entfernt (Iteration 2).
- Client: Sperrgründe über `Shared.Domain.removedLockReason` (Flag `lenaRemovedReason`, Memo `memoRemovedReason`, Kategorie `CategoryLockedRemoved`, Payee, Aufteilen), eine zusammengelegte Buchung sagt „Zusammengelegt, …“ (Kann-Zeile 99). Handy-Zeile `Badge.neutralSmall (removalWord …)` (`RowRemoved`), PC `removedStatusIcon` mit `Icons.Muted`, `Badge.Neutral`, Wort in `title` und `aria-label` (`PayeeRemoved`). Detailleiste `RemovedNotice` mit neuem Ton `Detail.NoticeNeutral` (ersetzt `NoticeRed`, der nur hier benutzt war). Zähler „{n} Buchungen, davon {k} gelöscht“. Toast des Sammelbefehls nennt jedes Wort einmal. `Money.transactionDeleted` mit `ListRoles.primarySize` und `font-medium`. Styleguide-Route: Zeile mit allen sechs Marken, Hinweisleiste neutral, Sperrgründe mit „Verworfen“ und „Zusammengelegt“.
- Fehler nebenbei: die Detailleiste suchte den Zeitpunkt über eine Zeile mit „In YNAB gelöscht“. Jetzt markiert der Server jeden Historie-Eintrag, nach dem die Buchung nicht mehr zählte (`LedgerHistoryLine.Removes`, `ReadModel.historyLinesOf`), und der Client nimmt den jüngsten (`removedAtOf`). Damit hängt der Zeitpunkt nicht mehr am Wortlaut, den ynab-sync-hvgyk ändern wird. Regressionstest „nach einer Löschung in BB nennt die Leiste den Zeitpunkt der Löschung“ in `src/Tests/LedgerDetailTests.fs`: vor dem Fix rot (erwartet 08:20, bekam 09:20 aus der späteren Spiegel-Zeile; ohne sie stand der Satz ohne Zeit), nach dem Fix grün. Die Server-Hälfte deckt seit Iteration 2 die Liste „Grund der Löschung: Historie markiert das Wegnehmen“ in `src/Tests/LedgerEntryRemovalTests.fs` gegen `getEntryHistory` mit der In-Memory-DB: je Ursache der Tabelle trägt genau das wegnehmende Ereignis `Removes`, eine lebende Buchung keins, eine spätere `EntryDeletionObservedInYnab` nach Löschen oder Verwerfen in BB ist nicht markiert, nach Wiederherstellen und neuem Löschen sind beide Löschungen markiert (die Leiste nimmt die jüngste). Gegenprobe: `getEntryHistory` zurück auf `List.map (ReadModel.toHistoryLine false)` macht 3 der 4 Tests rot; `historyLinesOf` ohne die Bedingung „vorher zählte sie“ macht den Test zur späteren Lösch-Beobachtung rot. Beide Mutationen danach zurückgenommen.
- Tests: `src/Tests/LedgerEntryRemovalTests.fs` (Domäne je Ereignis und Rücknahme, `removalShown`, Sätze, `toEntryView` vor und nach dem Umschalten, Ablehnungen von `setEntryMemo` je Ursache und von `setEntryAmount` für den Spiegel-Fall mit beiden Schalterständen, Migration einer Datenbank im alten Schema gegen das Replay), `src/Tests/LedgerEntryRemovalClientTests.fs` (Sperrgründe, Marke, Toast). Fixtures in `scripts/*.mjs` nachgezogen (`Removal`, `Removes: false` in der Historie von `layout-states.mjs`; der Zustand „Gelöscht und zu prüfen“ trägt das längste Wort „als doppelt verworfen“).
- Gate (Iteration 2): `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7097 grün, node 464 grün). `npm run test:sweeps`: 57 grün (layout 37, fokus 4, tastatur 16).
- grep: `grep -rn DeletedInYnab src/Shared src/Client src/Server/Ledger scripts` ergibt 0 Treffer. Übrig sind nur die Kategorien: `src/Server/Budgeting/{Categories,CategoryList,QueryHandlers}.fs` und die Kategorie-Fixtures in den Tests (`BotApiTests`, `BudgetWithoutYnabTests`, `CategoryAdminTests`, `CategoryGroupLayoutTests`, `CategoryLayoutFixture`, `CategoryLayoutTests`, `CategoryListTests`, `CategoryPickerListTests`, `IncomeExpenseReportTests`, `LeaveYnabTests`, `RuleCommandHandlerTests`, zwei Kategoriezeilen in `LedgerCashBookingTests`).
- Für den Conductor: in der Kann-Sammlung ledger-k4n2s Zeile 99 als erledigt streichen, Zeile 62 auf den Rest kürzen (Duplikat-Zustand als eigener Typ). Nicht hier: Historie-Sätze im Detail und übrige YNAB-Texte (ynab-sync-hvgyk), der Schalter „gelöschte zeigen“, `categoryReplacementTitle`.
- [human-eye] für Roman: Kassenbuch bei 412 px und am PC mit je einer gelöschten, verworfenen und zusammengelegten Buchung („gelöschte zeigen“ an). Am Handy die graue Marke mit dem Wort, am PC der graue Papierkorb (Hover nennt das Wort), im Detail die graue Leiste mit Wort und Zeitpunkt. Frage: wirken die Marken ruhig genug, und liest sich keine als Fehler?
- README_DELTA: neuer Begriff **Grund der Löschung**. „Ganz nachlesen“ meldet keine Einträge. Handänderungen in der README:

- ALT: aber deren Lösch-Beobachtung setzt `DeletedInYnab` nicht
  NEU: aber deren Lösch-Beobachtung setzt `Removal` nicht
- ALT: YNAB löscht sie mit dem DELETE ebenso); die Buchung gilt dann als gelöscht (`DeletedInYnab`).
  NEU: YNAB löscht sie mit dem DELETE ebenso); die Buchung gilt dann als verworfen (`Removal = Some DiscardedInBb`).
- ALT: mit dem Stand vor dem Löschen; die Buchung gilt dann als gelöscht (`DeletedInYnab`)
  NEU: mit dem Stand vor dem Löschen; die Buchung gilt dann als gelöscht (`Removal = Some DeletedInBb`)
- ALT: `EntryDiscardedAsDuplicateInBb` setzt `DeletedInYnab` wie `EntryDiscardedInBb`:
  NEU: `EntryDiscardedAsDuplicateInBb` setzt den **Grund der Löschung** `DiscardedAsDuplicateInBb` (Marke „als doppelt verworfen“), wie `EntryDiscardedInBb` den Grund `DiscardedInBb`:
- ALT: Spalte `merged_into_entry_id`, dazu `DeletedInYnab`)
  NEU: Spalte `merged_into_entry_id`, dazu `Removal = Some MergedIntoOtherInYnab`)
- ALT: mit `LinkedToYnab = false`, `DeletedInYnab = false` und ohne Duplikat-Halt
  NEU: mit `LinkedToYnab = false`, `Removal = None` und ohne Duplikat-Halt
- ALT: Bestätigt ist eine zählende Buchung (nicht `DeletedInYnab`,
  NEU: Bestätigt ist eine zählende Buchung (nicht `Removed`,
- ALT: Die alte YNAB-Id gilt als abgelöst, ihre Lösch-Beobachtung setzt `DeletedInYnab` nicht.
  NEU: Die alte YNAB-Id gilt als abgelöst, ihre Lösch-Beobachtung setzt `Removal` nicht.
- ALT: Version 1 liest sich als `Some`). `apply` setzt `DeletedInYnab`; eine spätere
  NEU: Version 1 liest sich als `Some`). `apply` setzt den Grund `DiscardedInBb`; eine spätere
- ALT: `apply`: Löschen setzt `DeletedInYnab`, eine spätere
  NEU: `apply`: Löschen setzt den Grund `DeletedInBb`, eine spätere
- ALT: ohne neue Id setzt es nur `DeletedInYnab` zurück.
  NEU: ohne neue Id nimmt es nur den Grund zurück (`Removal = None`).
- ALT: Verwerfen setzt `DeletedInYnab` und behält die Wartemarke, Rückgängig nimmt `DeletedInYnab` zurück.
  NEU: Verwerfen setzt den Grund `DiscardedAsDuplicateInBb` und behält die Wartemarke, Rückgängig nimmt den Grund zurück.
- ALT: `apply` setzt `DeletedInYnab` und `MergedIntoEntryId`
  NEU: `apply` setzt den Grund `MergedIntoOtherInYnab` und `MergedIntoEntryId`
- ALT: `apply`: `DeletedInYnab = true` (die Seite gilt als gelöscht, eine spätere
  NEU: `apply`: `Removal = Some (CounterpartRemovedInBb Reason)` (die Seite gilt als weggenommen, eine spätere
- ALT: `apply`: `DeletedInYnab = false`, sonst nichts (Konto, Betrag,
  NEU: `apply`: `Removal = None`, sonst nichts (Konto, Betrag,
- ALT: Actor `UserInBb`. `apply` setzt `DeletedInYnab`; eine spätere
  NEU: Actor `UserInBb`. `apply` setzt den Grund `DiscardedInBb`; eine spätere
- ALT: Eine in YNAB gelöschte Buchung trägt zusätzlich das Kennzeichen *in YNAB gelöscht*: sie
  NEU: Eine Buchung, die nicht mehr zählt, trägt zusätzlich das Wort ihres **Grunds der Löschung**: sie
- ALT: `DeletedCount`, die Zahl der in YNAB gelöschten Buchungen im
  NEU: `DeletedCount`, die Zahl der gelöschten, verworfenen und zusammengelegten Buchungen im
- ALT: - `EntryDeletionObservedInYnab`: in YNAB gelöscht; die Buchung bleibt mit Flag.
  NEU: - `EntryDeletionObservedInYnab`: in YNAB gelöscht; die Buchung bleibt mit dem Grund `DeletionObservedInYnab`, ein schon gesetzter Grund bleibt.
- ALT: sagt das auch, im Stil "13 Buchungen, davon 1 in YNAB gelöscht".
  NEU: sagt das auch, im Stil "13 Buchungen, davon 1 gelöscht" (ein Wort für alle Gründe).
