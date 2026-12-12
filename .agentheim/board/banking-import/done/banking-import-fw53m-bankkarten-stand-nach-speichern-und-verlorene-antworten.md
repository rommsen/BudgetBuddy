---
id: banking-import-fw53m
title: "Karten Comdirect und ING: Stand nach dem Speichern nachlesen, verlorene Antworten gelb statt rot"
status: done
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [bestandsreview, einstellungen, comdirect, ing, client, server, handy, pc]
related_adrs: ["0071", "0102", "0098"]
related_research: []
prior_art: [banking-import-bf3v9, banking-import-gjm4f, banking-import-n4z2a]
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G2 (`.agentheim/knowledge/reviews/2026-12-12-banking-import.md`).
Nach „Zugangsdaten speichern“ trennt der Server die Comdirect-Verbindung (`src/Server/Api.fs:216`), die Karte zeigt aber
weiter „Verbunden · Nächster Sync ohne TAN“, bis die Seite wieder in den Vordergrund kommt. Nach einem Abruf auf der
Seite Einstellungen fehlt dort eine im Sheet gestartete oder bestätigte TAN. Geht eine Antwort des Servers verloren,
stehen vier Wege rot mit technischem Text, obwohl die Aktion gelungen sein kann (README banking-import, **Invariante
verlorene Antwort**: gelb `SettingsNote.Uncertain`). Und ein gescheitertes „Ich habe bestätigt“ heißt immer
„Comdirect-Zugangsdaten ungültig“, auch bei einem Netzfehler.

## What
**Stand nachlesen**
- `ComdirectCredentialsSaved (_, Ok _)` (`Settings/State.fs:516`) schickt `LoadBankStatus` mit, wie Test, TAN und Trennen.
- Root (`src/Client/State.fs`, `fetchExternalCmd`): Steht die Seite auf Einstellungen, schicken `FetchFinished` und das
  Ende mit offener TAN (`TanRequired` aus dem Sheet „Abrufen“) zusätzlich `SettingsMsg LoadBankStatus`. Auf anderen
  Seiten passiert nichts Neues. Gibt es für die offene TAN heute keine Root-Nachricht, wird sie als `ExternalMsg` des
  Sheets ergänzt.

**Verlorene Antworten gelb (Entscheidung Roman, 2026-12-12: Sätze wie unten)**
- `testComdirectConnection` ohne Antwort (`State.fs:734`): eigene Nachricht wie `ComdirectTanAnswerLost`, gelb im Block
  Bankverbindung „Antwort auf „Verbindung testen“ fehlt. Eine Push-TAN kann trotzdem unterwegs sein, BB liest den
  Stand neu.“, dann `LoadBankStatus` (wie heute).
- `testIngConnection` ohne Antwort (`State.fs:324`): gelb am Platz des Testergebnisses (`IngTestBlock`) „Antwort auf
  „Verbindung testen“ fehlt. Die ING kann den Anmeldeversuch trotzdem erhalten haben, BB liest den Stand neu.“, dann
  `reloadIngCmd`, damit eine Sperre aus diesem Versuch sichtbar wird. BB wiederholt den Test nicht von selbst (README,
  **Verbindungstest ING**).
- `saveIngCredentials` und `saveIngImportAccounts` ohne Antwort (`State.fs:290`, `:358`): `SaveFailure.AnswerMissing`
  wie bei Comdirect, gelb `saveAnswerMissingText` am offenen Formular; Formular und Eingaben bleiben. Eine Ablehnung
  des Servers bleibt rot wie heute.
- Dafür gehen die drei ING-Aufrufe über `SettingsPorts` (heute rufen sie `Api.settings` direkt), damit `update` unter
  .NET testbar ist.
- `bankDisconnectNote` (`Settings/Types.fs:548`) erkennt die fehlende Antwort heute am Textvergleich; `BankDisconnect`
  bekommt einen eigenen Fall für die fehlende Antwort wie `LeaveFailure.AnswerMissing`. Die Zeile dazu in der
  Kann-Sammlung banking-import-asr13 wird beim Integrieren gestrichen.

**Späte Antwort auf „Zugangsdaten speichern“ (ING)**
- `IngCredentialsSaved` trägt die gesendeten `IngCredentials` (Vorbild `ComdirectCredentialsSaved of ComdirectSettings
  * …`). „PIN eingegeben“ kommt aus dem Gesendeten; ein Feld wird nur geleert, wenn es noch den gesendeten Wert hat.

**TAN-Fehler auf dem Server (Entscheidung Roman, 2026-12-12: drei Fälle)**
- `confirmComdirectTan` (`src/Server/Api.fs:2211`) wird eine `*With`-Funktion neben `testComdirectConnectionWith`
  (Port für `ComdirectAuthSession.confirmTan`), der Endpoint ein Einzeiler.
  - `InvalidCredentials`, `AuthenticationFailed` → `ComdirectCredentialsInvalid` wie heute.
  - `TanRejected`, `TanChallengeExpired` → eigener Fehler mit „Die TAN wurde abgelehnt oder ist abgelaufen. Teste die
    Verbindung neu.“ (neuer Fall in `SettingsError` oder `ComdirectConnectionTestFailed` mit diesem festen Satz; der
    Worker wählt, die Seite zeigt den Satz).
  - `NetworkError`, `SessionExpired`, `InvalidResponse` → `ComdirectConnectionTestFailed` mit dem Satz der Bank
    (`BankPort.comdirectErrorToString`). Die deutschen Sätze dafür kommen mit banking-import-zm271; diese Task ändert
    nur die Zuordnung.

## Acceptance criteria
- [ ] Kaputt (Client-`update` unter .NET): GIVEN Karte Comdirect mit Stand „Verbunden“, WHEN „Zugangsdaten speichern“
      mit `Ok` antwortet, THEN geht ein `LoadBankStatus` hinaus (Port-Zähler). Rot vor dem Fix.
- [ ] GIVEN Seite Einstellungen, WHEN das Sheet „Abrufen“ mit Ergebnis oder mit offener TAN endet, THEN schickt der
      Root `LoadBankStatus` an die Einstellungen; GIVEN eine andere Seite, THEN nicht (Test über `fetchExternalCmd`).
- [ ] GIVEN die Antwort auf `testComdirectConnection` fehlt, THEN steht im Block Bankverbindung gelb der Satz für
      Comdirect oben und ein `LoadBankStatus` geht hinaus; GIVEN der Server lehnt ab, THEN rot wie heute.
- [ ] GIVEN die Antwort auf `testIngConnection` fehlt, THEN steht am Testergebnis gelb der Satz für die ING, die
      ING-Sicht wird neu gelesen, es gibt keinen zweiten Testaufruf.
- [ ] GIVEN die Antwort auf `saveIngCredentials` bzw. `saveIngImportAccounts` fehlt, THEN steht gelb
      `saveAnswerMissingText`, Formular und Eingaben bleiben; GIVEN eine Ablehnung, THEN rot wie heute.
- [ ] GIVEN eine fehlende Antwort auf „Trennen“, THEN gelb `bankDisconnectAnswerMissingText` wie heute, ohne
      Textvergleich in `bankDisconnectNote` (der neue Fall ist im Typ, nicht im Text).
- [ ] GIVEN „Zugangsdaten speichern“ (ING) läuft und in die Kennung wird weitergetippt, WHEN `Ok` kommt, THEN bleibt das
      Getippte stehen; ein unverändertes Feld wird geleert. Eine PIN, die nur nach dem Senden getippt wurde, hebt keine
      Sperre auf.
- [ ] Server (`confirmComdirectTanWith` mit Fake-Port): je Comdirect-Fehlerfall das erwartete `SettingsError` nach den
      drei Gruppen oben (Aufzählung aller sieben Fälle); ein Netzfehler ergibt nicht „ungültig“. Der Endpoint in
      `Api.fs` schließt den Live-Port an (Aufruf-Test oder Strukturwächter mit Gegenbeweis, test-doctrine.md Punkt 3).
- [ ] Ein neuer Fall in `SettingsError` ist in den Playwright-Fixtures unter `scripts/*.test.mjs` nachgezogen, wo sie
      darauf antworten (CLAUDE.md, Laufzeitfalle Fable.Remoting).
- [ ] README banking-import: **Invariante verlorene Antwort** nennt die neuen Wege, die Karte Comdirect das Nachlesen
      nach dem Speichern und nach einem Abruf; `npm run check:readme-delta` endet mit Exit 0.
- [ ] Route `/settings`, Handy 412 px und PC: nach „Zugangsdaten speichern“ (Comdirect) zeigt die Karte sofort „Nicht
      verbunden“. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-12. Quelle: Bestandsreview `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`, G2.
- Keine Skizze: die Task ändert keine Gestalt, nur Zustand und Texte in vorhandenen Bausteinen
  (`SettingsNote.Uncertain` gelb, `SettingsNote.Failed` rot, Styleguide §2: Gelb heißt unsicher oder braucht dich).
  Die Sätze folgen der Form der vorhandenen „Antwort … fehlt“-Sätze (`tanAnswerLostText`,
  `bankDisconnectAnswerMissingText`).
- Zustandsregeln über mehrere Nachrichten (Speichern läuft, Tippen, Antwort) als Aufzählung durch das echte `update`
  testen (test-doctrine.md Punkt 20), Vorbild `SettingsIngCardTests.fs:385`.
- Berührt banking-import-zm271 (englische Comdirect-Sätze): diese Task ordnet die Fehler zu, zm271 übersetzt die Sätze.
  Keine Abhängigkeit, beide gehen in beliebiger Reihenfolge; wer zweit kommt, zieht Tests mit Satzvergleich nach.
- Prüfliste nach dem Bau: Punkt (a) für die Karte Comdirect nach dem Speichern.

## Outcome

Gebaut wie beschrieben, `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7202 grün, node 465 grün), `npm run test:sweeps` grün (57 von 57), `npm run check:readme-delta -- --bc banking-import --delta <datei>` Exit 0 („Ganz nachlesen: keine Einträge“, keine Handänderungen).

**Stand nachlesen**
- `ComdirectCredentialsSaved (_, Ok _)` schickt zusätzlich `LoadBankStatus` (`src/Client/Components/Settings/State.fs`). Der Test „Kaputt: nach gelungenem „Zugangsdaten speichern“ …“ (`src/Tests/SettingsComdirectLockTests.fs`) war vor dem Fix rot (geprüft durch Rücknahme der einen Zeile).
- Neue Root-Nachricht des Sheets `Fetch.Types.TanPending`: `SyncStarted (Ok (TanRequired _))` meldet sie statt `NoOp`. `fetchExternalCmd` (`src/Client/State.fs`) schickt bei `FetchFinished` und `TanPending` ein `SettingsMsg LoadBankStatus`, nur wenn `CurrentPage = Settings` (`settingsBankStatusCmd`). Test in `src/Tests/OverviewTests.fs`, Anpassung in `FetchSheetTests.fs`.

**Verlorene Antworten gelb**
- `testComdirectConnection` ohne Antwort: neue Nachricht `ComdirectTestAnswerLost`, gelb `comdirectTestAnswerLostText` im Block Bankverbindung, dann `LoadBankStatus`; eine Ablehnung bleibt rot.
- `testIngConnection` ohne Antwort: neue Nachricht `IngTestAnswerLost`, gelb `ingTestAnswerLostText` an `IngTestBlock` (View zeigt dort jetzt rot oder gelb über `problemBelow`), danach liest `reloadIngCmd ports` die ING-Sicht über `ports.GetSettings`; kein zweiter Test.
- `saveIngCredentials` und `saveIngImportAccounts` laufen über `saveCmd` und tragen `Result<unit, SaveFailure>`; `AnswerMissing` setzt gelb `saveAnswerMissingText` an `FormField IngSection` (in beiden ING-Formularen über dem Knopf gezeigt), Formular, Eingaben und Kontenliste bleiben. `Refused` bleibt rot wie bisher.
- Die drei ING-Aufrufe gehen über neue Felder in `SettingsPorts` (`SaveIngCredentials`, `TestIngConnection`, `SaveIngImportAccounts`).
- `BankDisconnect` ist jetzt `BankDisconnectState` (`DisconnectReady of DisconnectFailure option | DisconnectRunning`, Muster `LeaveYnabState`); eine verlorene Antwort ist `BankDisconnectAnswerLost` und landet als `DisconnectFailure.AnswerMissing`. `bankDisconnectNote` vergleicht keinen Text mehr. **Für den Conductor:** die Zeile zum Textvergleich in `bankDisconnectNote` in der Kann-Sammlung banking-import-asr13 beim Integrieren streichen.

**Späte Antwort ING**
- `IngCredentialsSaved of IngCredentials * Result<unit, SaveFailure>`: „PIN eingegeben“ kommt aus dem Gesendeten, ein Feld wird nur geleert, wenn es noch den gesendeten Wert hat (`clearIfSent`). Aufzählung aller acht Fälle (PIN gesendet ja/nein mal kein, ein oder beide Felder nachgetippt) durch das echte `update` in `SettingsIngCardTests.fs`.

**TAN-Fehler auf dem Server**
- `confirmComdirectTanWith` in `src/Server/Api.fs` (Port für `ComdirectAuthSession.confirmTan`), Endpoint ist ein Einzeiler. `InvalidCredentials`/`AuthenticationFailed` → `ComdirectCredentialsInvalid`; `TanRejected`/`TanChallengeExpired` → neuer Fall `SettingsError.ComdirectTanRejected` (Client zeigt allein „Die TAN wurde abgelehnt oder ist abgelaufen. Teste die Verbindung neu.“, `comdirectTanRejectedText`); `NetworkError`/`SessionExpired`/`InvalidResponse` → `ComdirectConnectionTestFailed` mit `comdirectErrorToString`. Aufzählung aller sieben Fälle in `BankConnectionTests.fs` (`confirmComdirectTanTests`), Anschluss per Strukturwächter in `StructureGuardTests.fs` (`apiWirings`) mit zwei Gegenbeweisen (leere Bestätigung, Zusatz dahinter).
- Gewählt wurde der neue Fall in `SettingsError` statt eines festen Satzes in `ComdirectConnectionTestFailed`, damit die Seite den Satz ohne den Vorsatz „Verbindungstest gescheitert:“ zeigt. Kein Playwright-Fixture unter `scripts/*.test.mjs` antwortet auf `confirmComdirectTan` oder einen `SettingsError`, darum war dort nichts nachzuziehen (per grep geprüft).

**Nicht maschinell geprüft:** die Sichtprüfung [human-eye] (Route `/settings`, Handy 412 px und PC: nach „Zugangsdaten speichern“ zeigt die Comdirect-Karte sofort „Nicht verbunden“) steht noch aus und gehört als Prüflisten-Punkt (a) dazu. Die gelben Sätze an `IngTestBlock` und in den ING-Formularen sind nur am `update` getestet; einen Browser-Test für diese Stellen gibt es nicht.
