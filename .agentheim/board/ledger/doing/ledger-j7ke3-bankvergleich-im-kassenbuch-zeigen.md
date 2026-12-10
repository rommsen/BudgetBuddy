---
id: ledger-j7ke3
title: "Kassenbuch zeigt bei gewähltem Konto unter dem Kopf „Bank stimmt“ oder die Abweichung mit Bank, bestätigt und noch nicht bei der Bank; am PC „weicht ab“ an der Kontozeile"
status: doing
type: feature
context: ledger
created: 2026-12-09
completed:
depends_on: [ledger-bvw57]
blocks: []
tags: [etappe-4, abgleich, bankstand, client, skizze]
related_adrs: ["0114"]
related_research: []
prior_art: [ledger-cnaz3, ledger-d9z3n]
---

## Why
Etappe 4 Punkt 5 (ADR 0114 Punkt 5). Roman sieht nach jedem Abruf, ob ein Konto zur Bank passt. Passt es, reicht eine
kleine Bestätigung; passt es nicht, soll er sofort sehen, woher die Differenz kommt (Roman, 2026-12-10).

## What
Anzeige des **Bankvergleichs** (`getBankComparison`, ledger-bvw57) im Kassenbuch, nach der von Roman am 2026-12-10
freigegebenen Skizze, Board B (PC) und Board D (Handy). Zwei Zustände je gewähltem Konto mit Bankstand:
- **Passt** (Differenz 0): eine kleine graue Zeile „✓ Bank stimmt · <Zeitpunkt des Bankstands>“.
- **Passt nicht** (Differenz ungleich 0): ein kleiner umrandeter Block, oben in der Warnfarbe „Weicht um <Differenz mit
  Vorzeichen> von der Bank ab“, darunter drei Zeilen mit Bezeichnung links und Betrag rechts:
  „Bank, <Zeitpunkt>“ mit dem Bankstand, „Bestätigt“ mit dem bestätigten Saldo, „Noch nicht bei der Bank“ mit dem Rest.
- Am PC zusätzlich in der Kontenliste der Seitenleiste unter jeder Kontozeile mit Differenz ungleich 0 ein kleines
  „weicht ab“ in der Warnfarbe, für alle Konten, nicht nur das gewählte.
- Bei „Alle Konten“ und bei Konten ohne Bankstand fehlt die Anzeige im Kopf ganz.

## Acceptance criteria
- [ ] PC (Board B), Konto mit Bankstand, Differenz 0: direkt unter der Kopfzeile („Girokonto · 3.180,27 € · Gespiegelt
      …“) eine Zeile mit Haken und „Bank stimmt · <Zeitpunkt>“, Schrift klein, gedeckte Textfarbe, ohne Rahmen.
- [ ] PC, Differenz ungleich 0: an derselben Stelle ein Block mit Rahmen (Warnton, gedämpft) und dunklem Grund, links
      ausgerichtet, nicht über die volle Breite (Skizze etwa 340 px). Erste Zeile „Weicht um +12,40 € von der Bank ab“
      in der Warnfarbe; darunter drei Zeilen, Bezeichnung links in gedeckter Farbe, Betrag rechtsbündig in der Zahlen-
      schrift (Mono): „Bank, <Zeitpunkt>“ (Bankstand, helle Textfarbe), „Bestätigt“ (bestätigter Saldo, helle Textfarbe),
      „Noch nicht bei der Bank“ (gedämpfte Textfarbe). Reihenfolge wie in der Skizze: Bank, Bestätigt, Noch nicht bei
      der Bank.
- [ ] Die Differenz trägt immer ein Vorzeichen (+ oder −), Beträge im Format der übrigen Kassenbuch-Beträge.
- [ ] Zeitpunkt in derselben Form wie „Gespiegelt heute 21:34“ (heute, gestern, sonst Datum mit Uhrzeit), über den
      vorhandenen Formatierer, Berliner Zeit.
- [ ] Seitenleiste am PC: unter dem Namen jedes Kontos mit Differenz ungleich 0 „weicht ab“, klein (Skizze 11 px), in
      der Warnfarbe; Konten ohne Bankstand oder mit Differenz 0 unverändert.
- [ ] Handy 412 px (Board D): dieselben zwei Zustände direkt unter dem Feld „Konto“, über Suche und Filter. Der Block
      nimmt die volle Breite der Kopfkarte. Keine Seitenleiste am Handy.
- [ ] „Alle Konten“ und Konten ohne Bankstand: keine Anzeige im Kopf, kein Platzhalter, kein Sprung im Layout.
- [ ] Die Daten kommen aus `getBankComparison` (ein Aufruf für alle Konten), geladen mit dem Kassenbuch und neu nach
      einem Abruf („Abrufen“) und nach „Jetzt spiegeln“. Scheitert der Aufruf, fehlt die Anzeige still, das Kassenbuch
      funktioniert weiter.
- [ ] Farben, Schrift und Abstände nur aus den Tokens und DS-Bausteinen des Styleguides
      (`standards/frontend/styleguide.md`). Ein vorhandener DS-Baustein ersetzt ein Element der Skizze nur, wenn er
      gleich aussieht, sonst wird er eine neue DS-Variante in `src/Client/DesignSystem/` und erscheint auf `/styleguide`.
- [ ] Logik in reinen Funktionen mit .NET-Tests (welcher Zustand, welche Texte, Vorzeichen), die View ruft sie nur auf
      (Test-Doktrin Punkt 1). Layout über den Sweep: einen bestehenden Zustand in `scripts/layout-states.mjs` um den
      Bankvergleich (beide Zustände, PC und Handy) erweitern oder begründen, warum ein neuer nötig ist.
- [ ] Playwright-Fixtures in `scripts/*.test.mjs`, die das Kassenbuch laden, routen `getBankComparison` mit, damit
      kein Test an einem fehlenden Endpoint hängt.
- [ ] Seite neben der Skizze verglichen, Abweichungen nur die genannten, Screenshot-Vergleich (PC 1440 und Handy 412,
      je beide Zustände) im Outcome.
- [ ] README-Delta: der Bankvergleich hat jetzt einen Aufrufer im Client; die Sätze „ohne Aufrufer in der Produktion bis
      ledger-j7ke3“ im ledger- und banking-import-README werden nachgezogen.

## Notes
- Skizze (freigegeben 2026-12-10): https://claude.ai/artifact/DqkUoMViVBeHUhsUJZkFCS, Board B (PC) und Board D (Handy).
  Die Boards A und C sind verworfen. Für Worker und Verifier liegen sie als Dateien und Screenshots im Scratchpad:
  `/private/tmp/claude-501/s/261758140715/scratchpad/skizze-j7ke3/static/` (`pc-stimmt.png`, `pc-weicht-ab.png`,
  `handy-stimmt.png`, `handy-weicht-ab.png`, dazu die HTML-Dateien mit den genauen Maßen).
- Heutiges Kassenbuch zum Vergleich: `/private/tmp/claude-501/s/261758140715/scratchpad/shots/pc-1440x900-ledger.png`
  und `handy-390x844-ledger.png` (2026-12-09).
- Abweichungen von der Skizze, mit Grund (BB gilt, wo die Skizze vereinfacht):
  - Die Skizze zeigt weder App-Navigation noch Tabs („Buchungen“, „Regeln“), Filter-Chips, Knöpfe („Jetzt spiegeln“,
    „Abrufen“, „Durchgehen“, „Buchung“) noch die Detailspalte. Das bleibt alles wie heute. Der Bankvergleich sitzt
    zwischen Kopfzeile und Tabs.
  - Die Seitenleiste der Skizze ist vereinfacht. In BB ist es die Kontenliste unter „KONTEN“ in der App-Navigation, dort
    kommt das „weicht ab“ unter den Namen.
  - Die Farben der Skizze sind Näherungen. Es gelten die Tokens des Styleguides (Warnfarbe, gedeckter Text).
- Der Bankvergleich gilt nur für Konten mit Bankstand: heute das Comdirect-Girokonto und die ING-Importkonten.
- Die Regel „bestätigt“ (ohne `importid`, Nachtrag ADR 0114) steht in der Prüfliste zur Entscheidung; die Anzeige hängt
  nicht davon ab.

## Verifier note (iteration 1, FAIL)
- Kriterium „geladen mit dem Kassenbuch und neu nach einem Abruf („Abrufen“)“ nur zum Teil erfüllt: Der Vergleich lädt nur
  über das Ledger-`LoadBalances`. `src/Client/State.fs` (`FetchFinished`, `fetchExternalCmd`, etwa Zeile 591–596) schickt
  `LoadBalances` nur `if isLedgerPage model.CurrentPage`. Startet Roman „Abrufen“ auf der Übersicht, bleibt
  `model.Ledger.BankComparison` alt, und die Seitenleiste am PC (`src/Client/View.fs:41-56`, auf jeder Seite) zeigt
  ein veraltetes „weicht ab“, bis das Kassenbuch wieder geöffnet wird. Kein Test deckt den Abruf außerhalb des
  Kassenbuchs ab.
- README-Deltas (ledger und banking-import) behaupten das Neuladen nach jedem „Abrufen“ ohne diese Grenze.
- Vorschlag: den Vergleich nach jedem beendeten Abruf neu laden, egal auf welcher Seite (eigenes `LoadBankComparison`
  oder außerhalb des `isLedgerPage`-Zweigs), dasselbe für „Jetzt spiegeln“ prüfen. Test über das echte Top-Level-`update`,
  rot vor dem Fix. Danach die Delta-Sätze an das echte Verhalten anpassen.
- Sonst grün: `./verify.sh` PASS (dotnet 6834, node 456), beide `check:readme-delta` Exit 0, Skizzenvergleich der
  Abweichungs-Screenshots ohne ungenannte Abweichung. Sweeps nicht gelaufen (Abbruch beim ersten Fund).
