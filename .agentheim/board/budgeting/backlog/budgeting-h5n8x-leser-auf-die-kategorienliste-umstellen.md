---
id: budgeting-h5n8x
title: "Kategorie-Picker, Seite Kategorien und Regel-Editor lesen BBs Kategorienliste, ohne YNAB-Aufruf"
status: backlog
type: feature
context: budgeting
created: 2026-12-06
completed:
depends_on: [budgeting-c4t7k]
blocks: []
tags: [etappe-4, ohne-ynab, stammdaten, kategorien, picker, regeln, server]
related_adrs: ["0111", "0106", "0088", "0101"]
related_research: []
prior_art: [budgeting-nyx75, budgeting-sn2sn, budgeting-wyhhr]
---

## Why
Etappe 4 Punkt 2 (ADR 0111 Punkt 5, Roman 2026-12-06: sofort umstellen). Der Kategorie-Picker (Kassenbuch-Filter,
Detail, Neue Buchung, Regel-Editor), die Seite Kategorien und das Anlegen einer Regel rufen heute live YNAB auf und
fallen ohne YNAB aus. Mit der Liste aus budgeting-c4t7k läuft der Alltag zwei Monate auf dem Pfad, der ab Februar
allein trägt.

## What
- `YnabApi.getCategories` (`Api.fs`, `Categories.pickerOptionsWith`): Kategorien, Gruppen und Reihenfolge aus BBs
  Liste. Verfügbar je Kategorie und Zu verteilen aus dem Lesepfad der Budget-Seite für den laufenden Monat (derselbe
  Stand, den die Budget-Seite zeigt), ohne `getCategoriesPlaced` und ohne `getReadyToAssign`.
- Seite Kategorien (`Categories.groupsWith`): Gruppen und Kategorien aus der Liste, ohne `FetchGroups`.
- Regeln anlegen und ändern (`RuleCommands.lookupCategoryName`): Name aus der Liste, ohne `YnabClient.getCategories`.
- Interne Kategorien (Art ungleich `Normal`) stehen in keiner Auswahl, wie heute.
- „In YNAB ausgeblendet“ und „in YNAB gelöscht“ wirken wie heute `hidden` und `deleted` (bis zum Schalter, ADR 0111
  Punkt 8). Wirksam deaktiviert bleibt unverändert (ADR 0088 Nachtrag 2026-11-20).
- Der tote Endpunkt `YnabApi.getPayees` entfällt samt Zeile in `RemotingEndpointNegativeTests` und Fixture in
  `scripts/layout-states.mjs` (ADR 0111 Punkt 10).
- Sichtbar ändert sich nichts: gleiche Einträge, gleiche Reihenfolge, gleiche Texte. Kein neues Element.

Nicht in dieser Task: Bob (ledger-b3q6w). Schreibwege der Seite Kategorien (budgeting-w6s2a). Die Budget-Seite selbst
(Punkt 1 Stufe 2).

## Acceptance criteria
- [ ] GIVEN eine gefüllte Liste und ein YNAB-Port, der bei jedem Aufruf scheitert, WHEN `getCategories` gerufen wird,
      THEN kommen dieselben Gruppen und Kategorien in derselben Reihenfolge wie aus der Liste, und der Port wurde nicht
      gerufen (Handler-Test, Port als Funktionswert mit Zähler).
- [ ] GIVEN ein Monatsstand in BB mit Verfügbar für zwei Kategorien und Zu verteilen, WHEN der Picker lädt, THEN zeigt
      er genau diese Werte; fehlt der Stand des laufenden Monats, kommen die Kategorien ohne Verfügbar statt eines
      Fehlers.
- [ ] GIVEN eine deaktivierte Kategorie, eine Kategorie in einer deaktivierten Gruppe, eine in YNAB ausgeblendete und
      eine interne, WHEN der Picker lädt, THEN fehlen sie bzw. tragen dasselbe Merkmal wie vor der Umstellung (Test
      mit den erwarteten Einträgen als Literale).
- [ ] GIVEN derselbe scheiternde YNAB-Port, WHEN die Seite Kategorien lädt, THEN stehen alle Gruppen mit ihren
      Kategorien, Zustand und Reihenfolge da, ohne YNAB-Aufruf.
- [ ] GIVEN derselbe scheiternde YNAB-Port, WHEN eine Regel mit einer Kategorie aus der Liste angelegt oder geändert
      wird, THEN gelingt es und die Regel trägt den Namen aus der Liste; eine Id, die nicht in der Liste steht, wird
      mit dem heutigen Satz abgelehnt.
- [ ] `YnabApi.getPayees` gibt es nicht mehr in `src/Shared`, Server, Negativtabelle und Fixtures; `npm run
      test:scripts` ist grün.
- [ ] Die Playwright-Fixtures für `getCategories` liefern weiter dieselbe Form; kein Browser-Test ändert sein
      erwartetes Bild.
- [ ] README budgeting und categorization nennen die Liste als Quelle von Picker, Seite Kategorien und Regeln.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Folge, die Roman kennen muss (Prüfliste nach dem Bau): Eine Kategorie, die direkt in YNAB angelegt oder umbenannt
  wird, erscheint im Picker erst nach dem nächsten Spiegel-Lauf.
- Der Picker zeigt Verfügbar dann aus demselben Stand wie die Budget-Seite. Stellt Punkt 1 Stufe 2 die Budget-Seite
  auf BBs Kette um, folgt der Picker ohne eigenes Zutun.
- Fundstellen: `Api.fs` (`getCategories` um Zeile 662, `getPayees` 676, Regeln 695, Seite Kategorien 2105),
  `Budgeting/Categories.fs`, `Rules/CommandHandlers.fs:18-45`, Client `State.fs:1100`.
- Gemeinsame Dateien mit budgeting-w6s2a (`Budgeting/Categories.fs`, `Api.fs`) und ledger-b3q6w (`Api.fs`): nicht in
  derselben Welle.
- Aus dem Review-Lauf zu budgeting-c4t7k (2026-12-06, review-backend): Eine Kategorie, die YNAB nicht mehr liefert, behält in der Liste ihre alte `position` und teilt sie danach mit einer neuen Kategorie; `loadOn` sortiert dann nach dem Namen. Für die Leser dieser Task ist die Reihenfolge an der Stelle nicht festgelegt. Beim Bauen eine Regel setzen, etwa: was in YNAB fehlt, steht am Ende der Gruppe.
