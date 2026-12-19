---
id: ADR-0113
title: Gegenbuchung eines Übertrags in BB, der Übertrag als Paar gleichrangiger Buchungen, Spiegel-Stufe „Gegenbuchung aus BB“
scope: ledger
status: accepted
date: 2026-12-07
related_tasks: [ledger-g6x1m, ledger-q5p0v, ledger-r8b3k, ledger-n2c7d, ledger-s2f8v, ledger-w4r8t, ledger-xbgv2, ledger-g4d0b, ledger-s5ytq]
related_adrs: ["0112", "0016", "0021", "0089", "0091", "0092", "0015", "0083"]
---

# ADR-0113: Gegenbuchung eines Übertrags in BB, Paar und Spiegel-Stufe

## Context
ADR 0112 Punkt 5 (Roman, 2026-12-06): Die Gegenbuchung eines Übertrags legt BB ab sofort selbst an, auch mit YNAB-Ziel.
Bis dahin entstand beim Setzen eines Übertrags in BB nur die Quelle; die zweite Seite legte YNAB an, und der Spiegel brachte
sie als neue Buchung ins Zielkonto. Ohne YNAB fehlte sie, der Saldo des Zielkontos stimmte nicht. Das taktische Modell
(`research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md`) und der Probelauf ledger-q5p0v im Budget „Test“
belegen YNABs Verhalten: PUT und POST mit Übertrags-Payee legen die andere Seite an (Gegenbetrag, Datum und Memo der Quelle,
Payee „Transfer : <Konto>“, `uncleared`, `approved`, ohne Flag und `import_id`); ein Zielwechsel verschiebt die andere Seite mit
derselben Id ins neue Konto, von beiden Seiten; Aufheben und DELETE nehmen die andere Seite mit, ein zweites DELETE ergibt 404;
YNAB führt das Memo an der anderen Seite nach; gelöschte Datensätze tragen `transfer_transaction_id` uneinheitlich.
Roman entschied am 2026-12-07 F1 bis F4 sowie R1 und R2 (Task ledger-g6x1m).

## Decision
1. **Ein Übertrag ist ein Paar gleichrangiger Buchungen** (F3). Jede Seite bleibt ein eigener Stream. Die Seite, an der Roman
   handelt, ist für diese Handlung die Ursprungsbuchung; BB schreibt die Ereignisse der anderen Seite im selben `appendAndApply`
   unter der Schreib-Sperre. Die Planung ist rein: `Ledger.Domain.transferPairEvents` mit `TransferPairChange`
   (`CounterpartAdded`, `CounterpartMoved`, `CounterpartRemoved`, `MemoFollowed`). Als andere Seite zählt nur eine lebende,
   ungeteilte Buchung, die gegenseitig per `TransferEntryId` verknüpft ist (`wholeTransferPartner`); sonst verhält sich ein
   Übertrag wie vorher (andere Seite unbekannt).
2. **Drei neue Ereignisse**, Actor `UserInBb`, Version 1:
   - `TransferCounterpartAddedInBb`: Entstehung der Gegenbuchung im Kassenbuch-Konto des Ziels (F1: wie YNABs, also
     Gegenbetrag, Datum und Memo der Ursprungsbuchung, Payee „Transfer : <Konto der Ursprungsbuchung>“, `uncleared`,
     `approved`; sie zählt in „Zu prüfen“). `apply`: `TransferEntryId` = Partnerseite, `LinkedToYnab = false`,
     `AwaitsCounterpartLink = true`. Kein `CashExpenseAdded` mit Verweis, weil dieses an fünf Stellen „in BB erfasst, geht nach
     YNAB“ bedeutet.
   - `TransferCounterpartRemovedInBb` (Grund `PartnerDeleted` | `PartnerDiscarded` | `TransferCleared`): die andere Seite gilt
     als gelöscht. Kein `EntryDeletedInBb`, damit sie sich nicht allein wiederherstellen lässt.
   - `TransferCounterpartMovedInBb`: Zielwechsel an der Partnerseite, die andere Seite zieht ins Kassenbuch-Konto des neuen
     Ziels, dieselbe Buchung mit derselben YNAB-Verknüpfung (Probelauf: YNAB behält die Id). Das Modell sah hier Wegnehmen und
     Neuanlegen vor; der Probelauf hat das widerlegt.
3. **`EntryTransferTargetSetInBb` Version 2** mit `CounterpartEntryId: EntryId option` und `TransferPayeeId: string option`;
   `apply` setzt `TransferEntryId` auf die andere Seite. Version 1 liest sich unverändert (`None` bzw. `Some`).
4. **Zustand `Entry.AwaitsCounterpartLink`** (Spalte `awaits_counterpart_link`, Vorgabe 0): die Gegenbuchung wartet auf YNABs.
   Sie geht nie selbst nach YNAB: `retryPushToYnab` lehnt ohne Push ab, `AwaitsYnab` ist für sie `false` (keine Marke, kein
   „Erneut senden“), sie fehlt in „Buchung nicht in YNAB“ und „Zu tun“. Die Befehle sperren sie bis zum Verknüpfen über
   `LinkedToYnab` wie jede nicht verknüpfte Buchung. `EntryLinkedToYnab` beendet das Warten.
5. **Handlungen** (an jeder der beiden Seiten): Übertrag setzen (`setEntryTransfer`) und Neue Buchung als Übertrag
   (`addLedgerBooking`) legen die Gegenbuchung an; Ziel wechseln verschiebt die andere Seite; Aufheben (`setEntryCategory`),
   Löschen und Verwerfen nehmen sie weg; das Memo folgt. Mit YNAB-Ziel geht genau ein Aufruf an die Seite, an der Roman
   handelt, nie an die andere. Der Betrag folgt wie bisher erst nach erfolgreichem Update (ADR 0092). Aufheben ohne Payee vor
   dem Übertrag setzt „ohne Payee“ (ADR 0089 Punkt 3 fällt). Nach erfolgreichem PUT von `setEntryTransfer` stößt BB den Spiegel
   an (F4).
6. **R1**: Ziel wechseln und Aufheben lehnen ohne Ereignis und ohne YNAB-Aufruf ab, wenn die andere Seite ein Bankimport ist
   (Comdirect oder ING, an ihren Verknüpfungen erkannt): „Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort
   ändern.“ Beim Aufheben fiele der Import weg, beim Zielwechsel würde er samt `import_id` in ein anderes Konto verschoben
   (Probelauf I6); beides verfälscht das Bankkonto. Löschen bleibt erlaubt und nimmt auch einen Bankimport mit (F3).
7. **Vierte Match-Stufe „Gegenbuchung aus BB“** in `resolveEntry`, nach YNAB-Id, ImportId und offener Erfassung, kein Nachlauf:
   Eine Beobachtung ohne `import_id`, nicht gelöscht, mit `transfer_transaction_id` = s wird mit der Gegenbuchung verknüpft,
   wenn die Seite zu s bekannt ist (verknüpft oder vor der Schleife geplant über offene Erfassung oder ImportId, damit auch
   „Gegenbuchung im Batch vor der Quelle“ und „POST-Antwort verloren“ greifen), auf eine wartende, nicht gelöschte Gegenbuchung
   zeigt und diese im Konto der Beobachtung liegt. Ereignis `EntryLinkedToYnab` (Actor `YnabMirror`), danach `observe`. Weicht
   YNABs Stand in Betrag oder Datum ab, gilt er (F2), mit Beobachtung und Log-Zeile. Bei zwei Beobachtungen gewinnt die erste,
   die zweite wird neu angelegt, mit Log-Zeile. Gelöschte Beobachtungen nutzt die Stufe nicht. Scheitert der PUT beim
   Setzen, legt YNAB keine Gegenbuchung an; die Gegenbuchung in BB wartet dann bis zum ersten Spiegel-Lauf nach einem
   gelungenen „Erneut senden“ an der Ursprungsbuchung.

## Invarianten
- I1: Ein lebender ganzer Übertrag, der nach dieser Entscheidung entsteht, hat genau eine lebende andere Seite; beide zeigen
  aufeinander. Alt-Paare gelten ab der Verknüpfung durch den Spiegel.
- I2: Betrag der anderen Seite = minus Betrag; mit YNAB-Ziel nach erfolgreichem Update.
- I3: Gleiches Datum beim Anlegen.
- I4: Die andere Seite liegt im Kassenbuch-Konto des Ziels, ihr `TransferAccountId` ist das YNAB-Konto der Partnerseite.
- I5: Eine wartende Gegenbuchung geht nie selbst nach YNAB.
- I6: Je YNAB-Buchung höchstens eine Buchung in BB.
- I7: Nie bleibt eine Seite allein lebend: Löschen, Verwerfen und Aufheben nehmen die andere im selben Anhängen weg.

## Consequences
### Positive
- Ein Übertrag steht sofort in beiden Konten, die Salden stimmen vor dem Spiegel-Lauf.
- Der Weg ohne YNAB (ledger-n2c7d) braucht nur noch das Wegfallen der Ablehnungen.
- Der Handler-Test zählt Folgen von Handlungen an beiden Seiten gegen ein Fake-YNAB nach dem Probelauf auf.

### Negative
- Ein Fehler in der Stufe zeigt sich als doppelte Buchung im Zielkonto mit echten Daten (ADR 0112).
- Scheitert der PUT eines Zielwechsels, steht die andere Seite in BB schon im neuen Konto, in YNAB noch im alten. Der Spiegel
  liest nur YNABs Delta; YNAB hat an der Buchung nichts geändert, also bleibt sie in BB im neuen Konto, bis „Erneut senden“ an
  der handelnden Seite gelingt. Der Hinweis steht nur an der handelnden Seite. Liefert YNAB die andere Seite vorher aus anderem
  Grund im Delta, zieht `observe` sie auf YNABs Konto zurück, nach dem „Erneut senden“ wandert sie wieder. Ebenso beim Memo: die
  andere Seite behält das neue Memo, YNAB das alte.
- Zwischen Setzen und Spiegel-Lauf zeigt die wartende Gegenbuchung den Löschen-Knopf, der Befehl lehnt dort ab.
- Scheitert der PUT eines Aufhebens, ist die andere Seite in BB schon weggenommen, in YNAB lebt sie weiter, bis „Erneut senden“ an
  der handelnden Seite gelingt. Wird davor dasselbe Ziel neu gesetzt, legt BB eine weitere Gegenbuchung an, die dauerhaft wartet
  (Review-Lauf 2026-12-08, am Code nachgelesen; Kann-Sammlung ledger, entfällt am Schalter).

### Neutral
- Wiederherstellen holt die mit weggenommene andere Seite noch nicht zurück (R2, nur ohne YNAB-Ziel mit ledger-n2c7d); YNABs neue Gegenbuchung bringt
  der Spiegel wie bisher als neue Buchung.
- Alle Ablehnungen ohne YNAB-Ziel bleiben bis ledger-n2c7d, Übertragszeilen im Split bis ledger-s2f8v.

## Alternatives considered
- **`CashExpenseAdded` mit Verweis als Entstehung**: verworfen, die Gegenbuchung käme in offene Erfassungen, „Rückgängig“ und
  „Erneut senden“.
- **Wegnehmen und Neuanlegen beim Zielwechsel**: verworfen nach dem Probelauf (YNAB behält die Id), es bräuchte eine
  Umverknüpfung.
- **Nachlauf statt Stufe**: verworfen, `observe` hätte YNABs Gegenbuchung schon neu angelegt.
- **Ziel wechseln und Aufheben nur an der ursprünglich gesetzten Seite (R1 = C)**: verworfen (Roman).

## Nachtrag 2026-12-09 (ledger-n2c7d): das Paar ohne YNAB-Ziel
Ohne YNAB-Ziel gelten Punkt 1 (Paar, Planung `transferPairEvents`), Punkt 5 (Handlungen an jeder der beiden Seiten) und Punkt 6 (R1) ohne YNAB-Aufruf: BB legt die Gegenbuchung beim Setzen und bei „Neue Buchung“ an, verschiebt sie beim Zielwechsel, nimmt sie beim Aufheben, Löschen und Verwerfen weg und führt das Memo nach; I2 gilt sofort im selben Anhängen, weil es kein Update gibt, auf das der Betrag warten müsste. Punkt 4 ändert sich im Verhalten nicht: `TransferCounterpartAddedInBb` setzt `AwaitsCounterpartLink` auch ohne Ziel, die Marke bleibt gesetzt, weil kein Spiegel verknüpft, und hat keine sichtbare Folge (`AwaitsYnab` ist ohne Ziel immer `false`, ohne Ziel wartet keine Buchung auf YNAB); Memo, Prüfvermerk, Betrag, Ziel wechseln, Aufheben und Löschen gehen an ihr ohne Sperre. Sie fällt beim Rückbau mit dem Spiegel weg. Kennt BB die andere Seite nicht, lehnen Ziel wechseln, Aufheben, Löschen und Verwerfen ohne Ziel ab („BB kennt die andere Seite dieses Übertrags nicht.“), statt sich wie vor ledger-g6x1m zu verhalten. Der Satz unter „Neutral“, alle Ablehnungen ohne YNAB-Ziel blieben bis ledger-n2c7d, ist damit erledigt; offen bleiben Wiederherstellen ohne Ziel (R2, ledger-w4r8t) und Übertragszeilen im Split (ledger-s2f8v). In der Produktion hat der Fall ohne Ziel bis Etappe 4 Punkt 7 keinen Aufrufer.

## Nachtrag 2026-12-09 (ledger-w4r8t): Wiederherstellen ohne YNAB-Ziel
R2 ist ohne YNAB-Ziel umgesetzt als A: die mit weggenommene andere Seite kommt zurück, es entsteht keine neue. „Rückgängig“ an der gelöschten Seite eines ganzen Übertrags schreibt `EntryRestoredInBb` ohne YNAB-Ids an ihr und das neue Ereignis `TransferCounterpartRestoredInBb` (Version 1, Actor `UserInBb`, Payload nur `PartnerEntryId`) an der anderen Seite, in einem Anhängen. `apply` setzt nur `DeletedInYnab = false`, `linksFrom` stiftet nichts. Die andere Seite findet `wholeTransferPartnerEvenIfDeleted` (beide zeigen per `TransferEntryId` aufeinander, keine ist aufgeteilt); es zählt, ob sie gelöscht ist, nicht der Weg (Wegnehmen in BB oder Lösch-Beobachtung des Spiegels). Lebt sie, schreibt BB nur `EntryRestoredInBb`. Abweichend vom Modell vom 2026-12-07 gibt es keine Version 3 von `EntryRestoredInBb` mit `CounterpartEntryId` und kein `SupersededYnabTransactionId`: ohne Ziel lassen `EntryDeletedInBb` und `EntryRestoredInBb` ohne neue Id den Zustand samt `TransferEntryId` stehen, beide Seiten zeigen nach Löschen und Wiederherstellen weiter aufeinander; das Feld brauchte nur der Weg mit Ziel, dessen `apply` die Verknüpfung löst, und ein YNAB-Begriff hat in einem Ereignis ohne Ziel keinen Inhalt. Kennt BB die andere Seite nicht, auch wenn nur das Lösch-Ereignis das Ziel trägt, lehnt Wiederherstellen ohne Ziel mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab, statt eine Seite allein oder mit neuer Gegenbuchung (`TransferCounterpartAddedInBb`) wiederherzustellen: allein stünde eine Seite ohne Gegenbuchung im Kassenbuch, und neben einer neuen Gegenbuchung könnte eine vom Spiegel gelöschte alte stehen. Ist die andere Seite zusammengelegt, zurückgehalten oder hat sie einen offenen Ersatz, lehnt BB mit den Sätzen ab, die für die Buchung selbst gelten. Übertragszeilen im Split lehnen weiter ab (bis ledger-s2f8v). Mit YNAB-Ziel bleibt Wiederherstellen beim Stand nach ledger-g6x1m. In der Produktion hat der Fall ohne Ziel bis Etappe 4 Punkt 7 keinen Aufrufer.

## Nachtrag 2026-12-09 (ledger-s2f8v, beim Verfeinern beschlossen): Übertragszeilen im Split ohne YNAB-Ziel
Ohne YNAB-Ziel legt BB je Übertragszeile eines Splits eine Gegenbuchung im Konto des Zeilenziels an
(`TransferCounterpartAddedInBb`, `PartnerEntryId` ist die aufgeteilte Buchung, Betrag minus Zeilenbetrag, Datum der Buchung,
Memo der Zeile, sonst das der Buchung). Beim Speichern des Splits folgen die Gegenbuchungen im selben Anhängen: eine neue
Zeile legt an, eine entfernte oder zur Kategorie gewechselte Zeile nimmt weg (`TransferCleared`), ein geänderter Betrag
schreibt `EntryAmountChangedInBb`, ein geändertes Ziel verschiebt (`TransferCounterpartMovedInBb`). Eine Split-Zeile hat in
BB keine Id; BB ordnet Zeile und Gegenbuchung über Zielkonto und Betrag zu. Eine Zeilen-Id in `TransactionSplit` ist
verworfen (Vertrag mit dem Client, gespeicherte Ereignisse). `EntryRecategorized` Version 2 trägt
`SplitTransferCounterparts` als Option; ohne Ziel ersetzt sie die Zuordnung, mit Ziel und in Version 1 bleibt sie stehen.
Neue Schlüssel beginnen mit `bb:`. F3 gilt für Löschen auch an der Gegenbuchung einer Zeile (Roman): es nimmt die ganze
Split-Buchung samt aller Gegenbuchungen mit, auch einen Bankimport; Wiederherstellen holt die ganze Gruppe zurück. Ziel
wechseln, Aufheben und Betrag lehnen an der Gegenbuchung einer Zeile ab, abweichend von Punkt 5: die Zeile gehört dem Split
der Ursprungsbuchung. Kennt BB zu einer Übertragszeile keine Gegenbuchung, lehnen Split ändern, Löschen, Verwerfen und
Wiederherstellen ab; den Altbestand hat der Vollabruf der Generation 1 (ledger-nkwqb)
schon verknüpft, in der Produktion alle 210 Zeilen (gezählt am 2026-12-09, ledger-v7c6q verworfen). Mit YNAB-Ziel bleibt der Weg über
`pushSplitState` und `linkSplitTransferCounterparts`. Gebaut mit ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4
Punkt 7.

## Nachtrag 2026-12-09 (ledger-s2f8v, gebaut): Klarstellungen aus dem Bau
Ohne YNAB-Ziel steht beim Löschen einer Aufteilung mit Übertragszeilen `EntryDeletedInBb` immer an der aufgeteilten
Buchung, auch wenn Roman an der Gegenbuchung einer Zeile löscht; jede Gegenbuchung bekommt `TransferCounterpartRemovedInBb`
mit `PartnerEntryId` = aufgeteilte Buchung. „Rückgängig“ an einer mit weggenommenen Gegenbuchung holt die Gruppe über dieses
Löschen zurück. Als bekannt zählt eine Gegenbuchung, wenn sie in `SplitTransferCounterparts` steht und per `TransferEntryId`
auf die aufgeteilte Buchung zeigt; ob BB sie angelegt oder der Spiegel sie verknüpft hat, zählt nicht. Eine zusammengelegte
Gegenbuchung gilt beim Ändern als gesperrt, nicht als unbekannt. Ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7.

## Nachtrag 2026-12-13 (ledger-xbgv2): der Import ersetzt die Gegenbuchung beim Abruf
Ohne YNAB-Ziel prüft der Abruf (Comdirect, ING) in `pushBankImports` unter der Schreib-Sperre jeden neuen Umsatz gegen die offenen Gegenbuchungen im Kassenbuch-Konto des Ziels, bevor eine Wartemarke der Duplikatprüfung geschrieben wird. Offen ist eine Gegenbuchung, deren erstes Ereignis `TransferCounterpartAddedInBb` ist, die kein Bankimport ist, lebt und ganzer Partner einer lebenden Buchung ist (`wholeTransferPartner`; die Gegenbuchung einer Split-Zeile ist es nie). Treffer: gleiches Konto, genau gleicher Betrag, höchstens 4 Kalendertage Abstand; bei mehreren der kleinste Abstand, dann die früher angelegte; treffen zwei Umsätze eines Abrufs dieselbe, ersetzt der erste. Eine Wartemarke „Bei der ING geändert?“ schließt das Ersetzen aus. Im selben Anhängen nach der Entstehung des Imports (ohne Regel-Schritte, Payee der Bank) stehen `EntryTookOverTransferCounterpartOnImport` am Import, `TransferCounterpartRemovedInBb` mit dem neuen Grund `ReplacedByImport` an der Gegenbuchung und `TransferCounterpartReplacedOnImport` an der Partnerseite, mit dem Actor des Imports. Damit gilt I1 weiter: der Import ist die eine lebende andere Seite. Rückgängig (Actor `UserInBb`) schreibt `CounterpartTakeoverRevokedInBb` an allen drei Buchungen und am Import `EntryHeldAsPossibleDuplicate` mit der Gegenbuchung als Treffer; es geht nur, solange das Ersetzen das jüngste Ereignis am Import und das Umhängen das jüngste an der Partnerseite ist. Abweichend von Punkt 6 lehnt Aufheben ohne YNAB-Ziel nicht mehr ab, wenn beide Seiten Bankimporte sind (Review-Lauf 2026-12-13, Entscheidung Roman: ist nur die andere Seite ein Bankimport, etwa beim Aufheben an BBs Gegenbuchung, bleibt R1): BB löst die Verbindung (`TransferCounterpartUnlinkedInBb`, die andere Seite bleibt als normale Buchung ohne Kategorie mit ihrem Payee stehen), statt sie wegzunehmen; I7 gilt für diesen Fall nicht, weil die andere Seite danach kein Übertrag mehr ist. Ziel wechseln lehnt weiter ab (R1), Löschen bleibt wie in F3. Mit YNAB-Ziel ändert sich nichts. In der Produktion hat der Fall ohne Ziel bis zum Schalter „ohne YNAB“ keinen Aufrufer.

## Nachtrag 2026-12-13 (ledger-g4d0b): Verbinden beim Setzen, Kategorie beim Lösen zurück
Ohne YNAB-Ziel sucht `setEntryTransfer` an einer Buchung, die noch kein Übertrag ist, vor dem Anlegen einer Gegenbuchung im Kassenbuch-Konto des Ziels eine passende Buchung (`Ledger.Domain.transferLinkFor`). Passend heißt: genau der Gegenbetrag, höchstens 4 Kalendertage Abstand, nicht weggenommen oder zusammengelegt, kein Übertrag (weder Gegenkonto noch Gegenbuchung), nicht aufgeteilt, keine Wartemarke „doppelt?“ und nicht die Buchung selbst. Bei mehreren gewinnt der kleinste Abstand, dann die früher angelegte. Gibt es eine, verbindet BB sie als andere Seite: `EntryTransferTargetSetInBb` (Version 2) zeigt mit `CounterpartEntryId` auf sie, und im selben Anhängen steht an ihr das neue Ereignis `TransferCounterpartLinkedInBb` (Version 1, Actor `UserInBb`, Payload `PartnerEntryId`, `PartnerYnabAccountId`, `PartnerAccountName`, `PreviousCategory`). Sie bekommt Gegenkonto und Partnerseite, ihre Kategorie fällt weg. Payee, Betrag, Datum, Memo, Prüfvermerk und `Cleared` bleiben, ihr Payee wird der Payee vor dem Übertrag, und `AwaitsCounterpartLink` bleibt `false`. Beim Verbinden folgt das Memo nicht. Damit gelten I1 und I2, I3 dagegen nicht: Die beiden Seiten dürfen bis zu 4 Tage auseinander liegen. Ohne passende Buchung bleibt es bei `TransferCounterpartAddedInBb`. „Neue Buchung“ als Übertrag und Übertragszeilen im Split verbinden nie. Ein Paar gilt als verbunden, wenn das jüngste paarbildende Ereignis einer der beiden Seiten `TransferCounterpartLinkedInBb` auf die andere ist. Aufheben an einem solchen Paar löst ohne YNAB-Ziel immer, an jeder Seite und auch ohne Bankimport (abweichend vom Stand nach ledger-xbgv2, dort nur bei zwei Bankimporten). `TransferCounterpartUnlinkedInBb` trägt dabei im neuen optionalen Feld `NewCategory` die Kategorie, die die gelöste Seite von vor dem Paar hatte: an der verbundenen Seite `PreviousCategory`, an der Seite, an der damals gesetzt wurde, die `OldCategory` des Setzens. Ältere Ereignisse ohne das Feld lesen sich ohne Kategorie. I7 gilt für das gelöste Paar nicht, weil die andere Seite danach kein Übertrag mehr ist. Ziel wechseln lehnt bei einem Bankimport als anderer Seite weiter ab (R1). Löschen nimmt die andere Seite mit (F3), Wiederherstellen holt beide verbunden zurück. Mit YNAB-Ziel sucht BB nie, weil YNABs API beim Setzen eines Übertrags stets eine neue Gegenbuchung anlegt. In der Produktion hat der Fall ohne Ziel bis zum Schalter „ohne YNAB“ keinen Aufrufer.

Nachtrag Review-Lauf ledger-g4d0b (2026-12-13, Entscheidung Roman): Ziel wechseln an einer Seite eines durch Verbinden entstandenen Paars lehnt ohne Ereignis ab (`linkedPairRetargetReason`), statt die verbundene Buchung ins neue Zielkonto zu verschieben; eine verbundene Buchung stand schon vorher in ihrem Konto und darf es nicht verlassen. Fehlt das eigene Konto im Kassenbuch, lehnt Übertrag setzen ab (`transferSetAccountUnknownText`). Mit YNAB-Ziel gibt es kein verbundenes Paar, weil das Umschalten auf „ohne YNAB“ keinen Rückweg hat.

## Nachtrag 2026-12-13 (ledger-s5ytq): Verwerfen und Memo bei einer vorhandenen Buchung als anderer Seite
Ohne YNAB-Ziel unterscheidet `Ledger.Domain.transferPairOrigin`, ob ein Paar BBs eigene Gegenbuchung hat oder eine vorhandene Buchung. Eine vorhandene Buchung ist entweder beim Setzen verbunden (`linkedPairCategoryOnUnlink` erkennt das Paar) oder ein Import, der die Gegenbuchung ersetzt hat (das jüngste paarbildende Ereignis einer Seite ist `EntryTookOverTransferCounterpartOnImport` auf die andere). Alle anderen Paare zählen als Paare mit eigener Gegenbuchung, auch nach einem zurückgenommenen Ersetzen und aus der Zeit mit YNAB-Ziel. Verwerfen einer Erfassung, deren andere Seite eine vorhandene Buchung ist, löst die Verbindung (`TransferCounterpartUnlinkedInBb` mit der Kategorie von davor; ein Import, der ersetzt hat, bleibt ohne Kategorie), statt sie wegzunehmen. Sie lebt weiter, ist kein Übertrag mehr und behält Payee und Memo. Fehlt das Konto der Erfassung im Kassenbuch, lehnt Verwerfen ohne Ereignis ab. Das Memo folgt nur im Paar mit BBs eigener Gegenbuchung, dort in beide Richtungen; im Paar mit einer vorhandenen Buchung folgt es in keine Richtung. Damit gilt für das Memo nicht mehr der Satz aus dem Nachtrag ledger-g4d0b, nach dem Verbinden verhalte sich das Paar wie jedes andere (Entscheidung Roman 2026-12-13). Löschen bleibt wie in F3, mit YNAB-Ziel ändert sich nichts. In der Produktion hat der Fall ohne Ziel bis zum Schalter „ohne YNAB“ keinen Aufrufer.

Nachtrag Review-Lauf ledger-s5ytq (2026-12-13): Ziel wechseln ohne YNAB-Ziel lehnt bei jedem Paar mit vorhandener Buchung ab (`linkedPairRetargetReason`), auch am Import, der die Gegenbuchung ersetzt hat. Vorher zog ein neues Ziel den Import als Übertrag ins neue Konto, und Verwerfen der Erfassung hätte danach den Bankimport weggenommen. An der Partnerseite eines ersetzten Paars ist die andere Seite der Bankimport; dort lehnt der Befehl wie bisher mit R1 ab, weil Aufheben erst am Import die Verbindung löst. In der Produktion ohne Aufrufer bis zum Schalter „ohne YNAB“.

## Nachtrag 2026-12-19 (ADR 0118)
Die Partnerseite eines Paars trägt ihr Ziel künftig als Kassenbuch-Konto-Id (Schritte ledger-bvrw9, ledger-pjqs6, ledger-fb961); alte Ereignisse löst der Decoder beim Laden auf.
