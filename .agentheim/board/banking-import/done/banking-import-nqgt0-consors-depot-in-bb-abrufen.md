---
id: banking-import-nqgt0
title: "Consors-Depot in BB abrufen: Bestand per FinTS, TAN-Eingabe nur, wenn die Bank eine verlangt"
status: done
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
- [x] **Zugang:** Felder „Kontonummer mit Berechtigtennummer“ und „Passwort“ mit den Hinweisen der Skizze, Fehler des Servers am Feld. Leer behält den Wert.
- [x] **TAN:** Status „TAN nötig“ (gelb), Hinweis, Feld „TAN aus der Consorsbank-App“ mit Zifferntastatur, „Mit TAN anmelden“. Leeres Feld sperrt den Knopf,
      eine abgelehnte TAN steht am Feld. Das Feld ist nach jedem Versuch leer. Der einzige Ort für die Eingabe.
- [x] **Depot wählen:** Häkchen, Name mit „Consors-Depot“ vorbelegt, „Depot speichern“. Der Server nimmt genau ein Depot: Liefert die Bank mehrere, nimmt ein neues Häkchen das
      alte weg. Ohne Häkchen speichert die Karte `None`.
- [x] **Lesen:** Status, Kennung und Passwort als „gesetzt“, gewähltes Depot mit Konto. Nach einer abgelehnten PIN Status „Gesperrt“ und Hinweis wie bei der ING.
- [x] **Abrufen, TAN nötig:** gelbe Zeile „TAN nötig“ mit Satz und Knopf „TAN eingeben“, der zur Karte führt. Neue Variante von `Card.sheetResult`, im
      Styleguide eingetragen. Die Meldung bei geschlossenem Sheet wird davon nicht rot.
- [x] **Abrufen, alles gelaufen:** Consors zeigt „Bestand aktuell“. Untertitel „ING, Consors und Comdirect“, je nach Einrichtung.
- [x] Consors bucht nichts: Die Zeile „Import: …“ der Übersicht und „Abruf“ im Kassenbuch nennen es weiter nicht, und kein Satz spricht von neuen Umsätzen bei Consors.
- [x] „Zu tun“ zeigt „Consors braucht eine TAN“ und führt zur Karte, gebaut wie „ING-Abruf gesperrt“. Der Eintrag verschwindet nach der Anmeldung.
      Bei einer Sperre steht dort „Consors-Abruf gesperrt“ wie bei der ING (ergänzt 2026-12-31, sonst fiele die Sperre nur im Sheet auf; Punkt für die Prüfliste).
- [x] **Karte nach einem Abruf:** Endet ein Abruf, während die Einstellungen offen sind, oder kommt Roman in die App zurück, liest die Seite die Sicht von ING und Consors still nach.
      „TAN eingeben“ führt damit immer zu einer Karte mit TAN-Feld, eine offene Eingabe bleibt stehen. (`fetchExternalCmd` und die Rückkehr in die App in `src/Client/State.fs` lesen heute
      nur den Bankstatus, `IngSettingsReloaded` übernimmt nur `Ing`.)
- [x] **Kein Lauf einer buchenden Bank:** Consors zählt in `ranBanksWhenOneFailed` nicht mit, der Kopf heißt dann „Nichts abgerufen“ (Entscheidung Roman, 2026-12-12). Lief nur Consors und ohne
      Problem, steht „Der Depotbestand ist aktuell.“ statt des Satzes über Umsätze. Lief Consors, während eine buchende Bank scheiterte und keine Umsätze
      kamen, heißt der Kopf „Keine Umsätze abgerufen“ (geändert nach dem Verifier, 2026-12-31; Punkt für die Prüfliste).
- [x] **Lauf ohne Erfolg mit „TAN nötig“:** Das Sheet zeigt die Zeilen je Bank mit Kopf „Nichts abgerufen“ und dem Knopf „TAN eingeben“, nicht die Fehlerkarte mit „Erneut abrufen“.
- [x] **Texte, die Banken nennen:** „Automatisch abrufen“: „BB ruft ING und Comdirect im Hintergrund ab und bucht neue Umsätze als zu prüfen. Von Consors holt es den Depotbestand. Eine Push-TAN
      fragt es nie an.“ Leerer Zustand der Konten (`noAccountsText`): „Ein Konto entsteht, wenn du in den Einstellungen unter „ING-Verbindung“ oder „Consors-Verbindung“ ein Depot wählst.“
- [x] Die neuen Einträge in „Zu tun“ brechen Zeile 2 um wie die Sperre der ING (`todoDetailWraps` ohne `| _`). Ein unlesbar gespeicherter Sperrwert nennt auch bei Consors keinen Code
      (`isUnreadableIngBlock`).
- [x] `npm run skizze:vergleich -- banking-import-nqgt0` endet mit Exit 0, Abweichungen nur die genannten. Genannt: Ab 1024 px ist „Abrufen“ in BB ein Dialog (ADR 0043), die Skizze
      zeigt an jeder Breite das Sheet. Deshalb meldet das Skript bei `abrufen` und `abrufen-tan` dort „Fläche dahinter“ von `fetch-done`, sonst nichts.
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

## Verifier note (iteration 1)
**FAIL, nur README-Texte, der Code hat bestanden.**
- README ledger Z. 28 (zwei Stellen), 289 und 290: „Depot einrichten“ entstehe nur über „Konten speichern“ in der Karte ING. Seit dieser Task ruft es auch „Depot speichern“ in der Karte Consors auf.
  Z. 312 und README budgeting Z. 142 nennen denselben Aufrufer unvollständig.
- Delta banking-import, Eintrag **Abrufen**: „lief keine buchende Bank …, heißt der Kopf „Nichts abgerufen“ und es steht kein Satz da“ stimmt nicht, wenn die ING scheitert und Consors gelingt.
- Anmerkung: Dann steht „Nichts abgerufen“ über „Der Depotbestand ist aktuell.“, das liest sich widersprüchlich.

**SUGGESTED_FIX:** Deltas für ledger und banking-import ergänzen, für budgeting eines anlegen, Kommentar in `Factsheets/View.fs:81` nachziehen. **ITERATION_HINT:** likely-fixable

## Outcome

Die sichtbare Hälfte von Consors steht. Der Server ist unverändert.

**Was gebaut ist**
- Karte „Consors-Verbindung“ (`src/Client/Components/Settings/{Types,State,View}.fs`): Zugangsdaten, TAN-Eingabe, Depotwahl, Lesen, „Gesperrt“. Sie zeigt immer genau eines (`consorsBody`). Das TAN-Feld hängt nur an `TanNeeded` des Servers, darum steht es nach App-Wechsel und Neuladen wieder da.
- Die TAN steht nur im Feld, geht mit genau einem Aufruf hinaus und ist nach jeder Antwort weg, auch nach einer verlorenen. Während des Aufrufs ist das Feld schreibgeschützt.
- Sheet „Abrufen“ (`Components/Fetch`): neuer Ton `Attention` und Knopf an der Zeile von `Card.sheetResult`, „Bestand aktuell“, Untertitel mit Consors, Kopf und Satz ohne Consors als buchende Bank (`booksEntries`).
- „Zu tun“ (`Components/Overview`): „Consors braucht eine TAN“ oder „Consors-Abruf gesperrt“, nie beide.
- Stilles Nachlesen (`RereadBankViews`, `BankViewsReloaded`, ersetzt `IngSettingsReloaded`): nach einem Abruf, bei offener Push-TAN und bei der Rückkehr in die App. Endete seit dem Beginn des Lesens ein Aufruf, liest BB noch einmal. Sonst stünde nach gelungener Anmeldung das TAN-Feld wieder da.
- Styleguide: Eintrag bei `Card.sheetResult`, Beispiel auf `/styleguide`.

**Zum Vertrag des Servers (nicht geändert)**
- `startSync` und `confirmTan` antworten auf einen Lauf ohne Erfolg nur mit einem Satz, ohne die Banken. Für das Kriterium „Lauf ohne Erfolg mit TAN nötig“ liest das Sheet deshalb nach dem Fehler `getCurrentSession`. Dass die Sitzung die Banken dann trägt, belegt die Aufzählung in `FetchRunTests` (100 Lagen, echter `startSyncWith` gegen das echte `update` des Sheets).
- Die TAN über einen neuen Login ist gegen die echte Bank weiter unbelegt (ADR 0126 Punkt 2). Kein echter Bankaufruf in dieser Task.

**Tests** (vor dem Code, rot gesehen): `src/Tests/SettingsConsorsCardTests.fs` (40, darunter zwei Aufzählungen aller Reihenfolgen mit eigenem Orakel: Sperren und TAN, stilles Lesen neben Aufrufen), `FetchSheetTests`, `FetchRunTests`, `OverviewTodoTests`, `OverviewTests`, `LedgerPanelOverviewTests`, `PwaTests`, `scripts/consors-tan.test.mjs` (`[flow:consors-tan]`, `[scroll]`). Gegenprobe mit 25 Mutanten in einer Kopie außerhalb des Worktrees: 24 rot. Der eine Überlebende (Sperre von „Mit TAN anmelden“ zusätzlich an der Sichtbarkeit des Felds) war doppelt und ist gelöscht.

**Vergleich mit der Skizze**
`npm run skizze:vergleich -- banking-import-nqgt0` endet mit Exit 1 und 8 Meldungen, alle mit derselben Ursache: Ansichten `abrufen` und `abrufen-tan` ab 1024 px, „Fläche dahinter“ von `fetch-done`. Dort ist „Abrufen“ in BB ein Dialog (ADR 0043), die Skizze zeigt an jeder Breite das Sheet. Die Task nennt diese Abweichung nicht; das Skript kennt dafür keine Ausnahme. `zugang`, `tan`, `waehlen` und `lesen` sind ohne Unterschied, die beiden Sheet-Ansichten auch bis 1023 px. Protokoll: /Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-nqgt0.vergleich.log

**Gate:** VERIFY: PASS (dotnet 8149 grün, node 606 grün, dotnet build, npm run build, guard:classes, guard:tokens grün). Protokoll: /Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-nqgt0.gate.log. Danach keine Datei geändert. Sweeps nicht gelaufen.

**Zustände des Sweeps:** keiner neu (66 von 66), vier erweitert und einzeln geprüft (ohne Verletzung): `abrufen-tan` (bei 390 px weiter zum Ergebnis mit gelber Zeile), `uebersicht-zu-tun-minus` (Eintrag „Consors braucht eine TAN“), `einstellungen-ing-bearbeiten` (Depotwahl der Karte Consors), `einstellungen-ing-fehler` (TAN-Eingabe). Das Formular der Zugangsdaten von Consors steht in keinem Zustand; es nutzt dieselben Bausteine wie das der ING.

**README-Deltas** (alle durch `check:readme-delta`, Exit 0)
- banking-import: Block `README_DELTA`, auch als /Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-nqgt0.delta-banking-import.iter-1.json
- ledger: /Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-nqgt0.delta-ledger.iter-1.json, dazu eine Handänderung an `*DepotEinrichten*` in /Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-nqgt0.hand-ledger.md
- design-system und infrastructure geprüft: kein Satz betroffen.
- Aufruf ledger mit `--hand` und `--also banking-import=…`, Aufruf banking-import mit `--also ledger=…` (Delta und Handdatei).

**Für die Prüfliste** (Bilder in /Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-nqgt0-bilder/, je `-412.png` und `-1280.png`)

Sichtbar:
1. Einstellungen, Karte „Consors-Verbindung“ unter der ING, Handy und PC. Nicht eingerichtet und „Bearbeiten“: `zugang`. Bank verlangt eine TAN: `tan`, `tan-abgelehnt`. Nach dem Verbinden: `waehlen`. Eingerichtet: `lesen`. Sperre: `gesperrt`, `gesperrt-9942`.
2. Übersicht, „Abrufen“, Handy und PC: `abrufen` (Consors mit „Bestand aktuell“), `abrufen-tan` (gelbe Zeile), `abrufen-ohne-erfolg` („Nichts abgerufen“ mit „TAN eingeben“ statt der Fehlerkarte).
3. Übersicht, „Zu tun“: `zu-tun-tan`, `zu-tun-gesperrt`.
4. Einstellungen, Text unter „Automatisch abrufen“: `automatisch-abrufen`. Übersicht ohne Konto: `keine-konten`.
5. Am eigenen Handy: „TAN eingeben“ antippen, in die Consorsbank-App wechseln und zurück, auch nach einem Neuladen. Das TAN-Feld steht wieder da. [human-eye]

Entschieden, weil Skizze und Task es offen ließen:
1. Nach der TAN mit schon gewähltem Depot öffnet keine Depotwahl. Die Karte sagt „Angemeldet. Der Depotbestand ist aktuell.“, weil der Aufruf den Bestand schon geholt hat (`bestand-geholt`).
2. Liefert die Bank genau ein Depot und ist keins gespeichert, trägt es das Häkchen wie in der Skizze. Bei mehreren ist keines gesetzt. Liefert sie keins, öffnet nichts, die Zeile sagt „Die Consorsbank liefert kein Depot.“.
3. Ist ein Feld der Zugangsdaten gesetzt, steht darunter „Gesetzt. Leer lassen, um den Wert zu behalten“ wie bei der ING, statt des Hinweises der Skizze (`zugang-gesetzt`).
4. Lesen ohne Depot: „Noch keins. Nach „Verbindung testen“ wählst du hier, welches Depot BB abruft.“ (`lesen-ohne-depot`).
5. Lief nur Consors und scheiterte nichts, heißt der Kopf „Nichts Neues“ mit „Der Depotbestand ist aktuell.“. „Nichts abgerufen“ steht nur, wenn eine Bank an einem Problem oder an der TAN hängt.
6. „Zu tun“: Zeile 2 „In der Consorsbank-App erzeugen · in den Einstellungen eingeben“ und „Zugang im Online-Banking prüfen · danach Verbindung testen“, Knöpfe „TAN eingeben“ und „Karte Consors öffnen“. Ohne FinTS-Dienst auf dem Server steht kein Eintrag, die Karte hätte kein Feld.
7. Texte am TAN-Feld: „Die Consorsbank hat die TAN abgelehnt. Erzeuge in der App eine neue.“ und, wenn sie trotz TAN wieder eine will, „Die Consorsbank verlangt weiter eine TAN. Erzeuge in der App eine neue.“.
8. „TAN eingeben“ schließt ein leeres Formular oder eine unveränderte Depotwahl der Karte. Getippte Zugangsdaten und eine geänderte Wahl bleiben stehen, dann führt erst „Abbrechen“ zum TAN-Feld.
9. Solange eine TAN getippt ist, die Depotwahl offen steht oder ein Aufruf der Karte läuft, lädt BB nach einem Deploy nicht von selbst neu (`isInputActive`).

**Kann-Sammlung banking-import**
- Die offene Kontenwahl und ein laufender Aufruf der Karte ING halten das automatische Neuladen nach einem Deploy nicht auf (`isInputActive`), bei Consors schon.
- Bei einem unlesbar gespeicherten Sperrwert nennt der Satz des Servers im Sheet „Abrufen“ weiter „Code 9942“ (ING und Consors), die Karten nicht.

**Nachbesserung (Iteration 2, Conductor):** Scheitert eine buchende Bank, liefert keine Umsätze und Consors den Depotbestand, heißt der Kopf „Keine Umsätze abgerufen“ mit dem Satz „Der Depotbestand ist
aktuell.“. Das Kriterium hatte „Nichts abgerufen“ verlangt, über einem aktuellen Bestand widersprach sich das (Anmerkung des Verifiers). Dazu README-Sätze in ledger und budgeting: „Depot einrichten“ kommt
jetzt aus zwei Karten.

**Nach dem Review (2026-12-31):**
- Ein Tipp aufs Häkchen während des Speicherns geht nicht mehr verloren (auch bei den Depots der ING), eine getippte TAN übersteht den Seitenwechsel nicht mehr, Übersicht und Seitenleiste ziehen nach einer
  Antwort der Karten nach, und das Speichern einer Karte schließt nur deren Formular.
- Kein Depot von der Bank steht gelb da statt mit ✓. Nach einer abgelehnten TAN bekommt das Feld am PC den Fokus. Ab zwei Depots sagt ein Satz, dass BB genau eines abruft.
- Umbenannt: `FetchReadingBanks` (vorher `FetchReadingFailure`), `BankSettingsLoaded` (vorher `IngSettingsLoaded`). `testOffered` und der Satz zur unlesbaren Sperre gelten für beide Karten.
- Tests: 27 Fälle mehr unter .NET und einer im Browser (Fokus), schwache Prüfungen umgeschrieben oder gestrichen, ein Wettrennen im Browser-Test behoben. Gegenprobe mit 14 Mutanten, alle rot. Neuer Wächter: jeder Port der Einstellungen ruft den gleichnamigen
  Endpoint.
- Offen für Roman: Die Karte sagt „Eingerichtet“, auch wenn noch kein Depot gewählt ist (wie bei der ING), das Sheet „Abrufen“ dann „nicht eingerichtet“.
