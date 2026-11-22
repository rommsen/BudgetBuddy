---
id: banking-import-kxjj1
title: "Abrufen-Ergebnis, Meldungsplatz, Kopfzeile der Übersicht und „Zu tun“ zeigen beide Banken: Zahlen je Bank, übersprungene Bank, ING-Ablehnung"
status: backlog
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-t7adz]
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
- **Skizze nötig, deshalb backlog.** Offen sind die Form der Kopfzeile („Comdirect · Import vor 2 Std. · ING · Import vor
  2 Std.“ oder nur der ältere Stand), die Bankzeilen im Sheet und der Eintrag in „Zu tun“. Eine Skizze zusammen mit
  banking-import-n4z2a.
