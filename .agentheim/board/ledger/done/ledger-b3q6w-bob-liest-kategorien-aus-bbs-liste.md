---
id: ledger-b3q6w
title: "Bob liest Kategorien aus BBs Kategorienliste: Liste, Vorschau und Commit ohne YNAB-Aufruf und ohne Cache"
status: done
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

## Outcome

Bob liest seine Kategorien aus BBs Kategorienliste, ohne YNAB-Aufruf und ohne Cache.

- `src/Server/BotApi.fs`: `BotDeps.LoadCategoryList` (live `Budgeting.CategoryList.loadWith Persistence.getConnection`)
  ersetzt `LoadCategories`. `botCategoriesOf` filtert die Liste auf Art `Normal` und ruft `Categories.pickerEntries None`
  (nur Aufruf, keine Änderung an `Budgeting/Categories.fs`). `readCategoryState` liest Liste und Zustand zusammen; ist
  eins nicht lesbar, antworten Liste, Vorschau und Commit 503 `category_state_unavailable`, Grund nur im Log. Der Commit
  liest beides vor dem Start und unter `bookingGate` und nimmt die Gruppe aus der Liste (`botCategoryGroupIn`).
  Entfernt: `BotCategoryCache`, `categoriesTtl`, `cachedCategories`, `botCategoriesVia`, `BotPreview.CategoryGroupId`,
  der 502-Zweig `ynab_unavailable` beim Lesen der Kategorien.
- `src/Server/Ledger/Bot/Domain.fs`: `botCommitGroupOf` entfernt, Kommentar von `checkBotCategoryActive` angepasst.
  `selectableBotCategories` unverändert.
- `grep -rn "BotCategoryCache\|categoriesTtl\|botCommitGroupOf\|botCategoriesVia\|cachedCategories\|CategoryGroupId" src docs`:
  0 Treffer.
- `docs/bot-api.md`: Abschnitt „Kategorien-Cache und Drosselung“ heißt jetzt „Drosselung“; neuer Abschnitt „Herkunft
  der Kategorien“ (BBs Liste, neue YNAB-Kategorie nach dem nächsten Spiegel-Lauf); Cache-Satz und Absatz zur Gruppe aus
  dem Cache ersetzt; `ynab_unavailable` steht nicht mehr in der Datei.
- ADR 0097: Nachtrag im ADRS-Block (an die bestehende Datei anhängen, keine neue Nummer).

Tests (`src/Tests/BotApiTests.fs`, Fixture baut jetzt eine `CategoryList` statt `BotCategories`):
- Kriterium 1 und 2: „ohne YNAB-Token liefern Liste und Vorschau die Kategorien aus BBs Liste, der Commit bucht und
  meldet nur den Push“ (Push-Port scheitert mit Unauthorized; Liste 200 mit Literal, Vorschau 200, Commit 200
  `pushed_to_ynab: false`, eine Buchung, ein YNAB-Aufruf = der Push). `BotDeps` hat keinen YNAB-Port für Kategorien.
- Kriterium 3: „Commit sofort nach dem Wechsel der Kategorie in eine deaktivierte Gruppe ergibt 422
  category_deactivated“. Rot vor der Änderung belegt: dieselbe Lage gegen den alten Code (LoadCategories liefert nach
  der Vorschau die neue Gruppe, Commit ohne Zeitsprung) ergab 200 statt 422, weil `TryGetValid` den alten Cache-Stand
  lieferte. Mutante „Gruppe immer None“ macht ihn rot.
- Kriterium 4: „BBs Kategorienliste nicht lesbar: …“ mit Lader wirft (echtes `CategoryList.loadWith` mit werfender
  Verbindung) und Lader meldet Fehler; je 503 für Liste, Vorschau, Commit, kein Text der Ausnahme, keine Vorschau,
  Commit nicht begonnen, danach bucht derselbe Commit.
- Kriterium 5: „GET /bot/categories bietet aus BBs Liste nur die normale und die Kreditkarten-Kategorie, in der Folge
  der Liste“ mit allen neun Fällen, Erwartung als Literal, Vorschau auf jede der sieben anderen 422 `category_not_found`.
- Kriterium 6: „leere Kategorienliste: die Liste ist 200 und leer, die Vorschau 422 category_not_found“.
- Kriterium 8, Live-Verdrahtung: „die echte Umgebung liest BBs Kategorienliste aus der Datenbank“ (`liveDeps` mit Token,
  Liste per `CategoryList.upsertOn` in die In-Memory-DB, `GET /bot/categories` enthält die Kategorie). Gegenbeweis:
  `LoadCategoryList` in `liveDepsOn` auf eine leere Liste gestellt, der Test wird rot; zurückgedreht. Der
  Strukturwächter `isBotPushWired` (`src/Tests/StructureGuardTests.fs`) prüft nur noch den Push; Regex und
  Gegenbeweis-Zeilen zu `botCategoriesVia` sind entfernt, weil der Anschluss jetzt per Verhalten belegt ist.
- Angepasst: der Cache-Test, der 502-Test, der Cache-Verschiebe-Test und der `botCategoriesVia`-Test entfallen
  (ersetzt durch die obigen). „Commit nach dem Deaktivieren der Gruppe …“ verliert die Zusicherung „kein neuer
  YNAB-Abruf“, „eine in BB deaktivierte Kategorie fehlt ab der nächsten Anfrage …“ prüft jetzt, dass Liste und Zustand
  je Anfrage gelesen werden. `BotDomainTests`: Test zu `botCommitGroupOf` entfernt. `LedgerCashBookingTests`: BotDeps
  mit `LoadCategoryList`.
- Bob-Grenzen (Kriterium 7): Kein Grenztest geändert (500 € je Buchung, Tagesgrenze 500 €/10 Commits, 31 Tage, 10
  Anfragen je Minute, gesperrter Deckel, kein Flag). Die Tests „gesperrter Deckel …“ und „Rumpf über 8192 Bytes …“
  zählen weiter `env.CategoryLoads`, jetzt das Lesen der Liste; Text und Zusicherung unverändert, nur der Port in der
  Fixture ist ein anderer. Keine Konstante in `Ledger/Bot/Domain.fs` oder `ServerConfig` berührt.

Gate: `./verify.sh` endet mit `VERIFY: PASS (dotnet 6579 grün, node 465 grün, …)`. Zwei Läufe davor waren rot nur am
Strukturwächter, weil der erste Lauf `Tests.dll` gebaut hatte, während ich `StructureGuardTests.fs` änderte (Datei
älter als die DLL, kein Neubau); nach `touch` grün. Der Schritt test:scripts wartete einmal auf die Sperre des
parallelen Laufs in budgeting-w6s2a.

README-Delta: `npm run check:readme-delta -- --bc ledger --delta …` Exit 0, ohne Treffer von Prüfung 7. Ganz
nachlesen: `## Ereignisse: EntryImportedFromIng` (gemeinsam `date`, `payee`): passt, kein Bezug zu Bob.

Für die Prüfliste:
- (b) Bob-Antwort bei nicht lesbaren Kategorien: vorher 502 `ynab_unavailable` mit dem YNAB-Grund im Rumpf, nachher
  503 `category_state_unavailable` mit „BBs Kategorie-Zustand ist nicht lesbar, Bob kann gerade nicht buchen“. Grund:
  von der Task so vorgegeben. Wer Bob betreibt, sollte prüfen, ob Bob 503 wie 502 als „später erneut“ behandelt.
- (d) Nach dem Deploy mit echten Daten: `GET /bot/categories` zeigt dieselben Kategorien wie vorher (ohne „Inflow:
  Ready to Assign“, mit den Kreditkarten-Kategorien), in der Reihenfolge der Seite Kategorien.

Kann-Sammlung ledger:
- `selectableBotCategories` filtert weiter auf den Gruppennamen „Internal Master Category“, obwohl `botCategoriesOf`
  schon nur Art `Normal` durchlässt; der Namensfilter ist jetzt doppelt und könnte entfallen.
- Die Tests „gesperrter Deckel …“ und „Rumpf über 8192 Bytes …“ nennen in ihren Meldungen noch „keine Kategorien von
  YNAB geladen“ / „kein YNAB-Aufruf“; gezählt wird jetzt das Lesen von BBs Liste. Bewusst nicht geändert (Kriterium 7).
