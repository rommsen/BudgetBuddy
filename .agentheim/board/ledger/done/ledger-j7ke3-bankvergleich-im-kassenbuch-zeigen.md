---
id: ledger-j7ke3
title: "Kassenbuch zeigt bei gewähltem Konto unter dem Kopf „Bank stimmt“ oder die Abweichung mit Bank, bestätigt und noch nicht bei der Bank; am PC „weicht ab“ an der Kontozeile"
status: done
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

## Outcome

Bankvergleich im Kassenbuch nach Skizze Board B (PC) und Board D (Handy). `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6837 grün, 18 übersprungen „(requires .env)“, node 456 grün; der Expecto-Schritt brauchte unter hoher Last der Maschine 752 s statt sonst etwa 60 s, ohne Abbruch). `npm run test:sweeps`: 49 von 49 grün.

**Iteration 2 (Verifier-FAIL iteration 1)**: Der Vergleich lud nur über das Ledger-`LoadBalances`, und das schickt der Root nach „Abrufen“ nur auf dem Kassenbuch. Nach „Abrufen“ auf der Übersicht blieb „weicht ab“ in der Seitenleiste alt. Jetzt hat der Vergleich eine eigene Nachricht `LoadBankComparison` mit eigener `BankComparisonGeneration`; `LoadBalances` schickt sie mit, und `State.fetchExternalCmd` schickt sie nach jedem beendeten Abruf außerhalb des Kassenbuchs (im Kassenbuch über `LoadBalances`, damit nicht doppelt). „Jetzt spiegeln“: `MirrorFinished` schickt `LoadBalances` auf jeder Seite, das lädt den Vergleich mit (bestehender Test in `LedgerPageTests`). Regressionstest „Ein beendeter Abruf außerhalb des Kassenbuchs lädt den Bankvergleich neu“ über das echte Top-Level-`State.update` (`FetchMsg (SyncStarted (Ok (Fetched …)))` auf Übersicht und Budget): mit dem alten `fetchExternalCmd` (Zweig ohne Kassenbuch zu `Cmd.none` zurückgedreht) rot, 1 von 7, danach wiederhergestellt. `src/Tests/OverviewTests.fs`: die drei Erwartungen an `fetchExternalCmd` auf der Übersicht um `LedgerMsg LoadBankComparison` ergänzt.

**Code**
- `src/Client/Components/Ledger/Types.fs`, `State.fs`: Modellfelder `BankComparison: RemoteData<BankComparisonView list>` und `BankComparisonGeneration`, Nachrichten `LoadBankComparison` und `BankComparisonLoaded`. `LoadBankComparison` ruft `getBankComparison` (ein Aufruf für alle Konten, über `Retry.reading`). `LoadBalances` schickt `LoadBankComparison` mit, `src/Client/State.fs` (`fetchExternalCmd`) nach jedem beendeten Abruf außerhalb des Kassenbuchs. Damit lädt der Vergleich beim Öffnen des Kassenbuchs, nach „Abrufen“ auf jeder Seite, nach „Jetzt spiegeln“ und nach jeder Buchungsänderung, die heute schon die Kontostände nachlädt. Ein geladener Stand bleibt beim Nachladen stehen (kein Sprung), ein Fehler setzt `Failure` und die Anzeige fehlt still, ohne Hinweis.
- `src/Client/Components/Ledger/View.fs`: reine Funktionen `dayTimeText` (der vorhandene Formatierer aus `mirrorRunSubtitle`, herausgezogen, „Gespiegelt …“ nutzt ihn weiter), `bankComparisonDisplay` (Zustand und Texte, `BankMatches` oder `BankDiffers`), `deviatingAccountIds` (Seitenleiste). Die View ruft sie nur auf: am PC `hidden lg:flex` zwischen Kopfzeile und Tabs, am Handy in `handyControls` direkt unter dem Feld „Konto“ über Suche und Filter.
- DS: `src/Client/DesignSystem/Card.fs` neue Varianten `Card.bankMatch` und `Card.bankDeviation` (kein vorhandener Baustein sah gleich aus), `src/Client/DesignSystem/Navigation.fs` neues Feld `SidebarAccount.Hint` (Hinweis 11 px in `attention` unter dem Namen, die Zeile wird dafür höher). Beide auf `/styleguide` (Abschnitt „8a. Ruhige Listen“ und Seitenleisten-Vorschau mit „weicht ab“) und in `standards/frontend/styleguide.md` §5 (Zeilen Card und Navigation). `src/Client/View.fs` setzt `Hint = Some "weicht ab"` aus `deviatingAccountIds`.
- Fixtures: `getBankComparison` gemockt (leer) in `scripts/ledger-filter-bar.mjs` (`mockFilterBarApi`), `ledger-status-column.mjs`, `ledger-background-refresh.test.mjs`, `ledger-compact-mouse.test.mjs`, `ledger-selection.test.mjs`, `ledger-read-retry.test.mjs`.
- `src/Tests/RetryTests.fs`: Inventar der lesenden Abfragen um `getBankComparison` ergänzt. `src/Tests/OverviewTests.fs`: Erwartungen an den Root nach einem Abruf nachgezogen.

**Tests** (`src/Tests/LedgerBankComparisonClientTests.fs`, neu, 15)
- Zustände und Texte: Differenz 0 „Bank stimmt · heute 21:30“; Abweichung „Weicht um +12,40 € von der Bank ab“ mit den drei Zeilen in Skizzen-Reihenfolge, Beträgen und gedämpfter dritter Zeile; negatives Vorzeichen; Differenz unter einem halben Cent gilt als passend; Zeitpunkt „gestern 07:05“ und „03.12. 18:00“; keine Anzeige bei „Alle Konten“, ohne Bankstand, ohne Filter, beim Laden und nach Fehler; `deviatingAccountIds`.
- Laden über das echte `update`: `LoadBalances` schickt `LoadBankComparison` mit, `LoadBankComparison` lädt und seine Antwort gilt, Nachladen lässt den Stand stehen und die neue Antwort ersetzt ihn, ein Fehler lässt Kontostände und Hinweis unberührt, eine Antwort auf einen älteren Start fällt weg.
- Über das Top-Level-`State.update`: ein beendeter Abruf auf Übersicht und Budget schickt `LoadBankComparison`, im Kassenbuch `LoadBalances`.

**Layout-Sweep**: kein neuer Zustand. `kassenbuch` (Handy 412 und PC 1440) zeigt jetzt die Abweichung mit großen Beträgen (-12.345,67 €) und an zwei Konten „weicht ab“ in der Seitenleiste; `kassenbuch-ausgegraut` (beide Breiten) zeigt „Bank stimmt“ (`mockLedger` mit Option `bank`).

**Skizzenvergleich** (Screenshots aus Playwright mit denselben Mocks wie der Sweep)
- PC weicht ab: `/private/tmp/claude-501/s/261758140715/scratchpad/j7ke3-built/pc-weicht-ab.png` neben `/private/tmp/claude-501/s/261758140715/scratchpad/skizze-j7ke3/static/pc-weicht-ab.png`. Block unter „Testkonto 1 · 100,00 € · Gespiegelt …“, links, mindestens 340 px, gelbe Kopfzeile, drei Zeilen mit Mono-Beträgen rechts, dritte gedämpft; Seitenleiste „weicht ab“ unter dem gewählten und unter einem nicht gewählten Konto. Passt.
- PC stimmt: `/private/tmp/claude-501/s/261758140715/scratchpad/j7ke3-built/pc-stimmt.png` neben `/private/tmp/claude-501/s/261758140715/scratchpad/skizze-j7ke3/static/pc-stimmt.png`. Kleine graue Zeile mit Haken unter der Kopfzeile, ohne Rahmen. Passt.
- Handy weicht ab: `/private/tmp/claude-501/s/261758140715/scratchpad/j7ke3-built/handy-weicht-ab.png` neben `/private/tmp/claude-501/s/261758140715/scratchpad/skizze-j7ke3/static/handy-weicht-ab.png`. Block in voller Breite unter dem Feld „Konto“, über Suche und Filter. Passt.
- Handy stimmt: `/private/tmp/claude-501/s/261758140715/scratchpad/j7ke3-built/handy-stimmt.png` neben `/private/tmp/claude-501/s/261758140715/scratchpad/skizze-j7ke3/static/handy-stimmt.png`. Passt.
- Abweichungen nur die in der Task genannten: Navigation, Tabs, Chips, Knöpfe und Detailspalte bleiben wie heute; am Handy stehen die Tabs wie heute zwischen Kopf und Feld „Konto“; Farben aus den Tokens.

**Vom Worker entschieden (Task offen, für die Prüfliste)**
- Minuszeichen: Bindestrich „-“ wie alle übrigen Kassenbuch-Beträge (`Money.formatAmountText`), die Skizze zeigt „−“. Grund: Kriterium „im Format der übrigen Kassenbuch-Beträge“.
- „Passt“ heißt: Differenz auf den Cent gerundet 0,00 €. Grund: sonst stünde „Weicht um +0,00 € ab“.
- Negative Beträge im Block (Bank, Bestätigt) bleiben hell, nicht rot. Grund: das Kriterium nennt die helle Textfarbe; Kontostände im Kopf sind sonst negativ rot (§2). Roman entscheidet, ob der Block das übernehmen soll.
- Fläche des Blocks `bg-app` (#08081a) statt Skizze #0c0c20, Rand `attention` 20 % statt #3a3420. Grund: nächste Tokens.
- „weicht ab“ in der Seitenleiste erscheint erst, wenn der Vergleich einmal geladen ist (Kassenbuch geöffnet oder ein „Abrufen“ beendet). Auf der Übersicht direkt nach dem Start steht es noch nicht. Grund: Kriterium „geladen mit dem Kassenbuch“; ein eigener Abruf beim Start wäre zusätzlicher Umfang.
- Der Vergleich lädt auch nach jeder Buchungsänderung neu (hängt an `LoadBalances`). Grund: „Noch nicht bei der Bank“ ändert sich mit denselben Buchungen wie der Kontostand.
- Abstände am Handy: 10 px zum Feld „Konto“ wie in der Skizze, 12 px zur Suche (vorhandener Abstand der Filterzone).

**README**: Delta für ledger oben (Bullets **Bankstand** und **Bankvergleich**), `npm run check:readme-delta -- --bc ledger --delta /Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-j7ke3.delta-ledger.json` Exit 0, „Ganz nachlesen: keine Einträge“. Delta für banking-import (Bullet **Bankstand beim Abruf**) als Datei `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-j7ke3.delta-banking-import.json`, `npm run check:readme-delta -- --bc banking-import --delta <datei>` Exit 0, „Ganz nachlesen: keine Einträge“. Keine Handänderungen.

**Kann-Hinweise (kein Ticket)**
- Ein gescheiterter Vergleich hat keinen Hinweis und kein „Erneut laden“; er kommt mit dem nächsten Laden der Kontostände wieder.
- Die Seitenleiste könnte den Vergleich beim Start mitladen, damit „weicht ab“ auch vor dem ersten Öffnen des Kassenbuchs oder Abruf steht.
