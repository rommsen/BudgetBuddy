---
id: categorization-sr0zs
title: "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“"
status: doing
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
Abruf, „Greift auf diese Buchung“, Muster-Test und Regel-Angebot prüfen denselben bereinigten Text, und der ist frei von Zeilennummern.

1. **Zeilennummern der Comdirect an ihrer Position entfernen** (`src/Server/ComdirectClient.fs`, heute `removeLineNumberPrefixes`). Der
   Banktext besteht aus Zeilen fester Breite: zwei Ziffern Zeilennummer, dann 35 Zeichen, mit Leerzeichen aufgefüllt, ohne Umbruch
   dazwischen. Heute entfernt BB nur die erste Nummer und solche nach einem Umbruch, und die erste nur vor Buchstabe oder Ziffer. Neu: Die
   Nummer fällt weg, wenn sie am Anfang einer 37er-Zeile steht und die erwartete laufende Nummer ist. Alles andere bleibt Text. Das gilt für
   `BankTransaction.Memo`, also auch für das gespeicherte Memo neuer Buchungen.
2. **Leerraum zusammenziehen, bevor eine Regel prüft**: in `RulesEngine.getMatchText` mit `MemoFormatting.compressWhitespace`, für Payee und
   Memo, damit es für Comdirect, ING und die Prüfungen im Formular gilt. Das Muster bei „Enthält“ und „Exakt“ ebenso, ein Regex-Muster
   bleibt, wie es ist.
3. **Der Zusatz `, Ref: …`** steht nur im gespeicherten Memo. „Greift auf diese Buchung“ und `ruleCategoryFor` prüfen ohne ihn, sonst urteilen
   „Exakt“ und der Abruf verschieden.

Nicht Teil der Task: Muster der Form „Name, Zweck“ (10 Regeln, seit Payee und Memo getrennt ankommen, ohne Treffer). „Enthält“ behält
seine Bedeutung, das Komma wird nicht weggerechnet. Die Regeln werden einmalig von Hand bereinigt (Notes).

## Acceptance criteria
- [ ] Kaputt, Leerraum: GIVEN ein Umsatz mit dem Memo „Beispiel   4711“ und eine Regel „Enthält Beispiel 4711“ auf das Memo WHEN der Abruf
      läuft THEN greift die Regel. Regressionstest, vor dem Fix rot.
- [ ] Kaputt, Nummer im Wort: GIVEN ein Banktext aus zwei vollen Zeilen, in dem „Zahlung“ über die Zeilengrenze geht („…Z“, „02ahlung…“)
      WHEN BB ihn liest THEN steht im Memo „Zahlung“, und eine Regel darauf greift. Vor dem Fix rot.
- [ ] Kaputt, erste Nummer vor einem Sonderzeichen: „01/Beispiel“ wird „/Beispiel“. Vor dem Fix rot.
- [ ] Intakt: Ziffern, die keine Zeilennummer sind, bleiben, auch „02“ mitten in einer Zeile und eine falsche Nummer an der Zeilengrenze.
      Ein Text mit Umbrüchen und die vorhandenen Fälle in `ComdirectDecoderTests` verhalten sich wie vorher.
- [ ] Intakt: Eine Amazon-Bestellnummer wird wie bisher erkannt, zusätzlich auch, wenn sie über die Zeilengrenze geht.
- [ ] Intakt: Die Duplikatprüfung über Reference und `import_id` erkennt eine vor dem Fix gebuchte Buchung beim nächsten Abruf weiter wieder.
      Es entsteht keine zweite.
- [ ] Ein Test fährt denselben Umsatz über beide Wege, Abruf (`classifyTransactions`) und Formular (`patternMatchesEntry` mit dem gespeicherten
      Memo samt `, Ref: …`), und erwartet dasselbe Urteil, für „Enthält“, „Exakt“ und Regex.
- [ ] Ein ING-Umsatz mit mehrfachem Leerraum im Memo wird von derselben Regel getroffen wie im Formular.
- [ ] Gespeicherte Ereignisse werden nicht geändert. Das README von `categorization` beschreibt, welchen Text die Regeln prüfen.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
**Beleg für die feste Breite** (lokale Datenbank, Memos ab 2026): In 324 Memos steht die „02“ mitten im Wort, 292-mal genau an Stelle 35, 29-mal
an Stelle 37 (dort steht die „01“ noch davor) und 3-mal an Stelle 34 (führendes Leerzeichen abgeschnitten). Eine Rohantwort der Bank liegt
nicht vor. Weicht ein echter Text ab, bleibt er unverändert stehen, das ist der sichere Fall.

**Bekannte Grenzen**
- Endet ein Wort genau am Zeilenende, hängt das nächste ohne Leerzeichen an. Das lässt sich aus dem Text nicht erkennen.
- Ältere Buchungen behalten ihr Memo mit Nummern. Ein neues Muster in normaler Schreibweise meldet an ihnen „Greift nicht“, obwohl es
  künftige trifft. Wichtig für „Regeln prüfen“ und die Konfliktfrage (Vision), die gegen alte Buchungen rechnen.
- Bei einer Kartenzahlung ohne Payee kommt der Händler aus dem Memo (`extractCardMerchant`), er kann sich dadurch verbessern.

**Regeln bereinigt am 2027-01-02** (Auftrag Roman, Sicherung `vor-regeln-bereinigen` auf docker-host): 6 Muster geändert, 9 Regeln gelöscht, 98
übrig. Die Muster mit Komma ohne Wirkung und die bekannten mit Zeilennummer sind damit weg. Die Gegenprobe vor dem Deploy bleibt nötig:

**Vor dem Deploy gegenprüfen.** Mit dem Fix greifen Regeln, die bisher stumm waren, und Muster, die eine Zeilennummer
enthalten, greifen nicht mehr. Die konkrete Liste steht nicht im Repo, weil
sie echte Vertragsdaten enthält. Vor dem Deploy spielt der Conductor die Regeln gegen die Buchungen seit Oktober durch, zeigt Roman jede
geänderte Zuordnung und ändert Regeln nur auf seinen Auftrag.

Erfasst aus dem Brainstorm vom 2027-01-01, verfeinert am selben Tag. Der Rest des Themas steht in der Vision („Regeln · Sehen, was sie tun“)
und im Fahrplan. Das Repo ist öffentlich: Beispiele in Code, Tests und Doku bleiben erfunden.
