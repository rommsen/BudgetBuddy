---
id: ledger-p4n7c
title: "Eine Entscheidung „YNAB-Ziel“ fürs Kassenbuch: Kategorie, Memo, Payee, Betrag, Prüfvermerk und Lena fragen schreiben ohne YNAB-Ziel nur in BB"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: []
blocks: []
tags: [etappe-4, ohne-ynab, schreibwege, server, ynab-ziel]
related_adrs: ["0112", "0106", "0021", "0111"]
related_research: []
prior_art: [ledger-a7k4t]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkte 1 bis 3). Jeder Feld-Schreibweg des Kassenbuchs schreibt sein Ereignis und pusht
dann zu YNAB. Ohne YNAB entsteht an jeder Änderung ein Fehlschlag („nicht in YNAB“). Rund ein Dutzend Push-Fabriken in
`Api.fs` lesen Token und Budget je selbst, eine gemeinsame Stelle fehlt. Das ist die erste Task des Punkts, alle
weiteren bauen auf ihrer Entscheidung auf.

## What
- **Eine Funktion „YNAB-Ziel aktiv“** in einem eigenen Modul, heute: Token und Budget gesetzt und nicht leer. Sie ist
  die einzige Stelle; `Budgeting.Categories.ynabTarget` ruft sie. Punkt 7 hängt sie an den Schalter.
- **Push als Option.** Die Fabriken für Prüfvermerk, Kategorie, Lena fragen, Memo, Payee und Betrag (einzeln und für
  eine Auswahl) liefern ohne Ziel keinen Push. Ansatz: `ynabPushWith` (`Api.fs` um 1065) liefert eine Option statt
  eines Pushs, der mit Fehler antwortet.
- **Befehle ohne Ziel:** Der Befehl schreibt sein Ereignis und sonst nichts: kein Push, kein `…WriteBackFailed`, kein
  Spiegel-Auslöser. Das Ergebnis ist die vorhandene Variante `…NotSent` (`ReviewMarkNotSent`, `CategoryNotSent`,
  `FlagNotSent`, `MemoNotSent`, `PayeeNotSent`, `AmountNotSent` in `src/Shared/Domain.fs`), kein neues Pflichtfeld im
  Vertrag. Gilt für die Rückgängig-Wege und für die Auswahl-Befehle mit.
- **Mit Ziel unverändert**, auch der Fall „nicht verknüpft“ (heute sofort ein Fehlschlag).
- Übertrag setzen, Split, Neue Buchung, Verwerfen, Löschen, Wiederherstellen: nicht hier (ledger-t8k2h). Die Lesesicht
  und die Sperren: nicht hier (ledger-w3r9d).

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel (Token leer, Budget leer oder nur Leerzeichen), WHEN Kategorie, Memo, Payee, Betrag,
      Prüfvermerk und Lena fragen je einzeln auf einer verknüpften und auf einer nicht verknüpften Buchung laufen, THEN
      steht je genau das Entscheidungs-Ereignis im Stream, kein Fehlschlag-Ereignis, der YNAB-Port wurde nicht gerufen
      (Port, der wirft), und der Spiegel wurde nicht ausgelöst.
- [ ] Dasselbe für die Auswahl-Befehle (Prüfvermerk und Kategorie für mehrere, Lena fragen für mehrere) und für die
      Rückgängig-Wege.
- [ ] GIVEN ein YNAB-Ziel, THEN verhält sich jeder dieser Befehle wie vor der Task; die bestehenden Tests laufen
      unverändert grün bis auf den Aufbau der Ports.
- [ ] Die Entscheidung steht an genau einer Stelle: `grep` nach `ynab_token` und `ynab_default_budget_id` im Outcome,
      mit jeder verbleibenden Fundstelle und ihrem Grund (Lesen für den Spiegel und Schreibwege späterer Tasks bleiben).
- [ ] Der Client zeigt nach einer Änderung ohne Ziel keinen Fehler und keinen Hinweis „nicht in YNAB“ aus dieser
      Antwort (am Code belegt, wie er `…NotSent` darstellt; weicht er ab, steht es als Fund im Outcome).
- [ ] Die Live-Verdrahtung der Fabriken ist per Verhalten oder Strukturwächter mit Gegenbeweis belegt.
- [ ] README ledger nennt die eine Entscheidungsstelle und sagt ausdrücklich, dass der Fall ohne YNAB-Ziel in der
      Produktion bis Etappe 4 Punkt 7 keinen Aufrufer hat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06 aus der Bestandsaufnahme am Code, noch nicht verfeinert. Vor dem Promoten am Code prüfen:
  die genaue Liste der Fabriken (`reviewMarkPush` um `Api.fs:1010`, `categoryPush` 1028, `flagPush` 1046, `amountPush`
  1096, Sammel-Pushes 1113, 1248, 1265, `ynabPushWith` 1065), die Form des Ports im Handler (`push: XPush option`), und
  ob „Erneut senden“ (`retry…`) ohne Ziel überhaupt erreichbar ist.
- Fundstellen der Befehle in `src/Server/Ledger/CommandHandlers.fs`: `sendReviewMark` 1959, `changeReviewMarkBatch`
  2161, `pushCategory` 2347, `setEntryCategoryBatch` 2940, `pushFlag` 4162 und 4891, `pushMemo` 4341, `pushPayee` 4482,
  `pushAmount` 4631.
- Rückweg (ADR 0112 Punkt 3, Roman): keine Vormerkung, Änderungen aus dem Probelauf gehen beim Zurückschalten verloren.
