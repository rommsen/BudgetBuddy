---
id: banking-import-pf5n2
title: "ING-Abruf mit Buchen je Konto: Sidecar, CAMT, Stichtag, 89 und 365 Tage, ein Anmeldeversuch je Lauf, keine Anmeldung nach Ablehnung"
status: done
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

## Verifier note (iteration 1)

**REASONS:**
- Prüfung 5 (README): Op `replace` Anker „Sperre nach Anmeldeablehnung“ sagt „Eine andere Ablehnung hebt jeder gelungene Verbindungstest auf, ebenso „Abrufen“ von Hand vor dem Aufruf (`runIngFetchWith` mit `Manual`)“. In der README heißt `Manual` „Abrufen“ (Bullets Sync-Sitzung und Abrufen); heute erreicht „Abrufen“ `runIngFetchWith` aber nicht, das kommt mit banking-import-t7adz.
- Gleicher Fehler in Op `replace` Anker „Invariante Ablehnung:“: „… oder ein gelungener Verbindungstest oder „Abrufen“ von Hand eine Ablehnung ohne 9942 aufhebt (`ForgetRejection`)“. In der Produktion heben heute nur ein gelungener Verbindungstest oder neue Zugangsdaten auf.
- Klein, im neuen Bullet **ING-Abruf**: „`IngAccountFailed` (fester Satz)“ stimmt nicht genau; beim Buchungsfehler kommt die Meldung aus `fetchFailureMessage` („Kassenbuch-Schreiben für <n> Buchungen gescheitert: <reason>“), bei einer Ausnahme „Abruf abgebrochen (<Typname>)“ (`src/Server/Ing/IngImport.fs` 271-279).
- Alles andere bestanden: Kriterien 1 bis 11 und 13 mit Tests, `./verify.sh` `VERIFY: PASS` (dotnet 5923, node 361), ledger-Delta und neun Handänderungen richtig formuliert, Fixtures unberührt, altes JSON ohne `kind` lesbar.

**SUGGESTED_FIX:** Nur die zwei README_DELTA-Bodies „Sperre nach Anmeldeablehnung“ und „Invariante Ablehnung:“ so ändern, dass das Aufheben von Hand zum ING-Abruf mit `Manual` gehört, den heute nur Tests und die Sonde rufen, und dass „Abrufen“ das ab banking-import-t7adz tut. „fester Satz“ im Bullet ING-Abruf genau fassen. Kein Code; `VERIFY: PASS` aus Iteration 1 gilt weiter, wenn `git diff --quiet 5d0f28bb HEAD` und `npm run check:readme-delta` Exit 0 haben.

**ITERATION_HINT:** likely-fixable

## Verifier note (iteration 2)

**REASONS:**
- Vorbedingungen erfüllt (Worktree sauber, HEAD 5d0f28bb, `check:readme-delta` Exit 0 für banking-import und ledger mit Handänderungen); die drei Funde aus Iteration 1 sind behoben.
- Prüfung 5 gegen die Regel in CLAUDE.md „README-Deltas“ (jeder Satz beschreibt das Produktionsverhalten; nicht angeschlossener Code mit Task-Id des Anschlusses). Im Server ruft niemand außerhalb von `IngImport.fs` `runIngFetchWith`, `fetchIngWith`, `fetchWindowOf`, `fromStartDate` oder `ingScheme` auf. Ohne Hinweis auf banking-import-t7adz stehen:
  - banking-import **Invariante Stichtag** (ganzer Bullet),
  - banking-import **Invariante Abruffenster ING** (Fenstersatz und Satz zu 3010/3997; der Teil zu `Kind` und `saveIngImportAccounts` stimmt),
  - banking-import **Invariante Ablehnung:** (Satz „Im ING-Abruf setzt eine Ablehnung …“; „nächster Abruf“ im Schlussteil),
  - ledger-Delta **Import-Kandidat** („`FromIng` erzeugt der ING-Abruf über `ingScheme`“),
  - ledger-Handänderung 2 („geschrieben vom ING-Abruf banking-import-pf5n2“).
- Kleiner, im selben Zug: **Sperre nach Anmeldeablehnung** („bis dahin fragen weder Verbindungstest noch **ING-Abruf**“, „im Verbindungstest und im ING-Abruf“ vor dem t7adz-Satz), **Verbindungstest ING** („das auch der **ING-Abruf** nutzt“), **Importschema** (Satz zu `ingScheme`), ledger-Handänderungen 3, 8, 9 (Actor `IngImport` ohne Hinweis).
- Prüfungen 1 bis 4, 6, 6b, 7 bestanden; Code und Tests unverändert, `VERIFY: PASS` aus Iteration 1 gilt.

**SUGGESTED_FIX:** Nur den RESULT-Block ändern. An jeder genannten Stelle ausdrücklich sagen, dass das heute nur Tests und die Live-Sonde aufrufen und „Abrufen“ es erst mit banking-import-t7adz tut. Danach `check:readme-delta` für banking-import und ledger (frische Kopie mit Handänderungen) mit Exit 0.

**ITERATION_HINT:** likely-fixable

## Outcome

Der ING-Abruf mit Buchen je Konto steht in `src/Server/Ing/IngImport.fs`. Den Einstieg bildet vorläufig `runIngFetchWith ports trigger`, angeschlossen wird er an „Abrufen“ und den automatischen Abruf erst mit banking-import-t7adz. `./verify.sh`: VERIFY: PASS (dotnet 5923 grün, 17 opt-in übersprungen, darunter die neue Sonde; node 361 grün).

**Code**
- `src/Server/Ing/IngImport.fs` (in `Server.fsproj` nach `Ing/IngSettings.fs`, vor `Budgeting/…` und `Api.fs`):
  - `windowDaysOf` und `fetchWindowOf`: Girokonto 89 Tage, Extra-Konto 365, bis heute.
  - `fromStartDate`: Stichtag.
  - `ingScheme`: `ImportIdOf` ist die Identität, Memo `MemoFormatting.truncateSplitMemo` ohne `, Ref:`, `ReferenceOf = None`, `FromIng`.
  - `fetchIngWith`: ein Aufruf `/v1/statements`, alle Teile auf einmal durch `readParts` und `bankTransactionsOf`, danach der Stichtag.
  - `runIngFetchWith`: `ImportPorts.Gate` (mit `Manual` warten, mit `Scheduled` überspringen), dahinter `IngLoginGate`. Erst dort werden Einstellungen und Sperre gelesen. Dann Konto für Konto `bookFetched`. Ergebnis `IngFetchRun` / `IngAccountOutcome`.
- `src/Shared/Domain.fs`: `IngAccountKind = IngGiro | IngExtra`, Feld `IngImportAccount.Kind`. Die Fixtures unter `scripts/` haben nur `Accounts: []`, der Client liest das Feld nicht. Deshalb musste keine Fixture geändert werden (`grep` nach `StartDate`/`LoginBlock` in `scripts/` und `src/Client`).
- `src/Server/Validation.fs`: `ingAccountKindOf`. „Extra“ in der Produktbezeichnung heißt Extra-Konto, sonst Girokonto. Gesetzt in `validateIngImportAccounts`, also bei `saveIngImportAccounts`.
- `src/Server/Ing/IngSettings.fs`:
  - `kind` im JSON der Importkonten. Ein alter Wert ohne `kind` bekommt die Art aus der Bezeichnung.
  - `readLoginBlockWith` ist öffentlich.
  - Neu `loginAccessWith`, `loginBlockBehindGateWith`, `recordLoginRejectionWith`, `liftLoginBlockWith`. Der Verbindungstest nutzt dieselben Helfer wie der Abruf.
  - `saveIngCredentialsWith` ruft bei neuen Zugangsdaten `LoginGate.ForgetRejections()`.
- `src/Server/Ing/FintsSidecarClient.fs`:
  - `IngLoginGate` merkt sich Ablehnungen im Speicher (`RememberRejection`, `RememberedRejection`, `ForgetRejection`, `ForgetRejections`). Das ist Romans Entscheidung vom 2026-12-02.
  - Neu `effectiveLoginBlock`: Passwort falsch geht vor.
  - `judgeStatements`/`fetchStatementsWith` liefern jetzt `byte[] list` statt Text. `readParts` liest die Kodierung so aus der XML-Deklaration.
- `src/Server/BankImport.fs`: neu `fetchFailureMessage`.

**Entscheidungen beim Bau** (kein eigenes ADR, alle innerhalb von ADR 0102 und der Task)
- Nach `bank-timeout` fragt der Lauf kein weiteres Konto an, setzt aber keine Sperre. Ob die Anmeldung ankam, ist unklar, und ein zweiter Versuch im selben Lauf wäre bei falschem Passwort der zweite Fehlversuch. Andere Fehler des Dienstes und ein unlesbarer Kontoauszug lassen nur ihr Konto scheitern, das nächste wird gefragt. Ob der automatische Abruf nach einem Timeout pausiert, gehört zu banking-import-t7adz.
- Das Gate merkt sich jede Ablehnung, nicht nur gescheiterte Schreibversuche. Aufgehoben wird sie an denselben Stellen wie die gespeicherte Sperre: bei neuen Zugangsdaten alle, bei gelungenem Verbindungstest und beim ING-Abruf mit `Manual` (heute nur Tests und Sonde, „Abrufen“ erst ab banking-import-t7adz) mit einer Sperre ohne 9942 die des Zugangs.
- Eine unbekannte Produktbezeichnung gilt als Girokonto, weil das kürzere Fenster der sichere Fall ist.
- Memo: Der Verwendungszweck bleibt ohne Trenner aneinandergehängt (wie im Schlüssel). Ob ein Trenner nötig ist, ließ sich ohne echte Daten nicht entscheiden; die Sonde zeigt es nicht, weil sie keine Inhalte ausgibt. Gekürzt wird auf `memoLimit` (300).
- Nur gebuchte Dokumente: Der Dienst gibt nur `booked` zurück (`fints-sidecar/bank.py`, `get_transactions_xml`). Den Vertrag prüft der vorhandene Test `test_pending_documents_are_not_returned` in `fints-sidecar/tests/test_bank.py`. Am Dienst ist nichts geändert.

**Tests** (`src/Tests/IngImportTests.fs`, 26 Fälle; dazu `IngSettingsTests` und `FintsSidecarContractTests` angepasst)
1. „Nur Umsätze ab dem Stichtag werden gebucht, ältere nur gezählt im Log, ohne Inhalt“:
   - `EntryImportedFromIng` und `EntryLinkedToYnab` mit Actor `IngImport`.
   - Ältere ohne Ereignis und ohne Push.
   - Log „2 vor dem Stichtag“ ohne Payee, Memo, IBAN, Kennung oder PIN.
2. „Derselbe Abruf zweimal bucht keine Buchung doppelt“.
3. „Girokonto fragt 89 Tage zurück, Extra-Konto 365, bis heute“: Rumpf der Anfrage, heute 22.11. Dazu rein „Das Fenster ist …“.
4. „Ein Übertrag in YNAB … unsicheres Duplikat warten“ (`EntryHeldAsPossibleDuplicate`, Actor `IngImport`, kein Push) und „Ein Übertrag Girokonto nach Extra-Konto ergibt zwei Buchungen“.
5. „Die Duplikaterkennung jedes Kontos sieht nur die YNAB-Buchungen seines eigenen Zielkontos“.
6. „9942 beim Girokonto“: ein Aufruf, Extra-Konto `IngAccountNotAsked`, Sperre `WrongPassword`, Logzeile mit Code und `/v1/statements`, ohne Kennung, PIN oder IBAN.
7. „Sperre ohne 9942: automatisch kein Aufruf, von Hand wird sie aufgehoben und angefragt“ und „Sperre Passwort falsch: auch von Hand kein Aufruf, die 9942-Meldung“. Dazu „Eine unlesbare Sperre sperrt den Abruf wie Passwort falsch“.
8. „3010 und 3997 neben Daten gelten als gelungener Abruf“ und „Eine 502 des Dienstes …“ („Die ING ist gerade nicht erreichbar.“, keine Sperre). Dazu „Ohne Antwort der ING (bank-timeout) …“.
9. „Ohne YNAB-Abgleich bucht der ING-Abruf nichts“.
10. Netzwächter: `IngImport` steht in `clientModules` (`src/Tests/NetworkCallGuardTests.fs`, Pfad `Ing/IngImport.fs`). Prüfung: `runIngFetchWith` und `fetchIngWith` gehen nicht selbst ins Netz. Die Sonde steht in der Liste „ING-Abruf: Live-Sonde gegen den lokalen FinTS-Dienst (requires .env)“:
    - Läuft nur mit `RUN_INTEGRATION_TESTS` und `ING_PROBE=1`, wobei `ING_PROBE` nur aus der Prozess-Umgebung zählt.
    - Holt zuerst die Kontenliste und bricht bei einer Ablehnung ohne weiteren Versuch ab.
    - Danach ein Lauf mit Fake-`BookImports` und YNAB-Fake; er bucht nichts und gibt nur Zählungen aus.
- Roman (2026-12-02), „Scheitert das Schreiben der Sperre, rufen nächster Abruf und nächster Verbindungstest nicht an, bis neue Zugangsdaten gespeichert sind“:
  - Der Fake zählt nach der Ablehnung 0 weitere Aufrufe, auch nach leerem Speichern.
  - Nach Speichern mit neuer PIN ruft der Abruf wieder an.
- Weitere Fälle:
  - Teile zusammen gelesen: gleiche Umsätze in zwei Teilen ergeben zwei Schlüssel.
  - Anmelde-Gate besetzt.
  - `ImportPorts.Gate` besetzt (automatisch).
  - Ohne Dienst oder Konten kein Aufruf.
  - Schema ohne `Ref:` und mit Kürzung.
  - Kontoart aus der Bezeichnung.
  - Altes JSON ohne `kind`.
  - Rundreise.
  - `IngSettingsTests` „Zwei gültige Konten …“ prüft jetzt `Kind = IngExtra` für „Extra-Konto“.
- Mutationsgegenprobe, lokal angewendet und wieder zurückgedreht. Gegen alle vier gleichzeitig wurden 6 Fälle rot:
  - `RememberRejection` als No-op;
  - `StopRun` nach Ablehnung zu `Continue`;
  - Extra-Fenster 366;
  - `fromStartDate` ohne Filter.

  Die Aussage gilt nur für diese vier Mutanten.

**Kriterium 11: Stellen mit Live-Port**
- In der Produktion schließt noch keine Stelle `runIngFetchWith` an. Es gibt kein `livePorts` in `IngImport`, keinen Endpoint und nichts in `Program.fs`; das kommt mit banking-import-t7adz und braucht dort einen Strukturwächter wie `ingWiringGuardTests`.
- `IngSettings.livePorts` (mit `liveLoginGate`) bleibt unverändert unter `ingWiringGuardTests` in `src/Tests/StructureGuardTests.fs`.
- `FintsSidecarClient.liveEndpoint` und `liveHttp` sind unverändert. Der Netzwächter hält `liveEndpoint` als Netzfunktion fest.
- Die Sonde baut ihren `HttpClient` selbst im Testfall hinter dem Schalter. Das prüft der Netzwächter über die Markierung `new HttpClient()`.

**README (Kriterium 12)**
- banking-import: `README_DELTA` unten. Neu sind **ING-Abruf**, **Invariante Stichtag** und **Invariante Abruffenster ING**. Nachgezogen sind **Invariante Ablehnung:**, **Importschema**, **ING-Einstellungen**, **Verbindungstest ING** und **Sperre nach Anmeldeablehnung**. In „Open questions“ sind **ING** und **Bank-Source-Port** als beantwortet umgeschrieben; ein Delta kann nicht löschen. Wer konsolidiert, kann beide Zeilen ganz streichen. `npm run check:readme-delta -- --bc banking-import` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.
- ledger (anderer BC): Das Delta liegt in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-pf5n2.delta-ledger.json`. Es ersetzt **Import-Kandidat** und **ING-Import (Kassenbuch)** unter `## Ubiquitous language`.
  - **Vor dem Delta von Hand** auf der ledger-README auf main anwenden, jeder Satz genau einmal (Zeilenumbrüche wie im Original):
    1. alt „*ING-Import* (ADR 0102, entsteht erst mit dem ING-Abruf banking-import-pf5n2)“ neu „*ING-Import* (ADR 0102, aus dem ING-Abruf banking-import-pf5n2, in der Produktion erst nach dessen Anschluss an „Abrufen“ in banking-import-t7adz)“
    2. alt „ledger-jebte, geschrieben ab banking-import-pf5n2)“ neu „ledger-jebte, geschrieben vom ING-Abruf banking-import-pf5n2, heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz)“
    3. alt „Actor `ComdirectImport`, `IngImport` (ab banking-import-pf5n2), `QuickAdd`, `Bob` bzw. `UserInBb` (Erneut senden, ledger-cks06;“ neu „Actor `ComdirectImport`, `IngImport` (ING-Abruf banking-import-pf5n2, heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz), `QuickAdd`, `Bob` bzw. `UserInBb` (Erneut senden, ledger-cks06;“
    4. alt „(Comdirect, ab banking-import-pf5n2 auch ING)“ neu „(Comdirect, mit dem ING-Abruf banking-import-pf5n2 auch ING; in der Produktion erst ab banking-import-t7adz)“
    5. alt „(`importActorOf`: `ComdirectImport`, ab banking-import-pf5n2 auch `IngImport`)“ neu „(`importActorOf`: `ComdirectImport` oder `IngImport`, Letzteres heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz)“
    6. alt „Geschrieben wird er erst mit dem ING-Abruf (banking-import-pf5n2), bis dahin kommen ING-Buchungen über den Spiegel (`YnabMirror`);“ neu „Geschrieben wird er vom ING-Abruf (`runIngFetchWith`, banking-import-pf5n2); bis dieser mit banking-import-t7adz an „Abrufen“ angeschlossen ist, kommen ING-Buchungen in der Produktion über den Spiegel (`YnabMirror`);“
    7. alt „Geschrieben erst mit dem ING-Abruf (banking-import-pf5n2), bis dahin kommen ING-Buchungen als `EntryObservedInYnab` über den Spiegel.“ neu „Geschrieben vom ING-Abruf (`runIngFetchWith`, banking-import-pf5n2); bis zu dessen Anschluss an „Abrufen“ (banking-import-t7adz) kommen ING-Buchungen in der Produktion als `EntryObservedInYnab` über den Spiegel.“
    8. alt „Schema-Version 1, Actor `ComdirectImport`, `IngImport` (ab banking-import-pf5n2), `QuickAdd`, `Bob` bzw.“ neu „Schema-Version 1, Actor `ComdirectImport`, `IngImport` (ING-Abruf, heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz), `QuickAdd`, `Bob` bzw.“
    9. alt „(Actor `ComdirectImport`, `IngImport` ab banking-import-pf5n2, `QuickAdd` bzw. `Bob`,“ neu „(Actor `ComdirectImport`, `IngImport` (heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz), `QuickAdd` bzw. `Bob`,“
  - Geprüft auf einer frischen Kopie der ledger-README von main mit den Handänderungen 1 bis 9: `node scripts/readme-delta-check.mjs --bc ledger --delta <Datei>` endet mit Exit 0.
  - Liste „ganz nachlesen“:
    - `## Key commands` BuchungÜbernehmen (`recordImportPush`): passt, nennt nur den Comdirect-Weg.
    - `## Key commands` BuchungÜbernehmen (Comdirect-Import-Push): passt, quellneutral beschrieben, sagt nichts über den ING-Abruf.
    - `## Key events` EntryHeldAsPossibleDuplicate (`importActorOf`): nachgezogen (Handänderungen 4 und 5, beide mit Hinweis auf banking-import-t7adz).
  - Die README-Sätze sagen bewusst, dass der Abruf in der Produktion erst mit banking-import-t7adz läuft. Das ist der Stand des Codes heute.

**Iteration 2** (Verifier-Fund, nur der RESULT-Block; Code und Tests unverändert, `git diff --quiet 5d0f28bb HEAD` endet mit Exit 0, `VERIFY: PASS` aus Iteration 1 gilt):
- **Sperre nach Anmeldeablehnung** und **Invariante Ablehnung:**: Das Aufheben einer Sperre ohne 9942 vor dem Aufruf gehört zum ING-Abruf mit `Manual` (`runIngFetchWith`). Den rufen heute nur Tests und die Live-Sonde; „Abrufen“ und der automatische Abruf erreichen ihn erst mit banking-import-t7adz. In der Produktion heben heute nur ein gelungener Verbindungstest oder neue Zugangsdaten eine Sperre auf.
- **ING-Abruf**: „mit `Manual` wartet er, mit `Scheduled` überspringt er“ statt „von Hand“/„automatisch“. `IngAccountFailed` ist genau beschrieben: Dienst `sidecarErrorText`, Ablehnung `ingLoginRejectedText`, unlesbarer Kontoauszug `describeError`, Buchen `fetchFailureMessage` („Kassenbuch-Schreiben für <n> Buchungen gescheitert: <Grund>“), Ausnahme „Abruf abgebrochen (<Typname>)“.
- Alle übrigen Sätze habe ich darauf geprüft, ob sie etwas als heute in der Produktion geschehend darstellen. Dabei kam ledger-Handänderung 4 dazu, sie nennt jetzt banking-import-t7adz. Das ledger-Delta ist unverändert, die Handänderungen 1 bis 9 sind auf einer frischen Kopie der ledger-README erneut geprüft (Exit 0, „ganz nachlesen“ wie oben). `npm run check:readme-delta -- --bc banking-import` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.

**Iteration 3** (Verifier-Fund, nur der RESULT-Block; Code und Tests unverändert, `git diff --quiet 5d0f28bb HEAD` endet mit Exit 0, `VERIFY: PASS` aus Iteration 1 gilt). Regel aus CLAUDE.md „README-Deltas“: Ich habe jeden Satz beider Deltas und aller neun Handänderungen gefragt, wer ihn heute in der Produktion aufruft. Für den ING-Abruf, `fetchWindowOf`, `fromStartDate`, `ingScheme`, `FromIng` und den Actor `IngImport` lautet die Antwort: niemand, nur Tests und die Live-Sonde.
- **ING-Abruf** und **Invariante Stichtag** beginnen mit „Gilt für den ING-Abruf, den heute nur Tests und die Live-Sonde rufen, in der Produktion ab banking-import-t7adz: …“. Jeder weitere Satz bezieht sich auf „dieser Abruf“.
- Den Zusatz „(heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz)“ tragen:
  - **Invariante Abruffenster ING**, im Fenstersatz; dazu „Für diesen Abruf“ bei 3010/3997;
  - **Invariante Ablehnung:**, im ING-Satz; aus „nächster Abruf“ wird „nächster ING-Abruf (ab banking-import-t7adz)“;
  - **Sperre nach Anmeldeablehnung**, bei ING-Abruf, Sicht und `Manual`/`Scheduled`;
  - **Verbindungstest ING**, beim Gate-Satz;
  - **Importschema**, bei `ingScheme`;
  - ledger **Import-Kandidat**, bei `FromIng` und bei den ING-Fällen von `importActorOf`;
  - ledger **ING-Import (Kassenbuch)**: „Aus diesem Abruf (in der Produktion ab banking-import-t7adz) entsteht“;
  - ledger-Handänderungen 2, 3, 5, 8 und 9.
- Die Handänderungen 1, 4, 6 und 7 nannten banking-import-t7adz schon.
- Im Präsens bleiben die Sätze über Verbindungstest, „Zugangsdaten speichern“, das Gedächtnis des `IngLoginGate` im Verbindungstest, `kind` beim Speichern und Lesen sowie `effectiveLoginBlock` im Verbindungstest. Das läuft heute.
- `npm run check:readme-delta -- --bc banking-import`: Exit 0, auch gegen die README von main, „Ganz nachlesen: keine Einträge“. ledger auf einer frischen Kopie der README von main mit den Handänderungen 1 bis 9: Exit 0, „ganz nachlesen“ siehe oben.

**Hinweise für banking-import-t7adz** (kein Ticket)
- Live-Ziel der ING: `liveImportTargetWith` erwartet einen Settings-Schlüssel. Die ING braucht ein Ziel zur `YnabAccountId` des Importkontos, also eine Variante von `liveImportTargetWith`/`loadYnabTransactionsForImport` mit Konto statt Schlüssel.
- Eine Sitzung bzw. ein Eintrag in `sync_sessions` mit Quelle fehlt noch (ADR 0102 Punkt 7). `IngFetchRun` trägt alles, was dafür nötig ist.

Nachtrag Conductor: Handänderungen 3 und 8 treffen dieselben zwei Stellen der ledger-README (Key events und Ereignisse); dort steht einheitlich „`IngImport` (ING-Abruf banking-import-pf5n2, heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz)“.
