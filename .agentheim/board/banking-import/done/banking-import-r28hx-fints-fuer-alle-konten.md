---
id: banking-import-r28hx
title: "Alle Konten per FinTS selbst abrufen (zuerst ING), damit YNABs eigener Abruf und Abgleich wegfallen"
status: done
type: feature
context: banking-import
created: 2026-11-13
completed: 2026-11-22
depends_on: [banking-import-y7m4r]
blocks: []
tags: [captured, fints, ing]
related_adrs: [0093, 0102, 0103]
related_research: [ing-fints-anbindung-2026-11-06]
prior_art: [banking-import-d0fey, banking-import-pknvp]
---

## Why
Roman, 2026-11-13, nach einer doppelten Buchung im Kassenbuch (ledger-nkwqb): Solange YNAB die ING selbst abruft und Überträge
auf der Gegenseite anlegt, arbeiten zwei Importe gegeneinander. „Langfristig ist wirklich das Beste: wir machen diesen
FinTS-Call, sodass ich alle Konten selber holen kann und die ganze Logik in BB liegt.“

## What
Abruf der ING (und weiterer Konten) per FinTS in BB, Dedup wie beim Comdirect-Import. Grundlage: Recherche
`knowledge/research/ing-fints-anbindung-2026-11-06.md` (MT940, Verfahren 999, Produktregistrierung bei der DK).

## Acceptance criteria
- [x] In baubare Teile geschnitten (2026-11-22), die Kriterien stehen in den Teil-Tasks.

## Notes
Captured raw, unrefined. Vision nennt FinTS als spätere Ausbaustufe; Einordnung in den Fahrplan beim Verfeinern.

Produktregistrierung (2026-11-17): Formular 1.0.4 für „BudgetBuddy“ an registrierung@hbci-zka.de abgeschickt, Kategorie
„Web-Server“, Hersteller Roman als Privatperson. Die DK nennt 10 bis 15 Werktage bis zur Nummer, also etwa bis 08.12.2026.
- Die Nummer kommt aus `.env` in `AppSettings` und steht nie im Code, in Tests, in der Doku oder in `AppSettingsView`. Das
  Repo ist öffentlich, und der DK wurde zugesagt, dass die Nummer nur für Romans eigene Installation gilt und nicht im
  Quellcode veröffentlicht wird. Wer BB selbst betreibt, registriert eine eigene Nummer.
- Sie geht bei jeder Dialoginitialisierung in das Element „Produktbezeichnung“. „Produktversion“ bleibt Pflicht, gehört aber
  nicht zur Registrierung (fints.org, FAQ Produktregistrierung, Stand 28.06.2023).
- Die Standardnummer von python-fints ist eine Bibliotheksnummer. Solche Nummern sind laut FAQ nur für interne Tests
  erlaubt, im Betrieb nicht.

Verfeinerung 2026-11-20 (Roman):
- Produktregistrierungsnummer am 2026-11-20 erhalten, sie liegt in `.env` als `FINTS_PRODUCT_ID`.
- Zuerst der Spike banking-import-y7m4r (FinTS-Sonde gegen die ING), danach wird diese Task verfeinert. Die Vision führt
  FinTS für Romans eigene Konten seit heute als Ziel.
- Umfang: Girokonto und Extra-Konto. Das Depot klärt nur der Spike, gebaut wird es hier nicht.
- YNABs eigene ING-Verbindung bleibt eine Probezeit lang an. In dieser Zeit muss BB YNABs Importe des Girokontos als
  Duplikat erkennen (heute `PossibleDuplicate` über Betrag, Tag ±1 und Payee, ADR 0093). Danach trennt Roman die
  Verbindung in YNAB, BB ist dann die einzige Quelle wie bei Comdirect.
- Bibliothek: entscheidet der Architect nach dem Befund des Spikes; ein Python-Sidecar ist erlaubt.
- Beim Verfeinern zu klären: Abruf je Konto im selben Ablauf wie Comdirect (`fetchAndBook`, automatisch abrufen) oder
  eigener Takt; Anzeige „ING · Import <Stand>“; Meldung, wenn der 90-Tage-Log-in bei der ING fällig ist.

Nach dem Spike (2026-11-21): Befund in der README von `banking-import` („Live-Befund ING per FinTS“), Vorschlag ADR 0102
(python-fints als Sidecar, CAMT.052, Importschlüssel `ING:` plus Hash aus dem Inhalt). Laut ADR 0102 kennt nur der Sidecar
die Produktnummer, der Server nie; das ersetzt den Satz oben „kommt aus `.env` in `AppSettings`“.
Offen für Roman beim Verfeinern:
- Stichtag je Konto für den ersten Import (sonst landen 90 Tage, die YNAB schon hat, als wartende Duplikate in BB).
- Umgang mit Doppelten in der Probezeit, solange YNABs ING-Abruf parallel läuft.
- Überträge zwischen Girokonto und Extra-Konto (erscheinen auf beiden Konten, vergleiche banking-import-pknvp).
- Abruftakt: wie Comdirect oder eigener.
- Eine gemeinsame Meldung für falsches Passwort und abgelaufenen 90-Tage-Log-in, bis die Codes beobachtet sind?
- Zugangsdaten in einer eigenen Karte in den Einstellungen oder nur `.env`.
- Welche der neun Konten BB abruft (weitere Giro- und Extra-Konten neben Romans eigenen).

## Outcome

Aufgeteilt am 2026-11-22, diese Task wird selbst nicht gebaut. Entscheidungen von Roman: nur Girokonto und Extra-Konto,
Karte ING in den Einstellungen mit Stichtag je Konto, keine Probezeit (ersetzt die Notiz „nach einer Probezeit“ oben),
Überträge wie bei Comdirect, ein Abruflauf für beide Banken (ADR 0103), 9942 heißt falsches Passwort und nur neue
Zugangsdaten heben die Sperre auf (Nachtrag zu ADR 0102), Depot als Zeile im Fahrplan.

Teile: banking-import-qtta4 (Abruf mit Buchen quellneutral), banking-import-xhvs8 (FinTS-Sidecar mit Vertrag),
infrastructure-kdrft (Sidecar im Compose und Deploy), infrastructure-wn83c (Sidecar nur zur ING), banking-import-pg8ba
(CAMT.052-Leser und Importschlüssel), ledger-jebte (Ereignis `EntryImportedFromIng`), banking-import-jjwms
(ING-Einstellungen im Server), banking-import-pf5n2 (ING-Abruf mit Buchen), banking-import-qyasr (Bei der ING geändert?),
banking-import-t7adz (ein Abruflauf für beide Banken), banking-import-n4z2a (Karte ING, wartet auf Skizze),
banking-import-kxjj1 (Ergebnis und Übersicht je Bank, wartet auf Skizze).
