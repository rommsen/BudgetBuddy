---
id: banking-import-krjey
title: "Spike: Consors-Depot-Sonde mit Roman und der Consors-App klärt, ob die Consorsbank HKWPD und HKWDU anbietet und wie oft eine TAN nötig ist"
status: done
type: spike
context: banking-import
created: 2026-12-18
completed: 2026-12-31
depends_on: []
blocks: []
tags: [fints, consors, depot, sonde]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Laut Research verlangt die Consorsbank beim FinTS-Log-in eine TAN. Ob sie Depotbestand und Depotumsätze liefert, zeigt nur ein eigener Dialog (ADR 0117 Punkt 10). Bis dahin steht Consors nicht in BB (Roman 2026-12-18).

## What
Mit Roman und der Consors-App ein Dialog-Init mit python-fints außerhalb des Repos, wie `banking-import-y7m4r` bei der ING: BPD und UPD lesen, HKWPD einmal, HIPINS und TAN-Häufigkeit notieren, keine Daten ins Repo. Ob die BPD HKWDU anbietet, nur notieren: python-fints hat dafür keine dokumentierte Methode.

Voraussetzungen: Consorsbank-App statt SecurePlus, eigene Produktnummer (vorhanden). Die FinTS-Adresse stammt aus einer einzigen Quelle und ist ungeprüft.

Stop-Loss: Zeigt sich mitten im Spike, dass die Lösung schon bekannt und günstig ist, wird sie festgehalten und der Spike endet. Verlangt schon der Log-in eine TAN je Dialog und gibt es kein entkoppeltes Verfahren, endet der Spike mit „kein automatischer Abruf“ und den Optionen (Abruf von Hand mit TAN, CSV-Import, Wert von Hand). Nach höchstens einer Sitzung mit Roman endet er in jedem Fall mit Befund.

## Acceptance criteria
- [x] Befund in der README von `banking-import`, ohne Kennung und Bestände.
- [x] Entscheidungsvorlage mit Optionen für Roman.
- [x] Folge-Task oder Zeile in der Kann-Sammlung von `banking-import`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
Stand 2026-12-23: Depotabruf, MT535-Leser und Depot-Ansicht sind für die ING gebaut, eine zweite Bank kann darauf aufsetzen. Die Folge-Task prüft dann „dieselbe Depotnummer bei einer anderen Bank geht“ und „Konten gehören nur zur Bank ihres Depots“.

## Outcome

Erledigt 2026-12-31 mit Roman und der Consorsbank-App. Befund in der README von `banking-import` („Live-Befund Consorsbank per FinTS“).

- HKWPD geht, HKWDU gibt es nicht. BBs MT535-Leser versteht das Dokument unverändert.
- Eine TAN beim ersten Login mit neuer Kundensystem-ID, danach mit gespeicherter Kundensystem-ID ohne TAN (gemessen nach fünf Minuten).
  Wie lange die Ausnahme hält, ist offen.
- Ein Login scheiterte am Signaturkopf von python-fints (9010, kein Fehlversuch), einer an einer falsch getippten PIN (9942).
- Sonden und Rohdaten liegen außerhalb des Repos unter `<DATA_DIR>/fints-probe/`. `sonden/consors.sh --wieder` prüft mit der gespeicherten
  Kundensystem-ID, ob der Login wieder eine TAN will, und fragt selbst nie nach einer.

### Entscheidungsvorlage

| Option | Was Roman tut | Was zu bauen ist | Spricht dagegen |
|---|---|---|---|
| A: Abruf im Hintergrund wie bei der ING | einmal eine TAN, erneut, wenn die Bank sie verlangt | Consors als zweite Bank im Sidecar (Schlüssel, eigener Egress-Host, eigenes ADR), Signaturkopf, Depot aus der UPD, Kundensystem-ID verschlüsselt speichern, Eingabe der TAN, Hinweis bei Ablauf | lohnt nur, wenn die Ausnahme Wochen hält |
| B: Abruf von Hand | bei jedem Abruf eine TAN, etwa einmal im Monat zur Bewertung | wie A, ohne gespeicherte Kundensystem-ID und ohne Hinweis | fast der gleiche Aufwand wie A |
| C: Wert von Hand | einmal im Monat den Depotwert eintragen | Eingabe für den Wert eines Depots ohne Bank | keine Positionen |
| D: Consors bleibt draußen | nichts | nichts | Vermögen in BB ist unvollständig |

Empfehlung: erst messen, dann bauen. `consors.sh --wieder` nach etwa einer Woche und Ende Januar. Hält die Ausnahme so lange, A, sonst C.

**Nachtrag (2026-12-31, 17:20):** Auch mit einer neuen Kundensystem-ID kam 54 Minuten nach der TAN keine neue. Die Ausnahme hängt nicht an ihr.
Weitere Läufe deshalb mit `consors.sh --tan-vorab`.

**Entscheidung Roman (2026-12-31):** A oder B, C und D entfallen. Folge-Task ist `banking-import-nqgt0` (Consors-Depot in BB abrufen), ein Bau für beide.
