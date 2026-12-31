---
id: banking-import-x8aj9
title: "FinTS-Sidecar: Consors als zweite Bank mit Kundensystem-ID und TAN, dazu der Egress"
status: backlog
type: feature
context: banking-import
created: 2026-12-31
completed:
depends_on: []
blocks: [banking-import-khyrs]
tags: [consors, fints, sidecar, tan, egress, backend]
related_adrs: [0126, 0102, 0117]
related_research: [consors-depot-und-kursquellen-2026-12-18]
prior_art: [banking-import-krjey, banking-import-vypb5]
---

## Why
Erster Teil von banking-import-nqgt0 (Consors-Depot in BB abrufen): der Sidecar kennt nur die ING.

## What
`/v1/accounts` und `/v1/holdings` bekommen `bank` (Pflicht), für Consors dazu optional `systemId` und `tan`. Umsetzung nach ADR 0126 Punkte 1 bis 3, 8 und 9.
Der Server schickt in dieser Task überall `bank: "ing"`, sonst ändert sich an ihm nichts.

## Acceptance criteria
- [ ] Unbekannte oder fehlende `bank` ergibt 400, eine URL oder BLZ in der Anfrage bleibt ohne Wirkung.
- [ ] Consors ohne `systemId`: der Sidecar synchronisiert und gibt die Kundensystem-ID zurück. Mit `systemId`: keine Synchronisierung.
- [ ] 0030 ohne `tan`: Dialog beendet, Antwort `tanRequired`, kein HKWPD gesendet. 0030 mit `tan`: TAN gesendet, Konten oder Bestand im selben Dialog.
      3076: Konten oder Bestand ohne TAN. Die 0030 zählt an HKIDN und an HKTAN.
- [ ] Eine abgelehnte TAN (9941) ist in der Antwort von einer abgelehnten PIN (9942) unterscheidbar. Je Aufruf höchstens eine TAN.
- [ ] HNSHK und HNVSK tragen bei Consors PIN:2. Die gesendeten Nachrichten für die ING sind unverändert (Test vergleicht den Aufbau vorher und nachher).
- [ ] HKWPD 6 geht bei Consors ohne HKTAN raus, das Depot kommt aus der UPD (HKWPD erlaubt), auch ohne IBAN und ohne SEPA-Kennzeichen.
- [ ] Kennung, PIN, TAN, Kundensystem-ID und Depotnummer stehen in keinem Log und keinem Fehlerrumpf (Tests wie in `tests/test_logging.py`).
- [ ] Vertrag als Beispiel-JSON unter `fints-sidecar/contract/`, gelesen von `src/Tests/FintsSidecarContractTests.fs`.
- [ ] Filter von `fints-egress` mit genau zwei Hosts, `scripts/fints-egress-probe.sh` prüft beide und einen fremden.
- [ ] READMEs von `fints-sidecar` und `banking-import` nachgezogen.

## Notes
Kein Test ruft die Bank an. Die Antworten der Bank stehen im README-Abschnitt „Live-Befund Consorsbank per FinTS“.
Vor dem Promoten: ADR 0126 angenommen, `consors.sh --tan-vorab` gelaufen.
