---
id: factsheets-pqk6h
title: "Personen in den Einstellungen: Liste für „läuft auf“ mit Anzahl der Steckbriefe, anlegen, umbenennen, löschen mit Sperre, nach der freigegebenen Skizze"
status: done
type: feature
context: factsheets
created: 2026-12-15
completed:
depends_on: [design-system-001-styleguide, factsheets-bzan0]
blocks: []
tags: [steckbrief, personen, einstellungen, frontend]
related_adrs: [0116]
related_research: []
prior_art: [factsheets-bzan0]
---

## Why
Das Feld „läuft auf“ eines Steckbriefs wählt eine Person aus einer kleinen Liste. Die Liste gehört dem Kontext
`factsheets`, gepflegt wird sie in den Einstellungen (Skizze factsheets-mww7f, Artboard „Personen in den
Einstellungen“, freigegeben von Roman am 2026-12-15). Der Server dafür steht seit factsheets-bzan0.

## What
Vorlage: Skizze https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW, Datei
`/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/project/Personen.dc.html`, Screenshot
`/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/screenshots/Personen.png`.

Elemente der Skizze, jedes ein Kriterium:
- Abschnitt „Personen“ in den Einstellungen mit dem Satz „Für „läuft auf“ im Steckbrief. Hat mit der Anmeldung nichts
  zu tun.“
- Je Person eine Zeile, 56 px hoch: Name, rechts „N Steckbriefe“ (Einzahl „1 Steckbrief“, ohne „keiner“), Knopf
  Umbenennen (Stift) und Knopf Löschen (✕), beide 48 px mit `aria-label` „<Name> umbenennen/löschen“.
- Löschen einer Person mit Steckbriefen ist gesperrt (gedämpft, `aria-disabled`). Ein Tipp darauf zeigt den Hinweis in
  `warning`-Tönung: „<Name> steht an N Steckbriefen. Erst dort eine andere Person wählen, dann löschen.“
- Feld „Neue Person“ (48 px, Schrift 16 px, Platzhalter „Name“) mit Knopf „Hinzufügen“ daneben.
- Umbenennen inline in der Zeile, Speichern mit Enter oder Knopf, Abbrechen mit Esc.
- Meldungen der Validierung (leer, zu lang, Name schon vergeben) stehen am Feld, nicht als Toast
  (`.claude/rules/task-ui-vorgaben.md`).

Abweichung von der Skizze: keine.

## Acceptance criteria
- [ ] Neben der Skizze verglichen (Screenshot der Einstellungen bei 412 px und am PC neben `Personen.png`), Abweichungen
      nur die genannten.
- [ ] Anlegen, Umbenennen und Löschen laufen über `FactsheetApi` und zeigen danach den neuen Stand ohne Neuladen.
- [ ] Löschen einer Person mit Steckbriefen ist gesperrt und nennt die Zahl, Löschen ohne Steckbriefe geht.
- [ ] Fehler der Validierung stehen am Feld, die Eingabe bleibt erhalten.
- [ ] Logik (Sperre, Zahl, Texte) in reinen Funktionen mit Tests unter .NET (Test-Doktrin Punkt 1), kein Browser-Test
      dafür.
- [ ] Fixtures in `scripts/*.test.mjs` nur mit ausgedachten Namen. Neue Pflichtfelder im selben Schritt nachziehen.
- [ ] `npm run test:sweeps` grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgespalten aus factsheets-rxszj beim Verfeinern nach der Freigabe der Skizze (2026-12-15), damit die Seite nicht zu
  groß wird.
- Nach dem Bau ein Punkt in der Prüfliste (Einstellungen, Handy und PC).

## Outcome

Die Einstellungen haben jetzt die Karte „Personen“ (nach der Karte „Kassenbuch: Lena fragen“), gebaut nach dem Artboard „Personen in den Einstellungen“. Server und Vertrag `FactsheetApi` sind unverändert, damit factsheets-aa7y2 (Keiner nötig) sauber zusammengeht.

- **Logik, rein:** `src/Client/Components/Settings/Persons.fs`. `factsheetCountsByPerson` und `personRows` zählen die Steckbriefe je Person aus `Factsheets` von `getFactsheetOverview` (der Vertrag liefert keine Zahl je Person, das Lesemodell trägt `PersonId` je Steckbrief). Die reinen Funktionen und Tests nehmen nur die Liste `FactsheetView list` und bauen keinen `FactsheetOverview`: factsheets-aa7y2 ist inzwischen auf `main` und gibt dem Record das Pflichtfeld `NoFactsheetNeeded`, ein Record-Literal im Test bräche nach dem Merge den Bau. Die JS-Fixtures tragen `NoFactsheetNeeded: []` schon mit, der heutige Client liest das Feld nicht. Dazu `factsheetCountText` („1 Steckbrief“, „N Steckbriefe“, bei 0 nichts), `removeBlocked`, `removeBlockedText` („<Name> steht an N Steckbriefen. Erst dort eine andere Person wählen, dann löschen.“, Einzahl „an 1 Steckbrief“), `renameLabel`/`removeLabel`, `hintView`, `loadRowsWith`. Update mit Ports (`PersonsPorts`, `livePorts`, `updateWith`). Die Ports werden beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd (wie `SettingsPorts`). Sperren: Anlegen, Speichern und Löschen gehen je nur einmal raus, solange keine Antwort da ist. Nach jedem gelungenen Schreiben liest die Karte still neu, die Liste bleibt dabei stehen. Fehlt die Antwort auf ein Schreiben, wird alles frei, ein gelber Satz steht da, und die Liste wird neu gelesen.
- **Anschluss des Live-Ports:** genau eine Stelle, `Persons.update` = `updateWith livePorts`, aufgerufen aus `Components/Settings/State.fs` (`PersonsMsg`). Gelesen wird beim Betreten der Einstellungen (`State.pageLoadCmd Settings` in `src/Client/State.fs`), nicht beim Start der App. Der erste Stand lud in `Settings.State.init` und damit auf jeder Seite; der Sweep fand das, ein Test belegt jetzt beide Hälften.
- **View:** `src/Client/Components/Settings/PersonsView.fs`, in `Components/Settings/View.fs` als `Card.standard` mit `cardHead "Personen"`. Zeile `min-h-14` (56 px) mit Name (gekürzt mit `title`), Zahl, `Button.rowIconAction` mit `Icons.edit` und `Icons.x`. Umbenennen in der Zeile: Feld mit Autofokus, Enter speichert, Esc bricht ab, dazu „Speichern“ und „Abbrechen“. Am Handy steht das Feld allein in der Zeile, die Knöpfe darunter. „Neue Person“: `Input.groupForSmallLabel` (Label 12 px `text-secondary`) mit Feld (48 px, 16 px, Platzhalter „Name“) und „Hinzufügen“ (`Button.Outline`, Rahmen ohne Füllung), Enter legt an. „Speichern“ beim Umbenennen ist ebenfalls `Outline`. Fehler des Servers stehen am Feld (roter Rand, `aria-invalid`, Text darunter), die Eingabe bleibt.
- **Client-Proxy:** `Api.factsheets` in `src/Client/Api.fs`.
- **Neue DS-Varianten** (die Skizze ließ sich mit keinem vorhandenen Baustein gleich darstellen): `Input.groupForSmallLabel` (Iteration 2: Label 12 px normal in `text-secondary`, 4 px über dem Feld, wie `.lbl` der Skizze), `Button.RowIconBlocked` (gedämpft, `aria-disabled`, ein Tipp ruft trotzdem `onClick`, damit der Grund erscheint) und `ErrorDisplay.attentionNote` (gelber Text 13 px über `FontSizes.compact`, Fläche `bg-attention/10`, Rand `border-attention/40`, Radius `Radius.tile` 10 px, ohne Symbol, wie in der Skizze). Alle drei stehen in `standards/frontend/styleguide.md` §5 und in der Galerie `/styleguide`.
- **Tests:** `src/Tests/SettingsPersonsTests.fs` mit 21 Fällen: Zahl, Zeilen, Sperre, Texte, Lesefehler; Löschen gesperrt ohne Aufruf, Hinweis weg bei der nächsten Aktion, Löschen mit neuem Stand, Ablehnung des Servers; Anlegen mit Fehler am Feld (die Eingabe bleibt) und mit neuem Stand; Umbenennen vorbelegt, abgelehnt, abgebrochen, mit neuem Stand; fehlende Antwort; Aufzählung aller Reihenfolgen von Doppeltipps (Doktrin Punkt 20, 630 Reihenfolgen, das Orakel zählt selbst); die Rückmeldung der Einstellungen geht bei einer Aktion der Karte weg; Lesen nur beim Betreten der Einstellungen. Gegenprobe mit drei Mutanten (Sperre beim Anlegen weg, Sperre beim Löschen weg, `count <= 0` zu `< 0`): jeder macht mindestens einen Test rot. Kein Browser-Test für Logik.
- **Fixtures:** `scripts/layout-states.mjs` (`mockSettings` mockt `getPersons` und `getFactsheetOverview` mit ausgedachten Namen, ein langer Name). Der Zustand `einstellungen` ist erweitert, kein neuer Zustand (`MAX_LAYOUT_STATES`): eine Zeile im Umbenennen und der gelbe Hinweis zum gesperrten Löschen. Der gesperrte Knopf wird dort mit `force` geklickt, weil Playwright `aria-disabled` als gesperrt behandelt. `scripts/nach-ohne-ynab.test.mjs` mockt die beiden Aufrufe, der Test zählt ungemockte Aufrufe. Neue Pflichtfelder in `src/Shared` gibt es nicht.
- **Gate:** `./verify.sh` endet mit VERIFY: PASS (dotnet 7516 grün, node 469 grün), auf dem Stand nach dem Merge von `main` (b43fb9eb, mit factsheets-aa7y2 und design-system-hcexn) und den Änderungen aus Iteration 2 und 3. `npm run test:sweeps` grün (58 von 58) auf dem Stand von Iteration 2; Iteration 3 ändert nur Markdown, deshalb liefen die Sweeps nicht neu. Unterwegs rot und behoben: `nach-ohne-ynab` (ungemockter Aufruf `getPersons`, Fixture nachgezogen) und der Sweep (Lesen beim Start der App auf jeder Seite, dann der gesperrte Knopf, den Playwright ohne `force` nicht klickt).
- **README-Delta** gegen das README auf `main` gebaut (mit den Änderungen von factsheets-aa7y2 an „Kategorien ohne Steckbrief“, „Lesemodell der Steckbriefe“ und `## Key commands`).
- **Neben der Skizze verglichen** (Iteration 2 Punkt für Punkt gegen HTML und CSS von `Personen.dc.html`): `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/personen-hinweis-412.png` und `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/personen-hinweis-1440.png` (Aufbau wie die Skizze: Zeile mit Zahl und gedämpftem ✕, Zeile ohne Steckbrief ohne Zahl, gelber Hinweis, „Neue Person“), `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/personen-umbenennen-fehler-412.png` und `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/personen-umbenennen-fehler-1440.png` (Umbenennen mit Fehler am Feld), `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/personen-handy-412.png` und `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/personen-pc-1440.png` (Zustand `einstellungen` des Sweeps), dazu die ganze Seite gegen die Entwicklungsdatenbank ohne Personen: `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/handy-390x844-settings.png` und `/private/tmp/claude-501/s/523154514984/scratchpad/pqk6h-shots/pc-1440x900-settings.png`. Skizze: `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/screenshots/Personen.png`.
  - Gleich wie die Skizze: Einleitungssatz 12 px `text-secondary` (`#a3a3bd`), Abstand der Blöcke 6 px (`space-y-1.5`), Liste mit 6 px oben, Zeile mindestens 56 px mit Trennlinie `border-subtle` (`#1c1c38`) unter jeder Zeile und 8 px Lücke, Name 15 px `text-primary` am Handy (`FontSizes.body`), Zahl 12 px `text-secondary`, Symbolknöpfe 48 × 48 am Handy ohne Fläche in `text-secondary`, gesperrtes ✕ mit Deckkraft 0,4, Hinweis 13 px `attention` mit `px-3 py-2.5`, Radius 10 px, Fläche 10 % und Rand 40 % Gelb, Label „Neue Person“ 12 px `text-secondary` mit 10 px Abstand darüber und 4 px zum Feld, Feld 48 px hoch mit Fläche `bg-input` (`#16162e`), Rand `border-strong` (`#6a6c86`) und Schrift 16 px `text-primary`, „Hinzufügen“ 48 px hoch, ohne Fläche, Rand `border-strong`, Text `text-primary`.
  - Bleibende Abweichungen mit Grund: (a) Kopf „Personen“ 14 px halbfett in der Display-Schrift als Kartenkopf statt 16 px: der Abschnitt steht als Karte wie alle Abschnitte der Einstellungen (siehe unten). (b) Name ab `md` 16 px statt 15 px: `FontSizes.body` steigt am PC auf 16 px, die Skizze zeigt nur das Handy. (c) Einleitungssatz mit Zeilenhöhe 1,5 (`leading-normal`) statt 1,45: nächste Stufe der Skala. (d) Feld mit Radius 8 px und 16 px Innenabstand statt 10 px und 12 px: das ist `.input-field` des DS, jedes Feld in BB sieht so aus. (e) „Hinzufügen“ ist `Button.Outline`: halbfett 14 px, Radius 16 px und 18 px Innenabstand statt normal 15 px, Radius 10 px und 16 px. Jeder Knopf in BB ist halbfett mit diesem Radius; der Koordinator hat `Outline` für diesen Fund vorgegeben. (f) Symbolknöpfe ab `md` 32 × 32 statt 48 × 48 (siehe unten). (g) Ohne Steckbrief steht keine Zahl statt „keiner“: so verlangt es die Task. (h) Die Skizze zeigt den reinen Stift „✎“, die Karte nutzt `Icons.edit` (Stift im Kasten): das ist das einzige Symbol fürs Bearbeiten in BB, und rohe Glyphen sind verboten.

Vom Worker entschieden, weil Skizze oder Task es offen ließen (Kandidaten für die Prüfliste, Punkt b):
- Der Abschnitt steht als Karte wie alle anderen Abschnitte der Einstellungen (Kopf „Personen“ in der Schrift der Kartenköpfe). Die Skizze zeigt ihn ohne Karte, ihr übriger Seiteninhalt ist nur angedeutet („… Banken, YNAB, Lena fragen …“).
- Die Knöpfe Umbenennen und Löschen sind `Button.rowIconAction`: am Handy 48 × 48 wie verlangt, ab `md` 32 × 32 wie jedes Symbol am Ende einer Zeile. Der Styleguide verlangt die 48 px am PC nicht (§7.15).
- Die Skizze zeigt kein Umbenennen. Gebaut ist ein Feld in der Zeile mit „Speichern“ (`Outline` wie „Hinzufügen“) und „Abbrechen“ (`Ghost`), am Handy zweizeilig.
- Ablehnung des Löschens durch den Server (etwa wenn inzwischen ein Steckbrief auf die Person zeigt) steht rot unter der Liste mit dem Satz des Servers, danach wird neu gelesen.
- Fehlt die Antwort auf ein Schreiben, steht gelb „Keine Antwort vom Server. Die Liste ist neu gelesen, bitte prüfen.“

Iteration 2 (Verifier-FAIL): „Hinzufügen“ von `Secondary` auf `Outline` (ohne Füllung wie die Skizze); Label „Neue Person“ als neue DS-Variante `Input.groupForSmallLabel` in 12 px; Bullet **Person** im README_DELTA beschreibt jetzt jeden Weg richtig (Ablehnung beim Anlegen und Umbenennen am Feld, abgelehntes Löschen rot unter der Liste); alle Elemente noch einmal gegen die Skizze geprüft und nachgezogen (Name 15 px, Abstände 6 px und 10 px, Zeilenhöhe des Einleitungssatzes, „Speichern“ als `Outline`), die bleibenden Abweichungen stehen oben mit Grund.

Iteration 3 (Verifier-FAIL, Doku): In `standards/frontend/styleguide.md` §5, Zeile Input, stand `groupForSmallLabel` mitten in der Beschreibung von `groupForProps`, sodass deren Anwendungsfall (Zugangsdaten der Karten Comdirect und ING, banking-import-gc66m) dem neuen Eintrag zugeschrieben wurde. `groupForProps` hat jetzt wieder den Text von b43fb9eb bis „… banking-import-gc66m“, `groupForSmallLabel` steht danach als eigener, abgeschlossener Eintrag. Geprüft mit `git diff --word-diff b43fb9eb -- standards`: dort ändert sich nur noch das Anhängen von `groupForSmallLabel` und ein Komma in der Zeile Button. Die beiden übrigen Einträge aus Iteration 1 mit derselben Prüfung gegen `main` (aabfe322): `Blocked` steht als letzter Zustand von `rowIconAction` hinter Locked („Idle, Busy (…), Locked (…) und Blocked (…)“, das „und“ vor Locked wurde dafür zum Komma), `attentionNote` steht als eigener Eintrag zwischen `inlineAttention` und `cardCompact`; hinter keinem steht ein fremder Anwendungsfall. Abweichung (h) ergänzt. Code unverändert. Die Sweeps liefen nicht neu, weil sich nur Markdown ändert (Stand Iteration 2: 58 von 58 grün); `./verify.sh` lief voll.

Handänderungen:
- ALT: Stand 2026-12-15: Tabellen, Vertrag `FactsheetApi`, Terminregel und Lesemodell gebaut (factsheets-bzan0), ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj.
  NEU: Stand 2026-12-15: Tabellen, Vertrag `FactsheetApi`, Terminregel und Lesemodell gebaut (factsheets-bzan0, „Keiner nötig“ mit factsheets-aa7y2). In der Produktion ruft heute nur die Karte „Personen“ der Einstellungen den Vertrag auf (factsheets-pqk6h): Personen und Lesemodell lesen (das Lesemodell nur für die Zahl der Steckbriefe je Person), Personen anlegen, umbenennen und löschen. Die Seite der Steckbriefe kommt erst mit factsheets-rxszj, bis dahin sind `saveFactsheet`, `deleteFactsheet`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded` ohne Aufrufer in der Produktion.
- ALT: Im Vertrag `FactsheetApi` (factsheets-bzan0 und factsheets-aa7y2), ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj: `saveFactsheet` (anlegen ohne Id oder als Ganzes bearbeiten), `deleteFactsheet`, `addPerson`, `renamePerson`, `removePerson`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded`.
  NEU: Im Vertrag `FactsheetApi` (factsheets-bzan0 und factsheets-aa7y2): `addPerson`, `renamePerson`, `removePerson`, aufgerufen von der Karte „Personen“ der Einstellungen (factsheets-pqk6h). `saveFactsheet` (anlegen ohne Id oder als Ganzes bearbeiten), `deleteFactsheet`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded` sind ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj.
- ALT: - Steckbriefe einer deaktivierten, in YNAB gelöschten oder nicht mehr gelisteten Kategorie bleiben lesbar und tragen im Lesemodell den Zustand der Kategorie (`AnchorState`; Lesemodell ohne Aufrufer in der Produktion, angeschlossen erst mit factsheets-rxszj). Wie die Seite sie zeigt, legt die Task der Seite fest.
  NEU: - Steckbriefe einer deaktivierten, in YNAB gelöschten oder nicht mehr gelisteten Kategorie bleiben lesbar und tragen im Lesemodell den Zustand der Kategorie (`AnchorState`; gezeigt erst mit factsheets-rxszj, bis dahin ohne Aufrufer in der Produktion). Wie die Seite sie zeigt, legt die Task der Seite fest.

README-Gate: `npm run check:readme-delta -- --bc factsheets --delta <delta> --hand <result>` endet mit Exit 0, Prüfung 8 lief für factsheets-rxszj. „Ganz nachlesen“: keine Einträge.

Kann-Sammlung factsheets:
- Die Karte liest das ganze Lesemodell der Steckbriefe (mit Kategorien, Targets und Terminen), nur um je Person zu zählen. Reicht das nicht mehr, wäre eine Zahl in `getPersons` billiger, das ist eine Vertragsänderung.
- „Speichern“ beim Umbenennen schickt auch einen unveränderten Namen an den Server.
