---
id: banking-import-pf5n2
title: "ING-Abruf mit Buchen je Konto: Sidecar, CAMT, Stichtag, 89 und 365 Tage, ein Anmeldeversuch je Lauf, keine Anmeldung nach Ablehnung"
status: doing
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-qtta4, banking-import-pg8ba, ledger-jebte, banking-import-jjwms]
blocks: [banking-import-t7adz, banking-import-qyasr]
tags: [fints, ing, money, server]
related_adrs: [0102, 0093, 0071, 0021]
related_research: [ing-fints-anbindung-2026-11-06]
prior_art: [banking-import-d0fey, banking-import-pknvp]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). Hier kommen die Bausteine zusammen: der ING-Adapter holt je eingerichtetem
Konto die Umsätze über den Sidecar, liest sie als CAMT, bildet die Schlüssel und bucht sie über denselben Weg wie
Comdirect ins Kassenbuch und nach YNAB. Roman (2026-11-22): Stichtag je Konto, ältere Umsätze holt BB, bucht sie aber
nicht. Keine Probezeit: YNABs ING-Verbindung wird getrennt, sobald BB abruft. Überträge wie bei Comdirect
(banking-import-pknvp).

## What
- `src/Server/Ing/IngImport.fs` (nach `BankImport.fs`, vor `Api.fs`): `fetchIngWith ports (account: IngImportAccount)`
  baut den Abruf für `bookFetched` (aus banking-import-qtta4):
  - Fenster: Girokonto höchstens 89 Tage, Extra-Konto höchstens 365 (ADR 0102 Punkt 7), unabhängig von `DaysToFetch`.
    Welches Konto welches ist, steht in der Produktbezeichnung der Kontenliste; gespeichert wird es mit dem Konto
    (`IngImportAccount` bekommt dafür `Kind: IngGiro | IngExtra`, festgelegt bei `saveIngImportAccounts`).
  - CAMT lesen (`Camt052`), Schlüssel bilden (`IngImportKey`), dann den Stichtag anwenden: ein Umsatz mit Buchungstag vor dem
    Stichtag wird nicht gebucht, nicht gehalten und nicht gezählt, nur eine Log-Zeile „<n> vor dem Stichtag“.
  - Schema `ImportScheme` für die ING: `ImportIdOf` ist die Identität (die `TransactionId` ist schon der Schlüssel),
    `MemoOf` ohne `, Ref:`, `OriginOf = FromIng`. Ziel: das YNAB-Konto des Kontos mit seinem Kassenbuch-Konto.
- Je Konto ein `/v1/statements`-Aufruf, also ein Anmeldeversuch. Lehnt die ING beim ersten Konto ab, ruft BB das zweite im
  selben Lauf nicht mehr an. Die Ablehnung setzt `ing_login_block` (aus banking-import-jjwms).
- Eine bestehende Sperre: ohne Handlung von Roman kein Aufruf. Bei `LoginRefused` hebt „Abrufen“ von Hand die Sperre vor dem
  Aufruf auf; bei `WrongPassword` nur „Zugangsdaten speichern“ (Roman, 2026-11-22, wie in banking-import-jjwms).
- Ein Abruf für die ING läuft unter `ImportPorts.Gate` wie Comdirect.
- Vorläufiger Einstieg bis banking-import-t7adz: eine interne Funktion `runIngFetchWith` (ein Lauf über beide Konten,
  Ergebnis `FetchCounts` je Konto), noch ohne Anschluss an „Abrufen“ und den automatischen Abruf. Sie wird von Tests und
  der Live-Sonde benutzt.
- Live-Sonde `ING_PROBE` (hinter `RUN_INTEGRATION_TESTS`, Liste „(requires .env)“): ein Abruf mit `ING_FINTS_USER` und
  `ING_FINTS_PIN` aus `.env` gegen den lokalen Sidecar, bucht nichts (Fake-Ports für Kassenbuch und YNAB), meldet nur
  Zählungen. Nie mit falschem Passwort (Test-Doktrin Punkt 12).

## Acceptance criteria
- [ ] 1. GIVEN Girokonto mit Stichtag 01.12. und ein Fake-Sidecar mit Umsätzen vom 20.11. bis 05.12. WHEN der Abruf läuft
      THEN werden nur die Umsätze ab 01.12. gebucht (Kassenbuch zuerst, dann Push, Ereignis `EntryImportedFromIng`), die
      älteren erzeugen kein Ereignis, keinen Push und keine Zahl; das Log nennt ihre Anzahl ohne Inhalt.
- [ ] 2. GIVEN derselbe Abruf zweimal WHEN der zweite läuft THEN entsteht keine Buchung doppelt (Abgleich über `knownImports`).
- [ ] 3. Fenster: GIVEN heute ist der 22.11. WHEN Girokonto und Extra-Konto abgerufen werden THEN fragt BB den Sidecar mit
      von = heute minus 89 Tage bzw. minus 365 Tage, bis = heute (Fake prüft die Anfrage).
- [ ] 4. Überträge wie banking-import-pknvp: GIVEN in YNAB auf dem Zielkonto ein Übertrag mit gleichem Betrag am Tag ±1
      WHEN die ING-Buchung kommt THEN wartet sie als unsicheres Duplikat (`EntryHeldAsPossibleDuplicate`, Actor `IngImport`).
      GIVEN ein Übertrag Girokonto nach Extra-Konto THEN entstehen zwei Buchungen, je eine auf jedem Konto.
- [ ] 5. Zwei Ziele: die Duplikaterkennung des Girokontos sieht nur YNAB-Buchungen des Giro-Zielkontos, die des Extra-Kontos
      nur die des Extra-Zielkontos.
- [ ] 6. GIVEN die ING lehnt beim Girokonto mit 9942 ab WHEN der Lauf weitergeht THEN wird das Extra-Konto nicht angefragt
      (Fake zählt einen Aufruf), `ing_login_block` steht mit `WrongPassword`, und das Server-Log hat eine Zeile mit dem Code
      ohne Kennung, PIN, IBAN.
- [ ] 7. GIVEN eine Sperre `LoginRefused` WHEN der Lauf ohne Handlung von Roman startet (automatisch) THEN kein Aufruf.
      WHEN er von Hand startet THEN wird die Sperre aufgehoben und angefragt. GIVEN eine Sperre `WrongPassword` WHEN er von
      Hand startet THEN kein Aufruf und die 9942-Meldung.
- [ ] 8. GIVEN 3010 und 3997 neben Daten THEN gilt der Abruf als gelungen. GIVEN 502 des Sidecars THEN endet der Abruf des
      Kontos gescheitert mit „Die ING ist gerade nicht erreichbar.“, ohne Sperre.
- [ ] 9. GIVEN YNAB nicht erreichbar THEN bucht der ING-Abruf nichts (Invariante YNAB-Abgleich gilt auch hier).
- [ ] 10. `IngImport` steht in `clientModules` des Netzwächters; die Sonde läuft nur hinter `RUN_INTEGRATION_TESTS` und
      `ING_PROBE` und steht in einer Liste „(requires .env)“.
- [ ] 11. Jede Stelle, die den Live-Port anschließt, steht im Outcome mit Beleg (Test-Doktrin Punkt 3).
- [ ] 12. README `banking-import`: Begriff **ING-Abruf**, Invarianten **Stichtag**, **Abruffenster ING**, **Ablehnung**
      (Wortlaut aus dem gebauten Verhalten), Abschnitt „Open questions“ ohne die beantwortete Frage zur ING; geprüft mit
      `npm run check:readme-delta`.
- [ ] 13. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Shared ändert sich hier nur, wenn `IngImportAccount.Kind` dazukommt; dann Fixtures mitziehen (Kriterium aus
  banking-import-jjwms gilt sinngemäß). Der Worker darf `Kind` auch schon in banking-import-jjwms anlegen.
- Das Netz „Bei der ING geändert?“ ist banking-import-qyasr, der Anschluss an „Abrufen“ und den automatischen Abruf ist
  banking-import-t7adz. Beide sollten mit dieser Task zusammen ausgeliefert werden: ohne t7adz ruft BB die ING nur in Tests
  und in der Sonde ab.
- `FutureDated` kommt bei der ING praktisch nicht vor (nur gebuchte Umsätze), bleibt aber gültig.
- Hinweise aus dem Review-Lauf zu banking-import-pg8ba (2026-12-02), Code in `src/Server/Ing/Camt052.fs` und
  `src/Server/Ing/IngImportKey.fs`:
  - Nur die Dokumente der gebuchten Umsätze gehen an `readParts`. Jeder Eintrag mit einem Status ungleich `BOOK` macht
    den ganzen Abruf zum Fehler; reicht der Sidecar vorgemerkte Teile durch, scheitert der Abruf fast täglich. Dazu ein
    Test am Vertrag des Sidecars.
  - Alle Teile eines Abrufs eines Kontos gehen auf einmal durch `readParts`, dann `bankTransactionsOf`. Die laufende
    Nummer je Teil oder je Tag zu verteilen verschiebt Schlüssel.
  - Im `ImportScheme` der ING: `ImportIdOf = fun (TransactionId k) -> k` (die Id ist schon `ING:` mit 32 Zeichen),
    `ReferenceOf = fun _ -> None` (`Reference` ist leer), `OriginOf` mit `FromIng` (ledger-jebte).
  - Memo: `RemittanceInfo` hängt die `Ustrd` ohne Trenner aneinander (für die Zeile `v1` fest). Das Memo an YNAB gehört
    nicht zum Schlüssel: an echten Daten entscheiden, ob `MemoOf` einen Trenner braucht, und die YNAB-Grenze für die
    Memo-Länge im Schema selbst einhalten (bei Comdirect macht das `buildMemoWithReference`).
- Hinweise aus dem Review-Lauf zu banking-import-jjwms (2026-12-02):
  - Der Abruf nutzt dasselbe Gate wie der Verbindungstest (`FintsSidecarClient.IngLoginGate`, `liveLoginGate`, je Kennung
    höchstens ein Anmeldeversuch) und prüft die Sperre (`IngSettings.readLoginBlockWith`, unlesbar heißt gesperrt) hinter
    dem Gate.
  - Offen: Scheitert das Schreiben der Sperre nach einer Ablehnung (DB gesperrt oder voll), gibt es danach keine Sperre,
    und der nächste Versuch sendet dasselbe Passwort. Entschieden (Roman, 2026-12-02): `IngLoginGate` merkt sich abgelehnte Zugänge zusätzlich
    im Speicher, bis neue Zugangsdaten gespeichert sind; gilt für Verbindungstest und Abruf. Kriterium: scheitert das
    Schreiben der Sperre, ruft der nächste Abruf und der nächste Verbindungstest die ING nicht an (Fake zählt 0), bis
    „Zugangsdaten speichern“ mit neuen Daten läuft.
