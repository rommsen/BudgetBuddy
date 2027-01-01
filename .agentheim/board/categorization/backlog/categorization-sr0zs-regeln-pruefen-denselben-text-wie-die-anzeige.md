---
id: categorization-sr0zs
title: "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“"
status: backlog
type: bug
context: categorization
created: 2027-01-01
completed:
depends_on: []
blocks: []
tags: [regeln, abruf, memo, muster]
related_adrs: [0021, 0093]
related_research: []
prior_art: [categorization-enp54, categorization-m47g8]
---

## Why
Beim Abruf laufen die Regeln über das Memo, wie die Bank es liefert. Erst danach zieht BB den Leerraum zusammen und speichert das Memo.
Roman sieht und kopiert das gespeicherte Memo. Ein Muster daraus kann beim Abruf scheitern, obwohl „Greift auf diese Buchung“
(categorization-enp54) grün meldet, denn das Formular prüft gegen das gespeicherte Memo. Die Buchung bleibt dann ohne Kategorie, oder eine
allgemeinere Regel ordnet sie falsch zu.

Auswertung am 2027-01-01 (Sicherung desselben Tages): 108 Regeln, 297 Treffer seit dem 2026-10-20. Spielt man die Regeln gegen die
gespeicherten Texte, gewinnt in 291 Fällen dieselbe Regel. In den 6 anderen hätte ein Muster mit Leerzeichen gewinnen müssen und hat es nicht.
Der Rohtext wird nicht gespeichert, der doppelte Leerraum ist deshalb aus Code und Treffern erschlossen und nicht direkt gesehen.

## What
Abruf, „Greift auf diese Buchung“, Muster-Test und Regel-Angebot prüfen denselben bereinigten Text. Drei Ursachen, aus Code und Daten:

1. **Leerraum:** `classifyTransactions` läuft in `src/Server/BankImport.fs` (`bookFetchedInto`) über `BankTransaction.Memo`.
   `compressWhitespace` (`src/Server/MemoFormatting.fs`) kommt erst in `ImportPreparation.buildMemoWithReference`. Betroffen: 5 Regeln.
2. **Zeilennummern der Comdirect:** `removeLineNumberPrefixes` (`src/Server/ComdirectClient.fs`) entfernt sie nur am Textanfang und nach einem
   Zeilenumbruch. Im gespeicherten Memo stehen sie mitten im Text, auch mitten im Wort („Beispiel Z02ahlung“). Ein Muster in normaler
   Schreibweise passt dort nie.
3. **Muster mit Komma:** Bis Ende 2025 stand der Payee im Memo („Name, Zweck“), seitdem kommen Payee und Memo getrennt an und werden für
   `Combined` mit einem Leerzeichen verbunden. Muster der Form „Name, Zweck“ passen nicht mehr. Betroffen: 10 Regeln.

## Acceptance criteria
- [ ] Kaputt: GIVEN ein Umsatz mit dem Memo „Beispiel   4711“ (mehrere Leerzeichen) und eine Regel „Beispiel 4711“ auf das Memo WHEN der Abruf
      läuft THEN greift die Regel. Regressionstest, vor dem Fix rot.
- [ ] Intakt: Ein Muster ohne Leerzeichen und ein Regex-Muster treffen dieselben Umsätze wie vorher.
- [ ] Für denselben Umsatz ergeben Abruf und „Greift auf diese Buchung“ dasselbe Urteil, belegt durch einen Test über beide Wege.
- [ ] Gespeicherte Memos, Bestellnummern und die Duplikatprüfung sind für dieselben Umsätze unverändert, oder die Änderung steht mit Grund in
      der Task.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
**Beim Verfeinern klären**
- Zeilennummern mitten im Text entfernen: Woran erkennt BB sie sicher, ohne echte Ziffern zu löschen (feste Zeilenlänge im Rohtext)? Braucht
  ein Beispiel der Rohantwort, anonymisiert. Nur für das Prüfen oder auch im gespeicherten Memo? Bestehende Muster, die eine solche Nummer
  enthalten, dürfen dabei nicht still ausfallen.
- Die 10 Muster mit Komma: beim Prüfen das Komma wie ein Leerzeichen behandeln, oder die Muster einmalig anpassen? Die erste Variante ändert,
  was „Enthält“ bedeutet, die zweite ändert Romans Regeln und braucht sein Ja.
- Mit dem Fix greifen ältere, weiter oben stehende Regeln wieder, darunter mindestens eine mit inzwischen falscher Kategorie. Vor dem Deploy
  die Regeln gegen die Buchungen seit Oktober durchspielen und Roman jede geänderte Zuordnung zeigen.

Erfasst aus dem Brainstorm vom 2027-01-01. Der Rest des Themas steht in der Vision („Regeln · Sehen, was sie tun“) und im Fahrplan. Das Repo
ist öffentlich: Beispiele in Code, Tests und Doku bleiben erfunden.
