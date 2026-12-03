---
id: banking-import-gjm4f
title: "Farben bei unsicherem Ausgang: „Der Abruf läuft noch“ blau, „Antwort fehlt“ gelb, fremder Abbruch öffnet das Sheet nicht"
status: done
type: bug
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [settings, fetch-sheet, review]
related_adrs: [0071]
related_research: []
prior_art: [banking-import-bf3v9, banking-import-kqj13]
---

## Why
Rückfragen aus dem Review-Lauf nach Welle 1 am 2026-12-03 (review-design, review-frontend zu banking-import-bf3v9). Roman hat
alle drei entschieden (2026-12-03). Styleguide §2: Rot heißt Fehler, Gelb heißt „braucht dich“, Blau heißt Hinweis. Drei
Zustände zeigen heute die falsche Rolle.

## What
- Sheet „Abrufen“, Zustand `FetchStillRunning`: „Der Abruf läuft noch. …“ ist ein Hinweis (blau), kein Aufruf zum Handeln.
- Karten Comdirect und Sync-Einstellungen, und „Bank trennen“: Fehlt die Antwort des Servers
  (`SaveFailure.AnswerMissing`, `ComdirectTanAnswerLost`, verlorene Antwort beim Trennen), ist der Ausgang unsicher. Diese
  Sätze stehen gelb statt rot. Eine Ablehnung des Servers (`Refused`) bleibt rot.
- Sheet „Abrufen“, Nachlesen einer laufenden Sitzung (`RecoveryCause.RunningSession`): verschwindet die Sitzung, weil sie
  auf einem anderen Gerät abgebrochen wurde, und ist das Sheet zu, springt es nicht auf. Der Satz „Der Abruf ist nicht mehr
  offen. Bitte neu abrufen.“ steht beim nächsten Öffnen. Ist das Sheet offen, zeigt es den Satz wie heute.

## Acceptance criteria
- [ ] „Der Abruf läuft noch.“ (`StillRunningScreen`, `src/Client/Components/Fetch/View.fs`) nutzt den blauen DS-Hinweis
      (`ErrorDisplay` mit Ton Info, vorhandener Baustein oder neue Variante mit Zeile in `/styleguide`), Text unverändert.
- [ ] Die Sätze für „Antwort fehlt“ in den Karten Comdirect und Sync-Einstellungen („Antwort auf das Speichern fehlt. …“,
      „Antwort auf „Ich habe bestätigt“ fehlt. …“, „Antwort auf das Speichern fehlt. BB liest den gespeicherten Stand neu.“)
      und die verlorene Antwort bei „Bank trennen“ stehen gelb (DS-Ton Attention, kein rohes Tailwind). Ablehnungen des
      Servers bleiben rot. Die Unterscheidung kommt aus einer reinen Funktion (Doktrin Punkt 1), Test im Client-`update` oder
      auf die Funktion unter .NET: je Fall rot bzw. gelb.
- [ ] Nachlesen einer laufenden Sitzung mit geschlossenem Sheet: endet sie mit „Sitzung verschwunden“, bleibt `IsOpen`
      falsch, und beim nächsten Öffnen steht der Satz. Mit offenem Sheet unverändert. Regressionstest in
      `src/Tests/FetchSheetTests.fs`, vor dem Fix rot (kaputt: Sheet zu, fremder Abbruch → Sheet geht auf; intakt: Sheet
      offen → Fehler sichtbar; intakt: eigene verlorene Antwort `LostAnswer` springt weiter auf).
- [ ] README banking-import: Sätze zu „Der Abruf läuft noch.“ (gelb → blau) und **Invariante verlorene Antwort** nachziehen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Entscheidungen Roman 2026-12-03 (AskUserQuestion im work-Lauf): „läuft noch“ blau, „Antwort fehlt“ gelb (gilt auch für
„Bank trennen“), fremder Abbruch: nicht aufspringen. Eine eigene verlorene Antwort (`RecoveryCause.LostAnswer`) öffnet das
Sheet weiter, weil Roman den Abruf dort selbst gestartet hat.

Fundstellen heute: `src/Client/Components/Fetch/View.fs` (`StillRunningScreen`, `ErrorDisplay.noticeWithLead`),
`src/Client/Components/Fetch/State.fs` (`sessionGoneMessage`, `failed` über `surfaced`),
`src/Client/Components/Settings/View.fs` (`ErrorDisplay.inline'` an mehreren Stellen), `Settings/Types.fs`
(`saveAnswerMissingText`, `tanAnswerLostText`, `autoFetchAnswerMissingText`).

## Outcome

Alle drei Entscheidungen von Roman sind umgesetzt. `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6071 grün, 17 opt-in übersprungen, node 394 grün, dotnet build, npm run build, guard:classes, guard:tokens grün). Expecto hing nicht, kein Neustart nötig.

**„Der Abruf läuft noch.“ blau** (`src/Client/Components/Fetch/View.fs`, `StillRunningScreen`): neuer DS-Baustein `ErrorDisplay.infoWithLead` (Aufbau wie `noticeWithLead`, blaue Fläche `infoBoxClass` wie `hintWithLink`, `Icons.info`, `role="status"`), Text unverändert. `hintWithLink` nutzt jetzt dieselbe Konstante `infoBoxClass`. Kommentare in `Fetch/Types.fs` von gelb auf blau, Testname in `FetchSheetTests.fs` ebenso.

**„Antwort fehlt“ gelb, Ablehnung rot** (`src/Client/Components/Settings/`):
- `SettingsNote` hat einen dritten Fall `Uncertain` (gelb). Reine Funktion `saveFailureNote refused answerMissing failure` in `Types.fs`: `Refused` ergibt `Failed` (rot), `AnswerMissing` ergibt `Uncertain` (gelb). `saveFault` (Zugangsdaten speichern, Einstellungen speichern) und `autoFetchNote` (ersetzt `autoFetchErrorText`, Automatisch abrufen) nutzen sie. `ComdirectTanAnswerLost` setzt `SettingsNote.Uncertain tanAnswerLostText`.
- „Bank trennen“: der Satz bei verlorener Antwort ist jetzt die Konstante `bankDisconnectAnswerMissingText` (Text unverändert). Reine Funktion `bankDisconnectNote model`: dieser Satz gelb, jeder andere Fehler rot. Die View zeigt gelb `ErrorDisplay.notice`, rot weiter `ErrorDisplay.cardCompact`. Die Unterscheidung vergleicht mit der Konstante, weil `BankDisconnect` ein `RemoteData<unit>` mit Text bleibt (so bleiben `canDisconnectBank` und die Sperren unberührt).
- View: neuer DS-Baustein `ErrorDisplay.inlineAttention` (wie `inline'` in `text-attention` mit `Icons.warning`, Muster `Form.missingFieldsHint`). `noteBelow` kennt `Uncertain`; neuer Helfer `problemBelow` für Block Bankverbindung und über „Zugangsdaten speichern“. `faultAt`/`autoFetchErrorAt` liefern weiter nur Rotes, das Feld „Alle“ und das Feld „Transaktionszeitraum“ bekommen bei fehlender Antwort keinen Fehlerrahmen mehr; der gelbe Satz steht darunter (`uncertainAt`).
- `/styleguide` Abschnitt ErrorDisplay zeigt `inlineAttention` und `infoWithLead`; Styleguide §5 Zeile ErrorDisplay nennt beide.
- Tests (`src/Tests/SettingsComdirectLockTests.fs`): je Karte durch das echte `update` „Ablehnung rot, fehlende Antwort gelb“ für Zugangsdaten speichern, Einstellungen speichern, Automatisch abrufen, „Ich habe bestätigt“ und „Bank trennen“ (über `disconnectBankCmd` mit verlorener Antwort). Die bestehenden Tests der fehlenden Antworten erwarten jetzt `Uncertain`, der Ablehnungstest von „Automatisch abrufen“ prüft zusätzlich rot. Gegenprobe: `saveFailureNote` und `bankDisconnectNote` lokal auf `Failed` für den unsicheren Fall gesetzt, 7 der 10 Tests der Liste wurden rot, danach zurückgesetzt. Die Aussage gilt nur für diese zwei Mutanten.

**Fremder Abbruch öffnet das Sheet nicht** (`src/Client/Components/Fetch/State.fs`, `Types.fs`): neue Phase `FetchGoneUnseen`. Verschwindet beim Nachlesen mit `RecoveryCause.RunningSession` die Sitzung und das Sheet ist zu, bleibt `IsOpen` falsch, `Session = Failure sessionGoneMessage`. Das nächste `Opened` zeigt den Satz ohne zu lesen und geht nach `FetchIdle`, erst das übernächste „Abrufen“ liest wieder. Ist das Sheet offen, bleibt es wie bisher (`failed`). `fetchInFlight` zählt die neue Phase nicht als laufend. Eine eigene verlorene Antwort (`LostAnswer`) öffnet weiter.
- Regressionstest `FetchSheetTests.fs` „verschwindet die Sitzung bei geschlossenem Sheet, bleibt es zu und zeigt den Satz beim nächsten Öffnen“ (kaputt-Szenario). Vor dem Fix rot gesehen: geschrieben, gebaut, mit `--filter "Abrufen: eine laufende Sitzung beim Öffnen"` gelaufen, Fehler „springt nicht auf. Actual value was true but had expected it to be false.“; nach dem Fix grün. Intakt: „verschwindet die Sitzung beim Nachlesen, sagt das Sheet, …“ prüft jetzt zusätzlich `IsOpen` (Sheet offen, Fehler sichtbar); „die verlorene Antwort ohne Ergebnis öffnet das Sheet wieder“ (LostAnswer springt auf) blieb unverändert grün.

README_DELTA: ersetzt „Invariante verlorene Antwort:“ (Abschnitt Aggregates). Geprüft mit `npm run check:readme-delta -- --bc banking-import --delta <datei>`: Exit 0, Prüfung 7 ohne Treffer, kein `--keep`, „Ganz nachlesen: keine Einträge“. Kein anderer README-Satz nannte „Der Abruf läuft noch.“ oder den gelben Ton.

Für die Kann-Sammlung banking-import (kein eigenes Ticket): Scheitert das Nachlesen einer laufenden Sitzung (`runningSessionReadFailedMessage`) bei geschlossenem Sheet, springt das Sheet weiter auf; die Task nannte nur den Fall „Sitzung verschwunden“. `bankDisconnectNote` erkennt die fehlende Antwort am Satz; ein eigener Fehlertyp für `BankDisconnect` wäre sauberer.