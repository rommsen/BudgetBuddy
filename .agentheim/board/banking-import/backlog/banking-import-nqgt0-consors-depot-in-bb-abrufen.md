---
id: banking-import-nqgt0
title: "Consors-Depot in BB abrufen: Bestand per FinTS, TAN-Eingabe nur, wenn die Bank eine verlangt"
status: backlog
type: feature
context: banking-import
created: 2026-12-31
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [consors, fints, sidecar, depot, tan, einstellungen, skizze]
related_adrs: [0117, 0102, 0103, 0114, 0071]
related_research: [consors-depot-und-kursquellen-2026-12-18]
prior_art: [banking-import-krjey, banking-import-vypb5, banking-import-h6qw5, banking-import-rrvwj, banking-import-g8j9q]
---

## Why
Das Consors-Depot fehlt im Vermögen. Die Sonde banking-import-krjey (Consors-Depot-Sonde) hat gezeigt, dass die Consorsbank den Bestand per
FinTS liefert. Roman (2026-12-31): „ich will auf jeden Fall A oder B“, also Abruf im Hintergrund oder von Hand mit TAN. Wert von Hand (C) und
Weglassen (D) entfallen.

## What
Ein Bau für A und B. BB speichert die Kundensystem-ID verschlüsselt, meldet sich damit an und liest den Depotbestand. Verlangt die Bank eine TAN
(0030), fragt BB danach; Roman erzeugt sie in der Consorsbank-App und tippt sie ein. Verlangt sie keine (3076), läuft der Abruf ohne Zutun durch.
Ob Consors im automatischen Abruf mitläuft (A) oder nur auf Knopfdruck (B), hängt daran, wie lange die Bank nach einer TAN ohne weitere auskommt.

Teile, beim Verfeinern zu schneiden:
- **Sidecar:** Consors als zweite Bank, gewählt per Schlüssel, nie per URL (ADR 0117 Punkt 10). Signaturkopf mit PIN:2, HKWPD 6 ohne HKTAN, Depot aus der
  UPD statt aus `get_sepa_accounts`, TAN-Aufforderung aus der ganzen Antwort. Zwischen Login und TAN bleibt ein Dialog offen, heute ist der Sidecar
  zustandslos.
- **Egress:** `brokerage-hbci.consorsbank.de:443` im Filter von `fints-egress` und in `scripts/fints-egress-probe.sh`.
- **Server:** Zugangsdaten und Kundensystem-ID verschlüsselt, `DepotBank` um Consors erweitern, Abruf im Abruflauf, Sperre nach abgelehnter Anmeldung
  wie bei der ING, Zustand „TAN nötig“.
- **Client:** Karte für Consors in den Einstellungen und die TAN-Eingabe.

## Acceptance criteria
- [ ] Ein ADR entscheidet, wie der Sidecar eine zweite Bank kennt, wo der offene Dialog zwischen Login und TAN liegt und wann Consors im automatischen
      Abruf mitläuft.
- [ ] Mit gespeicherter Kundensystem-ID und Antwort 3076 liest BB den Depotbestand ohne Eingabe und schreibt ihn wie den der ING ins Kassenbuch.
- [ ] Bei 0030 zeigt BB, dass eine TAN nötig ist, nimmt sie an und liest danach den Bestand. Der automatische Abruf wartet nie auf eine TAN und bricht
      den Dialog ab, ING und Comdirect laufen weiter.
- [ ] Eine abgelehnte PIN (9942) führt zu genau einem Anmeldeversuch und sperrt weitere, bis Roman die Zugangsdaten neu speichert.
- [ ] Kundensystem-ID, PIN, TAN, Kennung und Depotnummer stehen in keinem Log und keinem Fehlertext, die ersten vier gehen nie an den Client.
- [ ] Der Egress-Proxy lässt genau zwei Hosts durch, die Probe prüft beide und einen fremden.
- [ ] Dieselbe Depotnummer bei zwei Banken geht, Konten gehören nur zur Bank ihres Depots.
- [ ] Einstellungen und TAN-Eingabe folgen einer von Roman freigegebenen Skizze.

## Notes
Technische Eigenheiten: README von `banking-import`, „Live-Befund Consorsbank per FinTS“. BBs MT535-Leser liest das Dokument schon unverändert, seine
Fehlertexte nennen aber „der ING“.

Offen, für das Verfeinern:
- **Wie lange geht es ohne TAN?** Gemessen sind fünf Minuten. `consors.sh --wieder` etwa am 7. Januar und Ende Januar. Blockiert den Bau nicht,
  entscheidet nur über den automatischen Abruf.
- **Nur das Depot, oder auch die Consors-Konten?** HKSAL und HKKAZ sind dort erlaubt, laut python-fints PR 218 aber nur mit HKTAN. Nicht gemessen.
- **Gehört das Depot ganz außerhalb des Budgets**, wie das ING-Direkt-Depot?
- **Signaturkopf:** eigener Eingriff im Sidecar oder eine neue Version von python-fints, falls sie die Änderung (PR 214) enthält.
