---
id: banking-import-kxjj1
title: "Abrufen-Ergebnis, Meldungsplatz, Kopfzeile der Übersicht und „Zu tun“ zeigen beide Banken: Zahlen je Bank, übersprungene Bank, ING-Ablehnung"
status: backlog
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
