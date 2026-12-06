---
id: ledger-b3q6w
title: "Bob liest Kategorien aus BBs Kategorienliste: Liste, Vorschau und Commit ohne YNAB-Aufruf und ohne Cache"
status: doing
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [budgeting-c4t7k]
blocks: []
tags: [etappe-4, ohne-ynab, stammdaten, bob, kategorien, sicherheitsgrenze, server]
related_adrs: ["0111", "0097", "0068", "0066", "0106"]
related_research: []
prior_art: [ledger-xeza9, ledger-nt03p]
---

## Why
Etappe 4 Punkt 2 (ADR 0111 Punkt 6, Roman 2026-12-06: Bobs Lesen jetzt, sein Schreiben zu YNAB bleibt Punkt 4). Bob
liest seine Kategorien heute über `getCategoriesPlaced` aus YNAB, mit einem Cache von fünf Minuten. Ohne YNAB scheitern
Liste, Vorschau und Commit. Der Cache lässt außerdem eine Lücke: Wird eine Kategorie in YNAB in eine deaktivierte
Gruppe verschoben, kann Bob sie bis zu fünf Minuten lang noch buchen (ADR 0097 Nachtrag 2026-12-06 Punkt 4).

## What
- `GET /bot/categories`, Vorschau und Commit (`src/Server/BotApi.fs`) lesen Kategorien und ihre Gruppen aus BBs
  Kategorienliste (`Server.Budgeting.CategoryList`, seit budgeting-h5n8x die Quelle von Picker, Seite Kategorien und
  Regeln). `BotCategoryCache`, `categoriesTtl`, `cachedCategories` und `botCategoriesVia` entfallen. Kein Token und
  kein Budget nötig, um Kategorien zu lesen.
- Wählbar für Bob ist wie heute (`selectableBotCategories`): Art `Normal`, nicht in YNAB ausgeblendet, nicht in YNAB
  gelöscht (auch nicht über eine gelöschte Gruppe), nicht wirksam deaktiviert (Kategorie oder Gruppe,
  `effectiveDeactivated`). „Inflow: Ready to Assign“ steht anders als im Picker nicht darin (heute fällt die ganze
  Gruppe „Internal Master Category“ weg). Die Kategorien von „Credit Card Payments“ bleiben wie heute wählbar. Die
  Reihenfolge ist die der Liste. Form der Antwort unverändert (`id`, `name`, `group`).
- Vorschau: Auflösung nach Id oder Name gegen diese Menge, Codes unverändert (422 `category_not_found`,
  422 `category_ambiguous` mit Kandidaten).
- Commit: Die Gruppe der Kategorie kommt aus der Liste, gelesen unter `bookingGate` zusammen mit dem zweiten Lesen des
  Kategorie-Zustands. `botCommitGroupOf` und das Feld `CategoryGroupId` der Vorschau entfallen. Geprüft wird wie heute
  nur das wirksame Deaktivieren (422 `category_deactivated`). Steht die Kategorie beim Commit nicht mehr in der Liste,
  zählt nur ihr eigener Zustand. Eine nach der Vorschau in YNAB gelöschte oder ausgeblendete Kategorie prüft der Commit
  wie heute nicht (die Vorschau gilt 15 Minuten).
- Fail-closed: Ist die Liste oder der Kategorie-Zustand nicht lesbar, antworten Liste, Vorschau und Commit mit 503
  `category_state_unavailable` und dem heutigen Satz, es entsteht keine Vorschau und keine Buchung. Ein Commit mit
  dieser Antwort hat nicht begonnen und lässt sich mit derselben `preview_id` wiederholen (wie heute beim
  Kategorie-Zustand). Der Grund steht nur im Log, ohne Text der Ausnahme.
- Der Code 502 `ynab_unavailable` kommt beim Lesen der Kategorien nicht mehr vor (Vorschau und `GET /bot/categories`).
  Beim Push bleibt er, wo er heute steht. 500 `categories_failed` bleibt für einen unerwarteten Wurf.
- Eine leere Liste (frische Installation vor dem ersten Spiegel-Lauf) ergibt 200 mit leerer Liste und in der Vorschau
  422 `category_not_found`.
- Der Push der Buchung zu YNAB bleibt unverändert (Punkt 4). Die Bob-Grenzen aus ADR 0068 bleiben unverändert und nicht
  konfigurierbar.
- `docs/bot-api.md`: der Abschnitt „Kategorien-Cache und Drosselung“ verliert den Cache (die Drosselung bleibt), der
  Satz „Vorschau und diese Route teilen einen Kategorien-Cache“ und der Absatz zur Gruppe aus dem Cache sind ersetzt,
  502 `ynab_unavailable` steht nicht mehr bei den Kategorien. Dazu der Satz: eine direkt in YNAB angelegte Kategorie
  kennt Bob nach dem nächsten Spiegel-Lauf.
- Nachtrag in ADR 0097: Punkt 4 des Nachtrags vom 2026-12-06 (Gruppe aus dem Cache, Lücke von fünf Minuten) ist
  ersetzt.

## Acceptance criteria
- [ ] GIVEN eine gefüllte Liste, kein Token und ein YNAB-Port, der bei jedem Aufruf scheitert, WHEN
      `GET /bot/categories` und eine Vorschau laufen, THEN antworten sie 200 mit den Kategorien der Liste, und kein
      Kategorie-Aufruf ging zu YNAB (Test über die Giraffe-Pipeline; `BotDeps` hat keinen YNAB-Port für Kategorien mehr
      oder der Zähler am Port steht auf 0).
- [ ] GIVEN dieselbe Lage, WHEN der Commit läuft, THEN bucht er ins Kassenbuch; nur der Push meldet den YNAB-Fehler wie
      heute (`pushed_to_ynab: false`).
- [ ] GIVEN eine Kategorie, deren Gruppe nach der Vorschau in BBs Liste zu einer deaktivierten Gruppe wechselt, WHEN
      sofort danach der Commit kommt, THEN 422 `category_deactivated` und keine Buchung. Der Test ist vor der Änderung
      rot, weil der Cache oder die Vorschau die alte Gruppe liefert.
- [ ] GIVEN die Liste ist nicht lesbar (Lader wirft oder meldet Fehler), WHEN Liste, Vorschau oder Commit gerufen
      werden, THEN 503 `category_state_unavailable`, keine Vorschau, keine Buchung, und der Commit lässt sich danach
      mit derselben `preview_id` wiederholen; die Antwort trägt keinen Text der Ausnahme.
- [ ] GIVEN eine normale, eine in BB deaktivierte, eine in einer deaktivierten Gruppe, eine in YNAB ausgeblendete, eine
      in YNAB gelöschte, eine in einer gelöschten Gruppe, „Inflow: Ready to Assign“, „Uncategorized“ und eine Kategorie
      von „Credit Card Payments“, WHEN `GET /bot/categories`, THEN stehen genau die normale und die von „Credit Card
      Payments“ in der Antwort, in der Folge der Liste (Erwartung als Literal). Die Vorschau auf jede andere ergibt
      422 `category_not_found`.
- [ ] GIVEN eine leere Liste, WHEN `GET /bot/categories`, THEN 200 mit leerer Liste.
- [ ] Die bestehenden Tests zu den Bob-Grenzen (500 € je Buchung, 500 € und 10 Commits je Berliner Tag, 31 Tage,
      10 Anfragen je Minute, kein Flag) laufen unverändert grün; der Diff ändert keine dieser Grenzen und keinen dieser
      Tests außer dem Aufbau der Kategorien in der Fixture.
- [ ] Im Code gibt es keinen Kategorien-Cache für Bob mehr (`grep` nach `BotCategoryCache`, `categoriesTtl`,
      `botCommitGroupOf` im Outcome). Die Live-Verdrahtung in `liveDepsOn` ist per Verhalten oder Strukturwächter mit
      Gegenbeweis belegt (Test-Doktrin Punkt 3).
- [ ] `docs/bot-api.md` und README ledger nennen BBs Liste als Quelle; ADR 0097 hat den Nachtrag.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Sicherheitsgrenze: Der Verifier prüft die Bob-Grenzen eigens, wie bei ledger-xeza9.
- Verfeinert am 2026-12-06 am Code nach budgeting-h5n8x. Entschieden ohne Rückfrage, weil es das heutige Verhalten
  erhält: Bob bekommt „Inflow: Ready to Assign“ weiter nicht, der Commit prüft weiter nur das Deaktivieren.
  Neu für Bob: nicht lesbare Kategorien heißen 503 `category_state_unavailable` statt 502 `ynab_unavailable`
  (steht so schon im ersten Entwurf der Task, Folge für `docs/bot-api.md` und Prüfliste).
- Baustein: `Budgeting.Categories.pickerEntries None list` liefert aus der Liste schon `YnabCategory list` mit
  Gruppennamen und die Zuordnung (Gruppe, Kategorie), in der Form von `BotCategories`. Es enthält „Inflow: Ready to
  Assign“ und ausgeblendete; `selectableBotCategories` (`src/Server/Ledger/Bot/Domain.fs:100`) filtert beides wie
  heute. Lesen der Liste: `CategoryList.loadWith connect` (Fehler als Satz, Log nur Typname).
- Fundstellen: `src/Server/BotApi.fs` (Cache 171-265, Vorschau 420-455, Commit 487-505, Liste 611-628, Verdrahtung
  708-735), `src/Server/Ledger/Bot/Domain.fs:95-175`, `src/Tests/BotApiTests.fs` (acht Stellen zum Cache).
- Bob selbst merkt keinen Unterschied in der Form der Antworten.
- Mit budgeting-w6s2a teilt die Task keine Server-Datei (hier `BotApi.fs` und `Ledger/Bot/Domain.fs`, dort `Api.fs`, `Budgeting/Categories.fs`, `Validation.fs`); beide können in dieselbe Welle. `Categories.pickerEntries` nur aufrufen, nicht ändern.
