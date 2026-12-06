---
id: budgeting-w6s2a
title: "Schreibwege der Seite Kategorien schreiben in BBs Kategorienliste: mit YNAB-Ziel zuerst YNAB und dessen Id, ohne YNAB-Ziel nur BB mit eigener Id"
status: done
type: feature
context: budgeting
created: 2026-12-06
completed:
depends_on: [budgeting-c4t7k, budgeting-h5n8x]
blocks: []
tags: [etappe-4, ohne-ynab, stammdaten, kategorien, schreibweg, server]
related_adrs: ["0111", "0088", "0106", "0101"]
related_research: []
prior_art: [budgeting-nyx75, budgeting-sn2sn, budgeting-wyhhr]
---

## Why
Etappe 4 Punkt 2 (ADR 0111 Punkt 2 und 7). Anlegen, Umbenennen und Verschieben einer Kategorie und das Anlegen und
Umbenennen einer Gruppe gehen heute zuerst zu YNAB. Geprüft wird gegen YNABs Liste (`FetchGroups`), danach holt
`RefreshMirror` die ganze Liste noch einmal aus YNAB (seit budgeting-h5n8x auch für BBs Kategorienliste). YNAB vergibt
die Id. Das Deaktivieren liest das Verfügbare live aus YNAB (`FetchMonth`). Ohne YNAB scheitert alles. Die Befehle
sollen BBs Liste selbst schreiben und ohne YNAB-Ziel allein in BB laufen, damit Etappe 4 Punkt 7 nur noch den Schalter
umlegt.

## What
**Eine Entscheidung „YNAB-Ziel aktiv“**
- Eine Funktion entscheidet es. In dieser Task: Token und Budget sind in den Einstellungen gesetzt. Punkt 7 hängt sie
  an den Schalter „ohne YNAB“. Kein anderer Ort trifft die Entscheidung für die Kategorie-Befehle; `withPort` in
  `categoryApiWith` lehnt ohne Token nicht mehr ab.

**Prüfen gegen BBs Liste** (`CategoryList`, statt `FetchGroups`)
- BB prüft in beiden Fällen selbst, vor jedem YNAB-Aufruf, und sammelt alle Fehler einer Anfrage (`Validation.fs`):
  Name nicht leer; Kategorie- und Gruppenname höchstens 50 Zeichen; Kategoriename eindeutig in der Gruppe und
  Gruppenname eindeutig unter den Gruppen, je ohne Unterschied der Schreibweise; Anlegen in oder Verschieben in eine
  deaktivierte Gruppe abgelehnt; unbekannte Kategorie oder Gruppe abgelehnt.
- Für die Eindeutigkeit zählen alle nicht gelöschten Zeilen der Liste, auch in YNAB ausgeblendete und in BB
  deaktivierte (ein ausgeblendeter Name wird mit dem Schalter zu einer deaktivierten Kategorie, ADR 0111 Punkt 8).
- Nicht änderbar und kein Ziel: Kategorien mit Art ungleich `Normal`, die Gruppe „Internal Master Category“, die Gruppe
  „Credit Card Payments“, in YNAB gelöschte und ausgeblendete Gruppen und Kategorien (was die Seite nicht zeigt,
  `categoryPageGroups`). Sie gelten wie unbekannt.
- Meldungen: die vorhandenen Sätze gelten weiter („Bitte einen Namen eingeben.“, „In der Gruppe <Gruppe> gibt es schon
  eine Kategorie <Name>.“, „Eine Gruppe <Name> gibt es schon.“, „Gruppe <Name> ist in BB deaktiviert.“). Neu ist nur
  die Länge des Kategorienamens: „Der Name einer Kategorie hat höchstens 50 Zeichen.“ Bei `GroupNameTooLongText`,
  `UnknownGroupText` und `UnknownCategoryText` entfällt der Bezug auf YNAB („(YNAB-Grenze)“, „in YNAB“): „Der Name
  einer Gruppe hat höchstens 50 Zeichen.“, „Die Gruppe gibt es nicht mehr. Seite neu laden.“, „Die Kategorie gibt es
  nicht mehr. Seite neu laden.“ Alle stehen wie heute am Feld (Styleguide §5), kein Toast.

**Schreiben**
- Mit YNAB-Ziel: zuerst der Aufruf zu YNAB wie heute. Bei Erfolg schreibt der Befehl in derselben Anfrage die Zeile in
  BBs Liste (neue Kategorie oder Gruppe mit YNABs Id, neuer Name, neue Gruppe) und den Namen samt Gruppennamen in
  `ledger_categories`, ohne zweiten Abruf. `RefreshMirror` und `refreshMirrorWith` entfallen. Bei einem YNAB-Fehler
  bleibt alles unverändert und die Meldung ist die heutige.
- Ohne YNAB-Ziel: kein YNAB-Aufruf. Eine neue Kategorie oder Gruppe bekommt eine Guid von BB.
- Stelle: eine neue Kategorie steht am Ende ihrer Gruppe, eine verschobene am Ende der neuen Gruppe, eine neue Gruppe
  am Ende der Gruppen (ADR 0111 Punkt 9). Art `Normal`, nicht ausgeblendet, nicht gelöscht.
- Umbenennen einer Gruppe zieht den Gruppennamen aller ihrer Kategorien in `ledger_categories` nach.
- Liste und `ledger_categories` schreibt der Befehl nacheinander; scheitert das lokale Schreiben nach einem gelungenen
  YNAB-Aufruf, meldet BB „In YNAB gespeichert, in BB noch nicht sichtbar. Der nächste Spiegel-Lauf zieht es nach.“,
  der Grund steht im Log ohne Text der Ausnahme.

**Deaktivieren** (Kategorie und Gruppe, statt `FetchMonth` und `FetchGroups`)
- Verfügbar kommt aus dem gespeicherten Stand des laufenden Berliner Monats, als BBs Zahl wie auf der Budget-Seite
  (`QueryHandlers.pickerFiguresWith`, gebaut in budgeting-h5n8x). Künftige Zuweisungen wie heute aus BBs Faltung.
- Hat der laufende Monat keinen Stand oder ist er nicht lesbar, lehnt BB ab und schreibt nichts: „Der laufende Monat
  hat in BB noch keinen Stand, nicht deaktiviert. Die Budget-Seite einmal öffnen.“ Angezeigt auf demselben Weg wie
  heute `FutureAssignedUnreadableText`.
- Eine Kategorie, die in der Liste steht, aber nicht im Stand (heute angelegt), hat Verfügbar 0. Eine Kategorie, die
  nicht in der Liste steht oder nicht änderbar ist, ergibt wie heute „Kategorie nicht gefunden.“, eine solche Gruppe
  „Gruppe nicht gefunden.“.
- Die Kategorien einer Gruppe für die Prüfung sind die nicht gelöschten der Liste, auch einzeln deaktivierte und
  ausgeblendete, in BBs Reihenfolge wie heute.
- Aktivieren prüft weiter nichts.
- `CategoryPort` verliert `FetchGroups`, `FetchMonth` und `RefreshMirror`; übrig bleiben die vier Schreibaufrufe.

- Sichtbar ändert sich: kein zweiter YNAB-Abruf nach dem Speichern, die geänderten Sätze oben, und Deaktivieren am
  Monatsersten vor dem ersten Stand ist abgelehnt.

## Acceptance criteria
- [ ] GIVEN ein YNAB-Ziel und ein Fake-Port, der eine Kategorie mit Id anlegt, WHEN „Kategorie anlegen“ läuft, THEN
      steht die Kategorie mit dieser Id, Gruppe, Art `Normal` und Position am Ende der Gruppe in BBs Liste und mit
      Name und Gruppenname in `ledger_categories`, der Port wurde genau einmal gerufen (kein Lesen), und
      `getCategoryGroups` zeigt sie danach (Handler-Test).
- [ ] GIVEN ein YNAB-Ziel und ein Port, der scheitert, WHEN angelegt, umbenannt oder verschoben wird, THEN sind BBs
      Liste und `ledger_categories` unverändert und die Meldung ist die heutige.
- [ ] GIVEN kein YNAB-Ziel (Token leer), WHEN eine Kategorie und eine Gruppe angelegt werden, THEN tragen beide eine
      neue Guid, stehen am Ende, und der YNAB-Port wurde nicht gerufen.
- [ ] GIVEN kein YNAB-Ziel, WHEN umbenannt und in eine andere Gruppe verschoben wird, THEN trägt die Liste den neuen
      Stand (am Ende der neuen Gruppe) und `ledger_categories` den neuen Namen und Gruppennamen.
- [ ] GIVEN eine Gruppe wird umbenannt, THEN tragen alle ihre Kategorien in `ledger_categories` den neuen Gruppennamen.
- [ ] GIVEN eine Gruppe mit „Urlaub“, WHEN in ihr „urlaub“ angelegt oder eine andere Kategorie so umbenannt wird,
      THEN lehnt BB mit „In der Gruppe <Gruppe> gibt es schon eine Kategorie urlaub.“ ab, ohne YNAB-Aufruf; derselbe
      Name in einer anderen Gruppe ist erlaubt; ein in YNAB ausgeblendetes „Urlaub“ in derselben Gruppe sperrt den
      Namen, ein in YNAB gelöschtes nicht.
- [ ] GIVEN ein leerer Name, ein Kategoriename mit 51 Zeichen, ein Gruppenname mit 51 Zeichen, ein Verschieben in eine
      deaktivierte Gruppe, eine interne Kategorie und ein Ziel „Credit Card Payments“, THEN lehnt BB jeden Fall mit dem
      Satz aus „What“ ab, ohne YNAB-Aufruf; mehrere Fehler einer Anfrage kommen zusammen.
- [ ] GIVEN ein YNAB-Port, der bei jedem Lesen scheitert, und ein Stand des laufenden Monats in BB, WHEN eine Kategorie
      mit Verfügbar 0 deaktiviert wird, THEN gelingt es; hat sie Verfügbares oder eine künftige Zuweisung, lehnt BB wie
      heute mit Betrag ab. Dasselbe für eine Gruppe mit allen Gründen.
- [ ] GIVEN kein Stand für den laufenden Monat, WHEN eine Kategorie oder Gruppe deaktiviert wird, THEN lehnt BB mit dem
      Satz aus „What“ ab und schreibt nichts; Aktivieren gelingt.
- [ ] GIVEN ein gelungener YNAB-Aufruf und ein Wurf beim Schreiben der Liste, THEN kommt der Satz aus „What“ und kein
      Text der Ausnahme.
- [ ] Die Entscheidung „YNAB-Ziel aktiv“ steht an genau einer Stelle; die Kategorie-Befehle fragen nirgends sonst Token
      oder Budget ab (`grep` im Outcome). `CategoryPort` hat kein `FetchGroups`, `FetchMonth` und `RefreshMirror` mehr.
- [ ] Der Schattenvergleich meldet nach einem Anlegen, Umbenennen und Verschieben mit YNAB-Ziel und anschließendem
      Spiegel-Lauf (Fake-Abruf mit YNABs Stand nach den Aufrufen) keine Abweichung außer höchstens „Reihenfolge weicht
      ab“; tritt die auf, steht der Grund im Outcome (Handler-Test über beide Schritte).
- [ ] Die Live-Verdrahtung (`liveCategoryAdminPort`, `categoryApiWith`) ist per Verhalten oder Strukturwächter mit
      Gegenbeweis belegt; `RemotingEndpointNegativeTests` ist nachgezogen (ohne Token kein Fehler mehr, dafür
      ungültige Eingabe und unbekannte Id).
- [ ] README budgeting beschreibt den Schreibweg in beiden Fällen und sagt ausdrücklich, dass der Fall ohne YNAB-Ziel
      in der Produktion bis Etappe 4 Punkt 7 keinen Aufrufer hat; ADR 0088 hat den Nachtrag zu Punkt 1.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Der Fall „ohne YNAB-Ziel“ hat in der Produktion bis Punkt 7 keinen Aufrufer, weil dort Token und Budget gesetzt
  sind. Fehlt der Token dort doch einmal, legt BB eine Kategorie nur in BB an; YNAB kennt sie nicht und der Push einer
  Buchung mit ihr scheitert. Das ist die Folge von ADR 0111 Punkt 7 (Prüfliste nach dem Bau).
- Verfeinert am 2026-12-06 am Code nach budgeting-h5n8x. Entschieden ohne Rückfrage: vorhandene Sätze statt der drei
  neuen aus dem ersten Entwurf (sie sagten dasselbe), Deaktivieren ohne Stand wird abgelehnt statt YNAB zu fragen,
  `RefreshMirror` entfällt, ausgeblendete Namen sperren.
- Eigene Reihenfolge der Gruppen baut BB nicht (ADR 0111 Punkt 9).
- Targets (`WriteGoal`, `FetchCategoryGoals`) gehören zu Punkt 4 und Punkt 1, nicht hierher.
- Kein Wettlauf mit dem Spiegel-Lauf: seit dem Review zu budgeting-h5n8x markiert er nur, was vor seinem Abruf in der
  Liste stand. Ein älterer Abruf kann einen gerade geänderten Namen bis zum nächsten Lauf zurückschreiben (Zeile in der
  Kann-Sammlung budgeting).
- Fundstellen: `Budgeting/Categories.fs` (`CategoryPort` 14-26, `refreshMirrorWith` 29, `checkedWrite` 90-115,
  `saveCategory`, `saveCategoryGroup`, `setCategoryActiveWith` 215-250, `setCategoryGroupActiveWith` 277-320),
  `Budgeting/CategoryList.fs` (`upsertOn`, `loadWith`, `categoryPageGroups`), `Budgeting/QueryHandlers.fs`
  (`pickerFiguresWith`), `Validation.fs` 840-930, `Api.fs` (`liveCategoryAdminPort` 2058-2072, `categoryApiWith`),
  `Ledger/Persistence.fs` (`upsertCategories` 2912). Tests heute: `CategoryAdminTests.fs`,
  `CategoryGroupLayoutTests.fs`, `CategoryLayoutTests.fs`.
- Mit ledger-b3q6w teilt die Task keine Server-Datei (dort `BotApi.fs` und `Ledger/Bot/Domain.fs`, hier `Api.fs`, `Budgeting/Categories.fs`, `Validation.fs`); beide können in dieselbe Welle. Bob nutzt `Categories.pickerEntries` nur lesend.

## Outcome

Die Schreibwege der Seite Kategorien prüfen und schreiben in BBs Kategorienliste (ADR 0111 Punkt 7). `VERIFY: PASS` (dotnet 6584 grün, node 465 grün). Der Lauf wartete etwa 60 s auf die Sperre von `test:scripts` aus dem Geschwister-Worktree ledger-b3q6w, ohne Neustart.

**Code**
- `src/Server/Budgeting/Categories.fs`: `CategoryPort` hat nur noch `CreateCategory`, `UpdateCategory`, `CreateGroup`, `UpdateGroup`. `FetchGroups`, `FetchMonth`, `RefreshMirror` und `refreshMirrorWith` sind entfallen. Neu sind `ynabTarget` (die eine Entscheidung „YNAB-Ziel aktiv“: Token und Budget gesetzt und nicht leer), `checkView` (Prüfsicht aus der Liste), die reinen `categoryListWrite` und `groupListWrite` (Position am Ende der Gruppe bzw. der Gruppen, Art `Normal`) und `writeLocally` (Liste und `ledger_categories` nacheinander in einer Transaktion). `saveCategory` und `saveCategoryGroup` nehmen `connect`, `target: CategoryPort option`, `newId` und `now`. `setCategoryActiveWith` und `setCategoryGroupActiveWith` nehmen `figures` (gespeicherter Stand) statt Port. Neu sind `NoCurrentMonthStateText`, `SavedOnlyInYnabText` und `CategoryListNotSavedText`.
- `src/Server/Validation.fs`: `CategoryCheckView`. `validateCategorySave` und `validateCategoryGroupSave` prüfen gegen die Liste, eindeutig gegen jede nicht gelöschte Zeile. Neu ist `CategoryNameTooLongText`. Die Sätze zu `GroupNameTooLongText`, `UnknownGroupText` und `UnknownCategoryText` haben keinen YNAB-Bezug mehr.
- `src/Shared/Budgeting.fs`: `CategoryNameMaxLength = 50` (Literal, kein Record-Feld, Fixtures unberührt).
- `src/Server/Budgeting/CategoryList.fs`: neu ist `upsertInTransaction`, `upsertOn` ruft es auf. `src/Server/Ledger/Persistence.fs`: neu ist `upsertCategoriesOn` (in der Transaktion des Aufrufers).
- `src/Server/Api.fs`: `liveCategoryAdminPort` hat nur die vier Schreibaufrufe. `categoryApiWith` bekommt `ledger` (für `QueryHandlers.pickerFiguresWith`) und `newId`. Die Name-Vorprüfung entfällt, damit alle Gründe zusammenkommen. Ohne Token wird nichts mehr abgelehnt. `categoryApi` verdrahtet `liveLedgerActivityPort` und `Guid.NewGuid`.
- `src/Server/YnabClient.fs`: `getCategoryGroups`, `getCategoryGroupsWith` und `interpretCategoryGroupsResponse` sind entfernt (kein Aufrufer mehr), samt ihren zwei Decoder-Tests.

**Entscheidungen, die die Task offen ließ**
- Liste und `ledger_categories` gehen in **einer** Transaktion (nacheinander, wie verlangt). Grund ist die Regel „mehrere Tabellen, eine Transaktion“ (`.claude/rules/query-safety.md`). Ein Wurf lässt beide unverändert.
- Ohne YNAB-Ziel meldet ein Wurf beim lokalen Schreiben „Nicht gespeichert: BB konnte die Kategorienliste nicht schreiben.“
- Die Namensprüfung an der Grenze (`categoryApiWith`) entfällt. Name, Länge, Kategorie und Gruppe prüft `validateCategorySave` in einem Schritt, damit mehrere Gründe einer Anfrage zusammenkommen. Folge: bei unlesbarer Liste meldet ein leerer Name die Liste, nicht den Namen.
- Für die Eindeutigkeit von Gruppennamen zählen auch „Internal Master Category“ und „Credit Card Payments“.

**Belege je Kriterium** (`src/Tests/CategoryAdminTests.fs`, sofern nicht anders genannt)
- Anlegen mit YNAB-Ziel: Id, Gruppe, Art, Position, `ledger_categories`, ein Port-Aufruf, `getCategoryGroups`: „mit YNAB-Ziel steht eine neue Kategorie …“.
- Ein YNAB-Fehler lässt Liste und `ledger_categories` unverändert, für alle fünf Wege.
- Ohne YNAB-Ziel (ohne Einstellungen, Token leer, ohne Budget): Guid von BB, am Ende, kein Port-Aufruf. Dazu Umbenennen und Verschieben ohne YNAB-Ziel.
- Umbenannte Gruppe: `ledger_categories` trägt den neuen Gruppennamen.
- Doppelte Namen, ausgeblendet und gelöscht, Länge, deaktivierte Gruppe, interne Kategorie, Kreditkarten-Gruppe, mehrere Gründe zusammen: Validierungstests und der Handler-Test „BB lehnt … ohne YNAB-Aufruf ab“.
- Deaktivieren aus dem gespeicherten Stand bei scheiterndem YNAB, Kategorie und Gruppe, mit Betrag: `storedStateTests`. Ohne Stand: Ablehnung, nichts geschrieben, Aktivieren geht. Die Fälle mit Gruppe in `CategoryGroupLayoutTests.fs`. Den Berliner Monat über `pickerFiguresWith` belegt dort der Endpoint-Test mit einem Gegenbeweis aus dem November-Stand.
- Wurf nach YNAB-Erfolg: ein SQLite-Trigger mit „Geheimer Grund“ auf `budget_category_list_categories` liefert `SavedOnlyInYnabText`, ohne den Text der Ausnahme.
- Schattenvergleich nach Anlegen, Umbenennen, Verschieben und Umbenennen einer Gruppe, dann Spiegel-Lauf mit YNABs Stand danach: **keine** Zeile, auch kein „Reihenfolge weicht ab“. Der Fake setzt neue und verschobene Kategorien wie BB ans Ende. Legt YNAB sie anders ab, käme „Reihenfolge weicht ab“, das ADR 0111 Punkt 9 hinnimmt.
- Live-Verdrahtung: `StructureGuardTests` (Muster für die vier Schreibaufrufe und `categoryApi` mit `liveLedgerActivityPort`, `Guid.NewGuid`, Uhr, Zone; Gegenbeweise für fremde Datenbank, fehlendes Kassenbuch, feste Id, feste Uhr, UTC, leere Settings). `RemotingEndpointNegativeTests`: ohne Token wird angelegt, abgelehnt werden ungültige Eingabe und unbekannte Id.
- Gegenprobe von Hand: Ohne `upsertCategoriesOn` in `writeLocally` werden 4 Tests rot. Das ist die einzige ausgeführte Mutante.
- grep: `ynab_token`, `ynab_default_budget_id`, `ynabSettingsWith` und `tokenOpt` stehen in `Categories.fs` nur in `ynabTarget`. In `categoryApiWith` steht nur der eine Aufruf `ynabSettingsWith` und dann `Categories.ynabTarget`. `FetchGroups`, `FetchMonth` und `RefreshMirror` kommen in `src/Server` nicht mehr vor.

**Entfernte Tests**
- `CategoryListTests`: „… markiert RefreshMirror sie nicht als in YNAB gelöscht“. Der Weg `refreshMirrorWith` ist entfallen. Der Wettlauf über den Spiegel-Lauf bleibt durch den Test davor belegt.
- `CategoryAdminTests`: die zwei Decoder-Tests zu `interpretCategoryGroupsResponse` (Funktion entfernt) und der Test zu `refreshMirrorWith`.

**README-Delta**: `npm run check:readme-delta -- --bc budgeting` endet mit Exit 0. Prüfung 7 ohne Treffer, kein `--keep`. „Ganz nachlesen: keine Einträge“.

**Für die Prüfliste**
- Route `#/budget/categories`, Handy und PC, Bedingung: ein Kategoriename mit mehr als 50 Zeichen. Vorher hat BB ihn an YNAB geschickt, jetzt steht am Feld Name „Der Name einer Kategorie hat höchstens 50 Zeichen.“
- Gleiche Route, Gruppenname über 50 Zeichen. Vorher „… höchstens 50 Zeichen (YNAB-Grenze).“, jetzt ohne den Zusatz. Ebenso „Die Gruppe/Kategorie gibt es nicht mehr. Seite neu laden.“ ohne „in YNAB“.
- Gleiche Route, Deaktivieren am Monatsersten, bevor die Budget-Seite im Monat geöffnet war. Jetzt steht am Schalter „BB-Daten nicht lesbar: Der laufende Monat hat in BB noch keinen Stand, nicht deaktiviert. Die Budget-Seite einmal öffnen.“ Vorher las BB YNAB. Frage an Roman: Wirkt der Vorsatz „BB-Daten nicht lesbar:“ hier passend? Er kommt vom selben Weg wie `FutureAssignedUnreadableText`, wie die Task es verlangt.
- (b) Mehrere Gründe kommen jetzt zusammen, etwa leerer Name und unbekannte Gruppe in einem Satz am Feld Name. Ein Name, der in YNAB ausgeblendet in derselben Gruppe steht, sperrt jetzt („In der Gruppe … gibt es schon eine Kategorie …“), obwohl die Seite ihn nicht zeigt.
- (d) Nach dem Deploy einmal auf der Seite Kategorien eine Kategorie anlegen und verschieben, dann im nächsten Spiegel-Lauf das Server-Log „Kategorienliste im Schatten: …“ ansehen. Erwartet: keine Abweichung, höchstens „Reihenfolge“, falls YNAB neue Kategorien anders einordnet.

**Für die Kann-Sammlung budgeting**
- Der Typ `YnabCategoryGroup` und `YnabListedCategory` stehen weiter in `YnabClient.fs`, obwohl sie nur noch die Seitensicht aus der Liste tragen. Umzug nach `CategoryList` beim Rückbau.
- Bei unlesbarer Liste meldet `saveCategory` mit leerem Namen den Lesefehler statt des Namens.
