---
id: banking-import-pg8ba
title: "CAMT.052-Leser und ING-Importschlüssel in reinem F# (`ING:` plus 28 Hex aus der kanonischen Zeile v1), festgehalten an synthetischen Beispieldokumenten"
status: done
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: []
blocks: [banking-import-pf5n2]
tags: [fints, ing, camt, money, server, tests]
related_adrs: [0102, 0058, 0071, 0105]
related_research: [ing-fints-anbindung-2026-11-06]
prior_art: [banking-import-y7m4r]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). ADR 0102 Punkt 3 und 4: BB liest camt.052.001.02 selbst als
Anticorruption Layer und bildet den Importschlüssel aus dem Inhalt, weil die ING keine Referenz je Buchung liefert. Jede
spätere Änderung an Normalisierung oder Feldliste brächte gebuchte Umsätze doppelt nach YNAB; deshalb halten feste Werte
den Schlüssel fest.

## What
- `src/Server/Ing/Camt052.fs` (rein, direkt nach `ComdirectClient.fs` in `Server.fsproj`): ein camt.052-Dokument
  (Bytes oder String) zu einer Liste von Einträgen mit IBAN des Kontos, Buchungstag, Valuta, Betrag in Cent mit Vorzeichen
  aus `CdtDbtInd`, Währung, `BkTxCd`, Name und IBAN der Gegenseite, Verwendungszweck (`Ustrd` aneinandergehängt). Nur
  `Sts` = `BOOK`; anderes ist ein Fehler, kein stilles Weglassen. Fehlende optionale Elemente werden leer.
- `src/Server/Ing/IngImportKey.fs` (rein): kanonische Zeile `v1` mit den Feldern aus ADR 0102 Punkt 4, Texte NFC,
  Leerraum auf ein Leerzeichen, außen getrimmt; laufende Nummer je gleicher Zeile innerhalb eines Abrufs eines Kontos;
  Schlüssel `ING:` plus die ersten 28 Hex-Zeichen (klein) von SHA-256 über die nummerierte Zeile (UTF-8), zusammen
  32 Zeichen. Übersetzung zu `BankTransaction` mit `Id` = Schlüssel, `Reference` leer, Payee aus dem Namen der Gegenseite,
  Memo aus dem Verwendungszweck, `RawData` ohne Kontodaten im Log.
- Mehrere Dokumente eines Abrufs (Blättern) werden in Reihenfolge zusammengefügt, bevor nummeriert wird.
- Synthetische Beispieldokumente unter `src/Tests/Fixtures/camt052/`: erfundene Namen, Test-IBANs, Beträge mit Umlauten
  und Sonderzeichen im Text, ein Dokument mit zwei inhaltsgleichen Buchungen, eines mit fehlenden optionalen Elementen,
  eines in zwei Teilen.

## Acceptance criteria
- [ ] 1. GIVEN ein Beispieldokument mit Gutschrift und Lastschrift WHEN gelesen THEN haben die Einträge Betrag mit
      richtigem Vorzeichen, Buchungstag, Valuta, Gegenseite und Verwendungszweck wie im Dokument (feste Erwartungswerte).
- [ ] 2. Regressionstest mit festen Werten (Kommentar: Änderung bringt Buchungen doppelt nach YNAB, ADR 0102 Punkt 4):
      für drei Einträge stehen kanonische Zeile, Nummer und Schlüssel als Literale im Test.
- [ ] 3. GIVEN zwei inhaltsgleiche Buchungen WHEN gelesen THEN zwei verschiedene Schlüssel (Nummer 1 und 2). GIVEN derselbe
      Abruf mit einer dritten gleichen Buchung später THEN behalten die ersten beiden ihre Schlüssel und die dritte bekommt
      Nummer 3. GIVEN die gleichen Zeilen in anderer Reihenfolge THEN dieselbe Menge Schlüssel.
- [ ] 4. GIVEN derselbe Text einmal mit NFD-Umlauten, doppelten Leerzeichen und Rand-Leerraum THEN derselbe Schlüssel wie in
      NFC einfach (FsCheck-Property erlaubt: Normalisierung ändert den Schlüssel nicht, Punkt 18 der Test-Doktrin).
- [ ] 5. GIVEN zwei Konten mit sonst gleicher Buchung THEN verschiedene Schlüssel (IBAN in der Zeile).
- [ ] 6. Jeder Schlüssel hat 32 Zeichen, beginnt mit `ING:`, der Rest ist Hex; `replacementImportId` (ADR 0058) hängt
      `:r1` bis `:r9` ohne Kürzen an, ab `:r10` kürzt es wie heute (Test mit einem ING-Schlüssel).
- [ ] 7. GIVEN ein Dokument mit `Sts` ungleich `BOOK`, ein nicht lesbares XML oder ein Betrag ohne `CdtDbtInd` WHEN gelesen
      THEN ein Fehler mit festem Satz, der weder Dokumentinhalt noch IBAN zitiert.
- [ ] 8. GIVEN ein Abruf in zwei Teilen THEN dasselbe Ergebnis wie derselbe Abruf in einem Teil.
- [ ] 9. README `banking-import`: neue **Invariante Importschlüssel ING** (Wortlaut aus dem gebauten Verhalten) und Begriff
      **CAMT-Leser**, geprüft mit `npm run check:readme-delta`.
- [ ] 10. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Keine echten Daten: das Repo ist öffentlich. Kein Dokument aus dem Spike ins Repo kopieren, auch nicht anonymisiert.
- Unabhängig von allen anderen Teilen, kann sofort parallel laufen.
- MT940 bleibt der Rückweg (ADR 0102 Punkt 3), wird hier nicht gebaut.

## Outcome

Erledigt. CAMT-Leser und Importschlüssel ING in reinem F#, `./verify.sh` mit `VERIFY: PASS` (dotnet 5778, node 361).

- `src/Server/Ing/Camt052.fs`: `readBytes`, `readString`, `readParts` (Teile eines Abrufs in Reihenfolge), `CamtEntry`,
  `CamtReadError` mit `describeError` (feste Sätze ohne Inhalt oder IBAN). XML ohne DTD und ohne Resolver. Status auch
  als `Sts/Cd` lesbar, Datum aus `Dt` oder `DtTm`.
- `src/Server/Ing/IngImportKey.fs`: `normalizeText`, `canonicalLine`, `keyEntries` (laufende Nummer je gleicher Zeile),
  `keyOfNumberedLine`, `toBankTransaction`, `bankTransactionsOf`. Beide Dateien in `Server.fsproj` direkt nach
  `ComdirectClient.fs`.
- Tests in `src/Tests/IngCamt052Tests.fs` (22 Fälle, darunter eine FsCheck-Property), synthetische Dokumente unter
  `src/Tests/Fixtures/camt052/` (Test-IBANs, erfundene Namen). Die Literale des Regressionstests sind unabhängig per
  `shasum -a 256` nachgerechnet. Gegenprobe: Normalisierung abgeschaltet macht zwei Tests rot, Nummer fest auf 1 drei.

Entscheidungen beim Bau:
- NFC über eine eigene Tabelle statt `String.Normalize`, weil Container und Testlauf ohne ICU laufen und `Normalize`
  dort nichts tut. Siehe ADR `0105-ing-importschluessel-nfc-ohne-icu.md` (vorläufige Nummer).
- Feldtrenner `|`, in Texten `\` und `|` maskiert, damit Feldgrenzen eindeutig bleiben. Nummer mit `|` angehängt.
- Geschäftsvorfallcode als `Domn/Cd`, `Fmly/Cd`, `SubFmlyCd`, `Prtry/Cd`, mit `/` verbunden, fehlende Teile leer.
- `Ustrd` ohne Trenner aneinandergehängt (wörtlich „aneinandergehängt“), Gegenseite nach Richtung (`Dbtr` bzw. `Cdtr`),
  nur die erste `TxDtls`. Betrag mit Bruchteil eines Cents ist ein Fehler. `RawData` bleibt leer.

Abweichung von AC 6: ADR 0102 Punkt 4 und die Task sagen „ab `:r10` kürzt `replacementImportId`“. Gerechnet passt `:r10`
(4 Zeichen) mit 32 Zeichen Schlüssel noch in 36. Der Test hält das tatsächliche Verhalten fest: `:r1` bis `:r99`
ungekürzt, ab `:r100` gekürzt. Am Produktionscode nichts geändert. ADR 0102 Punkt 4 sollte beim nächsten Nachtrag
korrigiert werden.

README-Delta geprüft mit `npm run check:readme-delta -- --bc banking-import` (Exit 0, „Ganz nachlesen: keine Einträge“).

Nachtrag Conductor: Der Verifier hat die Abweichung zu AC 6 bestätigt (der Wortlaut „ab `:r10`“ war falsch gerechnet, der Code ist richtig). ADR 0102 trägt dazu einen Nachtrag vom 2026-12-02, ebenso zur NFC-Tabelle (ADR 0105).
