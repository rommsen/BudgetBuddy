---
id: 0105
title: Die NFC-Normalisierung des ING-Importschlüssels läuft über eine eigene Tabelle, weil Server und Testlauf ohne ICU laufen
scope: banking-import
status: accepted
date: 2026-12-02
related_tasks: [banking-import-pg8ba]
related_adrs: [0102]
---

# ADR 0105: NFC im ING-Importschlüssel über eine eigene Tabelle

## Context
ADR 0102 Punkt 4 verlangt für die kanonische Zeile Texte in Unicode NFC. Der naheliegende Weg ist
`String.Normalize(NormalizationForm.FormC)`. Der Server-Container (`mcr.microsoft.com/dotnet/aspnet:10.0-alpine`)
läuft ohne ICU im Invariant-Modus, der Testlauf ebenso (`InvariantGlobalization` in `src/Tests/Tests.fsproj`). Dort
lässt `Normalize` Text mit Nicht-ASCII-Zeichen unverändert (belegt: `"Bäckerei".Normalize()` bleibt 9 Zeichen
lang mit `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, ohne den Schalter 8 Zeichen). Lokal auf dem Mac mit ICU normalisiert
es. Der Schlüssel hinge damit davon ab, wo der Server läuft; ein Testlauf könnte NFC gar nicht prüfen.

## Decision
`Server.Ing.IngImportKey` setzt Grundbuchstabe und folgendes diakritisches Zeichen über eine feste Tabelle zusammen:
alle Zeichen von U+00C0 bis U+017F, deren kanonische Zerlegung genau ein Grundzeichen und ein Zeichen aus U+0300 bis
U+0328 ist (161 Paare, einmal aus ICU erzeugt). Die Tabelle ist Teil der Zeile `v1` und wird nicht erweitert; eine
Erweiterung ändert Schlüssel und geht nur mit `v2`. Leerraum (`Char.IsWhiteSpace`) wird ohne ICU zusammengezogen.

## Consequences
- Gleicher Schlüssel auf Mac, im Container und im Testlauf. Der Regressionstest mit festen Werten läuft im Gate.
- Das ist NFC für lateinische Buchstaben mit einem diakritischen Zeichen, nicht volles Unicode-NFC. Zeichen außerhalb
  (mehrere Diakritika, Vietnamesisch, Griechisch, Hangul, Singletons wie U+212B) bleiben unverändert. Die ING liefert
  SEPA-Text mit deutschen Umlauten; das deckt die Tabelle.

## Alternatives considered
- **ICU in den Container und `InvariantGlobalization` aus dem Testlauf nehmen.** Verworfen: ändert Kulturverhalten im
  ganzen Server (Datums- und Zahlenformate, Vergleiche), mehr Image, und der Schlüssel hinge an der ICU-Version.
- **NuGet-Paket mit eigener Normalisierung.** Verworfen: eine Abhängigkeit, deren Aktualisierung den Schlüssel ändern kann.
- **Keine Normalisierung.** Verworfen: widerspräche ADR 0102 Punkt 4 und AC 4 der Task.