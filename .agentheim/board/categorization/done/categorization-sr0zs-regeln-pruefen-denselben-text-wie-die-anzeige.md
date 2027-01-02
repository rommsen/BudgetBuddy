---
id: categorization-sr0zs
title: "Regeln prüfen beim Abruf einen anderen Text, als BB anzeigt: aus dem Memo kopierte Muster greifen nie, das Formular sagt trotzdem „Greift auf diese Buchung“"
status: done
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

## Outcome

`./verify.sh`: `VERIFY: PASS` (dotnet 8295 grün, node 493 grün, Browser-Tests außer `[fable]` übersprungen, weil kein Client-Pfad im Diff liegt). Protokoll: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-sr0zs.gate.log`. Danach wurde keine Datei mehr geändert.

**Umsetzung**
- `src/Server/ComdirectClient.fs`, `removeLineNumberPrefixes`: Die Nummer fällt am Anfang einer 37er-Zeile weg, wenn sie die erwartete laufende Nummer ist, gezählt am Rohtext. Ab der ersten Abweichung bleibt der Rest stehen. Zeilen hängen ohne Zeichen aneinander, das Auffüllen bleibt Leerraum. Texte mit Umbrüchen laufen über dieselbe Regex wie vorher.
- `src/Server/RulesEngine.fs`: `getMatchText` zieht den Leerraum in Payee und Memo zusammen, `compileRule` den im Muster bei „Enthält“ und „Exakt“. Ein Regex-Muster bleibt unverändert. `entryProbe` lässt `, Ref: …` weg.
- `src/Server/DuplicateDetection.fs`, neu `withoutReference`: trennt am letzten `, Ref: ` ab, wenn `extractReference` dort eine Reference erkennt. Das Trennzeichen steht als `ReferenceSeparator` in `src/Server/ImportPreparation.fs` und gilt für Bauen und Abtrennen. Im fsproj steht `DuplicateDetection.fs` dafür vor `RulesEngine.fs`.
- Keine Migration, keine Änderung gespeicherter Ereignisse, keine Client-Änderung.

**Entscheidungen, die die Task offen ließ**
- Nach einer falschen Nummer an der Zeilengrenze endet das Entfernen, auch wenn später wieder eine passende käme.
- Ein Text ohne „01“ am Anfang verliert seine ersten zwei Ziffern nur noch vor einem Buchstaben (`02Amazon`, `20Sparkasse` wie bisher). Aus „4711 Beispiel“ wurde vorher „11 Beispiel“, jetzt bleibt es stehen.
- Auch der Muster-Test (`testRule`) lässt `, Ref: …` weg, damit ein aus BB kopiertes Memo dort dasselbe Urteil bekommt.

**Regressionstests, vor dem Fix rot**
- `ComdirectDecoderTests`, „Comdirect Line Number Prefix Removal“, 6 von 7 neuen rot:
  - „ein Wort über die Zeilengrenze …“: erwartet „Zahlung Mai“, war „Z02ahlung Mai“.
  - „die erste Nummer fällt auch vor einem Sonderzeichen weg“: erwartet „/Beispiel“, war „01/Beispiel“.
  - „jede laufende Nummer fällt weg …“: „02Zeile 2“ statt „Zeile 2“.
  - „führende Leerzeichen der ersten Zeile …“: war „01  Beitrag … 02Mai“.
  - „Ziffern mitten in einer Zeile bleiben, auch 02“: „02Etage 03“ statt „Etage 03“.
  - „ein Text ohne Zeilennummer behält seine Ziffern am Anfang“: war „11 Beispiel“.
  - Schon vorher grün (intakt): „nach einer falschen Nummer an der Zeilengrenze bleibt der Rest, wie er ist“.
- `RulesEngineTests`, „Abruf und Formular prüfen denselben Text“, alle 7 rot, jeweils „war false, erwartet true“:
  - Muster mit einem Leerzeichen auf „Beispiel   4711“ beim Abruf.
  - Leerraum im Payee und im Muster, „Enthält“ und „Exakt“.
  - Regex-Muster bleibt, wie es ist.
  - Banktext durch den Decoder, „Zahlung“ über die Zeilengrenze, Abruf und Formular.
  - 11 Kombinationen über beide Wege mit dem Memo samt `, Ref: …`, für „Enthält“, „Exakt“ und Regex, dazu `ruleCategoryFor`.
  - Ein `Ref:` im Text der Bank bleibt. Rot war das Formular bei „Kunde Ref: 77 Miete“.
  - ING-Umsatz mit mehrfachem Leerraum, Abruf und Formular.
- `OrderIdMatcherTests`: Bestellnummer über die Zeilengrenze, war `None`. Am Anfang der zweiten Zeile schon vorher grün (intakt).
- `RuleCommandHandlerTests`, „Regel testen“: Text mit Leerraum oder `, Ref: …`, war `Ok false`.
- `DuplicateDetectionTests` (intakt, vorher und nachher grün): Eine Buchung mit altem Memo wird über die Reference und über die `import_id` als sicheres Duplikat erkannt, `planImport` bucht keine zweite.

**READMEs**
- categorization: Delta im Block `README_DELTA`, neuer Eintrag „Prüftext einer Regel“, Gate Exit 0.
- banking-import: eigenes Delta `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-sr0zs.delta-banking-import.iter-1.json`, neuer Eintrag „Zeilennummern im Banktext der Comdirect“, Gate Exit 0.
- ledger: Der Eintrag „Regel aus der Buchung“ mit dem Regel-Angebot stimmt weiter, kein Delta.
- Keine Handänderungen. „Ganz nachlesen“ nannte bei beiden keine Einträge.

**Grenzen**
- Die Zeilenbreite ist aus gespeicherten Memos erschlossen, eine Rohantwort der Bank lag nicht vor. Auf echten Daten ist der Fix nicht geprüft.
- Das gespeicherte Memo ist auf 300 Zeichen gekürzt, das Formular sieht dann weniger Text als der Abruf (bestehend).
- Endet ein Memo ohne Zusatz von BB selbst auf `, Ref: <Text>`, etwa bei der ING, lässt das Formular dieses Ende weg. Am Text ist das nicht zu unterscheiden, und das Kassenbuch gibt den Prüfungen nur Payee und Memo.
- Vor dem Deploy bleibt die Gegenprobe der Regeln aus den Notes offen (Conductor).

**Kann-Sammlung categorization**
- Liefert die Bank keinen Payee, prüft der Abruf einen leeren Payee, das Kassenbuch speichert „Unknown“. Regeln auf Payee oder Payee & Memo können dort im Formular anders urteilen als beim Abruf (bestand schon vorher).

**Kann-Sammlung banking-import**
- `extractReference` nimmt das erste `Ref:` im Memo. Steht schon im Text der Bank eines, erkennt die Duplikatprüfung die Buchung nicht über die Reference, aber weiter über die `import_id` (bestand schon vorher).

**Gegenprobe vor dem Deploy** (Conductor, 2027-01-02, 98 Regeln gegen 541 importierte Buchungen seit Oktober, Rohtext aus den gespeicherten Memos
nachgebildet): 522 wie damals, 15 damals ohne Kategorie und jetzt richtig, 4 damals falsch und jetzt richtig, keine neu falsch oder verloren. Der neue
Prüftext allein ändert bei den heutigen Regeln keine Zuordnung, die 19 kommen von den Regeln, die seitdem angelegt oder bereinigt wurden.

**Nach dem Review (2027-01-02)**
- `withoutReference` steht jetzt in `src/Server/ImportPreparation.fs` neben `buildMemoWithReference`, die Reihenfolge im fsproj ist wieder die alte.
- Bug behoben: Ohne Memo oder ohne Payee blieb bei „Payee & Memo“ ein Leerzeichen am Rand, „Exakt“ griff dann nie (bestand schon vorher).
- Der Test zur Bestellnummer über die Zeilengrenze steht in `ComdirectDecoderTests`, der zweite aus `OrderIdMatcherTests` ist gelöscht (er war auch ohne den Fix grün).
