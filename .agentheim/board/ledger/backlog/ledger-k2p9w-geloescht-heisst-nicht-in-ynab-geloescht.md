---
id: ledger-k2p9w
title: "„Gelöscht“ nach Ursache benennen: Grund der Löschung im Zustand, je Ursache eigenes Wort in Marke, Sperrtext und Detailleiste, neutral statt rot, „in YNAB gelöscht“ nur bis zum Umschalten"
status: backlog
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
