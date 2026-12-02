---
id: banking-import-kxjj1
title: "Abrufen-Ergebnis, Meldungsplatz, Kopfzeile der Übersicht und „Zu tun“ zeigen beide Banken: Zahlen je Bank, übersprungene Bank, ING-Ablehnung"
status: done
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-t7adz, banking-import-n4z2a]
blocks: []
tags: [fints, ing, client, ui, skizze]
related_adrs: [0102, 0093, 0098]
related_research: []
prior_art: [banking-import-ns4re, ledger-s1weh]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). Roman (2026-11-22): ein Ergebnis mit Zahlen je Bank. Heute zeigt das Sheet
„Abrufen“ eine Summe (`resultTitle`, `resultSentence` in `src/Client/Components/Fetch/Types.fs`), die Übersicht die Zeile
„Comdirect · Import <Stand>“ (`importLine` in `src/Client/Components/Overview/Types.fs`) und „Zu tun“ Eintrag 1 „Import
<Stand>“. Mit zwei Banken muss sichtbar sein, welche Bank was gebracht hat, welche übersprungen wurde und warum die ING
nicht abgerufen hat.

## What
- Sheet „Abrufen“ (Ergebnis, Fehler) und Meldungsplatz (`resultMessage`): Kopf und Satz aus der Summe `Counts` wie heute,
  darunter je Bank eine Zeile aus `SyncSession.Banks` (Zahl neuer Buchungen, „übersprungen“ mit Grund, rot die Meldung einer
  gescheiterten Bank). Texte als reine Funktionen neben `resultSentence`.
- Übersicht: die Kopfzeile nennt den Stand je Bank, Form legt die Skizze fest. Ohne bekannten Import einer Bank kein Teil für
  sie (wie heute: BB behauptet keinen Stand, den es nicht kennt).
- „Zu tun“: eine ING-Sperre wird ein Eintrag mit Ziel Einstellungen, Karte ING (Titel und Detail aus der Skizze). Eintrag 1
  „Import <Stand>“ nimmt den jüngsten Stand über beide Banken.

## Skizze (freigegeben)
Freigegeben von Roman am 2026-12-02. Artifact (nur für den Conductor): https://claude.ai/artifact/2puWp4wrpZxDQ1oGMFQPZ2.
Dateien im Repo: `docs/ux/banking-import/skizze-ing/` (je Board die `.dc.html` und ein PNG, `canvas.json` mit den Annahmen
und dem Abgleich als Zetteln, `bb/` mit Screenshots von BB heute). Board 1 (`Main.dc.html`) ist bedienbar und hat drei
Zustände (Lesen, Bearbeiten, Konten wählen); das PNG zeigt nur „Lesen nach dem Speichern“, die anderen stehen im HTML.
Jede Abweichung von der Skizze steht im Outcome mit Grund; ein Baustein aus dem DS ersetzt ein Element nur, wenn er gleich
aussieht, sonst wird er eine DS-Variante.

Festgelegt durch die Skizze (Annahmen 7 bis 10, Roman 2026-12-02):
- Sheet „Abrufen“: Untertitel nennt die eingerichteten Banken („ING und Comdirect“, „ING“ oder „Comdirect“) statt fest
  „Comdirect“. Im Ergebnis unter Kopf und Satz je Bank aus `SyncSession.Banks` eine Zeile: Name links, rechts „<n> neu“
  (Mono), bei einem Problem „nicht abgerufen“ rot und darunter der feste Satz rot (`role="alert"`), bei `BankSkipped`
  „übersprungen“ grau mit dem Grund („nicht eingerichtet“, im automatischen Abruf „nicht verbunden“). Diese Zeilen ersetzen
  den heute angehängten Satz (`doneSentence`/`bankProblemSentences`, Übergang aus banking-import-t7adz).
- Meldung bei geschlossenem Sheet (`resultMessage`): die Zahl wie heute, bei einem Problem einer Bank kurz „· ING nicht
  abgerufen“ in Rot und die Aktion „Ansehen“, die das Sheet mit dem Ergebnis öffnet. Nie der lange Satz.
- Übersicht, Kopfzeile: „Import: ING vor 2 Std. · Comdirect vor 3 Tagen“, je Bank mit bekanntem Import ein Teil, Reihenfolge
  wie im Lauf (ING zuerst); ohne bekannten Import einer Bank kein Teil für sie, ohne jeden bekannten Import keine Zeile.
- Zu tun: bei einer ING-Sperre der Eintrag „ING-Abruf gesperrt“ mit gelbem Punkt, Detail „Passwort abgelehnt · in den
  Einstellungen neu eingeben“ bzw. „Log-in in der ING-App fehlt · danach Verbindung testen“, Ziel Einstellungen an der Karte
  ING (Anker aus banking-import-n4z2a). Eintrag „<n> neue Buchungen durchgehen“ zeigt „Import <Stand>“ mit dem jüngsten
  Stand beider Banken.

## Acceptance criteria
- [ ] 1. Seite und Sheet neben der Skizze verglichen, Abweichungen nur die genannten; Screenshots bei 412 px und 1280 px
      (Ergebnis mit beiden Banken, ING abgelehnt, Comdirect übersprungen, Nichts Neues) im Outcome.
- [ ] 2. Reine Funktionen für die Bankzeilen und die Kopfzeile, getestet unter .NET: GIVEN `Banks` mit ING 3 neu und Comdirect
      `BankSkipped NotConnected` THEN die Zeilen laut Skizze; GIVEN ING mit Problem THEN die Meldung rot; GIVEN nur eine Bank in
      `Banks` THEN keine Zeile für die andere.
- [ ] 3. GIVEN eine ING-Sperre in `AppSettingsView.Ing.LoginBlock` THEN enthält `todos` den Eintrag ING mit Ziel Karte ING;
      ohne Sperre nicht (Test über `todos`).
- [ ] 4. Kein Toast am Handy, Fehler am festen Platz (Styleguide §7.13, ADR 0098); der Layout-Sweep bekommt den Zustand
      „Ergebnis mit zwei Banken“ in `scripts/layout-states.mjs`.
- [ ] 5. Fixtures mit `SyncSession` tragen `Banks` (schon aus banking-import-t7adz), die neuen Zustände nutzen nur erfundene Zahlen.
- [ ] 6. [human-eye] Sheet, Kopfzeile und Eintrag in „Zu tun“ sehen aus wie die Skizze.
- [ ] 7. README `banking-import`: **Abrufen** (Sheet, Zeile „ING · Import“), README `ledger` oder `budgeting` dort, wo „Zu tun“
      steht; geprüft mit `npm run check:readme-delta`.
- [ ] 8. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Skizze freigegeben (2026-12-02), siehe Abschnitt „Skizze“. Hängt an banking-import-n4z2a wegen des Ankers der Karte ING
  und weil beide `scripts/layout-states.mjs` (Fixtures mit `AppSettingsView.Ing`) ändern.

## Outcome

Das Sheet „Abrufen“, die Meldung bei geschlossenem Sheet, die Kopfzeile der Übersicht und „Zu tun“ zeigen beide Banken nach der Skizze ING (Boards `SheetBeide`, `SheetProblem`, `Uebersicht`). `./verify.sh`: `VERIFY: PASS` (dotnet 6036 grün, node 385 grün, dotnet build, npm run build, guard:classes, guard:tokens grün).

**Sheet „Abrufen“** (`src/Client/Components/Fetch/`)
- `Types.fs`: `bankProblemSentences` und `doneSentence` (Übergang aus banking-import-t7adz) sind entfernt. Neu sind die reinen Funktionen `bankLines` (eine `BankLine` je Eintrag in `SyncSession.Banks`, in der Reihenfolge des Laufs), `bankProblemSummary` und `fetchSubtitle`. `DoneScreen` trägt jetzt `FetchCounts * BankFetch list`.
- Zeilen: „<n> neu“ (Mono). Bei einem Problem steht rechts „nicht abgerufen“ rot, darunter der feste Satz rot mit `role="alert"`. Bei `BankSkipped NotSetUp`/`NotConnected` steht „übersprungen“ grau, darunter „nicht eingerichtet“ bzw. „nicht verbunden“.
- Untertitel: „ING und Comdirect“, „ING“ oder „Comdirect“, nach denselben Bedingungen wie auf dem Server. Ohne eingerichtete Bank und ohne geladene Einstellungen steht kein Untertitel. Die Wurzel gibt ihn aus `model.Settings.Settings` mit (`src/Client/View.fs`).
- `State.fs`: `resultMessage counts banks` liefert `FetchResultMessage`. Ohne Problem bleibt es „✓ Abgerufen“ mit dem Titel wie bisher. Mit Problem steht oben rot (`FeedbackError`) „ING nicht abgerufen“, darunter die Zahl, dazu `ShowsResult = true`. Die neue Nachricht `ResultShown` öffnet das Sheet mit dem Ergebnis und liest dabei nichts und startet nichts.
- Wurzel (`src/Client/State.fs`, `src/Client/Types.fs`): Die Meldung trägt „Ansehen“ (`ToastActionKind.ShowFetchResult`) und führt auf `FetchMsg ResultShown`.
- DS: Die neue Variante `Card.sheetResult` mit `ResultRow`/`ResultRowTone` (Plain, Alert, Muted) und das Token `FontSizes.resultTitle` (18 px). Beides steht auf `/styleguide` und in `standards/frontend/styleguide.md` §5 (Card).

**Übersicht und Zu tun** (`src/Client/Components/Overview/`)
- `lastImportByBank`: je Bank das Ende der jüngsten abgeschlossenen Sitzung, in der sie ohne Problem lief, ING zuerst. `lastImportAt` nimmt das Jüngste über beide Banken.
- `importLine`: „Import: ING vor 2 Std. · Comdirect vor 3 Tagen“. Eine Bank ohne bekannten Import fehlt, ohne jeden Import gibt es keine Zeile. Das Modell hat dafür `ImportStands`.
- `todos`: Bei `IngLoginBlock` steht nach Eintrag 1 der Eintrag „ING-Abruf gesperrt“ (`TodoIngBlocked kind`, gelber Punkt). Das Detail kommt aus `ingBlockDetail`.
- `todoDetailWraps`: Zeile 2 dieses Eintrags bricht um, wie in der Skizze.
- Die Sperre liest die Übersicht selbst mit `Retry.reading Api.settings.getSettings` (`IngSettingsLoaded`), bei jedem Laden von Zu tun und damit nach jedem Abruf. Ein Lesefehler lässt den Stand stehen.
- Ziel: `OpenOverviewTodo (TodoIngBlocked _)` setzt `Settings.RevealIngCard` und navigiert zu den Einstellungen. Die Karte ING (Anker `ingCardAnchor`) rollt einmal ins Bild, sobald die Einstellungen stehen (`ref` mit `scrollIntoView`, dann `IngCardRevealed`).
- Im Browser geprüft: Der Tipp führt zu `#/settings`, die Karte steht bei 412 und 1280 px rund 72 px unter dem oberen Rand (`scroll-mt-20`).

**Tests** (11 neu)
- `src/Tests/FetchSheetTests.fs`:
  - Zeilen bei ING-Ablehnung und Comdirect mit Zahl, bei ING 3 neu und Comdirect `NotConnected` (Kriterium 2), bei `NotSetUp`, Sperre und Teilerfolg, und nur eine Bank in `Banks` ergibt nur eine Zeile.
  - Untertitel für beide Banken, nur ING, ING ohne Konto, ohne FinTS-Dienst, keine Bank und nicht geladen.
  - `resultMessage` mit Problem und Sperre, eine übersprungene Bank ist kein Problem.
  - Die Meldung aus der Sitzung trägt deren Banken. „Ansehen“ öffnet das Sheet ohne Lesen und ohne Start.
  - Die bestehenden Erwartungen an `DoneScreen` und `FetchFinished` sind auf die neue Form gezogen.
- `src/Tests/OverviewTodoTests.fs`:
  - Der ING-Eintrag steht in der Reihenfolge der Skizze, mit beiden Details, und fehlt ohne Sperre (Kriterium 3, über `todos`).
  - Die Sperre kommt über `IngSettingsLoaded` in `todoState`.
  - Root-Ziel: Einstellungen und `RevealIngCard`.
  - Stand je Bank: Ablehnung, Übersprungen und gescheiterte Sitzung zählen nicht. Dazu `importLine` mit zwei Banken, einer Bank und keiner.
- `src/Tests/OverviewTests.fs`: Die Meldung mit Problem trägt „Ansehen“, der Klick leert den Platz und schickt `ResultShown`.
- Sweep `scripts/layout-states.mjs` (Kriterium 4), neue Zustände je bei 412 und 1440 px: `abrufen-zwei-banken`, `abrufen-ing-abgelehnt`, `abrufen-nichts-neues-uebersprungen`, `abrufen-problem-leiste` (Leiste am Handy, Toast am PC mit „Ansehen“, kein Toast am Handy) und `uebersicht-ing-gesperrt`. Keine Verletzung. Die Ausnahme in `uebersicht-ing-gesperrt` ist dieselbe wie bei `uebersicht-zu-tun` (Leertext der neuesten Buchungen, Invariante 10, PC). Die Fixtures nutzen erfundene Zahlen und die Test-IBAN `DE000…4711` (Kriterium 5). Die bisherigen Fixtures mit `syncSession` tragen schon `Banks`.

**Vergleich mit der Skizze (Kriterium 1)**
Die Bilder liegen in `docs/ux/banking-import/skizze-ing/ist/`, je bei 412 und 1280 px. Jedes Paar habe ich neben den Skizzen-PNGs angesehen:
- `abrufen-zwei-banken-*` neben `SheetBeide.png`: Untertitel „ING und Comdirect“, gerahmte Karte, „5 neue Buchungen“, der Satz, die Zeilen „ING 3 neu“ und „Comdirect 2 neu“ mit Linie, „Später“/„Jetzt durchgehen“. Passt.
- `abrufen-ing-abgelehnt-*` neben `SheetProblem.png`: „ING · nicht abgerufen“ rot in Mono, darunter der 9942-Satz rot, „Comdirect 2 neu“. Passt.
- `abrufen-nichts-neues-uebersprungen-*`: „Nichts Neues“, „ING 0 neu“, „Comdirect · übersprungen“ grau mit „nicht eingerichtet“, nur „Schließen“. Das entspricht dem Hinweistext in `SheetProblem`.
- `abrufen-problem-leiste-*` neben der Meldung in `SheetProblem.png`: am Handy die Leiste mit „! ING nicht abgerufen“ rot, darunter „2 neue Buchungen“, rechts „Ansehen“. Am PC der Toast „ING nicht abgerufen: 2 neue Buchungen · Ansehen“.
- `uebersicht-ing-gesperrt-*` neben `Uebersicht.png`: „Import: ING vor 2 Std. · Comdirect vor 3 Tagen“, „2 neue Buchungen durchgehen / Import vor 2 Std.“, „ING-Abruf gesperrt / Passwort abgelehnt · in den Einstellungen neu eingeben“ (bricht um), gelber Punkt, Pfeil, danach „Targets anwenden“. Passt.

Abweichungen von der Skizze, je mit Grund:
1. Der Kopf des Ergebnisses ist bei neuen Buchungen grün statt im Akzent (Skizze #28d6df). Styleguide §2 und `sheetMessage`: ein gelungenes Ergebnis ist grün, der Akzent ist für Bedienbares.
2. Die Meldung bei geschlossenem Sheet steht zweizeilig: oben rot „ING nicht abgerufen“ mit „!“, darunter „2 neue Buchungen“. Die Skizze setzt beides in eine Zeile, nur der Teil „· ING nicht abgerufen“ ist rot. Die Leiste (`Feedback`, ADR 0098) hat zwei Zeilen mit einem Ton, eine teilweise rote Zeile kann sie nicht. Eine neue Variante hätte jedes der rund 50 Record-Literale von `Feedback.Message` berührt (Zahl vom Verifier korrigiert). Am PC steht der Toast entsprechend als „ING nicht abgerufen: 2 neue Buchungen“.
3. Eine Sperre der ING (`BankSkipped LoginBlocked`) steht wie eine Ablehnung als „nicht abgerufen“ rot mit dem Satz, nicht grau als „übersprungen“. Der Satz sagt, was Roman tun muss, und ist derselbe wie in der Skizze `SheetProblem`.
4. Teilerfolg (ein ING-Konto gebucht, eines gescheitert): rechts steht die Zahl, darunter der Satz rot. In der Meldung heißt es dann „ING teilweise abgerufen“. Die Skizze kennt den Fall nicht.
5. Der Fehlerzustand (alle Banken gescheitert) zeigt weiter den Satz des Servers ohne Bankzeilen. Die Antwort `Error` von `startSync` trägt keine Sitzung. Der Server nennt bei zwei Banken schon „ING: <Satz> Comdirect: <Satz>“.
6. In „Zu tun“ steht der ING-Eintrag vor den Einträgen „<Kategorie> ist im Minus“. Die Skizze zeigt keine solchen. Nur Zeile 2 dieses Eintrags bricht um, die übrigen kürzen wie heute mit „…“.

[human-eye] Kriterium 6 bleibt für Roman.

**README**
- `banking-import`: **Sync-Sitzung** und **Abrufen** ersetzt. `npm run check:readme-delta -- --bc banking-import --keep "ING: <Satz>" --keep "Comdirect: <Satz>"` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.
  - Grund für `--keep`: Die beiden Sätze stehen weiter richtig in **Invariante ein Lauf, alle Banken** (Zeile 79). Sie beschreiben dort die `Failed`-Meldung des Servers, nicht die Client-Anzeige.
- `ledger`: Das Delta für **Zu tun (Übersicht)** (ING-Eintrag, Stand beider Banken, Kopfzeile je Bank, Ziel Karte ING) liegt in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-kxjj1.delta-ledger.json`. `npm run check:readme-delta -- --bc ledger` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.
- Hand-Änderungen gibt es keine.

**Kann-Sammlung banking-import**
- Die Übersicht liest für die Sperre der ING `getSettings` ein zweites Mal neben dem Lesen der Wurzel beim Start. Ein gemeinsamer Stand würde einen Aufruf sparen.
- `PC_WIDTH` des Sweeps ist 1440. Die Bilder bei 1280 px für den Vergleich habe ich mit einem einmaligen Skript aufgenommen, das danach gelöscht wurde.