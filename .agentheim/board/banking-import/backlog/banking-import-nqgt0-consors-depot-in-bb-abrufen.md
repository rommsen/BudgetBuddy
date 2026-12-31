---
id: banking-import-nqgt0
title: "Consors-Depot in BB abrufen: Bestand per FinTS, TAN-Eingabe nur, wenn die Bank eine verlangt"
status: backlog
type: feature
context: banking-import
created: 2026-12-31
completed:
depends_on: [design-system-001-styleguide, banking-import-khyrs]
blocks: []
tags: [consors, fints, sidecar, depot, tan, einstellungen, skizze]
related_adrs: [0126, 0117, 0102, 0103, 0114, 0071]
related_research: [consors-depot-und-kursquellen-2026-12-18]
prior_art: [banking-import-krjey, banking-import-vypb5, banking-import-h6qw5, banking-import-rrvwj, banking-import-g8j9q]
---

## Why
Das Consors-Depot fehlt im Vermögen. Die Sonde banking-import-krjey (Consors-Depot-Sonde) hat gezeigt, dass die Consorsbank den Bestand per
FinTS liefert. Roman (2026-12-31): „ich will auf jeden Fall A oder B“, also Abruf im Hintergrund oder von Hand mit TAN. Wert von Hand (C) und
Weglassen (D) entfallen.

## What
Der sichtbare Teil: Karte „Consors-Verbindung“ in den Einstellungen mit der TAN-Eingabe, die Zeile „Consors“ im Sheet „Abrufen“ und der Eintrag in „Zu tun“.
Ein Bau für Abruf im Hintergrund (A) und von Hand (B): ADR 0126 Punkt 4. Den Rest tragen banking-import-x8aj9 (Sidecar und Egress) und
banking-import-khyrs (Server).

Entscheidungen Roman (2026-12-31): A oder B, nur das Depot, außerhalb des Budgets.

## Acceptance criteria
Skizze `design/skizzen/banking-import-nqgt0/`, sechs Ansichten:
- [ ] **Zugang:** Felder „Kontonummer mit Berechtigtennummer“ und „Passwort“ mit den Hinweisen der Skizze, Fehler des Servers am Feld. Leer behält den Wert.
- [ ] **TAN:** Status „TAN nötig“ (gelb), Hinweis, Feld „TAN aus der Consorsbank-App“ mit Zifferntastatur, „Mit TAN anmelden“. Leeres Feld sperrt den Knopf,
      eine abgelehnte TAN steht am Feld. Das Feld ist nach jedem Versuch leer. Der einzige Ort für die Eingabe.
- [ ] **Depot wählen:** Häkchen, Name mit „Consors-Depot“ vorbelegt, „Depot speichern“.
- [ ] **Lesen:** Status, Kennung und Passwort als „gesetzt“, gewähltes Depot mit Konto. Nach einer abgelehnten PIN Status „Gesperrt“ und Hinweis wie bei der ING.
- [ ] **Abrufen, TAN nötig:** gelbe Zeile „TAN nötig“ mit Satz und Knopf „TAN eingeben“, der zur Karte führt. Neue Variante von `Card.sheetResult`, im
      Styleguide eingetragen. Die Meldung bei geschlossenem Sheet wird davon nicht rot.
- [ ] **Abrufen, alles gelaufen:** Consors zeigt „Bestand aktuell“. Untertitel „ING, Consors und Comdirect“, je nach Einrichtung.
- [ ] „Zu tun“ zeigt „Consors braucht eine TAN“ und führt zur Karte, gebaut wie „ING-Abruf gesperrt“. Der Eintrag verschwindet nach der Anmeldung.
- [ ] `npm run skizze:vergleich -- banking-import-nqgt0` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Bei 412 px: Wechsel in die Consorsbank-App und zurück, auch mit Neuladen, zeigt die Karte wieder mit dem TAN-Feld. [human-eye]

## Notes
Skizze von Roman freigegeben am 2026-12-31, samt der gelben Zeile mit Knopf als neuer Variante von `Card.sheetResult`.
Ohne eigene Ansicht: „Gesperrt“ und „Zu tun“, beide sind in BB als Karte ING und „ING-Abruf gesperrt“ schon da.

Offen:
- **Wie lange geht es ohne TAN, und gilt eine TAN von vor dem Login?** `consors.sh --tan-vorab` etwa am 7. Januar und Ende Januar beantwortet beides.

**Aus banking-import-khyrs (Server, Typen in `src/Shared/Domain.fs`, Endpoints in `src/Shared/Api.fs`):**
- `AppSettingsView.Consors` (`ConsorsSettingsView`) trägt Kennung und PIN als gesetzt ja/nein, das gewählte Depot, die Sperre, `TanNeededSince` und `SidecarConfigured`. Steht eine
  Sperre, geht sie „TAN nötig“ vor. Ein unlesbar gespeicherter Zustand kommt mit dem Jahr 1, die Karte zeigt dafür kein Datum.
- Aufrufe: `saveConsorsCredentials`, `testConsorsConnection` („Verbindung testen“), `connectConsorsWithTan` („Mit TAN anmelden“), `saveConsorsDepot` (`None` wählt ab, genau ein Depot).
- `ConsorsConnection` hat drei Fälle: `ConsorsConnected` (Depots, Ausgang des Bestands), `ConsorsTanNeeded`, `ConsorsTanRejected`. Sperre, unklarer Ausgang und Eingabefehler kommen als
  `SettingsError`.
- Consors bucht nichts, der Client behandelt es noch wie eine buchende Bank. Anfassen: `bankLines` („0 neu“ statt „Bestand aktuell“), `resultSentence` („Von Consors gibt es keine neuen
  Umsätze.“), `fetchSubtitle`, `lastImportByBank` (Übersicht) und `lastSuccessfulFetches` (Kassenbuch).
