---
id: ledger-zhcmq
title: "Kontenwahl zeigt offene BB-eigene Konten: die Sicht „Übertragsziele“ nimmt die im Budget hinter den gespiegelten nach Name auf (Detail-Picker, Split-Editor, „Neue Buchung“), die Konto-Auswahl von „Neue Buchung“ alle offenen, auch außerhalb des Budgets"
status: done
type: feature
context: ledger
created: 2026-12-19
completed:
depends_on: [ledger-fb961, design-system-001-styleguide]
blocks: []
tags: [kassenbuch, uebertrag, kontenwahl, frontend]
related_adrs: [0119, 0118, 0117, 0013, 0113]
related_research: []
prior_art: [ledger-fb961, ledger-r1w23]
---

## Why
Damit `ledger-tfcyr` (Glattziehen) den Übertrag vom Extra-Konto ins Geldmarkt-ETF-Konto und die Anfangsbuchung des
Direkt-Depots über die Oberfläche buchen kann (ADR 0118 Punkt 8).

## What
Schritt 4 von 4 aus ADR 0118. Die Sicht „Übertragsziele“ entsteht mit `ledger-pjqs6`, `ledger-fb961` hängt
Detail-Picker und „Neue Buchung“ daran, lässt `BbOwned` als Ziel und als Konto einer erfassten Buchung zu und begrenzt
Übertragsziele auf Konten im Budget. Hier kommen die BB-eigenen Konten in die Oberfläche.
- Die Sicht „Übertragsziele“ (`transferTargetsOf`) liefert zusätzlich die offenen `BbOwned`-Konten im Budget, hinter den
  gespiegelten, nach Name sortiert. Die gespiegelten behalten ihre Reihenfolge (eingefrorene `ynab_position`, Konten
  ohne Stelle nach Name).
- Zeilen weiter als „→ Name“ im Abschnitt „Übertrag auf Konto“, in Detail-Picker, Split-Editor und „Neue Buchung“.
- Die Konto-Auswahl von „Neue Buchung“ (`captureAccounts`) zeigt zusätzlich alle offenen `BbOwned`-Konten, im und
  außerhalb des Budgets, hinter den gespiegelten nach Name (Entscheidung Roman 2026-12-20). Damit geht die
  Anfangsbuchung des Direkt-Depots (Buchung ohne Ziel auf einem Konto außerhalb) über die Oberfläche. Das Import-Konto
  bleibt draußen.
- Ist in „Neue Buchung“ ein Konto außerhalb des Budgets gewählt, bietet der Ziel-Picker keinen Abschnitt „Übertrag auf
  Konto“ an: der Server lehnt seit dem Review zu `ledger-fb961` jeden Übertrag ab, an dem ein Konto außerhalb beteiligt
  ist (`transferAccountNotBudgetText`, Entscheidung Roman 2026-12-20). Ein schon gewähltes Übertragsziel fällt beim
  Wechsel auf ein solches Konto weg.
- Keine Skizze: die Listen bleiben flach, Abschnitt und Zeilenform gleich, es kommen nur Zeilen mit vorhandener
  Darstellung hinten dazu (Orchestrator 2026-12-19, für die Konto-Auswahl Conductor 2026-12-20).
- Übertragsziele außerhalb des Budgets gibt es nicht (Prüfung seit `ledger-fb961`; Übertrag mit Kategorie, Roman
  2026-12-19: später entscheiden, offene Frage in `ledger-zjh7n`).
- `getBudgetAccounts` bleibt unverändert für die ING-Kontenauswahl; sein Rückgabetyp `YnabAccount` bleibt als
  Namensrest (ADR 0119 Punkt 7).

## Acceptance criteria
- [ ] Ein offenes `BbOwned`-Konto im Budget steht als Übertragsziel in Detail-Picker, Split-Editor und „Neue Buchung“;
      geschlossene Konten und Konten außerhalb des Budgets fehlen dort (Client-Test unter .NET, ein Browser-Test
      `[flow:…]`).
- [ ] Reihenfolge der gespiegelten Konten unverändert, BB-eigene dahinter nach Name (Regressionstest der Sicht).
- [ ] Die Konto-Auswahl von „Neue Buchung“ zeigt offene `BbOwned`-Konten im und außerhalb des Budgets hinter den
      gespiegelten nach Name; geschlossene `BbOwned`-Konten und das Import-Konto fehlen (Client-Test unter .NET).
- [ ] Mit einem Konto außerhalb des Budgets zeigt der Ziel-Picker von „Neue Buchung“ keinen Abschnitt „Übertrag auf
      Konto“, und ein vorher gewähltes Übertragsziel ist nach dem Wechsel auf dieses Konto leer (Client-Test unter .NET).
- [ ] Die Wahl eines `BbOwned`-Ziels in der UI erzeugt die Gegenbuchung dort; eine Buchung ohne Ziel auf einem
      `BbOwned`-Konto außerhalb des Budgets lässt sich über „Neue Buchung“ anlegen (im selben Browser-Test oder
      Client-Test mit dem gesendeten `LedgerBookingRequest`).
- [ ] `getBudgetAccounts` liefert weiter keine BB-eigenen Konten (`settings-secrets.test.mjs` unverändert grün).
- [ ] Fixtures mitgezogen (`layout-states.mjs`, betroffene Ledger-Fixtures, die Sicht und die Kontenliste mit einem
      BB-eigenen Konto im und einem außerhalb des Budgets gemockt).
- [ ] Ein Punkt (a) in der Prüfliste (Handy 412 px und PC, Picker und Konto-Auswahl mit Depot-Konto). [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0118 (Übertragsziel ist die Kassenbuch-Konto-Id), ADR 0117, ADR 0119. Keine echten Daten in Code, Tests,
Fixtures oder Doku (Repo öffentlich). Zählung Produktion 2026-12-19: kein Übertragsziel ohne Konto im Zustand.

Verfeinert 2026-12-20 gegen `main` (728ae694): Rückbau-Notiz eingearbeitet. Nach Romans Entscheidung zu
`ledger-pjqs6` (2026-12-20) entsteht die Sicht dort; diese Task nimmt nur die BB-eigenen Konten auf.

Verfeinert 2026-12-20 abends gegen `main` (bc818e26): `captureAccounts` filtert über `bookingAccounts` auf Konten mit
YNAB-Id, die Oberfläche böte BB-eigene Konten nach `ledger-fb961` also nicht als Konto an. Roman: alle offenen
BB-eigenen Konten in die Konto-Auswahl, in dieser Task. Eine Kategorie auf einem Konto außerhalb bleibt wählbar und hat
keine Budget-Wirkung (`BudgetBoundary`, `inBudgetEntries`); ob „Neue Buchung“ sie dort ausblendet, ist nicht Teil
dieser Task.

Review-Lauf zu ledger-fb961 (2026-12-20, review-frontend): `loadTransferTargets` (`src/Client/Components/Ledger/State.fs`) lädt die Sicht „Übertragsziele“ nur bei `NotAsked` oder `Failure`, nach `Success` bleibt sie die ganze Sitzung stehen. Sobald BB-eigene Konten in der Sitzung entstehen oder schließen können, zeigen Detail, Split und „Neue Buchung“ einen alten Stand. Beim Bau prüfen, ob die Sicht nach einem Kontowechsel neu geladen werden muss.

## Outcome

Schritt 4 von 4 aus ADR 0118: BB-eigene Konten stehen in der Oberfläche.

- Sicht „Übertragsziele“: `ReadModel.transferTargetsOf` (`src/Server/Ledger/QueryHandlers.fs`) liefert erst die offenen gespiegelten Konten im Budget in unveränderter Folge (eingefrorene `ynab_position`, ohne Stelle nach Name), dahinter die offenen BB-eigenen Konten im Budget nach Name (`YnabAccountId = None`). Geschlossene und Konten außerhalb fehlen weiter. Detail-Picker, Split-Zeile und Ziel-Picker von „Neue Buchung“ zeigen sie als „→ Name“ ohne Änderung am Client, weil alle drei aus `Model.TransferTargets` lesen.
- Konto-Auswahl von „Neue Buchung“: `Shared.Domain.bookingAccounts` (`src/Shared/Domain.fs`) liefert die gespiegelten Konten der Sicht in der Folge der Kontenliste, dahinter alle offenen BB-eigenen nach Name, im und außerhalb des Budgets; geschlossene und das Import-Konto fehlen, ein gespiegeltes Konto außerhalb des Budgets auch.
- Konto außerhalb des Budgets in „Neue Buchung“: `View.capturePickerProps` (jetzt öffentlich, `src/Client/Components/Ledger/View.fs`) gibt dann keine Konten und `PickerReady` weiter, der Picker zeigt also weder den Abschnitt „Übertrag auf Konto“ noch dessen Ladehinweis (Sheet-Titel entsprechend „Kategorie wählen“). `Capture.withAccount` (`src/Client/Components/Ledger/Capture.fs`), aufgerufen aus `ChooseCaptureAccount` in `State.fs`, leert ein gewähltes `BookAsTransfer`-Ziel beim Wechsel auf ein solches Konto; eine Kategorie bleibt, `TargetChosen` bleibt unverändert.
- Tests: `LedgerSplitTransferLedgerIdTests.fs` (Regressionstest der Folge der gespiegelten, neuer Test BB-eigene dahinter nach Name, geschlossen/außerhalb fehlen), `LedgerAccountSourceTests.fs` (Endpunkt mit echter Quelle: BB-eigenes Konto jetzt dahinter), `LedgerBookingCaptureTests.fs` (`bookingAccounts`), `LedgerSplitEditorClientTests.fs` (Detail-Picker und Split-Zeile mit BB-eigenem Ziel), `LedgerCaptureClientTests.fs` (Konto-Auswahl, Picker ohne Abschnitt, Ziel fällt weg, gesendeter `LedgerBookingRequest` mit BB-eigenem Ziel und ohne Ziel auf dem Depot). Browser-Test `[flow:uebertrag-bb-konto]` in `scripts/ledger-capture.test.mjs` (neuer Flow in `FLOWS`, `scripts/browser-usage.mjs`): am Handy Übertrag Bar → Haushaltskasse anlegen (Target `BookAsTransfer` mit Kassenbuch-Id), dann auf dem Depot ohne Abschnitt „Übertrag auf Konto“ eine Einnahme ohne Ziel. Die Gegenbuchung im BB-eigenen Ziel legt der Server seit ledger-fb961 an (dort getestet); hier ist der gesendete Request belegt.
- Fixtures: `scripts/ledger-capture-fixture.mjs` mit „Haushaltskasse“ (BB-eigen, im Budget, auch in der Sicht) und „Depot“ (BB-eigen, `LedgerSecuritiesAccount`, außerhalb); damit tragen auch die Sweep-Zustände `kassenbuch-erfassen*` beide Konten. `settings-secrets.test.mjs` unverändert grün, `getBudgetAccounts` unverändert.
- Fund nebenbei, behoben: ledger-fb961 hatte die Antwort auf `getBudgetAccounts` aus `mockApp` in `scripts/layout-states.mjs` entfernt, die Einstellungen laden sie aber beim App-Start. Seitdem brach `npm run test:sweeps` in jedem Zustand außerhalb des Kassenbuchs mit „nicht gemockt: /api/LedgerApi/getBudgetAccounts“ ab (36 rote Tests). Die Antwort steht wieder in `mockApp`.
- Gate: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6541, node 539). `npm run test:sweeps` 63 grün, 0 rot (nach dem Fix oben).
- `loadTransferTargets` lädt die Sicht weiter einmal je Sitzung: die Oberfläche kann keine Konten anlegen oder schließen, ein neues BB-eigenes Konto erscheint nach dem Neuladen der App. Kein Handlungsbedarf in dieser Task.
- README: Delta für ledger (Bullets „Übertrag in BB setzen“, „Buchung erfassen“, „Kontenwahl“, „Übertragsziele“; `check:readme-delta` Exit 0). Ganz nachlesen: Key commands BuchungÜbernehmen passt, KategorieÄndern passt, ÜbertragSetzen passt, BuchungErfassen passt, Ereignisse EntryTransferTargetSetInBb passt. Zweites Delta für ynab-sync in `.worktrees/.results/ledger-zhcmq.delta-ynab-sync.iter-1.json` (Bullets „Transfer-Ziel-Filter“ und „Oberfläche ohne YNAB“: „bietet solche Konten erst mit ledger-zhcmq an, bis dahin … keinen Aufrufer“ ersetzt; `check:readme-delta --bc ynab-sync` Exit 0).
- Prüfliste-Kriterium `[human-eye]` bleibt beim Conductor.