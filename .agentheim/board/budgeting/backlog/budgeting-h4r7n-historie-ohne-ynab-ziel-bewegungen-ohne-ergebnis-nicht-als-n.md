---
id: budgeting-h4r7n
title: "Historie ohne YNAB-Ziel: Bewegungen ohne Ergebnis nicht als „noch offen“ zeigen"
status: backlog
type: bug
context: budgeting
created: 2026-12-11
completed:
depends_on: [budgeting-mz7gg]
blocks: [ynab-sync-t62zr]
tags: [etappe-4, ohne-ynab]
related_adrs: [0107, 0112]
related_research: []
prior_art: [budgeting-mz7gg, budgeting-dyn8g, budgeting-h7q4v]
---

## Why
Seit budgeting-mz7gg schreiben die Budget-Befehle ohne YNAB-Ziel nur ihre Entscheidung in BB, ohne Ergebnis-Ereignis
(`AssignmentWrittenBackToYnab`). Der Bericht nach dem Befehl zählt eine solche Zeile als `Written`
(`unsentOutcome` in `src/Server/Budgeting/CommandHandlers.fs`), der Tab Historie und die Allgemeine Historie lesen
aber `HistoryMovement.Latest = None` und zeigen „noch offen“ (`Shared.Budgeting.historyStatus`,
`Inspector.historyStatusText`, `RunOpen` in `History.fs`). Nach dem Schalter ynab-sync-t62zr stünde jede neue Bewegung
dauerhaft als „noch offen“ da, im Alltag sichtbar.

## What
Ohne YNAB-Ziel gilt in der Historie dieselbe Regel wie im Bericht: ein fehlendes Ergebnis heißt „geschrieben“
(Roman, 2026-12-11). Mit YNAB-Ziel bleibt alles wie heute.

- Die Lese-Endpoints `getCategoryHistory` und `getBudgetHistory` fragen je Anfrage einmal das YNAB-Ziel
  (`YnabTarget.readWith`, wie `ynabTargetActive` im Kassenbuch, ADR 0112 Punkt 4) und geben es als Parameter an
  `QueryHandlers.categoryHistory` und `QueryHandlers.budgetHistory`. Der Handler bleibt rein in Bezug auf Settings.
- Ohne Ziel setzt eine reine Funktion im Server (Budgeting) bei jeder Bewegung aus einer Entscheidung in BB
  (`Origin = Decision _`) mit `Latest = None` das Ergebnis `Written`. Bewegungen aus YNAB, `ReplacedBy`, und vorhandene
  Ergebnisse (`Failed`, `ChangedInYnab`, `WithdrawnInBb`) bleiben unverändert.
- Dasselbe für Target-Änderungen des Altbestands, die nach YNAB gingen (`SentToYnab`): ohne Ziel steht keine als
  „noch offen“, auch nicht bei fehlendem Schritt 2.
- Kein neues Feld in `src/Shared`, kein Client-Code: der Client zeigt `HistoryWritten` wie heute („geschrieben“, grau).

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel WHEN Zuweisen, Verschieben und Targets anwenden ohne Ergebnis-Ereignis in der Historie
      stehen THEN liefert `getCategoryHistory` für jede Bewegung `Latest = Some Written` und die Zeile den Stand
      `HistoryWritten`. Handler-Test auf eigener Datenbank, Befehl ohne Ziel ausgeführt (nicht von Hand eingefügt).
- [ ] GIVEN kein YNAB-Ziel WHEN dieselben Bewegungen in `getBudgetHistory` gelesen werden THEN ist kein Durchlauf
      `RunOpen`. Handler-Test.
- [ ] GIVEN kein YNAB-Ziel WHEN eine Bewegung `Failed`, `ChangedInYnab`, `WithdrawnInBb` trägt oder `ReplacedBy`
      gesetzt ist, oder aus YNAB kommt THEN bleibt ihr Stand unverändert. Tests auf der reinen Funktion.
- [ ] GIVEN kein YNAB-Ziel WHEN eine Target-Änderung des Altbestands (`SentToYnab`) ohne Ergebnis oder ohne Schritt 2
      steht THEN ist ihr Stand nicht `HistoryOpen`. Test auf der reinen Funktion.
- [ ] GIVEN ein YNAB-Ziel WHEN eine Bewegung ohne Ergebnis steht THEN bleibt sie `HistoryOpen` („noch offen“), die
      bestehenden Historie-Tests bleiben grün.
- [ ] Beide Endpoints in `src/Server/Api.fs` schließen das Ziel an: je Endpoint ein Test über das Record-Feld (oder
      `*With` mit Settings-Port), der ohne Ziel `Written` und mit Ziel `None` belegt (Test-Doktrin Punkt 3, jede
      Stelle mit Live-Port genannt). Regressionstest rot vor dem Fix (Doktrin Punkt 8 und 9).
- [ ] README budgeting: der Satz zur Historie ohne YNAB-Ziel steht im README_DELTA.

## Notes
- Entscheidung Roman 2026-12-11: „geschrieben“, nicht „ohne Status“. Bericht und Historie sagen dasselbe.
- Hingenommen (ADR 0112 Punkt 3): Eine Entscheidung, die noch unter YNAB-Ziel festgehalten und nie gesendet wurde,
  zeigt nach dem Umschalten „geschrieben“, im Bericht wie in der Historie. Sie steht in BB, und BB ist dann führend.
- Zum Fund von review-backend (Review-Lauf 2026-12-11): Eine alte Zeile `Failed` bleibt in der Historie
  „fehlgeschlagen“. Das ist ein Fakt aus der Zeit mit YNAB-Ziel. Die Historie bietet kein „Erneut senden“, also führt
  der Stand zu keiner wirkungslosen Aktion. Dass „Erneut senden“ im Bericht ohne Ziel nichts ändert (`retryFailedIn`
  mit `OnlyInBb`), ist nicht Teil dieser Task; fällt es im Alltag auf, wird es eine eigene Zeile in der Kann-Sammlung
  budgeting.
- Keine sichtbare Layoutänderung: der Client zeigt einen vorhandenen Stand. Kein Fixture-Update in `scripts/*.test.mjs`
  nötig, weil kein Shared-Typ sich ändert.
