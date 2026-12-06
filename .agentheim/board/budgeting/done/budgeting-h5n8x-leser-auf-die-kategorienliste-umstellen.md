---
id: budgeting-h5n8x
title: "Kategorie-Picker, Seite Kategorien und Regel-Editor lesen BBs Kategorienliste, ohne YNAB-Aufruf"
status: done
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
Sichtbar ändert sich nichts: gleiche Einträge, gleiche Reihenfolge, gleiche Texte, kein neues Element. Die Liste ist
`Server.Budgeting.CategoryList` (`loadOn`).

**Picker** (`YnabApi.getCategories`, `Api.fs`, `Categories.pickerOptionsWith`)
- Kategorien, Gruppenname und Reihenfolge aus der Liste, ohne `getCategoriesPlaced`, ohne `getReadyToAssign`, ohne
  Token. Die Signatur des Endpunkts bleibt (`YnabBudgetId -> Async<YnabResult<YnabCategory list>>`), der Client und
  die Fixtures bleiben unverändert.
- Drin sind Kategorien der Art `Normal` und die eine der Art `ReadyToAssign` („Inflow: Ready to Assign“, wie heute
  über `withoutInternalCategories`). `Uncategorized` und `OtherInternal` fehlen.
- „In YNAB gelöscht“ fehlt, ebenso jede Kategorie einer in YNAB gelöschten Gruppe. „In YNAB ausgeblendet“ bleibt drin
  mit `Hidden = true` (der Picker zeigt sie unter „Versteckt“). Wirksam deaktivierte fehlen wie heute
  (`effectiveDeactivated`, ADR 0088 Nachtrag 2026-11-20); ist BBs Zustand nicht lesbar, gilt nichts als deaktiviert
  (`layoutBestEffort`, wie heute).
- Reihenfolge: Gruppen in der Folge der Liste, in der Gruppe zuerst BBs gemerkte Reihenfolge, dann die Folge der Liste
  (`orderWithin`). Kategorien ohne Gruppe am Ende.
- Verfügbar je Kategorie und Zu verteilen (an „Inflow: Ready to Assign“) kommen aus dem Lesepfad der Budget-Seite für
  den laufenden Monat nach Berliner Kalender: BBs abgeleitetes Verfügbar und Zu verteilen (`bbMonthOf`,
  `derivedToBeBudgeted`), also dieselben Zahlen wie auf der Budget-Seite. Jede Kategorie des Stands bekommt ihren
  Wert, auch eine ausgeblendete und eine, die die Budget-Seite wegen Deaktivieren weglässt. Der Picker liest nur den
  gespeicherten Stand: hat der laufende Monat keinen, wird nichts beobachtet und kein YNAB gerufen, alle Kategorien
  kommen mit `Available = None`. Dasselbe gilt, wenn der Stand nicht lesbar ist (Grund im Log, ohne `ex.Message`).
- Ist die Liste nicht lesbar, kommt `LocalReadFailed` mit einem deutschen Satz. Eine leere Liste ergibt `Ok []`.

**Seite Kategorien** (`Categories.groupsWith`, `CategoryApi.getCategoryGroups`)
- Gruppen und Kategorien aus der Liste, ohne `FetchGroups`, ohne Token und Budget. Wie heute fehlen: gelöschte und
  ausgeblendete Gruppen und Kategorien, alle Kategorien mit Art ungleich `Normal`, die Gruppe „Internal Master
  Category“ und die Gruppe „Credit Card Payments“ (`CreditCardPaymentsGroupName`). Zustand `Active` und BBs
  Reihenfolge wie heute (`arrangeGroups`). Ist BBs Zustand nicht lesbar, kommt wie heute ein Fehler.
- Die Schreibwege (`checkedWrite`, Deaktivieren einer Gruppe) lesen weiter `FetchGroups` aus YNAB, das ändert
  budgeting-w6s2a.
- Damit die Seite nach Anlegen, Umbenennen und Verschieben den neuen Stand zeigt, zieht `RefreshMirror`
  (`liveCategoryAdminPort`) nach einem gelungenen Schreiben auch die Liste nach: derselbe Abruf und derselbe Weg wie
  im Spiegel-Lauf (`getMirroredCategories`, `CategoryList.mirrorWith`). Bestes Bemühen wie heute. budgeting-w6s2a
  ersetzt das durch das Schreiben in derselben Anfrage.

**Regeln** (`RuleCommands.lookupCategoryName`, `Rules/CommandHandlers.fs`)
- Der Name kommt aus der Liste, ohne `YnabClient.getCategories`, ohne Token und Budget. Gültig ist eine Id, die im
  Picker stehen könnte: Art `Normal` oder `ReadyToAssign`, nicht in YNAB gelöscht. Ausgeblendete und in BB deaktivierte
  bleiben gültig (eine bestehende Regel lässt sich weiter ändern). Jede andere Id wird mit dem heutigen Satz zu
  `CategoryNotFound` abgelehnt.
- `RuleCommands.ynabPort` und `categoryNameIfKnown` (`Api.fs`, heute ohne Aufrufer) entfallen, wenn nichts sie mehr
  braucht.

**Was YNAB nicht mehr liefert, gilt als in YNAB gelöscht** (Spiegel-Lauf, `CategoryList.mirrorWith`)
- Heute behält eine Kategorie, die YNAB nicht mehr liefert, `deleted_in_ynab = 0`, ebenso jede beim Start nur aus
  `ledger_categories` übernommene (alte, in YNAB längst gelöschte Kategorien aus der Historie). Ohne diese Regel
  stünden sie nach der Umstellung im Picker und auf der Seite Kategorien.
- Nach einem erfolgreichen Abruf setzt der Upsert `deleted_in_ynab = 1` für jede Kategorie und Gruppe der Liste, die
  im Abruf fehlt. Liefert YNAB sie wieder, gilt YNABs Wert. Ein Abruf ohne eine einzige Gruppe markiert nichts.
- Der Schattenvergleich meldet „fehlt in YNAB“ nur für Zeilen, die noch nicht als gelöscht markiert sind. So zeigt der
  erste Lauf nach dem Deploy sie einmal, spätere Läufe nicht mehr.
- Damit ist auch die Reihenfolge festgelegt: was in YNAB fehlt, steht in keiner Auswahl (Fund aus dem Review-Lauf zu
  budgeting-c4t7k, geteilte `position`).

**Toter Endpunkt**
- `YnabApi.getPayees` entfällt samt Zeile in `RemotingEndpointNegativeTests` und Route in `scripts/layout-states.mjs`
  (ADR 0111 Punkt 10). `YnabClient.getPayees` bleibt (Übertrags-Payee, Neue Buchung).

Nicht in dieser Task: Bob (ledger-b3q6w). Schreibwege der Seite Kategorien (budgeting-w6s2a). Die Budget-Seite selbst
(Punkt 1 Stufe 2). `ResolveCategory` in „Neue Buchung“ (`Api.fs`, `LoadYnabCategories`): der Rückfall auf YNABs
Kategorien bleibt, bis der Push selbst ohne YNAB läuft (Punkt 4).

## Acceptance criteria
- [ ] GIVEN eine gefüllte Liste, kein Token in den Einstellungen und ein YNAB-Port, der bei jedem Aufruf scheitert,
      WHEN `getCategories` gerufen wird, THEN kommen die Kategorien der Liste mit Gruppennamen in der Reihenfolge der
      Liste, und der Port wurde nicht gerufen (Handler-Test, Port als Funktionswert mit Zähler).
- [ ] GIVEN ein gespeicherter Stand des laufenden Monats, ein Soll und eine Buchung im Kassenbuch, WHEN der Picker
      lädt, THEN trägt jede Kategorie des Stands (auch eine ausgeblendete) dasselbe Verfügbar, das `getBudgetMonth` für
      diesen Monat zeigt, und „Inflow: Ready to Assign“ dasselbe Zu verteilen.
- [ ] GIVEN kein Stand für den laufenden Monat, WHEN der Picker lädt, THEN kommen alle Kategorien mit `Available =
      None`, es wird kein Stand geschrieben und YNAB nicht gerufen.
- [ ] GIVEN eine deaktivierte Kategorie, eine Kategorie in einer deaktivierten Gruppe, eine in YNAB ausgeblendete, eine
      in YNAB gelöschte, eine in einer gelöschten Gruppe, „Inflow: Ready to Assign“, „Uncategorized“ und eine
      `OtherInternal`, WHEN der Picker lädt, THEN stehen genau die ausgeblendete (`Hidden = true`) und „Inflow: Ready
      to Assign“ darin (Test mit den erwarteten Einträgen als Literale).
- [ ] GIVEN eine Gruppe mit gemerkter Reihenfolge in BB und eine ohne, WHEN der Picker lädt, THEN folgt die erste BBs
      Reihenfolge, die zweite der Folge der Liste, und die Gruppen stehen in der Folge der Liste.
- [ ] GIVEN eine nicht lesbare Liste, WHEN `getCategories` gerufen wird, THEN kommt `LocalReadFailed` mit einem
      deutschen Satz ohne Text der Ausnahme (Zeile in `RemotingEndpointNegativeTests` statt „ohne Token Fehler“).
- [ ] GIVEN derselbe scheiternde YNAB-Port und kein Token, WHEN die Seite Kategorien lädt, THEN stehen alle Gruppen mit
      ihren Kategorien, Zustand `Active` und BBs Reihenfolge da, ohne YNAB-Aufruf; ausgeblendete und gelöschte Gruppen
      und Kategorien, interne Kategorien, „Internal Master Category“ und „Credit Card Payments“ fehlen.
- [ ] GIVEN ein Fake-Port, der eine Kategorie in YNAB anlegt, WHEN `saveCategory` gelingt und danach
      `getCategoryGroups` gerufen wird, THEN steht die neue Kategorie in der Antwort, ohne dass ein Spiegel-Lauf des
      Kassenbuchs lief. Die Verdrahtung in `liveCategoryAdminPort` ist per Verhalten oder Strukturwächter mit
      Gegenbeweis belegt (Test-Doktrin Punkt 3).
- [ ] GIVEN derselbe scheiternde YNAB-Port und kein Token, WHEN eine Regel mit einer Kategorie aus der Liste angelegt
      oder geändert wird, THEN gelingt es und die Regel trägt den Namen aus der Liste; eine Id, die nicht in der Liste
      steht, eine in YNAB gelöschte und „Uncategorized“ werden mit dem heutigen Satz abgelehnt; eine ausgeblendete und
      eine deaktivierte gelingen.
- [ ] GIVEN eine Liste mit einer Kategorie und einer Gruppe, die im Abruf fehlen, WHEN der Spiegel-Lauf mit einem
      erfolgreichen Abruf läuft, THEN tragen beide `deleted_in_ynab = 1`, der Vergleich dieses Laufs meldet sie als
      „fehlt in YNAB“, der nächste Lauf nicht mehr; liefert YNAB die Kategorie wieder, ist sie nicht mehr gelöscht.
- [ ] GIVEN ein Abruf ohne Gruppen, WHEN der Spiegel-Lauf läuft, THEN wird nichts als gelöscht markiert.
- [ ] `YnabApi.getPayees` gibt es nicht mehr in `src/Shared`, Server, Negativtabelle und `scripts/layout-states.mjs`;
      `npm run test:scripts` ist grün.
- [ ] Die Playwright-Fixtures für `getCategories` liefern weiter dieselbe Form; kein Browser-Test ändert sein
      erwartetes Bild.
- [ ] README budgeting und categorization nennen die Liste als Quelle von Picker, Seite Kategorien und Regeln, die
      Regel „fehlt in YNAB gilt als gelöscht“ und dass `loadOn` jetzt Leser hat. ADR 0111 bekommt einen Nachtrag zu
      dieser Regel.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Folgen, die Roman kennen muss (Prüfliste nach dem Bau):
  - Eine Kategorie, die direkt in YNAB angelegt oder umbenannt wird, erscheint im Picker erst nach dem nächsten
    Spiegel-Lauf.
  - Verfügbar im Picker ist BBs Zahl wie auf der Budget-Seite, nicht mehr YNABs Live-Wert: eine in BB erfasste Buchung
    zählt sofort, eine Zuweisung direkt in YNAB erst nach dem Nachziehen.
  - Am Monatsersten zeigt der Picker kein Verfügbar, bis der neue Monat einen Stand hat (erstes Öffnen der
    Budget-Seite oder die Übernahme im Hintergrund).
- Stellt Punkt 1 Stufe 2 die Budget-Seite auf BBs Kette um, folgt der Picker ohne eigenes Zutun.
- Verfeinert am 2026-12-06 am Code. Entschieden ohne Rückfrage, weil es das heutige Bild erhält: „fehlt in YNAB gilt
  als gelöscht“, `RefreshMirror` zieht die Liste mit nach, „Inflow: Ready to Assign“ bleibt im Picker (der erste
  Entwurf der Task schloss alle internen aus), „Credit Card Payments“ fehlt auf der Seite Kategorien.
- Fundstellen: `Api.fs` (`getCategories` um Zeile 677, `getPayees` 691, Regeln 710, Seite Kategorien 2062 und 2087),
  `Budgeting/Categories.fs` (`groupsWith` 62, `pickerOptionsWith` 340), `Budgeting/CategoryList.fs` (`loadOn`,
  `upsertOn`, `compareLists`, `mirrorWith`), `Budgeting/QueryHandlers.fs` (`budgetMonthWithChain`, `pageMonthOf`: der
  Zweig ohne Stand beobachtet, den darf der Picker nicht nehmen), `Rules/CommandHandlers.fs:18-45`,
  `Shared/Budgeting.fs` (`pickerCategories`, `flatCategoryOrder`, `effectiveDeactivated`), `YnabClient.fs`
  (`interpretCategoryGroupsResponse` als Vorlage der Filter, 2634), Client `State.fs:1100`. Tests heute:
  `CategoryLayoutTests.fs`, `CategoryGroupLayoutTests.fs`, `RuleCommandHandlerTests.fs`, `CategoryListTests.fs`.
- Gemeinsame Dateien mit budgeting-w6s2a (`Budgeting/Categories.fs`, `Api.fs`) und ledger-b3q6w (`Api.fs`): nicht in
  derselben Welle.

## Outcome

Picker (`YnabApi.getCategories`), Seite Kategorien (`CategoryApi.getCategoryGroups`) und Anlegen/Ändern einer Regel lesen BBs Kategorienliste, ohne Token und ohne YNAB-Aufruf. Sichtbar bleibt alles gleich (Einträge, Reihenfolge, Texte, Fixtures unverändert).

- `src/Server/Budgeting/CategoryList.fs`: `rowsAfterFetch` (fehlt im Abruf: `deleted_in_ynab = 1`, leerer Abruf markiert nichts), `compareLists` meldet „fehlt in YNAB“ nur für unmarkierte Zeilen, `selectableCategories` (Normal und ReadyToAssign, ohne gelöscht und ohne gelöschte Gruppe), `categoryPageGroups` (Filter wie `interpretCategoryGroupsResponse`), `loadWith` mit `CategoryListUnreadableText` (Log nur Typname), `portWith connect` (`livePort` = `portWith Core.getConnection`), `mirrorWith` lädt einmal, vergleicht, markiert beim Upsert.
- `src/Server/Budgeting/QueryHandlers.fs`: `pickerFiguresWith` (gespeicherter Stand, `bbMonthOf` mit Faltung und Kassenbuch-Aktivität; ohne Stand `None`, beobachtet nicht, schreibt nicht).
- `src/Server/Budgeting/Categories.fs`: `pickerEntries`, `pickerOptionsWith` (Liste, Zahlen, Layout), `groupsWith connect` (nur Liste und Layout), `refreshMirrorWith` mit `getMirroredCategories`-Ergebnis, `ledger_categories` und Liste.
- `src/Server/Rules/CommandHandlers.fs`: `CategorySource` und `categoryListSource` statt `YnabPort`/`ynabPort`.
- `src/Server/Api.fs`: `categoryPickerWith` (Berliner laufender Monat), `getCategories` ohne Token, `getPayees` entfernt, `liveRuleCategories` statt `liveCategoryPort`, `categoryNameIfKnown` entfernt, `getCategoryGroups` ohne Settings, `RefreshMirror` in `liveCategoryAdminPort` mit `getMirroredCategories` und `CategoryList.mirrorWith CategoryList.livePort`.
- `src/Shared/Api.fs`: `getPayees` entfernt; `scripts/layout-states.mjs`: Route entfernt. `src/Server/YnabClient.fs`: `getReadyToAssign` entfernt (kein Aufrufer mehr, `YnabClient.getPayees` bleibt).

Tests (Expecto): `src/Tests/CategoryPickerListTests.fs` (neu: Liste ohne Stand und ohne YNAB in Folge der Liste, Verfügbar und Zu verteilen gleich `budgetMonthWithLedger` mit Stand, Soll 40 und Buchung −25, alle Fälle als Literale, Reihenfolge gemerkt/ungemerkt, nicht lesbare Liste, leere Liste), `CategoryListTests.fs` (Markieren, leerer Abruf, Vergleich, Spiegel-Lauf auf eigener DB über drei Läufe, Auswahl und Seite als Literale), `CategoryAdminTests.fs` (Seite ohne Token mit scheiterndem Port und Literal-Erwartung, neue Kategorie nach `saveCategory` ohne Spiegel-Lauf), `RuleCommandHandlerTests.fs` (über `Server.Api.rulesApi` ohne Token: Liste gültig, ausgeblendet und deaktiviert gelingen, fremd, gelöscht, Uncategorized `CategoryNotFound`; nicht lesbare Liste). Negativtabelle: `getPayees` entfernt, `getCategories` und `getCategoryGroups` prüfen ohne Einrichtung Ok und unlesbare Liste als Satz. `CategoryLayoutFixture` legt das Listen-Schema an und hat `fillList`.

Live-Anschlüsse (Test-Doktrin Punkt 3): `ynabApi.getCategories` (Einzeiler `categoryPickerWith Persistence.getConnection liveLedgerActivityPort DateTime.UtcNow liveBerlinZone.Value`) und `RefreshMirror` in `liveCategoryAdminPort` per Strukturwächter `apiWirings` mit Gegenbeweisen (andere DB, ohne Kassenbuch, feste Uhr, UTC, ohne Liste, ohne YNAB-Abruf, Liste nicht nachgezogen, andere Listen-DB, feste Uhr der Liste); `liveRuleCategories` per Verhalten (Test über `rulesApi` auf der Anwendungs-DB); `categoryApiWith.getCategoryGroups` per Verhalten (eigene DB). Gegenproben lokal, alle rot gesehen und zurückgedreht: Markieren aus (`when false`), Schutz leerer Abruf entfernt, Vergleichsfilter `DeletedInYnab` entfernt, Zu verteilen an RTA `None`, Zahlen ohne `bbMonthOf`, Filter gelöschte Gruppe entfernt, `mirrorList` in `refreshMirrorWith` entfernt, Regeln ohne `selectableCategories`, `liveRuleCategories` mit leerer Liste. Kein Überlebender für diese neun Mutanten.

`./verify.sh`: VERIFY: PASS (dotnet 6579 grün, 17 opt-in übersprungen, node 465 grün, Build, guard:classes, guard:tokens). Kein Dev-Server auf 5081/5181.

README-Gate: `npm run check:readme-delta -- --bc budgeting` Exit 0 (vier `replace`: Seite Kategorien, Deaktiviert, Kategorienliste, Schattenvergleich; „Ganz nachlesen: keine Einträge“). `--bc categorization` Exit 0 („Available“ ersetzt, „Kategorie einer Regel“ angehängt; „Ganz nachlesen: keine Einträge“). Kein `--keep`.

Delta für die README von categorization (der Block README_DELTA trägt nur budgeting; bitte dieses Delta auf `.agentheim/knowledge/contexts/categorization/README.md` anwenden, geprüft mit Exit 0):

```json
[
 {
  "document": "README.md",
  "section": "Ubiquitous language",
  "ops": [
   {
    "op": "replace",
    "anchor": "Available",
    "expected": "- **Available** — der aktuelle Budgetwert einer Kategorie (YNAB `balance`, das \"Available\"\n  des laufenden Monats), als `Money option` (None = keine Zahl zeigen). Im Kategorie-Picker\n  rechtsbündig und farbcodiert (grün >0 / rot <0 / neutral =0) hinter dem Namen, damit \"passt\n  diese Buchung hier rein\" am Zuweisungspunkt entscheidbar ist. So frisch wie der letzte\n  Kategorien-Load, kein Live-Refresh pro Zeile. **Ausnahme \"Inflow: Ready to Assign\":** deren\n  eigenes `balance` ist ein interner Akkumulator (Fantasiewert); stattdessen zeigt sie den\n  echten Ready-to-Assign des Monats (`to_be_budgeted`), via `applyReadyToAssign` (ADR 0011).",
    "body": "- **Available** — das Verfügbar einer Kategorie im laufenden Monat nach Berliner Kalender, als `Money option` (None = keine Zahl zeigen). Seit budgeting-h5n8x ist es BBs Zahl wie auf der Budget-Seite (Vortrag aus dem gespeicherten YNAB-Stand, BBs Soll, Aktivität aus dem Kassenbuch): eine in BB erfasste Buchung zählt sofort, eine Zuweisung direkt in YNAB erst nach dem Nachziehen. Hat der laufende Monat noch keinen Stand (etwa am Monatsersten bis zum ersten Öffnen der Budget-Seite oder zur Übernahme im Hintergrund), tragen alle Kategorien `None`. Im Kategorie-Picker rechtsbündig und farbcodiert (grün >0 / rot <0 / neutral =0) hinter dem Namen, damit \"passt diese Buchung hier rein\" am Zuweisungspunkt entscheidbar ist. So frisch wie der letzte Kategorien-Load, kein Live-Refresh pro Zeile. „Inflow: Ready to Assign“ zeigt BBs Zu verteilen des Monats, dieselbe Zahl wie die Budget-Seite (ADR 0011)."
   },
   {
    "op": "append",
    "body": "- **Kategorie einer Regel** (budgeting-h5n8x, ADR 0111 Punkt 5): Anlegen und Ändern einer Regel schlagen den Namen der Kategorie in BBs Kategorienliste nach (Context `budgeting`, `CategoryList.selectableCategories`, `RuleCommands.categoryListSource`), ohne Token, Budget und YNAB-Aufruf. Gültig ist eine Kategorie, die ein Picker anbieten könnte: Art `Normal` oder „Inflow: Ready to Assign“, nicht in YNAB gelöscht und nicht in einer in YNAB gelöschten Gruppe; in YNAB ausgeblendete und in BB deaktivierte bleiben gültig, damit sich eine bestehende Regel weiter ändern lässt. Jede andere Id, auch „Uncategorized“, lehnt BB mit `CategoryNotFound` ab, eine nicht lesbare Liste mit `CategoryLookupFailed` \"Kategorienliste nicht lesbar.\". Ändern fragt die Liste nur, wenn sich die Kategorie wirklich ändert. Wiederherstellen fragt sie nie. Eine direkt in YNAB angelegte oder umbenannte Kategorie kennt die Liste erst nach dem nächsten Spiegel-Lauf."
   }
  ]
 }
]
```

ADR: Der Block ADRS trägt ADR 0111 vollständig mit angehängtem Abschnitt „Nachtrag 2026-12-06 (budgeting-h5n8x)“. Er ersetzt die bestehende Datei `0111-bb-fuehrt-die-stammdaten.md`, keine neue Nummer.

### Entschieden ohne Roman
- Kategorien ohne Gruppe (nur aus `ledger_categories` übernommen): vorher nicht im Picker (kamen aus YNAB), nachher am Ende mit leerem Gruppennamen, solange nicht als gelöscht markiert. Grund: Task „Kategorien ohne Gruppe am Ende“; nach dem ersten Spiegel-Lauf sind sie ohnehin markiert.
- Kategorien einer in YNAB ausgeblendeten Gruppe bleiben im Picker, `Hidden` nur nach dem Merkmal der Kategorie. Grund: wie heute (YNABs Antwort trug nur das Merkmal der Kategorie).
- Regeln: auch eine Kategorie einer in YNAB gelöschten Gruppe wird abgelehnt. Vorher (Task): „nicht in YNAB gelöscht“. Grund: Task sagt „eine Id, die im Picker stehen könnte“, dieselbe Funktion `selectableCategories`.
- Seite Kategorien bei nicht lesbarer Liste: Meldung „BB-Daten nicht lesbar: Kategorienliste nicht lesbar.“ (über `ynabErrorText` wie BBs Zustand). Grund: gleicher Weg wie der bestehende Fehler bei nicht lesbarem Zustand.
- `YnabClient.getReadyToAssign` entfernt. Grund: einziger Aufrufer war der alte Picker, totes Netzziel.
- Wirft im Spiegel-Lauf der Vergleich (nicht das Laden), markiert der Upsert trotzdem. Grund: die eigene Liste ist gelesen, das Markieren hängt nicht am Festhalten des Vergleichs.
- Kriterium 1 „YNAB-Port mit Zähler“: `categoryPickerWith` hat weder Settings noch einen YNAB-Port, YNAB ist strukturell nicht erreichbar. Der Test zählt stattdessen die Kassenbuch-Aufrufe (ohne Stand 0) und prüft, dass weder Stand noch Ereignis geschrieben wurde.

### Folgen für die Prüfliste (aus der Task, für Roman)
- Eine direkt in YNAB angelegte oder umbenannte Kategorie erscheint im Picker erst nach dem nächsten Spiegel-Lauf.
- Verfügbar im Picker ist BBs Zahl wie auf der Budget-Seite: eine in BB erfasste Buchung zählt sofort, eine Zuweisung direkt in YNAB erst nach dem Nachziehen.
- Am Monatsersten zeigt der Picker kein Verfügbar, bis der neue Monat einen Stand hat.
- Der erste Spiegel-Lauf nach dem Deploy meldet im Server-Log einmal „fehlt in YNAB n“ für die alten, nur aus `ledger_categories` übernommenen Kategorien und markiert sie.

### Kann-Zeilen
- `Shared.Domain.categoriesForPicker` und `applyReadyToAssign` haben keinen Produktionsaufrufer mehr (nur Tests); der Doc-Kommentar an `YnabCategory.Available` beschreibt noch YNABs `balance`.
- `YnabApi.getCategories` trägt die nicht mehr gebrauchte Budget-Id (bewusst, Vertrag bleibt).
- Meldung der Seite doppelt „nicht lesbar“ („BB-Daten nicht lesbar: Kategorienliste nicht lesbar.“).
