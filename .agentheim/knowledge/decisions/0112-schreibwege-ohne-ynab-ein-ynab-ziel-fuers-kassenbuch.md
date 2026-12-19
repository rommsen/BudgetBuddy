---
id: ADR-0112
title: Schreibwege ohne YNAB; eine Entscheidung „YNAB-Ziel“ fürs Kassenbuch, ohne Ziel schreibt nur BB, die Gegenbuchung eines Übertrags legt BB ab sofort selbst an
scope: global
status: superseded
superseded_by: [0119]
date: 2026-12-06
related_tasks: [ledger-p4n7c, ledger-t8k2h, ledger-w3r9d, ledger-g6x1m, ledger-s2f8v, ledger-c9j4q, banking-import-m7b3z, ledger-n2c7d, ledger-w4r8t, ynab-sync-t62zr, ynab-sync-f21nv]
related_adrs: ["0106", "0111", "0021", "0091", "0016", "0066", "0068", "0088"]
---

# ADR-0112: Schreibwege ohne YNAB

## Context
Etappe 4 Punkt 4 (ADR 0106): Ab dem 2. Februar 2027 gibt es YNAB nicht mehr. Die Bestandsaufnahme vom 2026-12-06 am
Code zeigt drei Gruppen von Schreibwegen im Kassenbuch:

- **Feld-Push auf eine verknüpfte Buchung** (Kategorie, Memo, Payee, Betrag, Prüfvermerk, Lena fragen, Übertrag
  setzen, je einzeln, für eine Auswahl, als Rückgängig und als „Erneut senden“). BB schreibt das Ereignis und pusht
  dann. Scheitert der Push oder fehlt die Verknüpfung, entsteht ein Fehlschlag-Ereignis und die Buchung zeigt „nicht in
  YNAB“.
- **YNAB zuerst** (Verwerfen einer Erfassung nach ADR 0091, Löschen, Wiederherstellen, Split). Ohne YNAB lehnt BB ab.
  Die Ereignisse `EntryDiscardedInBb` und `EntryDeletedInBb` tragen YNABs Buchungs-Id als Pflichtfeld.
- **Neuanlage** (Neue Buchung, Bob, „Ist neu“, Import-Sammelpush) über den Kern `addCashExpenseWith`: Ereignis, Push,
  dann Verknüpfung oder Fehlschlag.

Eine gemeinsame Stelle, die über das YNAB-Ziel entscheidet, gibt es im Kassenbuch nicht: Rund ein Dutzend
Push-Fabriken in `Api.fs` und `BotApi.fs` lesen Token und Budget je selbst. Der Zustand „noch nicht in YNAB“ folgt aus
`Entry.LinkedToYnab` und sperrt Betrag, Payee, Split, Übertrag, Löschen und Verwerfen.

Die Gegenbuchung eines Übertrags legt heute YNAB an. Der Spiegel bringt sie als neue Buchung ins Zielkonto und
verknüpft beide Seiten über YNABs `transfer_transaction_id` (`EntryTransferCounterpartObservedInYnab`).

Für die Seite Kategorien gilt das Muster schon (ADR 0111 Punkt 7, budgeting-w6s2a): `Categories.ynabTarget`
entscheidet an einer Stelle, mit Ziel bleibt alles wie heute, ohne Ziel schreibt nur BB.

## Decision
1. **Eine Entscheidung „YNAB-Ziel aktiv“ für alle Schreibwege.** Eine Funktion in einem eigenen Modul entscheidet es,
   heute aus Token und Budget in den Einstellungen. Die Kategorie-Befehle (`Categories.ynabTarget`), alle
   Push-Fabriken des Kassenbuchs, Bob und der Import-Push fragen nur sie. Etappe 4 Punkt 7 hängt sie an den Schalter
   „ohne YNAB“.
2. **Mit YNAB-Ziel bleibt jeder Schreibweg unverändert**, mit einer Ausnahme (Punkt 5). YNAB ist bis zum 1. Februar
   Rückweg und Vergleich.
3. **Ohne YNAB-Ziel schreibt nur BB (Roman, 2026-12-06).** Der Befehl schreibt sein Ereignis, es gibt keinen Push,
   kein Fehlschlag-Ereignis, keinen Spiegel-Auslöser und keine Vormerkung für ein späteres Senden. Folge für den
   Rückweg nach dem Probelauf: Schaltet Roman zurück, kennt YNAB die Änderungen aus dem Probelauf nicht, und der
   nächste Spiegel-Lauf überschreibt sie an verknüpften Buchungen mit YNABs Stand. Das ist hingenommen.
4. **Ohne YNAB-Ziel ist keine Buchung „offen“.** Der abgeleitete Begriff heißt „wartet auf YNAB“: nicht verknüpft und
   YNAB-Ziel aktiv. Er ersetzt `not LinkedToYnab` in den Sperren und in der Lesesicht (Zeilenmarke, Detailleiste,
   „Zu tun“, Zähler nach dem Abruf). Befehle, die heute zuerst YNAB brauchen, schreiben ohne Ziel direkt: Verwerfen,
   Löschen und Wiederherstellen ohne YNAB-Aufruf (die Ereignisse tragen YNABs Id dann nicht, neue Schema-Version),
   Split ohne Verknüpfungszwang, die Prüfung auf ein Tracking-Konto entfällt, ein Übertragsziel braucht keine
   Übertrags-Payee, eine unbekannte Kategorie wird nicht mehr bei YNAB nachgeschlagen.
5. **Die Gegenbuchung eines Übertrags legt BB ab sofort selbst an, auch mit YNAB-Ziel (Roman, 2026-12-06).** Ein
   Entscheidungs-Ereignis legt sie als eigene Buchung im Zielkonto an, mit Verweis auf die Quelle. BB führt sie bei
   jeder Folgeänderung der Quelle nach (Betrag, Ziel wechseln, Übertrag aufheben, Löschen, Wiederherstellen). Eine
   Gegenbuchung wird nie selbst gepusht. Mit YNAB-Ziel legt YNAB weiter seine eigene an: Der Spiegel verknüpft YNABs
   Gegenbuchung über `transfer_transaction_id` und die Quelle mit der von BB angelegten, statt eine zweite Buchung
   anzulegen. Der neue Weg läuft damit vor dem Termin mit echten Daten.
6. **Übertragszeilen in einem Split gehören dazu (Roman, 2026-12-06).** Jede Übertragszeile bekommt ihre eigene
   Gegenbuchung im Zielkonto und wird bei einer Änderung des Splits nachgezogen. Das kommt als eigene Task nach dem
   einfachen Übertrag.
7. **Bob ohne YNAB-Ziel (Roman, 2026-12-06).** Der Commit bucht ohne Push und antwortet `pushed_to_ynab: false` und
   `push_error: null`. Der Vertrag aus ADR 0066 bleibt, die Grenzen aus ADR 0068 bleiben unberührt.
8. **Der Import-Push gehört zu diesem Punkt**, nicht zu Punkt 3: `banking-import-rw1j5` ersetzt nur das Lesen für die
   Duplikatprüfung. Der Import-Push ohne Ziel kommt nach rw1j5, weil beide dieselben Dateien ändern.
9. **Nicht Teil dieses Punkts:** die Sperren durch YNABs `Reconciled` und ein eigener Abgleich (Punkt 5), der Schalter
   selbst und der Rückbau (Punkt 7), Konto anlegen und schließen (Rest von Punkt 2).

## Consequences
### Positive
- Punkt 7 legt für die Schreibwege nur einen Schalter um.
- Die Gegenbuchung ist vor dem Termin im echten Betrieb erprobt, ein Übertrag steht sofort in beiden Konten.
- Bob und der Client behalten ihre Verträge.

### Negative
- Ein Fehler in der Verknüpfung von BBs und YNABs Gegenbuchung zeigt sich als doppelte Buchung im Zielkonto, mit
  echten Daten.
- Änderungen aus dem Probelauf gehen beim Zurückschalten an verknüpften Buchungen verloren.
- `Ledger/CommandHandlers.fs` und `Api.fs` stecken in fast jeder Task, parallel baubar ist wenig.

### Neutral
- Der Fall „ohne YNAB-Ziel“ hat in der Produktion bis Punkt 7 keinen Aufrufer, außer bei der Gegenbuchung (Punkt 5),
  die in beiden Fällen gleich angelegt wird.
- Nach dem Rückbau entfallen Fehlschlag-Ereignisse, „Erneut senden“ und der Begriff „wartet auf YNAB“.

## Alternatives considered
- **Änderungen ohne Ziel vormerken** (ausgeblendeter Fehlschlag, beim Zurückschalten „Erneut senden“). Verworfen
  (Roman): mehr Bau und tote Zustände nach dem Termin für einen Rückweg, der nicht der Plan ist.
- **Gegenbuchung nur ohne YNAB-Ziel anlegen.** Verworfen (Roman): Der Weg wäre bis zum Probelauf nur per Test belegt.
- **Übertragszeilen im Split ohne YNAB sperren.** Verworfen (Roman).
- **Ein neues Feld in Bobs Antwort.** Verworfen (Roman): ändert den Vertrag, Bob müsste es kennen.
- **Den Schalter zuerst bauen und die Schreibwege danach.** Verworfen: Ohne die Schreibwege ließe sich mit dem
  Schalter nichts buchen.

## Nachtrag 2026-12-07 (ledger-g6x1m)
Punkt 5 ist mit YNAB-Ziel gebaut (ADR 0113): BB legt die Gegenbuchung beim Setzen und bei „Neue Buchung“ als Übertrag
selbst an, pusht sie nie, und der Spiegel verknüpft YNABs Gegenbuchung über die vierte Match-Stufe „Gegenbuchung aus BB“.
Nachgeführt werden Ziel wechseln (die andere Seite wird verschoben, YNAB behält die Id, Probelauf ledger-q5p0v), Aufheben,
Löschen, Verwerfen und das Memo, an jeder der beiden Seiten; der Betrag wie bisher nach erfolgreichem Update. Mit YNAB-Ziel
geht genau ein Aufruf an die Seite, an der Roman handelt. Wiederherstellen folgt mit ledger-r8b3k, der Fall ohne YNAB-Ziel
mit ledger-n2c7d, Übertragszeilen im Split mit ledger-s2f8v. Die Ausnahme von Punkt 2 („mit YNAB-Ziel bleibt jeder
Schreibweg unverändert“) umfasst damit auch R1 (Ziel wechseln und Aufheben lehnen ab, wenn die andere Seite ein Bankimport
ist) und F4 (`setEntryTransfer` stößt nach erfolgreichem PUT den Spiegel an).

## Nachtrag 2026-12-08 (Roman): neue Fähigkeiten nur noch ohne YNAB-Ziel
Anlass: Der Review-Lauf über ledger-g6x1m fand fast nur Fehler im Zwischenzustand „BB hat geschrieben, YNAB noch nicht“
(gescheiterter PUT, „Erneut senden“, Verknüpfen über den Spiegel). Diesen Zustand gibt es ohne YNAB-Ziel nicht, und
alles, was ihn absichert, fällt am Schalter (Etappe 4 Punkt 7) weg. Roman will bis zum Schalter in YNAB nichts mehr
tun, außer BB hat einen Fehler gemacht.

Regel für den Rest von Etappe 4: Eine neue Fähigkeit wird nur für den Fall ohne YNAB-Ziel gebaut. Mit YNAB-Ziel bleibt
der Stand, der heute in der Produktion läuft. Ein Weg, der mit YNAB funktioniert, wird nicht durch einen ersetzt, der
am Schalter wegfällt.

Folgen:
- Punkt 5 bleibt, wie mit ledger-g6x1m gebaut (ADR 0113); zurückgebaut wird nichts. Die verworfene Alternative
  „Gegenbuchung nur ohne YNAB-Ziel anlegen“ gilt damit für alles Weitere.
- Punkt 6 (Übertragszeilen im Split) gilt nur ohne YNAB-Ziel. Mit Ziel bleibt der Weg über `pushSplitState`, YNABs
  Gegenbuchung und `linkSplitTransferCounterparts` (ledger-s2f8v umgeschnitten).
- ledger-r8b3k (Wiederherstellen holt die andere Seite zurück, mit Ziel) ist gestrichen. Der BB-Teil steht in
  ledger-n2c7d, nur ohne Ziel. Mit Ziel bringt der Spiegel die andere Seite weiter als neue Buchung; die Bank-Referenz
  eines mit weggenommenen Imports geht dabei verloren, hingenommen bis zum Schalter.
- Geschlossen ohne Bau, weil sie nur den Betrieb mit YNAB betreffen: ledger-h7de3 (Fehlertexte für Token und rohe
  YNAB-Antworten), ynab-sync-c7aag (YNABs Payee-Zuordnung), ledger-v7h3c (Aufheben mit gescheitertem PUT, jetzt
  Kann-Zeile).
- Gilt auch für noch nicht verfeinerte Punkte: Konto anlegen und schließen nur ohne Ziel; die Sperren durch
  `Reconciled` (Punkt 5 des Fahrplans) nur ohne Ziel aufheben.
- Preis: Diese Wege laufen vor dem Schalter nicht mit echten Daten gegen YNAB, sie sind nur durch Tests belegt.

## Nachtrag 2026-12-09 (ledger-n2c7d): Übertrag ohne YNAB-Ziel
Ohne YNAB-Ziel führt BB beide Seiten eines Übertrags allein. Übertrag setzen, Ziel wechseln, Aufheben, Betrag ändern, „Neue Buchung“ als Übertrag, Verwerfen und Löschen schreiben die Ereignisse beider Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne Fehlschlag und ohne Spiegel-Auslöser; der Betrag der anderen Seite folgt im selben Anhängen. Das Ziel prüft BB nur gegen die eigene Kontenliste (`Ledger.Persistence.loadAccounts`, `Validation.checkTransferTargetInLedger`), ohne Übertrags-Payee und ohne YNABs Payee-Liste; ein unbekanntes oder geschlossenes Ziel und das eigene Konto lehnen mit den festen Sätzen wie mit Ziel ab. Schlüssel des Ziels bleibt die YNAB-Konto-Id, der Umstieg auf BBs Konto-Id gehört zu „Konto anlegen ohne YNAB“. `EntryTransferTargetSetInBb` steht dann in Version 2 ohne `TransferPayeeId`; es gibt keine neue Ereignisart und keine neue Version. Je Befehl ist der Weg ohne Ziel ein eigener Zweig neben dem Weg mit Ziel (`setTransferWithoutYnab`, `clearTransferWithoutYnab`, `transferAmountWithoutYnab`, `addTransferBookingWithoutYnab`, in Verwerfen und Löschen `removalRefusalWithoutYnab`), damit am Schalter Zweige wegfallen statt umgebaut zu werden. Die Sätze „Ein Übertrag lässt sich ohne YNAB noch nicht setzen/aufheben/erfassen.“ und „Der Betrag eines Übertrags lässt sich ohne YNAB noch nicht ändern.“ sind entfallen; „… verwerfen.“ und „… löschen.“ gelten nur noch für Übertragszeilen im Split (bis ledger-s2f8v), „… wiederherstellen.“ für jeden Übertrag bis ledger-w4r8t. Kennt BB die andere Seite nicht (Alt-Übertrag ohne Verweis), lehnen Ziel wechseln, Aufheben, Löschen und Verwerfen mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab, der Betrag mit dem Sperrsatz des Lesepfads (`amountTransferUnlinkedReason`). R1 gilt auch ohne Ziel. Mit YNAB-Ziel bleibt jeder Weg unverändert. In der Produktion sind Token und Budget eingerichtet, der Fall ohne Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer.

## Nachtrag 2026-12-09 (ledger-w4r8t): Wiederherstellen eines Übertrags ohne YNAB-Ziel
Ohne YNAB-Ziel holt Wiederherstellen einen ganzen Übertrag an beiden Seiten in einem Anhängen zurück (`EntryRestoredInBb` ohne YNAB-Ids und `TransferCounterpartRestoredInBb`, ADR 0113 Nachtrag ledger-w4r8t), als eigener Zweig `restoreTransferWithoutYnab` neben dem Weg mit Ziel; „Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“ gilt nur noch für Übertragszeilen im Split, ihre Gegenseite und die Gegenbuchung einer Zeile (bis ledger-s2f8v), ein Übertrag ohne bekannte andere Seite lehnt mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab. Ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7.

## Nachtrag 2026-12-09 (ledger-s2f8v, beim Verfeinern beschlossen): Punkt 6 ohne YNAB-Ziel
Punkt 6 wird ohne YNAB-Ziel mit ledger-s2f8v umgesetzt (ADR 0113, Nachtrag ledger-s2f8v). Mit der Task entfallen
`splitTransferWithoutYnabReason` und die Sätze zu Löschen, Verwerfen und Wiederherstellen für Übertragszeilen im Split.
Neu ist „BB kennt die Gegenbuchung dieser Übertragszeile nicht.“ für Alt-Splits ohne bekannte Gegenbuchung. In der Produktion
gibt es keinen solchen Split: der Vollabruf der Generation 1 (ledger-nkwqb) hat alle 210 Übertragszeilen verknüpft
(gezählt am 2026-12-09), ledger-v7c6q ist verworfen.

## Nachtrag 2026-12-11 (ynab-sync-t62zr): Punkt 1 hängt am Schalter „ohne YNAB“
Etappe 4 Punkt 7, Teil 1. Die Entscheidung „YNAB-Ziel aktiv“ bekommt den Schalter als dritten Wert: die Einstellung
`without_ynab_since` (Zeitpunkt des Umschaltens in UTC, Zustand nach ADR 0083), einmal gesetzt, nie zurückgesetzt; jeder
Wert, der nicht leer ist, gilt als gesetzt. `YnabTarget.explain token budget withoutYnabSince` gibt mit gesetztem
Schalter nie ein Ziel, egal was in Token und Budget steht; ohne Schalter entscheidet es wie vorher. Ohne Ziel nennt es den
Grund (`WithoutYnab`, `TokenMissing`, `BudgetMissing`), `YnabTarget.resolveWith` liest die drei Einstellungen dafür,
`readWith` und `activeWith` folgen. Kein Endpoint setzt den Schalter; das Umschalten (Knopf, letzter Vollabruf,
Bestätigung) kommt mit ynab-sync-f21nv, bis dahin hat „ohne YNAB“ in der Produktion keinen Aufrufer. Den Token liest BB mit
dem Schalter nicht mehr, gespeichert bleibt er bis zum Rückbau.

Jede Stelle, die YNAB ruft oder das Ziel braucht, läuft über diese eine Entscheidung:
- Schreibwege des Kassenbuchs, Bob, „Ist neu“, Import-Ziel und Import-Push (`ynabPushWith`, `ynabTargetActive`,
  `importTargetOfAccountWith`, `BotApi`): unverändert über `readWith`, sie folgen von selbst.
- Spiegel (`Ledger.CommandHandlers.mirrorYnabBudget` über `mirrorYnabBudgetWith`, damit `triggerMirrorInBackground` und
  der Spiegel vor „Erneut senden“): ohne Ziel kein Lauf und kein Lauf-Status, mit dem Schalter das Ergebnis „BB läuft ohne
  YNAB.“; Öffnen des Kassenbuchs, PWA im Vordergrund, Push und Bob lösen so keinen Lauf aus.
- „Erneut senden“ (`retryPushToYnabWith`): mit dem Schalter „BB läuft ohne YNAB.“ ohne Push, Spiegel und Ereignis;
  es liest das Ziel je Aufruf einmal (`resolveWith`), `entryPushFor` baut den Push aus demselben Ergebnis statt aus den
  beiden Schlüsseln als Zeichenkette.
- Budget-Seite (`budgetApiWith`): liest das Ziel je Anfrage über `readWith` und gibt es an die Wege weiter
  (`budgetFrameFor`, `budgetMonthFor`, `syncBudgetMonthFor`, `destinationFor`, `targetCheckWith` und alle Befehle tragen
  das Ziel statt Token und Budget). `retryTargetToYnab` und `writeAllTargetsToYnab` fragen `resolveWith` und melden ohne
  Ziel den Grund als Satz, mit dem Schalter „BB läuft ohne YNAB.“.
- Seite Kategorien (`Categories.ynabTarget`): bekommt das Ziel aus `readWith`.
- Übernahme, YNAB-Referenz und Anker (`ynabAccessWith`): liefern mit dem Schalter `TakeoverOutcome.WithoutYnab`, der Dienst
  ruft YNAB nicht, schreibt keine Log-Zeile und prüft nach 6 Stunden neu.
- Einstellungen: Budget-Liste und Budget-Details (`withYnabToken`) und „Verbindung testen“ (`testYnabConnectionWith`)
  brauchen nur den Token (`YnabTarget.tokenWith`) und antworten mit dem Schalter „BB läuft ohne YNAB.“ ohne YNAB-Aufruf.
  „Token speichern“ (`saveYnabTokenWith`) antwortet mit dem Schalter mit demselben Satz, ohne YNAB-Aufruf und ohne zu
  speichern (Review-Fix).
- `YnabTarget.settingsWith` ist privat: keine Stelle außerhalb liest Token und Budget roh, um selbst zu entscheiden. Die
  Anzeige der Einstellungen (`loadAppSettingsFrom`) liest die Schlüssel weiter für sich und entscheidet nichts.

Die Zielkonten von Bob und Abruf bleiben YNAB-Konto-Ids in den Einstellungen und lösen sich über `ledger_accounts` auf,
ohne YNAB-Aufruf. Der Client lädt die Kategorien für Regeln und Kassenbuch auch ohne YNAB-Budget; der Vertrag von
`getCategories` behält die Budget-Id, der Server liest sie nicht.

## Nachtrag 2026-12-12 (ynab-sync-f21nv): das Umschalten setzt den Schalter
Etappe 4 Punkt 7, Teil 2. Den Schalter „ohne YNAB“ setzt der Endpoint `SettingsApi.leaveYnab` hinter dem Knopf „Ohne YNAB
weiter“ der Karte „YNAB Verbindung“ in den Einstellungen, mit Rückfrage und ohne Rückweg (Roman, 2026-12-11). Damit hat
der Fall ohne YNAB-Ziel in der Produktion einen Aufrufer: sobald Roman bestätigt hat, folgen alle Stellen aus dem Nachtrag
ynab-sync-t62zr. Ablauf (`LeaveYnab.leaveYnabWith`, eine eigene Sperre, zwei gleichzeitige Aufrufe ergeben einen Lauf):
1. Ist der Schalter schon gesetzt, ändert sich nichts, das Ergebnis nennt den ersten Zeitpunkt.
2. Mit letztem Abgleich läuft zuerst der Spiegel über den Weg von „Jetzt spiegeln“ (`mirrorYnabBudget`). Scheitert er,
   wird nichts gesetzt und nichts deaktiviert; die Karte bietet danach „Ohne letzten Abgleich umschalten“ an, das nach dem
   letzten gelungenen Spiegel-Lauf weitermacht.
3. Unter der Sperre der Kategorie-Befehle deaktiviert BB jede in YNAB ausgeblendete Kategorie und Gruppe, die in BB noch
   aktiv ist, mit den Prüfungen der Seite Kategorien (ADR 0088 Punkt 2, ADR 0111 Punkt 8); lehnt die Prüfung ab, bleibt
   sie aktiv und steht mit Grund im Ergebnis.
4. In einer Transaktion setzt BB YNABs Merkmal „ausgeblendet“ in der Kategorienliste überall auf 0 und den Schalter auf
   den Zeitpunkt (Roman, 2026-12-12). Weil danach kein Spiegel mehr läuft, schreibt niemand das Merkmal wieder, und jede
   Stelle, die nach ihm filterte (Seite Kategorien, Picker, Budget-Seite, Bob), zeigt diese Kategorien als in BB
   deaktiviert oder, mit Geld, als aktiv. Der Filtercode selbst bleibt bis zum Rückbau stehen.

Verworfen: das Merkmal stehen lassen und erst beim Rückbau entfernen (eine ausgeblendete Kategorie mit Geld bliebe bis
dahin unsichtbar); Deaktivieren über `setCategoryActiveWith` (sucht nur unter den Kategorien der Seite, die ausgeblendete
gerade herausfiltert); die Deaktivierung in der Sperre der Kategorie-Befehle verschachteln (die Sperre ist nicht
wiedereintrittsfähig, deshalb eine eigene äußere Sperre).

## Nachtrag 2026-12-19
Abgelöst durch ADR 0119: YNAB wird aus dem Code entfernt. Der beschriebene YNAB-Weg entfällt mit den Rückbau-Tasks; gespeicherte Ereignisse daraus bleiben lesbar.
