---
id: banking-import-zm271
title: "Ergebnis von „Abrufen“: kein „Nichts Neues“ bei nicht abgerufener Bank, einheitliche Wörter und feste deutsche Sätze"
status: done
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [bestandsreview, abrufen, rueckmeldung, comdirect, ing, client, server, handy, pc]
related_adrs: ["0071", "0087", "0093", "0102"]
related_research: []
prior_art: [banking-import-kxjj1, banking-import-t7adz, banking-import-m7b3z]
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G4 (`.agentheim/knowledge/reviews/2026-12-12-banking-import.md`).
Bei 0 neuen Buchungen steht im Ergebnis von „Abrufen“ „Nichts Neues“ und „Seit dem letzten Abruf gibt es keine neuen
Umsätze.“, auch wenn eine Bank gar nicht abgerufen wurde (`Fetch/Types.fs:253`, `:266`; Styleguide §8 „Direkt &
ehrlich“). Das unsichere Duplikat heißt an vier Stellen vier Wörter (§8 Konsistente Begriffe). Comdirect-Fehler gehen als
englische Sätze an Sitzung, Sheet und Einstellungen (standards/backend/overview.md: konkrete Meldungen auf Deutsch), und
ein gescheitertes Kassenbuch-Schreiben gibt `ex.Message` nach außen (README banking-import, **Invariante Fehlertexte**).
Scheitert der ganze Abruf, bietet das Sheet nur „Schließen“ (§7.13).

## What
**Kopf und Satz des Ergebnisses (Entscheidung Roman, 2026-12-12)**
- `resultTitle` und `resultSentence` bekommen die Banken des Laufs (`SyncSession.Banks`) mit.
- Ohne Bank mit Problem bleibt alles wie heute.
- Hat eine Bank ein Problem (`BankLineFailed`) und es gibt 0 neue Buchungen: Kopf „Nichts Neues“, der Satz nennt nur die
  gelaufenen Banken: „Von Comdirect gibt es keine neuen Umsätze.“, bei zwei gelaufenen „Von ING und Comdirect gibt es
  keine neuen Umsätze.“ Ein Satz zu Umsätzen mit Datum in der Zukunft geht weiter vor.
- Lief keine Bank (alle `BankLineFailed` oder übersprungen): Kopf „Nichts abgerufen“, kein Satz; die Zeilen je Bank
  darunter nennen die Gründe wie heute.
- Die kurze Meldung bei geschlossenem Sheet (`resultMessage`, „ING nicht abgerufen · …“) ändert sich nicht; den Satz der
  Bank dort regelt banking-import-h6m2w.

**Sperre der ING im Ergebnis (Entscheidung Roman, 2026-12-12)**
- Bleibt rot „nicht abgerufen“. `standards/frontend/styleguide.md` §2 bekommt eine Zeile: im Ergebnis eines Laufs ist
  „nicht abgerufen“ ein Fehlschlag dieses Laufs (rot), die Karte ING zeigt den dauerhaften Zustand „Gesperrt“ (gelb,
  braucht dich). Kein neuer DS-Ton.

**Ein Wort für das unsichere Duplikat (Entscheidung Roman, 2026-12-12)**
- Kurzform „doppelt?“ in der Zeile (`rowPossibleDuplicateText`, bleibt).
- Sonst überall „Vielleicht doppelt“: Detail (`possibleDuplicateNoticeBadge`, heute „Vielleicht doppelt.“, ohne Punkt
  wie die Plakette sonst), Karte im Durchgehen (`reviewDuplicateMetaText` „Vielleicht doppelt · noch nicht in YNAB“,
  ohne YNAB-Ziel „Vielleicht doppelt“; heute „Möglicherweise doppelt …“, ledger-Texte aus banking-import-m7b3z),
  Kommentar in `DesignSystem/ReviewCard.fs:75`, Styleguide-Seite (`Styleguide/View.fs:3568`).
- Im Abruf-Satz: „1 vielleicht doppelt, wartet auf dich“ bzw. „<n> vielleicht doppelt, warten auf dich“, mit YNAB-Ziel
  weiter mit „… und geht/gehen erst danach nach YNAB“.

**„Erneut abrufen“ im Fehlerzustand (Entscheidung Roman, 2026-12-12)**
- `ErrorScreen` zeigt „Erneut abrufen“ als Hauptaktion (gefüllt) und „Schließen“ als `Button.Outline`. „Erneut abrufen“
  startet einen neuen Lauf wie „Abrufen“ (Sitzung lesen, starten nur ohne laufende). Verlangt der neue Lauf eine TAN,
  zeigt das Sheet den TAN-Schritt wie sonst. Hängt der Fehler selbst an einer TAN und lässt sich das an der Sitzung
  erkennen, steht nur „Schließen“ (Entscheidung Roman); lässt es sich nicht sicher erkennen, steht der Knopf immer da,
  weil ein neuer Lauf dann ohnehin zur TAN führt (Grund im OUTCOME nennen).

**Feste deutsche Sätze für Comdirect-Fehler**
- `BankPort.knownComdirectCodeMessage` und `comdirectErrorToString` (`src/Server/BankPort.fs:43` bis `64`) liefern feste
  deutsche Sätze; Form wie der vorhandene 429-Satz (was passiert ist, was zu tun ist). Ebenso „Only Push-TAN
  (P_TAN_PUSH) is supported“ und „Missing %s header“ (`ComdirectClient.fs:450`, `453`), „No challenge received“ und „No
  active session“ (`ComdirectAuthSession.fs:191`, `223`). Status und Code bleiben nur im Log (`bankErrorLogDetail`),
  sichere Codes (`isSafeErrorCode`) dürfen im Satz stehen wie heute.
- `syncErrorToString` und `combineErrors` (`src/Server/Api.fs:37`, `41`) haben keinen Aufrufer und werden gelöscht. Die
  Zeilen dazu in der Kann-Sammlung banking-import-asr13 (englische Comdirect-Texte, `syncErrorToString`) werden beim
  Integrieren gestrichen.

**Kassenbuch-Schreiben ohne Ausnahmetext**
- `BankImport.describeFailure` (`src/Server/BankImport.fs:670`) gibt bei `BookingFailed` nur Anzahl und „Grund im
  Server-Log.“ nach außen, wie `IngImport.ingAccountFailureText`; der Grund geht ins Log. Danach ist der Sonderfall in
  `ingAccountFailureText` überflüssig und fällt weg, wenn beide denselben Satz bilden.

**Sprache „Abruf“**
- `BankConnectionBadge`: „Nächster Abruf ohne TAN“ und „Nächster Abruf braucht eine TAN“ statt „… Sync …“; Kommentar
  in Zeile 9 („SyncFlow“) auf Einstellungen und Sheet „Abrufen“.
- Kommentar `Fetch/Types.fs:6`: „bucht … ins Kassenbuch und mit YNAB-Ziel nach YNAB“.

## Acceptance criteria
- [ ] Kaputt (reine Funktionen, .NET): GIVEN Banken ING mit `BankLineFailed` und Comdirect gelaufen mit 0 neu, THEN Kopf
      „Nichts Neues“ und Satz „Von Comdirect gibt es keine neuen Umsätze.“. Rot vor dem Fix.
- [ ] GIVEN alle Banken ohne Lauf (gescheitert oder übersprungen), THEN Kopf „Nichts abgerufen“ und leerer Satz; GIVEN
      keine Bank mit Problem, THEN Kopf und Satz wie heute (bestehende Tests unverändert grün); GIVEN Umsätze mit Datum
      in der Zukunft, THEN deren Satz geht vor.
- [ ] Die Texte des unsicheren Duplikats: Zeile „doppelt?“, Detail und Karte „Vielleicht doppelt“ (mit und ohne
      YNAB-Ziel), Abruf-Satz „1 vielleicht doppelt, wartet auf dich“ / „2 vielleicht doppelt, warten auf dich“ (mit
      YNAB-Ziel samt „… nach YNAB“). Test über die vorhandenen reinen Funktionen (`heldDuplicateTextsFor`,
      `resultSentence`), keine Konstantentests.
- [ ] Client-`update` unter .NET: GIVEN `ErrorScreen`, WHEN „Erneut abrufen“, THEN startet ein neuer Lauf wie bei
      `Opened` (Port-Zähler); die Wahl der Knöpfe ist eine reine Funktion mit Test.
- [ ] Server: jeder Fall von `comdirectErrorToString` und jeder bekannte Code liefert einen deutschen Satz ohne
      Antwortrumpf (Aufzählung aller Fälle, Prüfung: kein englisches Schlüsselwort wie „error“, „failed“, „Please“ im
      Satz); die vier Sätze aus `ComdirectClient.fs` und `ComdirectAuthSession.fs` sind deutsch.
- [ ] Server: GIVEN `BookingFailed (2, "SQLite Error 19: …")`, THEN enthält der Satz aus `describeFailure` weder den
      Grund noch „SQLite“, nennt „2 Buchungen“ und „Grund im Server-Log“; der Grund steht im Log.
- [ ] `syncErrorToString` und `combineErrors` sind weg, `dotnet build` ohne Warnung dazu.
- [ ] Playwright-Fixtures und Tests mit Satzvergleich (`scripts/*.test.mjs`, `src/Tests`) sind nachgezogen.
- [ ] `standards/frontend/styleguide.md` §2 nennt die Ausnahme „nicht abgerufen“ im Ergebnis eines Laufs mit Grund.
- [ ] README banking-import (Ergebnis von „Abrufen“, **Invariante Fehlertexte**, DuplicateStatus-Wörter) und README
      ledger (Texte der wartenden Buchung) beschreiben den neuen Stand; `npm run check:readme-delta` endet für beide BCs
      mit Exit 0.
- [ ] `npm run test:sweeps` läuft einmal im Verifier (sichtbare UI-Änderung); der Zustand des Fehler-Sheets bleibt
      grün mit zwei Knöpfen.
- [ ] Sheet „Abrufen“, Handy 412 px und PC: Ergebnis mit gescheiterter ING und Comdirect ohne Neues zeigt „Nichts
      Neues“ und „Von Comdirect gibt es keine neuen Umsätze.“; Fehlerzustand zeigt „Erneut abrufen“ und „Schließen“.
      [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-12. Quelle: Bestandsreview `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`, G4.
- Keine Skizze: Texte und Knopfwahl in vorhandenen Bausteinen (`Card.sheetResult`, `footerButtons`, `Button.Outline`).
  Die Wörter sind Entscheidungen Roman vom 2026-12-12; sie ersetzen „Möglicherweise doppelt“ aus banking-import-m7b3z
  ausdrücklich.
- Die deutschen Comdirect-Sätze schreibt der Worker; sie stehen als Liste im OUTCOME, damit Roman sie in der Prüfliste
  lesen kann.
- Berührt banking-import-fw53m (TAN-Fehler in drei Fälle): fw53m ordnet zu, diese Task übersetzt. Keine Abhängigkeit;
  wer zweit kommt, zieht Satzvergleiche nach.
- Berührt banking-import-h6m2w (Satz der Bank in der Meldung bei geschlossenem Sheet), dort keine Änderung.
- Prüfliste nach dem Bau: Punkt (a) für Ergebnis und Fehlerzustand, Punkt mit der Liste der deutschen Comdirect-Sätze.

## Outcome

Das Ergebnis von „Abrufen“ behauptet nichts mehr über eine Bank, die nicht abgerufen wurde. Das unsichere Duplikat heißt überall „Vielleicht doppelt“ (Zeile „doppelt?“), Comdirect-Fehler kommen als feste deutsche Sätze an, ein gescheitertes Kassenbuch-Schreiben nennt nach außen nur die Anzahl, und im Fehlerzustand steht „Erneut abrufen“.

**Kopf und Satz des Ergebnisses** (`src/Client/Components/Fetch/Types.fs`)
- `resultTitle banks counts` und `resultSentence withoutYnab banks counts` bekommen `SyncSession.Banks`. Hat eine Bank `BankLineFailed` und es gibt 0 neue Buchungen, nennt der Satz nur die gelaufenen Banken („Von Comdirect gibt es keine neuen Umsätze.“, bei zwei „Von ING und Comdirect …“). Ein Satz zu Umsätzen in der Zukunft geht vor. Lief keine Bank: Kopf „Nichts abgerufen“, leerer Satz. `Card.sheetResult` lässt einen leeren Satz weg (kein leerer Absatz).
- Ohne Bank mit Problem bleibt alles wie bisher. Das gilt auch, wenn alle Banken nur übersprungen sind, ohne dass eine gescheitert ist („Ohne Bank mit Problem bleibt alles wie heute“ wörtlich genommen). „Nichts abgerufen“ kommt also nur, wenn mindestens eine Bank `BankLineFailed` hat.
- `resultMessage` (kurze Meldung bei geschlossenem Sheet) nimmt weiter die Summe allein (`countsTitle`), sie ändert sich nicht.
- Tests: `src/Tests/FetchSheetTests.fs` (vier neue Fälle). Gegenprobe: mit `ranBanksWhenOneFailed` immer `None` sind 2 Fälle rot (ING gescheitert und Comdirect ohne Neues; keine Bank gelaufen), die übrigen bleiben grün wie erwartet.

**„Erneut abrufen“** (`Fetch/State.fs`, `Fetch/Types.fs`, `Fetch/View.fs`)
- Neue Nachricht `RetryRequested`, geht denselben Weg wie `Opened`: Sitzung lesen, starten nur ohne laufende Sitzung (ADR 0071). Verlangt der neue Lauf eine TAN, zeigt das Sheet den TAN-Schritt.
- Die Knöpfe wählt die reine Funktion `sheetFooter` (alle Zustände). `ErrorScreen`: „Erneut abrufen“ als Hauptaktion (gefüllt) und „Schließen“ als `Button.Outline`. Die View ruft sie nur auf.
- TAN-Fall: Der Knopf steht immer da. `ErrorScreen` trägt nur den Satz (`Failure message` oder `Failed message`), ob der Fehler an einer TAN hing, ließe sich nur am Wortlaut ablesen, das wäre unsicher. Ein neuer Lauf führt dann ohnehin zum TAN-Schritt.
- Tests: zwei Fälle mit Port-Zählern in `FetchSheetTests.fs`, ein Test für `sheetFooter`. Die Aufzählung aller Reihenfolgen in `src/Tests/SyncStartOrderTests.fs` hat jetzt das Ereignis „Erneut abrufen“ (höchstens ein Start, nie neben einer laufenden Sitzung, Orakel für den wartenden Satz erweitert).

**Ein Wort für das unsichere Duplikat**
- `src/Client/Components/Ledger/View.fs`: Plakette `possibleDuplicateNoticeBadge` „Vielleicht doppelt“ (ohne Punkt), Karte „Vielleicht doppelt · noch nicht in YNAB“ bzw. „Vielleicht doppelt“. `HeldDuplicateTexts` trägt jetzt auch `NoticeBadge`, damit der Test über `heldDuplicateTextsFor` läuft und nicht über eine Konstante. Kommentar in `DesignSystem/ReviewCard.fs`, Styleguide-Seite `Components/Styleguide/View.fs`.
- Abruf-Satz: „1 vielleicht doppelt, wartet auf dich“ / „<n> vielleicht doppelt, warten auf dich“, mit YNAB-Ziel weiter mit „… und geht/gehen erst danach nach YNAB“.
- Tests: `LedgerHeldDuplicateClientTests.fs`, `FetchSheetTests.fs`, `WithoutYnabSurfaceTests.fs`, Browser-Test `scripts/nach-ohne-ynab.test.mjs` nachgezogen.

**Feste deutsche Sätze für Comdirect-Fehler** (`src/Server/BankPort.fs`, `ComdirectClient.fs`, `ComdirectAuthSession.fs`)
- `comdirectErrorToString` gibt aus `AuthenticationFailed` und `InvalidResponse` nur BBs eigene Sätze unverändert weiter (Liste `ownErrorSentences`). Jeder andere Text darin („HTTP 401: invalid_grant“, „HTTP 200: Antwort nicht lesbar“) wird zum festen Satz und bleibt im Log. `bankErrorLogDetail` gibt bei `InvalidResponse` jetzt den Text weiter (er enthält höchstens Status und „Antwort nicht lesbar“ oder einen festen Satz), damit der Status im Log nicht verloren geht.
- Test: `ComdirectHttpTests.fs` zählt alle Fälle auf (jeder `ComdirectError`-Fall, jeder bekannte Code, die eigenen Sätze), ohne englische Schlüsselwörter, ohne Antwortrumpf, als ganzer Satz.
- Die Sätze zum Lesen für Roman:
  - Anmeldung abgelehnt (`AuthenticationFailed` mit HTTP-Detail, Code `UNAUTHORIZED`): „Comdirect hat die Anmeldung abgelehnt. Benutzer, PIN, Client-ID und Secret in den Einstellungen prüfen.“
  - `InvalidCredentials`: „Comdirect kennt diese Zugangsdaten nicht. Benutzer, PIN, Client-ID und Secret in den Einstellungen prüfen.“
  - `TanChallengeExpired`: „Die Push-TAN ist abgelaufen. Noch einmal abrufen und die neue TAN rechtzeitig in der Comdirect-App bestätigen.“
  - `TanRejected`: „Comdirect hat die TAN abgelehnt. Noch einmal abrufen und die neue TAN bestätigen.“
  - `SessionExpired` und Code `SESSION_EXPIRED`: „Die Sitzung bei Comdirect ist abgelaufen. Noch einmal abrufen, dann kommt eine neue Push-TAN.“
  - Code `TAN_UNGUELTIG`: „Comdirect meldet die TAN als nicht bestätigt. Erst in der Comdirect-App bestätigen, dann noch einmal abrufen.“
  - Keine Antwort (`NetworkError (0, _)`): „Comdirect hat nicht geantwortet. Später noch einmal abrufen.“
  - 429 (unverändert): „Comdirect hat zu viele Anfragen in kurzer Zeit abgelehnt. In einer Minute noch einmal abrufen.“
  - Status ab 500: „Comdirect hat gerade eine Störung. Später noch einmal abrufen.“, mit sicherem Code „Comdirect hat gerade eine Störung (Code <code>). Später noch einmal abrufen.“
  - Anderer Status: „Comdirect hat die Anfrage abgelehnt. Später noch einmal abrufen.“, mit sicherem Code „… (Code <code>) …“
  - Antwort nicht lesbar: „Comdirect hat eine Antwort geschickt, die BB nicht lesen kann. Später noch einmal abrufen.“
  - Früher „Only Push-TAN (P_TAN_PUSH) is supported“: „Comdirect hat ein anderes TAN-Verfahren als Push-TAN angeboten. BB kann nur Push-TAN: in der Comdirect-App Push-TAN als Verfahren wählen.“
  - Früher „Missing %s header“: „Comdirect hat die Anfrage zur TAN ohne ihre Angaben geschickt. Noch einmal abrufen.“
  - Früher „No challenge found in session“ (`ComdirectClient.completeAuthFlow`, nicht in der Task genannt, gleich mitübersetzt): „Zur Anmeldung bei Comdirect fehlt die Push-TAN. Noch einmal abrufen.“
  - Früher „No challenge received“: „Comdirect hat nach der Anmeldung keine Push-TAN angefordert. Noch einmal abrufen.“
  - Früher „No active session“: „Es läuft keine Anmeldung bei Comdirect. Noch einmal abrufen, dann kommt eine neue Push-TAN.“
  - Unverändert deutsch: „Die Bank liefert dieselbe Umsatzseite erneut, der Abruf wäre unvollständig.“ und „Der Zeitraum umfasst zu viele Umsatzseiten, der Abruf wäre unvollständig.“ (jetzt als Konstanten, damit sie durchgehen).
- Dieselben Sätze sieht Roman auch beim Verbindungstest und bei der TAN in den Einstellungen (`Api.fs` ruft dort `comdirectErrorToString`). Das „abrufen“ in den Sätzen passt dort etwas weniger gut, ein eigener Satzsatz für die Einstellungen ist nicht gebaut.
- `syncErrorToString` und `combineErrors` aus `src/Server/Api.fs` gelöscht, `dotnet build` ohne Warnung dazu.

**Kassenbuch-Schreiben ohne Ausnahmetext** (`src/Server/BankImport.fs`, `src/Server/Ing/IngImport.fs`)
- `describeFailure` bei `BookingFailed`: „Kassenbuch-Schreiben für <n> Buchungen gescheitert, Grund im Server-Log.“ Der Sonderfall in `ingAccountFailureText` ist weg, beide bilden denselben Satz.
- Neue reine Funktion `failureLogDetail` (Bankfehler: Status und Code, Kassenbuch-Schreiben: der Grund, sonst die Meldung). Sie schreibt ins Log: im ING-Abruf (vorher `fst (describeFailure …)`, das hätte den Grund verloren), im automatischen Abruf und neu im Comdirect-Abruf von Hand. Dafür hat `ImportPorts` ein Feld `Log` (live `eprintfn "%s"` in `Api.fs`, Fixtures in `BankImportTests.fs`, `IngImportTests.fs`, `FetchRunTests.fs`).
- Tests: reiner Test mit `BookingFailed (2, "SQLite Error 19: …")` und der bestehende Comdirect-Test auf die neue Meldung umgestellt, mit Prüfung der Log-Zeile (rot vor dem Fix: er erwartete den Grund in der Meldung). Der ING-Test (`IngImportTests`, Grund im Log) bleibt grün.

**Sprache „Abruf“**: `BankConnectionBadge` „Nächster Abruf ohne TAN“ / „Nächster Abruf braucht eine TAN“, Kommentar Zeile 9 auf Einstellungen und Sheet „Abrufen“. Funktionsname `nextSyncHint` und sein Kommentar bleiben, damit der Merge mit banking-import-gc66m klein bleibt. Kommentar in `Fetch/Types.fs` Zeile 6 sagt „mit YNAB-Ziel nach YNAB“.

**Styleguide** `standards/frontend/styleguide.md` §2: neue Zeile unter „Praktische Konsequenzen“. Im Ergebnis eines Laufs ist „nicht abgerufen“ rot (Fehlschlag dieses Laufs), die Karte zeigt „Gesperrt“ gelb (dauerhafter Zustand), kein eigener Ton.

**Sweep**: Im Layout-Sweep gibt es keinen Zustand für das Fehler-Sheet (die Zustände stehen bei der Obergrenze 63). Der Fuß mit zwei Knöpfen ist dieselbe `footerButtons`-Form wie im Zustand `abrufen-tan` („Abbrechen“ und „Ich habe bestätigt“), deshalb kam kein neuer Zustand dazu und keiner fiel weg.

**README-Deltas**: banking-import (DuplicateStatus, Abrufen, Invariante Fehlertexte) im Block `README_DELTA`; ledger (Unsicheres Duplikat, Duplikat-Karte) als Delta im selben JSON-Format unten in diesem OUTCOME, weil `README_DELTA` nur die eigene README kennt. Es gilt für `.agentheim/knowledge/contexts/ledger/README.md` und ist mit `npm run check:readme-delta -- --bc ledger` geprüft (Exit 0). Beide mit `npm run check:readme-delta` Exit 0. „Ganz nachlesen“ für ledger: Key commands BuchungÜbernehmen (Zeile 451): passt. WartendeVerwerfen (Zeile 453): passt. Key events EntryHeldAsPossibleDuplicate (Zeile 371): passt (der Satz der Historie „Vielleicht doppelt, zurückgehalten: …“ bleibt).

**Für den Conductor**: In der Kann-Sammlung banking-import-asr13 die Zeilen zu den englischen Comdirect-Texten und zu `syncErrorToString` streichen (erledigt mit dieser Task).

**Ledger-README-Delta**: zwei replace-Ops im Abschnitt „Ubiquitous language“ der README ledger (Anker „Unsicheres Duplikat“ und „Duplikat-Karte“), beim Integrieren angewendet.

**Prüfliste**: (a) Sheet „Abrufen“ bei 412 px und am PC: ING gescheitert, Comdirect ohne Neues zeigt „Nichts Neues“ und „Von Comdirect gibt es keine neuen Umsätze.“; Fehlerzustand zeigt „Erneut abrufen“ (gefüllt) und „Schließen“. (b) Liste der deutschen Comdirect-Sätze oben zum Lesen.
