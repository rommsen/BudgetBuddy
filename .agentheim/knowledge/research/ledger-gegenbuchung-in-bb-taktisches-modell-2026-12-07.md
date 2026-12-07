---
topic: Taktisches Modell für die Gegenbuchung eines Übertrags in BB (Ereignisse, Spiegel-Stufe, Schnitt)
date: 2026-12-07
requested_by: model
related_tasks: [ledger-g6x1m, ledger-q5p0v, ledger-r8b3k, ledger-n2c7d, ledger-s2f8v]
---

# Taktisches Modell ledger-g6x1m: Gegenbuchung eines Übertrags in BB

Stand: `main` bei 23197a8c, 2026-12-07. Zeilennummern beziehen sich auf diesen Stand.
Überarbeitet nach Romans Antworten vom 2026-12-07 (Abschnitt 4), vor allem F3 = B: an der Gegenbuchung geht alles
wie an der Ursprungsbuchung, die andere Seite folgt.

## Kurzfassung

- Ein Übertrag ist ein **Paar gleichrangiger Buchungen**. Die Seite, an der Roman handelt, ist für diese Handlung die
  Ursprungsbuchung, die andere wird nachgeführt. Das gilt für Paare aus YNAB, für in BB gesetzte Paare und für eine
  Gegenbuchung, die BB angelegt hat, sobald sie mit YNAB verknüpft ist (mit YNAB-Ziel) bzw. sofort (ohne Ziel).
- Drei neue Ereignisse: `TransferCounterpartAddedInBb` (BB legt eine Gegenbuchung an), `TransferCounterpartRemovedInBb`
  (BB nimmt die andere Seite weg) und `TransferCounterpartRestoredInBb` (BB holt die mit weggenommene andere Seite beim
  Wiederherstellen zurück, Rückfrage R2). Nicht `CashExpenseAdded` mit Verweis und nicht `EntryDeletedInBb`.
- `EntryTransferTargetSetInBb` Version 2 (`CounterpartEntryId`, `TransferPayeeId` als Option), `EntryRestoredInBb`
  Version 3 (`CounterpartEntryId`). Zustandsfeld `Entry.AwaitsCounterpartLink` (wartet auf YNABs Gegenbuchung).
- Der Spiegel bekommt eine vierte Match-Stufe „Gegenbuchung aus BB“ in `resolveEntry`, keinen Nachlauf.
- Schnitt in vier Teile: Probelauf, Kern mit YNAB-Ziel (symmetrisch), Wiederherstellen beider Seiten, ohne YNAB-Ziel.
- Zwei Rückfragen, die B neu aufwirft (Abschnitt 4): R1 Ziel wechseln und Aufheben an einer Seite, deren andere Seite
  ein Bankimport ist; R2 Wiederherstellen holt die andere Seite zurück oder legt eine neue an.

---

## 1. Ist-Befund am Code

### Wie die Gegenbuchung heute entsteht

- `setEntryTransfer` (`src/Server/Ledger/CommandHandlers.fs:2642`) schreibt nur an der Buchung selbst
  `EntryTransferTargetSetInBb` (`:2682` bis `:2690`) und pusht danach den PUT mit der `transfer_payee_id`
  (`pushTransfer`, `:2555`, auf die eigene YNAB-Id, `:2583`). Ohne YNAB-Ziel lehnt er ab (`:2659`). Der Endpoint stößt
  danach keinen Spiegel an (`src/Server/Api.fs:1200` bis `:1207`).
- `apply` von `EntryTransferTargetSetInBb` setzt `TransferAccountId`, leert Kategorie, Split und `TransferEntryId`
  (`src/Server/Ledger/Domain.fs:1022` bis `:1035`). Die Gegenbuchung legt YNAB an.
- „Neue Buchung“ als Übertrag (`addLedgerBooking`, `:2771`) schreibt `CashExpenseAdded` plus
  `EntryTransferTargetSetInBb` in einem Anhängen (`:2818` bis `:2832`, Kern `addCashExpenseWith`, `:1105`), dann den
  POST mit Übertrags-Payee. Ohne Ziel abgelehnt (`:2779`).
- Der Spiegel bringt YNABs Gegenbuchung als neue Buchung: `resolveEntry` (`:422` bis `:437`) findet sie über keine der
  drei Stufen, `observe` schreibt `EntryObservedInYnab` (`Domain.fs:1676` bis `:1696`).

### Wie beide Seiten verknüpft sind

- `Entry.TransferEntryId` (`Domain.fs:251` bis `:254`, Spalte `transfer_entry_id`, `Persistence.fs:679`) und roh
  `TransferAccountId` (`Domain.fs:259`). Beide Seiten eines Paars aus YNAB tragen beides (`observe` setzt
  `TransferAccountId` aus YNAB, `Domain.fs:1690`).
- `linkTransferCounterpart` (`:465` bis `:528`, Aufruf `:851`) schreibt auf beiden Seiten
  `EntryTransferCounterpartObservedInYnab` (Actor `YnabMirror`), nur wo `TransferEntryId` noch nicht passt, in einem
  Anhängen. `apply`: `Domain.fs:736` bis `:754`.

### Wie die Gegenbuchung vom Spiegel aussieht

Alles aus YNABs Beobachtung (`Domain.fs:1678` bis `:1695`): Payee „Transfer : <Quellkonto>“, Memo, `approved`,
`cleared` und Flag, wie YNAB sie liefert (für eine per PUT oder POST erzeugte Gegenbuchung im Repo nicht belegt),
keine Kategorie, Herkunft „YNAB-Spiegel“ (Actor `YnabMirror`, `Persistence.fs:2397`), keine `import_id`,
`LinkedToYnab = true`, `PayeeBeforeTransfer = None` (`Domain.fs:608`). Sie zählt in „Zu prüfen“, weil `uncleared`
(`needsReview`, `Domain.fs:363`).

### Was heute an der Gegenseite eines Übertrags geht (Paar aus YNAB oder Spiegel-Gegenbuchung)

Jede Handlung läuft über denselben Befehl wie an der Quelle; der Push geht immer auf die **eigene YNAB-Id** der
Buchung, an der Roman handelt (`tryYnabTransactionId entryId` bzw. `currentYnabTransactionId links`). BB schreibt an
der anderen Seite nur beim Betrag etwas, sonst folgt sie über den Spiegel.

| Handlung an der Gegenseite | heute | Push | andere Seite in BB |
|---|---|---|---|
| Betrag (`setEntryAmount`, `:4963`) | erlaubt, Sperren aus `amountNotChangeableReason` mit der anderen Seite als Partner (`:3779` bis `:3799`) | Update auf die eigene Id (`pushAmount`, `:4863` bis `:4866`); YNAB zieht die andere Seite mit (Probelauf ledger-m7a9q, von beiden Seiten) | `followTransferCounterpart` schreibt `EntryAmountChangedInBb` auf die andere Seite, nur nach `AmountSent` (`:5012` bis `:5015`, `:4884` bis `:4905`) |
| Kategorie setzen, also Aufheben (`setEntryCategory`, `:2958`) | `categoryNotChangeable` gibt `SkipTransfer` (`:2427` bis `:2428`), `clearTransfer` (`:2912`) braucht `PayeeBeforeTransfer` (`:2920`); eine Gegenseite hat keine, also Ablehnung „BB kennt den Payee vor dem Übertrag nicht, bitte in YNAB ändern“ (`:2947`) | keiner | nichts |
| Ziel wechseln (`setEntryTransfer`) | erlaubt; `SkipTransfer` lässt durch (`:2656`), geprüft wird nur, dass das Ziel nicht das eigene Konto ist (`:2620` bis `:2622`) | PUT mit neuer Übertrags-Payee auf die eigene Id | BB schreibt nichts; YNAB entfernt nach allem, was bekannt ist, die bisherige andere Seite und legt im neuen Konto eine neue an; der Spiegel sieht beides. Nicht belegt (S5). |
| Löschen (`deleteEntry`, `:4146`) | erlaubt wie an jeder Buchung | DELETE auf die eigene Id (`:4191` bis `:4194`) | BB schreibt nichts; YNAB löscht die andere Seite mit (ADR 0092 Punkt 4, belegt in ADR 0058 Probelauf 5 nur für eine Seite), der Spiegel schreibt dort `EntryDeletionObservedInYnab` |
| Verwerfen (`discardCapturedBooking`, `:2860`) | nur für `CashExpenseAdded` mit `UserInBb` (`:2877`); eine Gegenseite ist nie so entstanden, also Ablehnung | | |
| Wiederherstellen (`restoreDeletedEntry`, `:4214`) | erlaubt; POST mit allen Feldern aus dem Lösch-Ereignis, bei einem Übertrag mit Übertrags-Payee (`restoreRequestOf`, `:4102` bis `:4120`) | POST, neue Id | YNAB legt eine **neue** andere Seite an; der Spiegel bringt sie als neue Buchung. Die alte andere Seite bleibt in BB gelöscht. |
| Memo, Flag (Lena), Prüfvermerk | erlaubt | auf die eigene Id | nichts; YNAB führt sie je Seite |
| Payee | gesperrt bei jedem Übertrag (`payeeNotChangeableReason`, `:4669` bis `:4673`) | | |

Folge heute schon: Ziel wechseln, Löschen oder Wiederherstellen an der Gegenseite trifft über YNAB die andere Seite,
auch wenn sie ein Bankimport ist. Ein so gelöschter Comdirect- oder ING-Import kommt beim nächsten Abruf nicht wieder:
die Duplikatprüfung sucht die `import_id` in `ledger_entry_links` ohne Rücksicht auf „gelöscht“
(`:1655` bis `:1669`), und die Verknüpfung bleibt an der gelöschten Buchung (Eindeutigkeit, `Persistence.fs:1023` bis
`:1046`).

### Was eine neue Gegenbuchung ohne Vorkehrung falsch machen würde

- `retryPushToYnab` (`:1325` bis `:1379`) pusht jede nicht verknüpfte Buchung; eine BB-Gegenbuchung, die auf den
  Spiegel wartet, legte in YNAB eine zweite Buchung und eine zweite andere Seite an.
- „Buchung nicht in YNAB“ (`Persistence.fs:1266`) und „Zu tun“ Punkt 5 listen sie mit „erneut senden“.
- Mit `CashExpenseAdded` als Entstehung käme sie zusätzlich in `loadOpenCaptures` (`Persistence.fs:2419` bis
  `:2435`), in „Rückgängig“ (`:2877`) und in `loadCapturedEntryIds` (`Persistence.fs:2302`).
- Mit `EntryDeletedInBb` als Wegnehmen ließe `restoreDeletedEntry` die mit weggenommene Seite allein wiederherstellen,
  mit Ziel per POST, und YNAB legte dazu eine zweite andere Seite an.

---

## 2. Modell

### Begriffe

- **Übertrag (Paar)**: zwei Buchungen in zwei Konten, gegenseitig über `TransferEntryId` verknüpft, Beträge
  spiegelbildlich. Beide Seiten sind gleichrangig (Roman, F3 = B).
- **Ursprungsbuchung**: die Seite, an der Roman eine Handlung ausführt. Die andere ist für diese Handlung die
  **Gegenbuchung**. Beim Setzen eines Übertrags ist es die Buchung, auf der er gesetzt wird.
- **Gegenbuchung in BB**: eine Buchung, deren erstes Ereignis `TransferCounterpartAddedInBb` ist. Nach dem Verknüpfen
  (mit Ziel) bzw. sofort (ohne Ziel) verhält sie sich wie jede Seite eines Übertrags.
- **Wartet auf YNABs Gegenbuchung** (`Entry.AwaitsCounterpartLink`): eine Seite, die BB angelegt oder zurückgeholt hat
  und die mit YNAB-Ziel noch nicht mit YNABs Buchung verknüpft ist. Sie wird nie gepusht.
- **Andere Seite nachführen**: BB schreibt bei jeder Handlung an einer Seite im selben Anhängen die Ereignisse an der
  anderen Seite, gleich wer sie angelegt hat.

### Aggregat und Konsistenzgrenze

Jede Buchung bleibt ein eigener Stream. Die Paar-Invarianten überspannen zwei Streams; BB hält sie synchron: der
Befehl schreibt die Ereignisse beider Buchungen unter `WriteGuard` in einem `appendAndApply`-Aufruf (eine
Transaktion, wie heute `linkTransferCounterpart`). Die Planung ist eine reine Funktion in `Domain.fs` (Vorschlag
`transferPairEvents`): aus der Seite, an der Roman handelt, der anderen Seite, der Handlung, dem Zielkonto, der Uhr und
einer neuen Id die Ereignisse beider Streams. Weil die Regel symmetrisch ist, braucht kein Befehl einen Sonderweg für
„Gegenbuchung“; er lädt die andere Seite über `TransferEntryId` und ruft die Planung. Eventuell konsistent ist nur die
Verknüpfung mit YNAB (Spiegel).

### Ereignis 1: `TransferCounterpartAddedInBb` (neu, Entstehung)

Stream: die neue Seite (neue `EntryId`). Actor `UserInBb`. Schema-Version 1.
Payload: `AccountId: LedgerAccountId` (Konto des Ziels), `PartnerEntryId: EntryId` (die Ursprungsbuchung),
`PartnerYnabAccountId: YnabAccountId option` (wird `TransferAccountId`), `PartnerAccountName: string` (für die
Historie), `Date`, `Amount` (Betrag der Ursprungsbuchung mit umgekehrtem Vorzeichen), `Payee` („Transfer : <Konto der
Ursprungsbuchung>“), `Memo` (das der Ursprungsbuchung), `Cleared = Uncleared`, `Approved = false` (F1 = A; die
genauen Werte YNABs bestätigt Teil 0, BB übernimmt sie).
`apply`: neue Buchung, `TransferEntryId = Some PartnerEntryId`, `TransferAccountId = PartnerYnabAccountId`,
`LinkedToYnab = false`, `AwaitsCounterpartLink = true`, keine Kategorie, kein Split, keine `PayeeBeforeTransfer`. In
`isCreationEvent` aufnehmen (`Domain.fs:477`). `linksFrom`: nichts.

Abgewogen gegen `CashExpenseAdded` mit Verweis: eigenes Ereignis, weil `CashExpenseAdded` an fünf Stellen „in BB
erfasst, geht nach YNAB“ bedeutet (Abschnitt 1). An F3 = B ändert das nichts: Verwerfen bleibt der Weg für eine
erfasste Buchung; an der Gegenbuchung ist Löschen der Weg (wie heute an jeder Seite aus YNAB).

### Ereignis 2: `TransferCounterpartRemovedInBb` (neu)

Stream: die andere Seite (BB- oder Spiegel-angelegt). Actor `UserInBb`. Schema-Version 1.
Payload: `PartnerEntryId: EntryId` (die Seite, an der Roman gehandelt hat), `Reason` mit
`PartnerDeleted | PartnerDiscarded | TransferCleared | TargetChanged`, dazu `Amount` und `Date` für den
Historien-Satz. `apply`: `DeletedInYnab = true` (heißt historisch so, bedeutet „gelöscht“). Eine spätere
Lösch-Beobachtung erzeugt nichts mehr (`Domain.fs:1673` bis `:1674`). `restoreDeletedEntry` an dieser Seite lehnt ab,
weil `pendingDeletionIn` (`:4124`) kein `EntryDeletedInBb` findet; zurück kommt sie nur mit ihrer Partnerseite.

### Ereignis 3: `TransferCounterpartRestoredInBb` (neu, nur bei R2 = A)

Stream: die beim Löschen mit weggenommene andere Seite. Actor `UserInBb`. Schema-Version 1.
Payload: `PartnerEntryId: EntryId` (die wiederhergestellte Seite), `SupersededYnabTransactionId: string option` (mit
YNAB-Ziel die alte, in YNAB gelöschte Id dieser Seite).
`apply`: `DeletedInYnab = false`; mit abgelöster Id zusätzlich `LinkedToYnab = false` und
`AwaitsCounterpartLink = true`. `linksFrom`: die alte Id als `ynabsuperseded` (wie beim Ersatz, ADR 0058 Punkt 5), damit
`currentYnabTransactionId` sie nicht mehr nimmt (`Persistence.fs:1337` bis `:1339`) und ihre Lösch-Beobachtung als
abgelöst gilt (`isSupersededDeletion`, `:643` bis `:657`). Die Buchung behält Konto, Betrag, Payee, Memo, Prüfvermerk,
`import_id` und Bank-Referenz.

### Verweis an der Ursprungsbuchung

- `EntryTransferTargetSetInBb` **Version 2**: `CounterpartEntryId: EntryId option`, `TransferPayeeId: string option`.
  Version 1 liest sich als `None` bzw. `Some …`. `apply`: `TransferEntryId = p.CounterpartEntryId` statt fest `None`
  (`Domain.fs:1033`). Die Ursprungsbuchung ist damit nie „Übertrag ohne Gegenbuchung“.
- `EntryRestoredInBb` **Version 3**: `CounterpartEntryId: EntryId option`; bei `Some` setzen beide `apply`-Zweige
  (`Domain.fs:821` bis `:846`) `TransferEntryId` darauf. Der Spiegel schreibt es über die ImportId mit `None`
  (`importIdMatchEvents`, `:627` bis `:636`).

### Zustandsfeld

`Entry.AwaitsCounterpartLink: bool`, Spalte `awaits_counterpart_link INTEGER NOT NULL DEFAULT 0` (additiv).
Gesetzt von `TransferCounterpartAddedInBb` und `TransferCounterpartRestoredInBb` mit abgelöster Id, gelöscht von
`EntryLinkedToYnab`. Ohne YNAB-Ziel bleibt es gesetzt und bedeutet nichts (kein Spiegel); `AwaitsYnab` im Lesepfad
ist ohne Ziel ohnehin falsch. Es ersetzt das in der ersten Fassung vorgeschlagene `CounterpartInBb`: unter B braucht
keine Sperre mehr zu wissen, wer eine Seite angelegt hat, nur ob sie noch auf YNAB wartet.

### Invarianten

| Nr. | Invariante | wo gehalten |
|---|---|---|
| I1 | Ein lebender ganzer Übertrag hat genau eine lebende andere Seite; beide zeigen per `TransferEntryId` aufeinander. Für Paare, die nach dieser Task entstehen, sofort; für Alt-Paare, sobald der Spiegel sie verknüpft hat. | Planung `transferPairEvents`, ein Anhängen |
| I2 | Betrag der anderen Seite = minus Betrag. Ohne YNAB-Ziel sofort im selben Anhängen. Mit Ziel nach erfolgreichem Update (wie heute), sonst setzte der Spiegel die verknüpfte andere Seite auf YNABs alten Betrag zurück. | `setEntryAmount`, `retryAmountWriteBack`, `followTransferCounterpart` |
| I3 | Gleiches Datum beim Anlegen und Zurückholen. Kein BB-Befehl ändert ein Datum. | Planung; eine künftige Task „Datum ändern“ muss nachführen |
| I4 | Die andere Seite liegt im Kassenbuch-Konto des Ziels; ihr `TransferAccountId` ist das YNAB-Konto der Ursprungsbuchung. | Planung |
| I5 | Eine Seite, die auf YNABs Gegenbuchung wartet, geht nie selbst nach YNAB: kein Push, kein „Erneut senden“, nicht in „Buchung nicht in YNAB“ und „Zu tun“. | `retryRefusal` (`:1301`), SQL `Persistence.fs:1266` mit `awaits_counterpart_link = 0` |
| I6 | Je YNAB-Buchung höchstens eine Buchung in BB. | Spiegel-Stufe 4; Eindeutigkeit System plus Wert (ADR 0015) |
| I7 | Handelt Roman an einer Seite (Löschen, Aufheben, Ziel wechseln), wird die andere im selben Anhängen weggenommen; wird eine Seite wiederhergestellt, kommt die andere zurück (R2 = A) oder neu (R2 = B). Nie bleibt eine Seite allein lebend. | Planung |
| I8 | Eine Seite, die auf YNABs Gegenbuchung wartet, ist mit YNAB-Ziel für Handlungen gesperrt, die einen Push auf ihre eigene Id brauchen (Betrag, Ziel, Aufheben, Löschen, Split), wie jede wartende Buchung. | bestehende Sperren über `LinkedToYnab` |

### Handlungen und Ereignisse

Schreibweise: X = Seite, an der Roman handelt; Y = ihre andere Seite (`X.TransferEntryId`); Y' = neue andere Seite.
Alles in einem `appendAndApply` unter `WriteGuard`. „Push“ geht immer auf die eigene YNAB-Id von X. Die Tabelle gilt
gleich, ob X die ursprünglich gesetzte Buchung oder die Gegenbuchung ist (F3 = B).

| Handlung an X | an X | an Y | an Y' | mit YNAB-Ziel (X verknüpft) | ohne YNAB-Ziel |
|---|---|---|---|---|---|
| Übertrag setzen (X war normal) | `EntryTransferTargetSetInBb` v2 | | `TransferCounterpartAddedInBb` | Ereignisse, dann PUT; danach Spiegel anstoßen (F4) | nur Ereignisse |
| Neue Buchung als Übertrag | `CashExpenseAdded`, `EntryTransferTargetSetInBb` v2 | | `TransferCounterpartAddedInBb` | Ereignisse, dann POST, Spiegel wie heute | nur Ereignisse |
| Ziel wechseln | `EntryTransferTargetSetInBb` v2 (Y') | `TransferCounterpartRemovedInBb` (`TargetChanged`) | `TransferCounterpartAddedInBb` im neuen Konto | Ereignisse, dann PUT; Spiegel anstoßen | nur Ereignisse |
| Aufheben (Kategorie setzen) | `EntryTransferTargetClearedInBb`, Payee = `PayeeBeforeTransfer`, ohne sie „ohne Payee“ (siehe unten) | `TransferCounterpartRemovedInBb` (`TransferCleared`) | | Ereignisse, dann PUT `BackToCategory` | nur Ereignisse |
| Löschen | `EntryDeletedInBb` | `TransferCounterpartRemovedInBb` (`PartnerDeleted`) | | DELETE zuerst, Ereignisse nur bei Erfolg | nur Ereignisse |
| Verwerfen (nur erfasste X) | `EntryDiscardedInBb` | `TransferCounterpartRemovedInBb` (`PartnerDiscarded`) | | DELETE zuerst | nur Ereignisse |
| Wiederherstellen, R2 = A | `EntryRestoredInBb` v3 (`CounterpartEntryId = Y`) | `TransferCounterpartRestoredInBb` | | POST zuerst; Ereignisse nur bei neuer Id; Y wartet dann auf YNABs neue Gegenbuchung; Spiegel anstoßen (heute schon) | nur Ereignisse, Y ohne abgelöste Id |
| Wiederherstellen, R2 = B | `EntryRestoredInBb` v3 (Y') | bleibt weggenommen | `TransferCounterpartAddedInBb` | wie links | wie links |
| Betrag | `EntryAmountChangedInBb` | `EntryAmountChangedInBb` (Gegenbetrag) | | Update, Y erst nach `AmountSent` (wie heute) | beide im selben Anhängen |
| Memo, Flag, Prüfvermerk | eigenes Ereignis | nichts | | Push auf die eigene Id | nur Ereignis |
| Payee | gesperrt wie heute | | | | |

Wiederherstellen ohne bekannte Partner-Seite (Lösch-Ereignis mit Ziel, aber Y nicht weggenommen, etwa ein Alt-Paar,
dessen andere Seite nie verknüpft war): mit Ziel wie heute (YNAB legt eine neue an, der Spiegel bringt sie); ohne
Ziel `TransferCounterpartAddedInBb` wie bei R2 = B.

### Fachliche Lesart der Handlungen an der Gegenbuchung

- **Ziel wechseln an der Gegenbuchung**: Die Gegenbuchung bleibt in ihrem Konto mit ihrem Betrag und bekommt ein
  anderes Gegenkonto. Ihre bisherige andere Seite (die ursprünglich gesetzte Buchung) fällt weg, im neuen Konto
  entsteht eine neue. Beispiel: Geldautomat, Comdirect-Import in Giro → Übertrag nach Bar; an der Bar-Seite das Ziel
  auf „Tagesgeld“ wechseln heißt: Bar bekommt +50 aus Tagesgeld, der Giro-Import ist weg. Das ist abbildbar und ist,
  was YNAB tut (Teil 0 bestätigt das). Es verfälscht Geld, wenn die wegfallende Seite ein Bankimport ist: Giro weicht
  danach vom Bankkonto ab, und der Abruf bringt den Import nicht wieder (Abschnitt 1). Rückfrage R1.
- **Aufheben an der Gegenbuchung**: Die Gegenbuchung wird eine normale Buchung mit Kategorie in ihrem Konto; ihre
  andere Seite fällt weg (wie YNAB: ein Payee ohne Übertrag löscht die andere Seite). Die ursprüngliche Buchung wird
  nicht ebenfalls normal, denn eine Buchung kann ohne die andere nur dann normal werden, wenn man an ihr handelt.
  Payee: die Gegenbuchung hat keine `PayeeBeforeTransfer`. Entschieden: sie wird „ohne Payee“ (Payee `None`, PUT mit
  `payee_id` und `payee_name` null, wie „Payee entfernen“, ledger-pkrwd; Teil 0 prüft das zusammen mit
  `category_id`). Den Payee der anderen Seite zu übernehmen wäre geraten. Für Paare, die ganz aus YNAB kommen, gilt
  dieselbe Regel; ADR 0089 Punkt 3 (Ablehnung ohne Payee davor) fällt damit für alle Seiten. Das ist eine Folge von B,
  der ADR bekommt einen Nachtrag. Verfälscht Geld wie beim Zielwechsel, wenn die andere Seite ein Bankimport ist (R1).
- **Löschen an der Gegenbuchung**: beide Seiten weg, auch ein Bankimport (Roman kennt die Folge). Der Abruf bringt
  den Import nicht wieder, weil seine `import_id` an der gelöschten Buchung hängt; Kontostand und Bank weichen ab, bis
  Roman wiederherstellt.
- **Verwerfen**: gibt es an einer Gegenbuchung nicht (sie ist nicht erfasst); der Weg ist Löschen.
- **Wiederherstellen**: von der Seite aus, die Roman gelöscht hat (nur sie trägt `EntryDeletedInBb`). Die mit
  weggenommene Seite kommt zurück (R2 = A), samt Bank-Referenz und `import_id`. Bei R2 = B entstünde im Konto der
  anderen Seite eine neue Buchung „Transfer : …“; der Bankimport bliebe gelöscht, sein Betrag stünde nur noch als
  Gegenbuchung da, Bank-Referenz, Original-Payee und Prüfvermerk wären weg.

### Vor dem Verknüpfen (mit YNAB-Ziel)

Eine Seite mit `AwaitsCounterpartLink` ist „wartet auf YNAB“ (`AwaitsYnab`, `QueryHandlers.fs:176`). Gesperrt sind dann
wie bei jeder wartenden Buchung: Betrag (`amountNotInYnabReason`, `:3796`), Ziel wechseln
(`transferNotLinkedReason`, `:2662` bis `:2663`), Aufheben (`:2923` bis `:2924`), Löschen (`entryDeleteNotLinkedText`,
`:4190`; der Knopf fehlt, `View.detailDeleteVisible`), Split, Payee (ohnehin). Nicht gesperrt sind Memo, Flag und
Prüfvermerk; ihr Push scheitert mangels Verknüpfung und hinterlässt einen Fehlschlag, den „Erneut senden“ nach dem
Verknüpfen behebt. Das ist mit B verträglich: B gilt ab dem Verknüpfen, und F4 macht das Fenster zu Sekunden. Lang
wird es nur, wenn der Push der Ursprungsbuchung scheitert; dann zeigt die Ursprungsbuchung „Kategorie nicht in YNAB“
mit „Erneut senden“, und genau das ist der Ausweg. Kein Sonderweg nötig. (Kann-Punkt: Memo, Flag und Prüfvermerk an
einer wartenden Gegenbuchung ebenfalls sperren, damit kein Fehlschlag entsteht.)

Nach dem Verknüpfen verhält sich eine Gegenbuchung in BB genau wie die Gegenseite eines Paars aus YNAB. Der einzige
Unterschied im Code ist ihr Entstehungs-Ereignis (Historie, Herkunft „Roman in BB“).

### Stellen, an denen B Geld oder Daten verfälschen kann

| Nr. | Stelle | Folge | Schutz im Modell |
|---|---|---|---|
| M1 | Löschen an der Gegenbuchung, andere Seite ist ein Bankimport | Import weg, Konto weicht von der Bank ab, kein Neu-Import (`:1655` bis `:1669`) | von Roman angenommen; Wiederherstellen holt ihn mit R2 = A unverändert zurück |
| M2 | Ziel wechseln an der Gegenbuchung, andere Seite ist ein Bankimport | wie M1, aber als Nebenfolge einer Handlung, die nicht nach Löschen aussieht | R1 |
| M3 | Aufheben an der Gegenbuchung, andere Seite ist ein Bankimport | wie M2 | R1 |
| M4 | Wiederherstellen mit neuer statt zurückgeholter Seite (R2 = B) | Bank-Referenz, `import_id`, Original-Payee, Prüfvermerk des Imports verloren; spätere Abgleiche (ledger-nb4tv) finden die Bankbuchung nicht | R2 = A |
| M5 | Betrag an der Gegenbuchung ändert den Betrag eines Bankimports | Import weicht von der Bank ab | gibt es heute schon (an beiden Seiten eines Paars aus YNAB); unverändert |
| M6 | Wiederherstellen mit verlorener POST-Antwort (409) bei R2 = A | YNAB hat beide Seiten neu, BB schreibt nichts; der Spiegel findet X über die ImportId (`EntryRestoredInBb` mit `CounterpartEntryId = None`) und legt YNABs andere Seite neu an; Y bleibt weggenommen | keine Dublette, aber der Import ist wie bei M4 nur noch als Spiegel-Buchung da. Kann-Punkt: der Spiegel holt Y zurück, wenn `EntryRestoredInBb` über die ImportId kommt und Y mit `PartnerDeleted` an X weggenommen ist |
| M7 | Löschen an der Gegenbuchung, YNAB löscht die andere Seite nicht mit | BB hat sie weggenommen, YNAB hält sie; der Spiegel ändert an einer gelöschten Buchung nichts zurück, Salden BB und YNAB weichen ab | Teil 0 prüft DELETE von beiden Seiten |

---

## 3. Spiegel mit YNAB-Ziel

### Vierte Stufe in `resolveEntry`

Reihenfolge: YNAB-Id, ImportId, offene Erfassung, **Gegenbuchung aus BB**, sonst neu. `EntryMatch` bekommt
`MatchedByBbCounterpart of EntryId`. Bedingungen:
1. Beobachtung nicht gelöscht, ohne `import_id`, mit `transfer_transaction_id = s`.
2. Die Seite X zu `s` ist bekannt: `MirrorBatchState.find state YnabSystem s`, sonst der vor der Schleife geplante
   Treffer des Laufs für die Beobachtung `s` (`PlannedLinks`, aus ImportId und offener Erfassung).
3. `X.TransferEntryId = Some y`, y hat `AwaitsCounterpartLink`, ist nicht gelöscht und liegt im Kassenbuch-Konto der
   Beobachtung.
4. y ist in diesem Lauf noch nicht vergeben.

Ereignisse: `EntryLinkedToYnab` (Actor `YnabMirror`), dann `observe` gegen den Stand danach, ein Anhängen. Weicht
Betrag oder Datum ab, eine Log-Zeile; `observe` schreibt YNABs Stand als Beobachtung (F2 = A).
`survivorBeforeRun` (`:662`) bekommt denselben Zweig (Zusammenlegung, ledger-nkwqb).

Die Stufe ist symmetrisch: Ob X die ursprünglich gesetzte Buchung oder eine Gegenbuchung ist, an der Roman das Ziel
gewechselt hat, spielt keine Rolle. Sie deckt auch R2 = A ab (zurückgeholte Seite mit `AwaitsCounterpartLink`).

### Warum eine Stufe und kein Nachlauf

Ein Nachlauf käme zu spät: `observe` hätte YNABs Gegenbuchung schon neu angelegt. `PlannedLinks` löst „X erst im
selben Lauf verknüpft“ unabhängig von der Reihenfolge im Batch (die offene Erfassung ist schon heute vorab geplant,
`OpenCaptureLinks`, `:292` bis `:294`).

### Zwei Kandidaten, Alt-Paare

Je Beobachtung höchstens ein Kandidat (X hat genau einen `TransferEntryId`). Zeigen zwei Beobachtungen auf dasselbe
X, gewinnt die erste, die zweite wird neu angelegt, Log-Zeile. Alt-Paare: verknüpft, Stufe 1 wie heute; ein vor dem
Deploy gesetzter Übertrag ohne gebrachte Gegenbuchung hat `TransferEntryId = None`, der Spiegel legt sie wie heute an.

### Szenarien mit Dublette oder verwaister Buchung

| Nr. | Szenario | ohne Vorkehrung | Modell |
|---|---|---|---|
| S1 | Übertrag gesetzt, Lauf bringt YNABs Gegenbuchung | Dublette | Stufe 4 |
| S2 | Neue Buchung als Übertrag, POST-Antwort verloren, YNABs Gegenbuchung im Batch vor X | Dublette | `PlannedLinks` |
| S3 | Wiederherstellen mit verlorener Antwort | | nur bei neuer Id entsteht Y bzw. Y'; sonst wie heute, keine Dublette (M6) |
| S4 | Löschen, Aufheben, Ziel wechseln, bevor Y verknüpft ist | Y verwaist (YNAB löscht seine Gegenbuchung, der Spiegel kennt sie nicht) | `TransferCounterpartRemovedInBb` im selben Anhängen. Mit Ziel ist X dann ohnehin gesperrt, wenn X selbst wartet; X verknüpft, Y wartend ist der Normalfall direkt nach dem Setzen |
| S5 | Ziel wechseln, nachdem Y verknüpft war, und YNAB behält die Id seiner Gegenbuchung und verschiebt sie ins neue Konto | Stufe 1 findet das weggenommene Y, Y' wartet für immer | offen bis Teil 0; bei „verschiebt“ braucht es eine Umverknüpfung (alte Id an Y als `ynabsuperseded`, `EntryLinkedToYnab` an Y'), Muster wie `TransferCounterpartRestoredInBb` |
| S6 | Push von X scheitert, Erneut senden | | Stufe 4 im nächsten Lauf; Y wird nie gepusht (I5) |
| S7 | „Erneut senden“ oder „Zu tun“ an einer wartenden Seite | zweite Buchung in YNAB samt zweiter anderer Seite | I5 |
| S8 | Lauf zwischen Ereignis und Push | | `WriteGuard` (heute schon) |
| S9 | Push meldet Fehler, YNAB hat ihn ausgeführt | | Stufe 4 verknüpft; der Fehlschlag endet über `observe` |
| S10 | In YNAB hebt jemand den Übertrag auf, bevor Y verknüpft ist | Y lebend, YNAB ohne Gegenbuchung | Restrisiko wie heute (`observe` zieht `TransferAccountId` nicht nach, `Domain.fs:1758` bis `:1761`); Kann-Punkt: Spiegel nimmt eine wartende Y weg, wenn X in YNAB kein Übertrag mehr ist |
| S11 | Probelauf ohne YNAB, dann zurück | Y wartet für immer | ADR 0112 Punkt 3 nimmt es hin |
| S12 | Offene Erfassung mehrdeutig | X neu angelegt, dann auch Y | heute schon geloggt |
| S13 | Ziel wechseln an einer Gegenbuchung (B) | YNAB löscht die andere Seite und legt eine neue an; ohne Nachführen stünde die alte bis zum Lauf lebend, die neue käme als Spiegel-Buchung | Y weggenommen, Y' angelegt; Stufe 4 findet Y' über X, gleich welche Seite X ursprünglich war |
| S14 | Wiederherstellen einer Gegenbuchung mit R2 = A | YNABs neue andere Seite und die zurückgeholte Y wären zwei Buchungen | Y wartet mit abgelöster alter Id, Stufe 4 verknüpft sie mit YNABs neuer Id; die Lösch-Beobachtung der alten Id gilt als abgelöst |
| S15 | Wiederherstellen nach Löschen von der anderen Seite aus, während Y auf einen Spiegel-Lauf wartet | | gesperrt: das Lösch-Ereignis liegt an der Seite, an der gelöscht wurde; nur sie bietet „Rückgängig“ |
| S16 | Löschen an der Gegenbuchung, YNAB löscht die andere Seite nicht (M7) | BB und YNAB weichen ab | Teil 0; falls YNAB nicht mitlöscht, löscht BB die andere Seite in YNAB selbst (zweites DELETE) oder lehnt ab |

---

## 4. Entschieden von Roman am 2026-12-07

- **F1 Aussehen der Gegenbuchung: A.** Wie YNAB: Payee „Transfer : <Konto der Ursprungsbuchung>“, Memo der
  Ursprungsbuchung, ungeprüft so, wie YNAB sie liefert. Sie zählt in „Zu prüfen“.
- **F2 YNABs Gegenbuchung weicht ab: A.** Verknüpfen, YNABs Stand gilt, mit Historie (Beobachtungs-Ereignis) und
  Log-Zeile.
- **F3 Handlungen an der Gegenbuchung: B.** Alles wie an der Ursprungsbuchung, die andere Seite folgt (wie YNAB).
  Roman kennt die Folge: Löschen der Gegenbuchung löscht auch die Ursprungsbuchung, etwa einen Comdirect-Import, und
  Wiederherstellen muss die Ursprungsbuchung zurückholen oder neu anlegen.
- **F4 Spiegel nach dem Setzen anstoßen: A.** Nach erfolgreichem PUT von `setEntryTransfer`.

### Rückfragen aus B, entschieden von Roman am 2026-12-07

- **R1: B.** Ziel wechseln und Aufheben gehen an beiden Seiten, außer die wegfallende Seite ist ein Bankimport; dann
  lehnt BB mit festem Satz ab. Ausdrückliches Löschen bleibt erlaubt und nimmt beide Seiten weg.
- **R2: A.** Beim Wiederherstellen kommt die mit weggenommene Seite zurück (`TransferCounterpartRestoredInBb`), mit
  Bank-Referenz, `import_id`, Payee und Prüfvermerk.

Die Optionen, wie sie Roman vorlagen:

**R1. Ziel wechseln und Aufheben an einer Seite, deren andere Seite ein Bankimport ist (Comdirect, ING).**
Ziel wechseln an der Gegenbuchung nimmt die ursprünglich gesetzte Buchung weg und legt im neuen Konto eine neue an,
auch wenn die weggenommene ein Bankimport ist; so gemeint?
- A: ja, wie YNAB. Folge: ein Bankimport verschwindet als Nebenfolge, ohne dass Roman „löschen“ gewählt hat; der
  Abruf bringt ihn nicht wieder (M2, M3).
- B: erlaubt, außer die wegfallende Seite ist ein Bankimport; dann Ablehnung mit „Die andere Seite ist ein Bankimport.
  Ziel und Kategorie bitte dort ändern.“. Löschen bleibt erlaubt (von Roman ausdrücklich angenommen).
- C: Ziel wechseln und Aufheben nur an der ursprünglich gesetzten Seite, alles andere an beiden Seiten.
- Empfehlung: B. Es hält „alles wie an der Quelle“ für alle Fälle außer dem einen, in dem eine Bankbuchung still
  verloren ginge.

**R2. Wiederherstellen nach einem Löschen, das die andere Seite mitgenommen hat.**
- A: die mit weggenommene Seite kommt zurück (`TransferCounterpartRestoredInBb`), mit Bank-Referenz, `import_id`,
  Payee und Prüfvermerk; mit YNAB-Ziel verknüpft der Spiegel sie mit YNABs neuer Buchung. Folge: der Import ist
  wieder vollständig, ein zusätzliches Ereignis und eine Umverknüpfung (S14).
- B: im Konto der anderen Seite entsteht eine neue Gegenbuchung. Folge: einfacher, aber ein gelöschter Bankimport
  bleibt gelöscht und steht nur noch als „Transfer : …“ da (M4).
- Empfehlung: A.

Am Code entschieden: eigene Ereignisse statt `CashExpenseAdded` und `EntryDeletedInBb`; Version 2 und 3; Stufe statt
Nachlauf; mit Ziel folgt der Betrag erst nach erfolgreichem Update; Aufheben ohne `PayeeBeforeTransfer` setzt „ohne
Payee“ (ADR 0089 Punkt 3 fällt, Nachtrag); vor dem Verknüpfen gelten die Sperren jeder wartenden Buchung; Memo wird
nicht nachgeführt.

---

## 5. Schnitt

B braucht keinen eigenen Teil „Aktionen an der Gegenbuchung“: weil die Planung symmetrisch ist, macht derselbe Code
beide Richtungen. Was B neu fordert (Aufheben ohne Payee davor, R1, Zurückholen nach R2), fällt in die Teile, die die
jeweilige Handlung bauen. Neu ist ein eigener Teil für das Wiederherstellen, weil R2 = A eine Umverknüpfung in der
Produktion bringt.

**Teil 0: Probelauf gegen YNAB.** Klein, kein Risiko für `main`. Abhängigkeit keine.
Akzeptanzkriterien:
- [ ] Integrationstest hinter `RUN_INTEGRATION_TESTS` im Budget „Test“, Vorbild `src/Tests/YnabIntegrationTests.fs:332`,
      räumt alles wieder ab.
- [ ] Belegt für PUT mit Übertrags-Payee auf eine bestehende Buchung und für POST einer neuen: `transfer_transaction_id`
      auf beiden Seiten, Datum, Betrag, Payee-Name, Memo, `cleared`, `approved`, Flag und `import_id` der Gegenbuchung.
- [ ] Belegt: Ziel wechseln per PUT, von der ursprünglichen Seite und von der Gegenseite (alte andere Seite gelöscht oder
      verschoben, neue Id oder gleiche).
- [ ] Belegt: Aufheben per PUT mit `category_id` und ohne Payee, von beiden Seiten (andere Seite im Delta gelöscht).
- [ ] Belegt: DELETE von beiden Seiten löscht die andere mit.
- [ ] Belegt: Memo ändern an einer Seite ändert die andere nicht (oder doch).
- [ ] Ergebnis als Nachtrag im ADR, S5 und M7 beantwortet.

**Teil 1: Kern mit YNAB-Ziel, symmetrisch.** Abhängigkeit Teil 0. Risiko hoch (echte Daten, Dubletten).
Umfang: `TransferCounterpartAddedInBb`, `TransferCounterpartRemovedInBb`, `EntryTransferTargetSetInBb` v2,
`AwaitsCounterpartLink` samt Spalte, Planung `transferPairEvents`, Anlegen in `setEntryTransfer` und
`addLedgerBooking`, Wegnehmen bei Ziel wechseln, Aufheben, Löschen, Verwerfen von jeder Seite, Aufheben ohne
`PayeeBeforeTransfer` („ohne Payee“), R1, Spiegel-Stufe 4 mit `PlannedLinks` und `survivorBeforeRun`, I5, F4.
Wiederherstellen bleibt wie heute. Ablehnungen ohne YNAB-Ziel bleiben.
Akzeptanzkriterien:
- [ ] GIVEN ein Übertrag von A nach B wird mit YNAB-Ziel gesetzt (Detail und „Neue Buchung“), THEN steht in B sofort eine
      Buchung mit Gegenbetrag, Datum der Quelle, Payee „Transfer : A“, Memo der Quelle, ungeprüft; beide Seiten sind
      verknüpft, die Salden von A und B stimmen.
- [ ] GIVEN danach ein Spiegel-Lauf mit YNABs Gegenbuchung, THEN gibt es in B genau eine Buchung, sie ist mit YNAB
      verknüpft; auch wenn YNABs Gegenbuchung im Batch vor der Quelle kommt und wenn die Quelle erst im selben Lauf
      verknüpft wird (POST-Antwort verloren).
- [ ] GIVEN YNABs Gegenbuchung weicht in Betrag oder Datum ab, THEN wird sie trotzdem verknüpft, YNABs Stand steht als
      Beobachtung in der Historie, das Log nennt die Abweichung.
- [ ] GIVEN Ziel wechseln, Aufheben, Löschen oder Verwerfen an einer der beiden Seiten, THEN ist die andere Seite im
      selben Schritt weggenommen (bzw. beim Zielwechsel im neuen Konto neu angelegt); nach dem nächsten Spiegel-Lauf gibt
      es keine Dublette und keine lebende verwaiste Buchung.
- [ ] GIVEN Aufheben an einer Seite ohne Payee vor dem Übertrag, THEN wird sie eine normale Buchung „ohne Payee“ mit der
      gewählten Kategorie.
- [ ] GIVEN Ziel wechseln oder Aufheben an einer Seite, deren andere Seite ein Bankimport ist, THEN wie in R1 entschieden.
- [ ] GIVEN eine Seite wartet auf YNABs Gegenbuchung, THEN bietet BB kein „Erneut senden“, sie fehlt in „Buchung nicht in
      YNAB“ und „Zu tun“, und `retryPushToYnab` lehnt ohne Push ab.
- [ ] GIVEN `setEntryTransfer` gelingt, THEN stößt BB den Spiegel an.
- [ ] GIVEN ein vor dieser Task gesetzter Übertrag, THEN verhält er sich bis zur nächsten Handlung unverändert.
- [ ] Die Historie beider Buchungen nennt Anlegen und Wegnehmen.
- [ ] ADR (scope ledger) mit Ereignissen, Stufe und Invarianten; Nachträge in ADR 0016, 0089 (Punkt 3), 0112;
      README ledger und ynab-sync nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

**Teil 2: Wiederherstellen beider Seiten.** Abhängigkeit Teil 1. Risiko mittel (Produktion, Umverknüpfung).
Umfang: `EntryRestoredInBb` v3, nach R2 `TransferCounterpartRestoredInBb` (oder `TransferCounterpartAddedInBb`), Stufe 4
für zurückgeholte Seiten, abgelöste YNAB-Id.
Akzeptanzkriterien:
- [ ] GIVEN eine Seite eines Übertrags wurde mit YNAB-Ziel gelöscht und die andere mit weggenommen, WHEN Roman
      „Rückgängig“ wählt, THEN stehen beide Seiten wieder da (R2 = A: die andere mit Bank-Referenz und `import_id`), und
      nach dem nächsten Spiegel-Lauf ist jede mit genau einer YNAB-Buchung verknüpft, ohne Dublette.
- [ ] GIVEN die POST-Antwort geht verloren, THEN entsteht keine Dublette (M6 dokumentiert).
- [ ] GIVEN die Lösch-Beobachtung der alten YNAB-Id der zurückgeholten Seite, THEN ändert sie nichts.
- [ ] Historie beider Buchungen nennt das Zurückholen. ADR-Nachtrag, README.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

**Teil 3: ohne YNAB-Ziel.** Abhängigkeit Teil 2. Risiko niedrig (kein Aufrufer in der Produktion bis Etappe 4 Punkt 7).
Umfang: alle `…WithoutYnabReason` zu einem ganzen Übertrag fallen (`transferTargetWithoutYnabReason`,
`transferClearWithoutYnabReason`, `amountTransferWithoutYnabReason`, `bookingTransferWithoutYnabReason`,
`discardTransferWithoutYnabReason`, `deleteTransferWithoutYnabReason`, `restoreTransferWithoutYnabReason`), außer für
Übertragszeilen im Split (ledger-s2f8v); `TransferPayeeId = None`; Betrag folgt im selben Anhängen; ohne bekannte
andere Seite lehnen Ziel wechseln, Aufheben, Löschen, Verwerfen ab.
Akzeptanzkriterien:
- [ ] GIVEN kein YNAB-Ziel, WHEN Roman an einer Seite einen Übertrag setzt, das Ziel wechselt, aufhebt, löscht,
      verwirft, wiederherstellt oder den Betrag ändert, THEN schreibt BB die Ereignisse beider Seiten in einem Schritt,
      ohne YNAB-Aufruf, ohne Fehlschlag, ohne Spiegel-Auslöser; die Salden stimmen sofort.
- [ ] GIVEN kein YNAB-Ziel und eine Seite, deren andere Seite BB nicht kennt, THEN lehnen Ziel wechseln, Aufheben,
      Löschen, Verwerfen mit festem Satz ab.
- [ ] Übertragszeilen im Split lehnen weiter ab.
- [ ] README nachgezogen (jeder Satz mit „ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7“).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

---

## 6. Tests, die das Risiko tragen

Handler-Tests mit In-Memory-SQLite, Ports als Funktionswerte, Spiegel über `runMirrorWith` mit gefälschten
`MirrorFetchers`.

1. **Setzen und Spiegeln.** `setEntryTransfer` mit Fake-PUT, Lauf mit Quelle und YNABs Gegenbuchung: in B genau eine
   lebende Buchung, verknüpft, `TransferEntryId` gegenseitig, Salden aus `loadAmountsForBalances`. Zweiter Lauf: keine
   Ereignisse.
2. **Reihenfolge im Batch**, auch „Quelle erst im selben Lauf verknüpft“ (Neue Buchung, POST-Antwort verloren).
3. **Wegnehmen vor dem Spiegel** (Löschen, Aufheben, Ziel wechseln, Verwerfen), dann ein Lauf mit gelöschter
   YNAB-Gegenbuchung: keine neue Buchung, Saldo B wie vorher.
4. **Symmetrie (B).** Jeder Test aus 3 auch von der Gegenbuchung aus, nachdem sie verknüpft ist: die ursprünglich
   gesetzte Buchung ist weggenommen bzw. beim Zielwechsel ersetzt; Push-Port mit der YNAB-Id der Gegenbuchung gerufen.
   Dasselbe für ein Paar, das ganz aus YNAB kommt.
5. **Ziel wechseln an der Gegenbuchung, dann Spiegel**, beide Varianten aus S5 als Fake (neue Id, gleiche Id im neuen
   Konto); im neuen Konto genau eine Buchung, verknüpft.
6. **Aufheben ohne Payee davor**: die Seite wird „ohne Payee“ mit Kategorie, PUT mit Payee null; die andere Seite ist
   weggenommen.
7. **R1**: Ziel wechseln und Aufheben an einer Seite, deren andere Seite eine `comdirect`- bzw. `ing`-Verknüpfung hat:
   Verhalten nach R1, bei Ablehnung kein Ereignis und kein Push. Gegenprobe: Löschen an derselben Seite geht.
8. **Wiederherstellen (Teil 2)**: Löschen an der Gegenbuchung eines Comdirect-Imports, Rückgängig, Lauf mit YNABs neuen
   Buchungen und der Lösch-Beobachtung der alten Id: beide Seiten lebend, jede mit genau einer YNAB-Id verknüpft, die
   alte Id `ynabsuperseded`, der Import trägt seine `comdirect`-Verknüpfung. Dazu der Fall verlorene Antwort (409).
9. **Nie gepusht.** `retryPushToYnab` an einer wartenden Seite: Ablehnung, Push-Port nicht gerufen;
   `getEntriesNotInYnab` ohne sie. Dasselbe für eine zurückgeholte Seite, die wartet.
10. **Alt-Übertrag**: Log mit `EntryTransferTargetSetInBb` Version 1, Lauf mit YNABs Gegenbuchung: genau eine Buchung.
11. **Aufzählung der Reihenfolgen** (trägt das Hauptrisiko): ein Fake-YNAB im Test mit Übertrags-Semantik (PUT mit
    Übertrags-Payee legt die andere Seite an, PUT auf ein anderes Ziel und Aufheben entfernen sie nach dem Ergebnis aus
    Teil 0, DELETE löscht beide, POST beim Wiederherstellen legt beide neu an) und Delta-Abruf. Alle Folgen bis Länge
    drei aus {setzen, Ziel wechseln, aufheben, löschen, wiederherstellen, Betrag, Spiegel-Lauf}, **jede Handlung
    wahlweise an einer der beiden Seiten** (B), mit abschließendem Lauf. Orakel unabhängig vom Code: je Konto sind Zahl
    der lebenden Buchungen und Saldo in BB gleich dem Fake-YNAB, jede lebende BB-Buchung ist mit genau einer
    YNAB-Buchung verknüpft. Ohne YNAB-Ziel (Teil 3) dieselbe Aufzählung mit dem Orakel „Salden spiegelbildlich, je Paar
    genau zwei lebende Seiten“.
12. **Reine Planung** `transferPairEvents`: je Handlung und je Seite die Ereignisse beider Streams.
13. **Decoder**: Version 1 von `EntryTransferTargetSetInBb` und Version 2 von `EntryRestoredInBb` lesen sich wie heute.

Integrationstest hinter `RUN_INTEGRATION_TESTS`: ja, Teil 0. Er muss unter B zusätzlich die Handlungen von der
Gegenseite aus belegen (Ziel wechseln, Aufheben ohne Payee, DELETE), weil BB dort die andere Seite selbst nachführt und
YNABs Verhalten nirgends belegt ist.

---

## Ubiquitous language: Ergänzungen für die README ledger

- **Übertrag (Paar)**: zwei gleichrangige Buchungen in zwei Konten, gegenseitig verknüpft, Beträge spiegelbildlich.
- **Ursprungsbuchung**: die Seite, an der Roman handelt; die andere ist für diese Handlung die Gegenbuchung.
- **Gegenbuchung in BB**: eine Seite, die BB selbst angelegt hat (`TransferCounterpartAddedInBb`). Nach dem Verknüpfen
  wie jede Seite eines Übertrags.
- **Wartet auf YNABs Gegenbuchung** (`Entry.AwaitsCounterpartLink`): angelegt oder zurückgeholt, mit YNAB-Ziel noch
  nicht verknüpft; wird nie gepusht.
- **Andere Seite nachführen**: BB schreibt bei jeder Handlung an einer Seite im selben Schritt die Ereignisse an der
  anderen.
- **Gegenbuchung aus BB (Match-Stufe)**: vierte Stufe des Spiegels.
- `TransferCounterpartAddedInBb`, `TransferCounterpartRemovedInBb`, `TransferCounterpartRestoredInBb`: Abschnitt 2.

## ADR

Eigener ADR mit `scope: ledger`; Nachträge in ADR 0016 (Verweis), ADR 0089 (Punkt 3 fällt: Aufheben ohne Payee davor
ergibt „ohne Payee“; Handlungen an der Gegenseite führen die andere Seite nach) und ADR 0112 Punkt 5. Inhalt:
Abschnitte 2 und 3, das Ergebnis von Teil 0, die Entscheidungen F1 bis F4 und R1, R2. README ynab-sync: die neue Stufe.

---

## Probelauf 2026-12 (ledger-q5p0v)

Probelauf ledger-q5p0v am 2026-12-07 im YNAB-Budget „Test“ (`src/Tests/YnabIntegrationTests.fs`, Test „Probelauf: was YNAB an
beiden Seiten eines Übertrags anlegt, verschiebt und löscht (Budget Test)“), zwei Läufe mit gleichem Ergebnis. A und B sind
Budget-Konten, C ein Tracking-Konto (das Budget hat nur zwei offene Budget-Konten); Q8 und Q9 belegen den Zielwechsel in das
Budget-Konto B. Quellen: Datum heute, `cleared`, `approved` true, Flag `purple`, Memo mit Marke; Q1, I6, I7 vorher mit
Kategorie K und Payee; I6 und I7 mit eigener `import_id`. Jede Handlung ist von einem Delta-Abruf
(`last_knowledge_of_server`) gefolgt.

| Handlung | was YNAB lieferte (Delta danach) |
|---|---|
| PUT Übertrags-Payee B auf Q1 (bestehende Buchung in A) | Q1: Payee „Transfer : B“, Kategorie leer, `cleared`, `approved`, Flag und Memo bleiben, `transfer_transaction_id` = neue Gegenbuchung. Gegenbuchung in B: Datum der Quelle, Gegenbetrag, Payee „Transfer : A“, Memo der Quelle, `uncleared`, `approved` true, kein Flag, keine `import_id`, keine Kategorie, `transfer_transaction_id` = Q1. Beide Seiten im Delta. |
| POST Q2 bis Q5 als Übertrag A nach B | Gegenbuchung genau wie beim PUT-Weg (alle Felder gleich). |
| PUT Übertrags-Payee B auf I6, I7 (Quelle mit `import_id`) | wie PUT-Weg; die Quelle behält ihre `import_id`, die Gegenbuchung hat keine. |
| Memo an Q1 (Quelle) geändert | Gegenbuchung trägt danach dasselbe neue Memo; beide Seiten im Delta. |
| Memo an der Gegenbuchung von Q2 geändert | Q2 trägt danach dasselbe neue Memo; beide Seiten im Delta. |
| Ziel wechseln an der Ursprungsseite (PUT Payee C auf Q1, vorher Ziel B) | Gegenbuchung behält ihre Id und liegt jetzt in C; Payee „Transfer : A“, Betrag, Memo, `uncleared` bleiben; nichts gelöscht, nichts neu. Q1: Payee „Transfer : C“, zeigt auf dieselbe Id. |
| Ziel wechseln an der Gegenseite (PUT Payee C auf die Gegenbuchung von Q2 in B) | Q2 behält ihre Id und zieht von A nach C, mit Payee „Transfer : B“, Betrag, Memo, `cleared`, Flag unverändert. Die Gegenbuchung in B: Payee „Transfer : C“. Nichts gelöscht, nichts neu. |
| Ziel wechseln an der Gegenseite einer Quelle mit `import_id` (PUT Payee C auf die Gegenbuchung von I6) | I6 zieht mit Id und `import_id` von A nach C. |
| Ziel wechseln in ein Budget-Konto (Q8: PUT Payee B an der Quelle; Q9: PUT Payee B an der Gegenbuchung in C) | Gegenbuchung von Q8 zieht mit ihrer Id von C nach B; Q9 zieht mit ihrer Id von A nach B. Wie oben. |
| Aufheben an der Ursprungsseite (PUT `category_id` K, `payee_id` und `payee_name` null auf Q1) | Q1: Kategorie K, kein Payee, keine Gegenbuchung. Gegenbuchung `deleted: true` (im Delta ohne Payee und ohne `transfer_transaction_id`). |
| Aufheben an der Gegenseite (dasselbe auf die Gegenbuchung von Q3) | Gegenbuchung lebt mit Kategorie K, ohne Payee, ohne Gegenbuchung. Q3 (die Quelle) `deleted: true`. |
| DELETE Q4 (Ursprungsseite) | beide Seiten `deleted: true`. Q4 ohne `transfer_transaction_id`, die Gegenbuchung zeigt weiter auf Q4. |
| DELETE der Gegenbuchung von Q5 | beide Seiten `deleted: true`. Die Gegenbuchung ohne `transfer_transaction_id`, Q5 zeigt weiter auf sie. |
| DELETE der Gegenbuchung von I7 (Quelle mit `import_id`) | I7 mit gelöscht, `import_id` steht im gelöschten Datensatz. |
| Aufräumen: DELETE auf die schon mit gelöschte andere Seite | 404 „Transaction not found“. |

Jedes Delta enthielt genau die berührten Seiten (beide Seiten eines Paars), keine fremden Einträge.

Annahmen des Modells:
- Abschnitt 1 „Wie die Gegenbuchung vom Spiegel aussieht“ (Payee „Transfer : <Quellkonto>“, Memo, keine Kategorie, keine
  `import_id`; `approved`, `cleared`, Flag „wie YNAB sie liefert, nicht belegt“): bestätigt und jetzt belegt, für PUT und POST
  gleich: `uncleared`, `approved` true, kein Flag (Flag und `cleared` der Quelle werden nicht übernommen). `approved` nur mit
  einer Quelle `approved` true geprüft.
- F1 (Payee „Transfer : <Konto der Ursprungsbuchung>“, Memo der Ursprungsbuchung, ungeprüft) und Teil 1 „Datum der Quelle,
  Gegenbetrag“: bestätigt.
- F2 (Abweichung in Betrag oder Datum beim Verknüpfen): im Lauf keine Abweichung; die Regel bleibt als Schutz.
- Stufe 4, Bedingung 1 (Beobachtung ohne `import_id`, mit `transfer_transaction_id` = s): bestätigt, auch wenn die Quelle eine
  `import_id` trägt.
- Tabelle „Was heute an der Gegenseite geht“, Zeile Ziel wechseln („YNAB entfernt die bisherige andere Seite und legt im neuen
  Konto eine neue an“): widerlegt. Folge für das Modell: YNAB verschiebt die andere Seite mit derselben Id ins neue Konto,
  Payee, Betrag, Memo, Prüfvermerk, Flag und `import_id` bleiben.
- S5: beantwortet, die Variante „YNAB behält die Id und verschiebt“ trifft zu, von der Ursprungsseite und von der Gegenseite,
  in ein Tracking- und in ein Budget-Konto. Folge für das Modell: Ziel wechseln braucht kein Wegnehmen plus Neuanlage, kein
  `AwaitsCounterpartLink` und keine Stufe 4; die andere Seite wechselt in BB das Konto und bleibt mit ihrer YNAB-Id verknüpft
  (Ereignis an der anderen Seite statt `TransferCounterpartRemovedInBb` plus `TransferCounterpartAddedInBb`, Umverknüpfung
  entfällt). Der Spiegel zieht den Kontowechsel heute schon nach (`observe` vergleicht `AccountId`).
- S13 („YNAB löscht die andere Seite und legt eine neue an“): widerlegt, Folge wie bei S5; „Stufe 4 findet Y'“ entfällt für
  den Zielwechsel.
- Aufheben („YNAB entfernt die Gegenbuchung“, Delta mit gelöschter anderer Seite), von beiden Seiten, und Aufheben ohne Payee
  per PUT mit `payee_id` null: bestätigt.
- Löschen (ADR 0092 Punkt 4, bisher nur für eine Seite belegt): bestätigt für beide Seiten, auch mit einer Quelle mit
  `import_id`.
- M7 (YNAB löscht die andere Seite nicht mit): widerlegt, das Risiko tritt nicht ein. Folge für das Modell: S16 entfällt, BB
  pusht an der anderen Seite kein zweites DELETE (YNAB antwortet darauf 404).
- M1 (Löschen an der Gegenbuchung nimmt einen Bankimport mit): bestätigt (Quelle mit `import_id`).
- M2 (Ziel wechseln an der Gegenbuchung, „Import weg“): widerlegt in der Form, bestätigt im Schaden. Folge für das Modell: der
  Bankimport wird nicht gelöscht, sondern samt `import_id` ins neue Zielkonto verschoben; das Bankkonto weicht trotzdem von der
  Bank ab, R1 bleibt richtig, die Begründung lautet „verschoben“ statt „gelöscht“. Gilt heute schon in der Produktion, weil Ziel
  wechseln an der Gegenseite erlaubt ist.
- M3 (Aufheben an der Gegenbuchung nimmt die Quelle weg): bestätigt, belegt mit einer Quelle ohne `import_id`.
- Memo („YNAB führt sie je Seite“, „Memo wird nicht nachgeführt“): widerlegt. Folge für das Modell: YNAB zieht das Memo an der
  anderen Seite nach, von beiden Seiten. BB führt das Memo an der anderen Seite im selben Anhängen nach (wie den Betrag), sonst
  bringt der nächste Spiegel-Lauf es dort als Änderung aus YNAB. Flag und Prüfvermerk einer bestehenden Seite hat der Lauf nicht
  geändert, für sie bleibt „je Seite“ unbelegt.
- S4 (Wegnehmen vor dem Verknüpfen, YNAB löscht seine Gegenbuchung, der Spiegel kennt sie nicht): YNAB liefert die Löschung im
  Delta; der Spiegel muss eine gelöschte, unbekannte Id ohne Ereignis übergehen (wie modelliert).
- Delta-Abruf: nach jeder Handlung beide Seiten. Gelöschte Datensätze tragen `transfer_transaction_id` uneinheitlich (die direkt
  gelöschte oder aufgehobene Seite ohne, die mit gelöschte Seite beim DELETE mit). Folge für das Modell: Spiegel und Stufe 4
  stützen sich bei gelöschten Beobachtungen nicht auf `transfer_transaction_id`.

Einschränkungen des Probelaufs (Verifier, 2026-12-07):
- Das Budget „Test“ hat nur zwei offene Budget-Konten, das dritte Konto C war ein Tracking-Konto. Nicht direkt
  beobachtet ist ein Zielwechsel an der Ursprungsseite, bei dem Start- und Zielkonto der anderen Seite beide
  Budget-Konten sind. Sechs gleiche Beobachtungen in den anderen Kombinationen sprechen dafür, dass YNAB die Id auch
  dort behält.
- „Keine Ids in der Ausgabe“ gilt für die Zeilen des Tests. Der YNAB-Client loggt bei jedem DELETE den Pfad mit
  Budget- und Buchungs-Id in die lokale Konsole; ins Repo ist davon nichts gelangt.
- Die Abschnitte 1 bis 6 oben sind der Stand vor dem Probelauf. Wo dieser Abschnitt widerspricht (Ziel wechseln
  verschiebt mit derselben Id, Memo wird nachgeführt, M7 und S16 entfallen), gilt dieser Abschnitt.

Zweiter Lauf am 2026-12-07 (von Roman selbst gestartet, nach den Review-Fixes 3cede344): grün, 45 Anfragen im Lauf
und 13 beim Aufräumen, kein 429, danach keine Buchung des Probelaufs im Budget „Test“. Jetzt als Erwartung belegt,
vorher nur geloggt:
- Memo: Nach dem PUT an einer Seite tragen beide Seiten den gesendeten Text, an der Ursprungsseite und an der
  Gegenbuchung ausgelöst. YNAB führt das Memo an der anderen Seite nach.
- Nach dem Zielwechsel behält die andere Seite Payee-Bezug, Betrag, Memo, Prüfvermerk, Flag und `import_id`.
- Jedes Delta nach einer Handlung enthielt genau die berührten Seiten des Paars, keine fremden Einträge.
- Verweis und `import_id` in gelöschten Datensätzen wie im ersten Lauf (die direkt gelöschte Seite ohne Verweis, die
  mitgelöschte mit).
