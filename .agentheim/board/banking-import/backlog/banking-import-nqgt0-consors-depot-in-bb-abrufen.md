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
- [ ] **Depot wählen:** Häkchen, Name mit „Consors-Depot“ vorbelegt, „Depot speichern“. Der Server nimmt genau ein Depot: Liefert die Bank mehrere, nimmt ein neues Häkchen das
      alte weg. Ohne Häkchen speichert die Karte `None`.
- [ ] **Lesen:** Status, Kennung und Passwort als „gesetzt“, gewähltes Depot mit Konto. Nach einer abgelehnten PIN Status „Gesperrt“ und Hinweis wie bei der ING.
- [ ] **Abrufen, TAN nötig:** gelbe Zeile „TAN nötig“ mit Satz und Knopf „TAN eingeben“, der zur Karte führt. Neue Variante von `Card.sheetResult`, im
      Styleguide eingetragen. Die Meldung bei geschlossenem Sheet wird davon nicht rot.
- [ ] **Abrufen, alles gelaufen:** Consors zeigt „Bestand aktuell“. Untertitel „ING, Consors und Comdirect“, je nach Einrichtung.
- [ ] Consors bucht nichts: Die Zeile „Import: …“ der Übersicht und „Abruf“ im Kassenbuch nennen es weiter nicht, und kein Satz spricht von neuen Umsätzen bei Consors.
- [ ] „Zu tun“ zeigt „Consors braucht eine TAN“ und führt zur Karte, gebaut wie „ING-Abruf gesperrt“. Der Eintrag verschwindet nach der Anmeldung.
      Bei einer Sperre steht dort „Consors-Abruf gesperrt“ wie bei der ING (ergänzt 2026-12-31, sonst fiele die Sperre nur im Sheet auf; Punkt für die Prüfliste).
- [ ] **Karte nach einem Abruf:** Endet ein Abruf, während die Einstellungen offen sind, oder kommt Roman in die App zurück, liest die Seite die Sicht von ING und Consors still nach.
      „TAN eingeben“ führt damit immer zu einer Karte mit TAN-Feld, eine offene Eingabe bleibt stehen. (`fetchExternalCmd` und die Rückkehr in die App in `src/Client/State.fs` lesen heute
      nur den Bankstatus, `IngSettingsReloaded` übernimmt nur `Ing`.)
- [ ] **Kein Lauf einer buchenden Bank:** Consors zählt in `ranBanksWhenOneFailed` nicht mit, der Kopf heißt dann „Nichts abgerufen“ (Entscheidung Roman, 2026-12-12). Lief nur Consors und ohne
      Problem, steht „Der Depotbestand ist aktuell.“ statt des Satzes über Umsätze.
- [ ] **Lauf ohne Erfolg mit „TAN nötig“:** Das Sheet zeigt die Zeilen je Bank mit Kopf „Nichts abgerufen“ und dem Knopf „TAN eingeben“, nicht die Fehlerkarte mit „Erneut abrufen“.
- [ ] **Texte, die Banken nennen:** „Automatisch abrufen“: „BB ruft ING und Comdirect im Hintergrund ab und bucht neue Umsätze als zu prüfen. Von Consors holt es den Depotbestand. Eine Push-TAN
      fragt es nie an.“ Leerer Zustand der Konten (`noAccountsText`): „Ein Konto entsteht, wenn du in den Einstellungen unter „ING-Verbindung“ oder „Consors-Verbindung“ ein Depot wählst.“
- [ ] Die neuen Einträge in „Zu tun“ brechen Zeile 2 um wie die Sperre der ING (`todoDetailWraps` ohne `| _`). Ein unlesbar gespeicherter Sperrwert nennt auch bei Consors keinen Code
      (`isUnreadableIngBlock`).
- [ ] `npm run skizze:vergleich -- banking-import-nqgt0` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Bei 412 px: Wechsel in die Consorsbank-App und zurück, auch mit Neuladen, zeigt die Karte wieder mit dem TAN-Feld. [human-eye]

## Notes
Skizze von Roman freigegeben am 2026-12-31, samt der gelben Zeile mit Knopf als neuer Variante von `Card.sheetResult`.
Ohne eigene Ansicht: „Gesperrt“ und „Zu tun“, beide sind in BB als Karte ING und „ING-Abruf gesperrt“ schon da.

Der Ablauf der Karte (Lesen, Bearbeiten, Speichern, Verbinden, Fehler am Feld, Sperre während eines Aufrufs) folgt der ING-Karte in `Components/Settings`.
In `tan.html` heißt das Eingabefeld seit dem 2026-12-31 `settings-consors-tan-input`, vorher trug es dieselbe `data-testid` wie der Kasten. Sichtbar ändert das nichts.

Offen:
- **Wie lange geht es ohne TAN, und gilt eine TAN von vor dem Login?** `consors.sh --tan-vorab` etwa am 7. Januar und Ende Januar beantwortet beides.

**Aus banking-import-khyrs (Server, Typen in `src/Shared/Domain.fs`, Endpoints in `src/Shared/Api.fs`):**
- `AppSettingsView.Consors` (`ConsorsSettingsView`) trägt Kennung und PIN als gesetzt ja/nein, das gewählte Depot, die Sperre, `TanNeeded` und `SidecarConfigured`. Sperre und
  „TAN nötig“ schließen sich aus, nach einem Schreibfehler geht die Sperre vor. Eine unlesbar gespeicherte Sperre kommt ohne Codes und mit dem Jahr 1.
- Aufrufe: `saveConsorsCredentials`, `testConsorsConnection` („Verbindung testen“), `connectConsorsWithTan` („Mit TAN anmelden“), `saveConsorsDepot` (`None` wählt ab, genau ein Depot).
- `ConsorsConnection` hat drei Fälle: `ConsorsConnected` (Depots, Ausgang des Bestands), `ConsorsTanNeeded`, `ConsorsTanRejected`. Sperre, unklarer Ausgang und Eingabefehler kommen als
  `SettingsError`.
- Consors bucht nichts, der Client behandelt es noch wie eine buchende Bank. Anfassen: `bankLines` („0 neu“ statt „Bestand aktuell“), `resultSentence` („Von Consors gibt es keine neuen
  Umsätze.“), `fetchSubtitle` (verlangt bei der ING heute ein Importkonto, der Server zählt sie auch mit nur einem Depot). Nicht anfassen: `lastImportByBank` (Übersicht) und
  `lastSuccessfulFetches` (Kassenbuch), sie zählen ING und Comdirect fest auf.
- Texte in den vier Kriterien ohne Ansicht in der Skizze hat der Conductor nach dem Review am 2026-12-31 festgelegt, Punkt für die Prüfliste.
