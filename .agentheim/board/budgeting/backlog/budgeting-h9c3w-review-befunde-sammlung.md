---
id: budgeting-h9c3w
title: "Kann-Sammlung budgeting"
status: backlog
type: chore
context: budgeting
created: 2026-11-04
completed:
depends_on: []
blocks: []
tags: [budget, review, ux, test, a11y, design, pause, bug]
related_adrs: [0075, 0080, 0049]
related_research: []
prior_art: [budgeting-c6vn4, budgeting-g2ty9, budgeting-f4k9n]
---

## Why
Ab budgeting-c6vn4 werden im selbstständigen work-Lauf nur Muss-Befunde sofort behoben (budgeting-f4k9n), damit keine endlose Kette aus Fix und Review entsteht. Alles andere steht hier, damit Roman priorisiert und schneidet. Quelle: Reviews zu 9faa461 (c6vn4) und bd78ffc (g2ty9).

## Aufteilung (2026-11-04, Roman: "teil ihn so auf und verfeinere, entscheide nach bestem Wissen")
- Punkte 1 und 2 (Kopf bei 1024 px, Historie am Handy): budgeting-a3k7m
- Punkte 4 und 5 (BB-eigene Ablehnungen, n von n): budgeting-b5n8q
- Punkte 6, 7, 9 bis 13 (Target-Formular): budgeting-c2t9w
- Punkte 14 und 15 (Regressionstests): budgeting-e6p4r
- Verworfen, Roman "Screenreader ist mir gerade egal": Punkt 3 (Badge "1 von 3" ohne Screenreader-Text) und Punkt 8 (Fokus nach erfolgreichem Entfernen mit VoiceOver).

Was hier bleibt, sind Kann-Befunde. Sie werden nicht automatisch gebaut.

## Kann

- Backend c6vn4: eigener `BudgetError`-Typ statt `LocalReadFailed` in `YnabError`; `loadApplication` (`Persistence.fs:236-269`) mit rohem Fehlertext und ohne try/with; zwei `logReadFailure` gleichen Namens; `List.head` in `Shared/Budgeting.fs:804` kommentieren; Doc `HistoryRun.Status` (`:768`) veraltet.
- Design c6vn4: `/styleguide` Beispiel 8a mit `md:hidden`/`md:inline`-Aufbau; Styleguide §7.3 Satzreihenfolge ("der Knopf" mehrdeutig), §5 Komma vor `listRow`; `History.fs:39` Leertext ohne Weg zurück (`Card.emptyState` "Zurück zum Budget"); `items-baseline` in `mobileLine2` DS-weit.
- Frontend c6vn4: `Pause.fs:128` `pauseAnswerInTab` mit `Option.exists` statt `Option.forall`; `State.fs:346-351` Ablehnung kann doppelt erscheinen (Toast und Karte); Doc-Kommentar `pauseNeedsReread`.
- QA c6vn4: Kommentar und Reihenfolge in `BudgetGeneralHistoryTests.fs:113`; `EntriesTab` in der `pauseAnswerInTab`-Matrix; `aria-controls` im Flow-Test; `runAmount` auch gegen `signedListAmountClass`; Bedingungen `generationMoved`/`notLoaded` in Q1 streichen oder benennen.
- g2ty9 Outcome: Verlustsätze der Warnung als Liste (braucht neue DS-Variante in `Modal.confirm` und `BottomSheet.confirm`); `Modal.confirm` fängt am PC den Fokus nicht (Design xp46a K11).

## Augenprüfung für Roman
- Uhr-Knopf ohne Text: als "Historie" auffindbar? (Design c6vn4)
- Am Handy während des Speicherns: wirken der gesperrte Rhythmus (opacity-50) und die gesperrten Felder (opacity-60) wie eine Gruppe? (Design g2ty9)
- `/styleguide` Abschnitt 4 bei 375 px: sind "teilweise geschrieben" und "in YNAB geändert" auseinanderzuhalten? (Design g2ty9)
- Gelber Hinweis `TargetPartlyNotice` und gesperrtes Segmented im echten Tab Target ansehen.

## Notes
Roman will BB bald zur Quelle machen und YNAB spiegeln. Kann-Punkte zu YNAB-Sonderfällen sind dann vermutlich hinfällig.

## Kann-Sammlung (ab 2026-11-06)
Diese Task ist die Kann-Sammlung des BC nach der Regel Backlog-Disziplin in CLAUDE.md. Neue Funde ohne Geld-, Daten-, Sicherheits- oder Alltagsfehler kommen als Zeile hierher. Sie wird nie automatisch gebaut.

## Aufgenommen aus budgeting-w2f6c (Triage 2026-11-06)
**Budget-Seite: Listenbeträge gegen ADR 0049** (bug, erfasst 2026-11-02)

### Why
`plainAmount` in `Components/Budget/View.fs:27-31` setzt `text-secondary` statt `text-primary`, und eine positive Aktivität ist nicht Teal. Das weicht von ADR 0049 ab. Die Reviews zu budgeting-g8s3w haben es gefunden, budgeting-p4n6r schloss es aus.

### What
Die Beträge an ADR 0049 angleichen oder die Abweichung per ADR als Ausnahme für die Budget-Seite festhalten.

### Acceptance criteria
- [ ] (Browser) Zugewiesen, Aktivität und Target folgen den Farbregeln aus ADR 0049, oder ein ADR nennt die Ausnahme und ihren Grund.
- [ ] Styleguide und `/styleguide` stimmen mit der Entscheidung überein.

## Aufgenommen aus budgeting-w5k2r (Triage 2026-11-06)
**Pause verschwindet, wenn beim Tipp ein Lesen des Monats schon läuft (Wechsel hin und zurück)** (bug, erfasst 2026-11-04)

### Why
Aus budgeting-m4v8t. Ablauf: Monat geladen, `SelectMonth` nächster Monat, vor dessen Antwort `SelectMonth` zurück. Die alte Liste steht, kein Wechsel läuft (`monthChanging` falsch), `Freshness = MonthRead`, das Lesen des Rückwegs läuft noch. Jetzt `SetTargetPause`: der Aufruf startet mit der Generation dieses Lesens. Kommt die Pause-Antwort vor dem Lesen, sieht `pauseNeedsReread` nichts (Generation gleich, geladen, nicht veraltet). Danach kommt das Lesen an, das vor dem Speichern begann, und `applyLoaded` überschreibt die Pause bis zum nächsten Lesen. Die Monatspfeile sind während eines Wechsels nicht gesperrt, der Fall ist in der UI erreichbar. Der Walk in `src/Tests/TargetPauseClientTests.fs` erreicht ihn nicht: sein Ereignis "Monat" kommt nur, wenn `Displayed = Chosen`.

### What
Kaputt-Szenario (GIVEN/WHEN/THEN): GIVEN Wechsel hin und zurück, das Lesen des Rückwegs läuft, Tipp auf Pausieren WHEN die Pause-Antwort vor dem Lesen kommt und danach das Lesen ohne Pause THEN zeigt der Monat nach allen Lesevorgängen die Pause. Intakt-Szenario: ohne laufendes Lesen beim Tipp liest die Antwort nicht neu (bestehender Test "GIVEN Fehlbetrag WHEN Pause bestätigt ..."). Mögliche Wege: ein Lesen, das beim Start schon lief, im Modell erkennbar machen (etwa `MonthStale` auch bei `select`, Folgen für `Moves.fs:481` prüfen) oder `startPause` sperren, solange ein Lesen läuft. Den Walk um "Monat" während eines Wechsels erweitern.

### Acceptance criteria
- [ ] Regressionstest mit Bug-Kommentar, vor dem Fix rot.
- [ ] Der Walk kennt den Monatswechsel während eines laufenden Wechsels und bleibt grün.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Aus dem Review zu budgeting-eh8xe (2026-11-06)
- Design: Die sieben Segmente des Wochentags (`Segmented`) sind am Handy (375 px) vermutlich etwa 43 bis 45 px breit, Styleguide Abschnitt 4 verlangt 48 px. Am Bildschirm prüfen, sonst Wochentag-Leiste ohne Rahmen oder mit kleinerer Lücke.
- Frontend: Die lesende Anzeige des Targets nennt den Wochentag nicht (`Month.fs` `targetText`), im vergangenen oder künftigen Monat ist er unsichtbar. Produktfrage an Roman: "/Woche, Freitag"?
- Backend: `categoryNameIn` (`Budgeting/Persistence.fs`) setzt für ein in BB angelegtes Target ohne Übernahme still `""`. `CategoryName` in `HistoryTargetChange` optional machen oder den Namen im `TargetSet` tragen.
- Tests: optional ein `[layout]`-Test, dass die sieben Segmente im 500-px-Sheet nicht abgeschnitten werden.
- Backend (Worker eh8xe): Die Vorschau kann jetzt die einmalige Target-Übernahme festhalten, sonst schreibt sie nichts. Im Alltag hat das Lesen des Monats vorher übernommen.
- Shared (Worker eh8xe): `TargetChangeResult` hat nur noch einen Fall. Ein Record wäre schlichter, bricht aber Fixtures und ältere Clients.

## Aus budgeting-k5q2w (2026-11-06)
- Backend (Worker k5q2w): Ein Lesefehler im Kassenbuch steht im Server-Log nur unter "Parallelrechnung Fehlbetrag", ohne eigenen Text für die Quelle.
- Backend (Review k5q2w, V1): `periodActivityFromLedger` ist rein und gehört nach `Domain.fs`; dabei `spendingOf` und das Monatsparsen wiederverwenden (eine Schreibweise des Null-Betrags).
- Backend (Review k5q2w, V4): Ein `TargetSet` trägt `effectiveFrom` als "YYYY-MM" und `rule.createdIn` als "YYYY-MM-01". Ein eigener Typ für den Monatsschlüssel schlösse Verwechslungen aus.
- Tests (Review k5q2w): Kein Test belegt, dass ohne Periodenmonat das Kassenbuch nicht gelesen wird (`loadPeriodActivity`, Zweig `[]`); nur eine überflüssige Abfrage, kein falsches Ergebnis.

## Aus budgeting-hbhzf (2026-11-06)
- Tests (Verifier hbhzf): `BudgetLeadTests` schreibt die Gruppe "Server-Log" als Literal statt `UnderfundedTests.ServerLogGroup`.
- Tests (Verifier hbhzf, wie bei k5q2w): der Aufruf von `dropUnderfundedComparisonsOn` in `initializeBudgetingSchema` ist nur über den Funktionstest belegt, ein Mutant ohne Aufruf überlebt.
- Backend (Review hbhzf, W1): "Nicht gerechnet" verschwindet ohne Spur, Targets anwenden lässt die Kategorie still weg und die Vorschau nennt sie nicht. Heute ohne Fall (fünfter Vergleich ohne "nicht gerechnet", das Formular legt nur NEED monatlich, wöchentlich, jährlich an). Vorschlag: Grund bis in die Vorschau tragen oder mindestens ins Log.
- Backend (Review hbhzf, V1/V2/V3): `LedgerActivityPort` und `loadPeriodActivity` sind Lese-Bausteine in `CommandHandlers`, eine eigene Datei vor beiden Handlern ordnete das; `DateTime.ParseExact` des Monatsersten doppelt zu `Domain.firstOfMonth`; `YnabError.LocalReadFailed` für einen lokalen Lesefehler führt im Namen in die falsche Richtung.
- Tests (Review hbhzf): `stderrOf` steht doppelt in `BudgetLeadTests` und `UnderfundedTests`, Helfer und Gruppenname an eine Stelle vor beiden Dateien.

## Aus budgeting-q4v8n (2026-11-06)
- UI (Worker q4v8n): Das vorbelegte Betragsfeld zeigt "1200,00" ohne Tausenderpunkt (`AmountMath.formatSignedAmount`, wie im Tab Target).
- UI (Review q4v8n, Frontend V6 und Design V2): Die Panel-Hülle der Seite Targets prüfen (`TargetCheckView.fs`, Klassenkette `budget-inspector-panel … rounded-xl border`) wiederholt die des Inspektors (`InspectorView.fs`), `groupCard` die Karte der Historie (`HistoryView.fs`). Eine gemeinsame Hülle bzw. eine `Card`-Variante ohne Innenabstand ordnete alle drei.

## Aus budgeting-c4ve4 (2026-11-06)
- UI (Review c4ve4, Frontend V3): Der Vorschlagshinweis im Panel nennt den Rhythmus des gelesenen Targets; wechselt man im Panel den Rhythmus, bleibt "… 35 € wöchentlich" stehen. Besser ein Zusatz "(im bisherigen Rhythmus)" oder der Hinweis verschwindet nach dem Wechsel.
- UI (Review c4ve4, Design V5): Die Titel der Seite Targets prüfen nutzen rohe Größen (`text-lg`, `text-xl`, `text-2xl`). Eine Rolle in `Tokens.fs` für schlanke Seitenköpfe teilten Budget-Historie und diese Seite.

## Aus budgeting-m3x7f (2026-11-06)
- UI (Worker m3x7f): Die Checkbox der Vorschau von Targets anwenden ist die native des Browsers wie in der Skizze. Ein DS-Baustein im Stil der Skizze wäre einheitlicher.
- UI (Verifier m3x7f): Am Handy steht "Zu verteilen" im Kopf ohne €, damit der Kopf in eine Zeile passt; die Beträge der Liste darunter tragen €. Am Bildschirm prüfen, ob das gemischt stört.
- Test (Verifier m3x7f): Der Dichte-Test bei 1440 × 900 in `scripts/budget-page.test.mjs` erlaubt die erste Zeile jetzt in den oberen 30 % statt 25 % (eigene Suchzeile wie die Skizze). Der Abstand zur Grenze ist klein (etwa 265 px bei 270 px).
- Code (Verifier m3x7f): In `src/Server/Budgeting/Persistence.fs` stehen die neuen Funktionen für Ausblenden zwischen dem Doc-Kommentar von `initializeBudgetingSchema` und der Funktion; der Kommentar hängt jetzt über dem Banner.

## Aus dem Bestandsreview budgeting (2026-11-07)
- Darstellung (Gruppe 5, 10 Befunde, höchste Schwere mittel): globale h-Regel in `styles.css:196` setzt Gruppenköpfe am Handy zu eng und Panel-Namen in Orbitron (Abhilfe `role "heading"` oder die Regel in `@layer base`), `Button` überstimmt zwischen 768 und 1023 px die 48 px im Sheet, Kopfzähler von Targets prüfen nicht in der Farbausnahme, Badges im Bericht, zwei verschiedene Zurück-Knöpfe, Ladetexte mit "...", "Keine Kategorien" ohne Aktion, Spinner statt Skeleton. Offen für Roman: Ist der Titel "Targets prüfen" in Orbitron gewollt? Befunde: `.agentheim/knowledge/reviews/2026-11-07-budgeting.md`, Abschnitt 5.
- Tests (Gruppe 6, 9 Befunde, höchste Schwere mittel): Pausieren im vergangenen Monat ohne update-Test, Aufzählung ohne Lesefehler, `viewSourceTests` ohne Gegenbeweis, Logik in `[fable]`- und `[layout]`-Tests der Budget-Seite, Konstanten- und Feldkopie-Tests, Grenzfall 1.000.000,00 € beim Target. Abschnitt 6.
- Kleinkram (Gruppe 7, 10 Befunde): Goal statt Target für YNABs Goals, `DestinationHeldBack`, eigener Fehlertyp der Budget-Abläufe, `berlinDayOf` aus `Ledger.Bot.Domain`, Bool-Flags `Retrying` und `LoadPending`, `init` ohne Cmd, Nachrichtennamen `Load`/`Loaded`, veralteter Kommentar in `YnabClient.fs:444`, stiller Default in `categoryNameIn`. Abschnitt 7.
- Design (Review m3x7f): Die Kommentare in `Tokens.fs` zu den Radien (sm 6, md 8, lg 12) stimmen nicht. `styles.css` setzt `--radius-xl: 24px` ungelayert, gemessen sind rounded-md 12 px, rounded-lg 16 px, rounded-xl 24 px. Deshalb bleiben `rounded-[12px]` und `rounded-[10px]` der Leiste und `p-[18px]` der Vorschau als Werte der Skizze stehen.
- Skizze (Review m3x7f): Nicht als Abweichung in budgeting-m3x7f gelistet, aber bestehender App-Standard: Historie ist ein Icon-Knopf (Skizze: Textknopf "Historie"), Zu verteilen am PC mit € (Skizze ohne). Beim nächsten Skizzen-Vergleich als bekannt behandeln oder in der Task nachtragen.

## Aus dem Modeling von budgeting-my8p8 (2026-11-07, Bestandsreview budgeting Gruppe 1)
- Benennung (erst beim nächsten Vertragsbruch): `retryFailedTargets` heißt besser `retryWriteBack` (`src/Shared/Api.fs:524`), `ApplyReport.ApplicationId` ist `string` statt `Guid` (`src/Shared/Budgeting.fs:340`), `Guid.TryParse` der Anwendungs-Id gehört nach `Validation.fs` (`src/Server/Api.fs:1998`), "Targets-Anwendung nicht gefunden" gilt auch für Verschieben und Zuweisen (`src/Server/Budgeting/CommandHandlers.fs:1082`).
- UI: Der Bericht von Targets anwenden trägt in jeder Zeile ein grünes `Badge.success` (`TargetsView.fs:110`); schlicht wie die Historie (styleguide §2).

## Aus budgeting-r5h2n (2026-11-07)
- Am Handy kürzt der Fehlgrund neben dem Badge ("Rate…") in der allgemeinen Historie. Das betrifft Durchläufe und Target-Zeilen gleich und bestand schon vorher.

## Aus infrastructure-nx14s (2026-11-07, Layout-Sweep)
- Tab Geld bei 320 px: die sechs Schritte messen 44,7 × 48 px statt 48. Zwei Zeilen schieben „Nur noch … zu verteilen“ aus dem 500-px-Sheet (budgeting-c5w2n); eine Lösung braucht einen kleinen Umbau des Tabs. Danach die Ausnahme in `scripts/layout-states.mjs` (Zustand `budget-geld-zuweisen`) und im Test „Ausnahmen sind einzeln benannt“ in `scripts/layout-invariants.test.mjs` streichen.

## Review-Lauf 2026-11-08 (e83f2d00..ad18f0c9)
- Fixtures: `BudgetCategory` mit `TargetInYnab = None; Deactivated = None` in 15 Testdateien, `YnabPort` mit `WriteGoal` in rund 27 Literalen; ein Modul `BudgetFixtures` mit `budgetCategory`, `ynabPortReadOnly`, `ynabPortOk`; `CategoryLayoutFixture.isolated` ist `BudgetEventsFixture.isolatedDb` plus eine Schema-Zeile.
- Seite Kategorien: die Gruppe als `Input.pickerField` wie in der Skizze statt nativem Auswahlfeld (Styleguide §7.5); `cardClass` und der Unterseiten-Kopf sind aus `TargetCheckView.fs` kopiert (eine DS-Variante `Card.list` und ein Unterseiten-Kopf in `PageHeader`).
- `TargetRules.fs` hängt an `YnabClient.GoalPatch` (Schreibform des Clients im reinen Regel-Modul); ein eigener kleiner Typ hielte die Richtung sauber. `categoryApiWith` und `Categories.checkedWrite` prüfen den Namen doppelt.
- Deaktivieren prüft künftige Monate, die BB noch nicht übernommen hat, nicht; Filter im Kassenbuch und Bobs Kategorienliste bieten deaktivierte Kategorien weiter an bzw. nicht mehr an (aus budgeting-sn2sn). Der Teil zu künftigen Monaten steht jetzt in budgeting-wjcqg.
- Targets nach YNAB: ein vergangener Monat vergleicht Lücken gegen YNABs heutiges Goal; eine offene Entfernung zeigt "Kein Target" mit "Nicht in YNAB" ohne eigenen Satz; je Speichern ein `GET /categories` für alle Kategorien; der Bericht des einmaligen Laufs fehlt im Layout-Sweep (aus budgeting-e2z7v).
- Am Handy hat der Kopf der Budget-Seite mit dem neuen ⋮ drei Symbol-Knöpfe; bei 390 px mit vierstelligem "Zu verteilen" prüfen, ob er in einer Zeile bleibt (Styleguide §7.3).
- Pausieren und Zuweisen einer deaktivierten Kategorie sind nicht eigens getestet; sie laufen über das unveränderte `preparedMonth None`, getestet ist nur Verschieben (aus budgeting-t7dka).
- Das strenge Lesen des Deaktivieren-Zustands bildet `loadCategoryLayoutWith` an zwei Stellen gleich auf `LocalReadFailed` ab (`CommandHandlers.deactivatedForTargets`, `Categories.groupsWith`); bei einem dritten Leser ein gemeinsames `categoryLayoutForCommand` (aus Review-Lauf nach budgeting-t7dka).
- Kann die Budget-Seite den Deaktivieren-Zustand nicht lesen (`deactivatedForPage`, leeres Set), zählt das Feld Targets anwenden der Leiste Monatserster deaktivierte Kategorien mit, während der Server die Vorschau ablehnt; nur eine Anzeige im seltenen Fehlerfall (aus Review-Lauf nach budgeting-t7dka).
- `BudgetCategory.Deactivated: bool option` macht `None` und `Some false` gleichbedeutend; ein DU wäre klarer, ist aber eine Vertragsänderung mit Fixtures (aus Review-Lauf nach budgeting-t7dka).
- Der Intakt-Test "aus einer deaktivierten Kategorie lässt sich weiter verschieben" bliebe grün, wenn `applyDeactivation` in `preparedMonth None` rutschte; schärfer mit gelöschter Tabelle `budget_category_layout` und erwartetem Erfolg. Der reine Test zu `targetApplicationLines` steht in `CategoryLayoutTests.fs` statt bei den übrigen in `TargetsApplyTests.fs` (aus Review-Lauf nach budgeting-t7dka).
- Der Hinweis "Name und Gruppe werden nach YNAB übertragen." im Kategorie-Formular hängt per `aria-describedby` an keinem Feld (`CategoriesView.fs`, aus Review-Lauf nach budgeting-pscgb).

## Aus budgeting-w9yt4 und Review-Lauf 2026-11-12
- Werden die Pins neu geladen, während ein Speichern läuft, verwirft BB die Leseantwort (Review-Fix); der angezeigte Stand kommt erst beim nächsten Lesen nach.
- Eine Kategorie, die in YNAB angelegt, aber noch nicht im Kategorie-Spiegel ist, gilt als unbekannt; Anpinnen lehnt sie mit Meldung ab.
- Esc wirkt im Dialog „Angepinnt“ nicht, wenn der Fokus auf „Schließen“ im Kopf steht (der Kopf liegt außerhalb des Rahmens).
- Layout-Ausnahmen Invariante 9 für die Leer-Karte „Angepinnt“: Zustand `uebersicht`, Breiten 320 und 390, Selektor `[data-testid="overview-pins-empty"]`; Zustand `uebersicht` mit 20 px Schrift, Breite 390, derselbe Selektor; dazu `uebersicht-ohne-minus`, `uebersicht-monat-fehler` und die Konten bei 320 px in `uebersicht-angepinnt`. Grund: „Zu tun“ wächst mit seinem Inhalt (§7.4).
- `orderArrow` trägt sein Symbol mit eigener Farbklasse (`Icons.Default`), `hover:text-text-primary` wirkt nicht aufs Symbol (Seite Kategorien, Sheet „Angepinnt“); Lösung wie bei `pinToggle`: `Icons.Inherit`.
- Kontrast unter 4,5:1 (Invariante 10, ledger-dn4vy, 2026-11-12): „1 von 2 fehlgeschlagen“ in Rot auf seiner Fläche 4,46:1, Ausnahme `budget-historie` @ 768 bis 1920, inv 10, `[data-testid="general-history-partly-failed"] span`; „Verfügbar“ 0,00 € in `text-muted` auf heller Fläche 4,44:1, Ausnahme `budget-target-anlegen` @ 1440, inv 10, `[data-testid="budget-available"] span`.
- ~~Historie im Budget (ledger-zfj78, 2026-11-15): `InspectorView.historyLineView` folgt §7.11 noch nicht. Seit ledger-zfj78 gibt es den DS-Baustein `HistoryList` (`src/Client/DesignSystem/HistoryList.fs`, auf /styleguide); die Kategorie-Historie darauf umstellen.~~ erledigt durch budgeting-yarty
- Review-Lauf 2026-11-15 (design-system-gcpws): Gruppen-Auswahl in „Kategorie bearbeiten“ steht am PC in `Modal.Large`; bei zehn oder mehr Gruppen bei 1024 × 768 prüfen, ob „+ Neue Gruppe“ im Bild bleibt.
- Review-Lauf 2026-11-15 (design-system-gcpws): `MonthView.fs:~430` `DesktopCategoryList` sucht die gewählte Zeile per `document.querySelectorAll` im ganzen Dokument; über den eigenen Ref suchen.
- Review-Lauf 2026-11-15 (design-system-gcpws): `scripts/layout-states.mjs` `budget-buchungen` prüft die Schwelle der Budget-Tabelle als `width >= 1440` (trennt nur 1280 von 1440, nicht die rund 1340 px); in budgeting-wnkgj die Schwelle aus dem Styleguide nennen und den Check dann entfernen.
- Work-Lauf 2026-11-18 (budgeting-ht88a): Das Bullet **Targets prüfen** der README nennt „Zurück („← Budget“)“, sichtbar ist schon länger nur „Zurück“.
- Work-Lauf 2026-11-18 (budgeting-yarty): Das Bullet **Allgemeine Historie** sagt „Der Satz zu direkt in YNAB Zugewiesenem steht unter der Liste.“; der Satz fehlt in `HistoryView.fs` seit budgeting-dgrp7 (34151163). Satz streichen oder wieder anzeigen.
- Work-Lauf 2026-11-18 (budgeting-yarty): Die Demo-Notiz zu `Button.disclosureListRow` in `src/Client/Components/Styleguide/View.fs` (~Zeile 853) nennt noch „ein Durchlauf Targets anwenden in der Budget-Historie“ als Beispiel; die Historie nutzt jetzt `HistoryList.disclosureRow`.
- Review-Lauf 2026-11-19 (budgeting-yarty): Am Handy steht der Teilfehlschlag eines Durchlaufs nur als rotes „1 von 2“ ohne Wort (`HistoryView.fs` ~34, Muster älter). `aria-label` mit der langen Form oder „1 von 2 fehlgeschl.“ (§2 Farbe mit Wort).
- Review-Lauf 2026-11-19 (budgeting-h2brj): Der Wochentag als ersetzter Sheet-Inhalt mit „Zurück“ fehlt auf /styleguide (`requiredSelectField` ist in drei Zuständen gezeigt, die Variante im Sheet nicht); ein Beispiel unter §7.15 ergänzen, sobald die ×-Regel entschieden ist.

## Aus budgeting-k7m3q (zweite Kann-Sammlung, zusammengelegt 2026-12-10)
- Work-Lauf 2026-11-20 (budgeting-gtrgk): bei offener Verschiebung nimmt deren Hinweis im festen Bereich des Sheets bei 320 px fast die ganze Höhe, die Tab-Leiste rückt unter den Rand (vorher schon so).
- Work-Lauf 2026-11-20 (budgeting-gtrgk): nach einem Fehler stehen „Erneut senden“ am Hinweis der offenen Verschiebung und in der roten Zeile doppelt da.
- Work-Lauf 2026-11-20 (budgeting-y1kkr): nach erfolgreichem „Erneut senden“ (alle Zeilen geschrieben) gibt es kein „Rückgängig“; die Task nennt nur die letzte Verschiebung aus dem Tab.
- Work-Lauf 2026-11-20 (budgeting-y1kkr): ein Doppeltipp auf „Rückgängig“ zeigt beim zweiten Tipp gelb „Eine Verschiebung läuft noch“; der Auftrag geht nur einmal hinaus.
- Work-Lauf 2026-11-20 (budgeting-p3sk0): ist der Monat beim ersten Betreten der Übersicht noch nicht geladen und dauert das Laden länger als 0,9 s, ist das Leuchten der neu angepinnten Kategorie vorbei, bevor die Zeile erscheint.
- Work-Lauf 2026-11-20 (budgeting-p3sk0): auf einem anderen Gerät angepinnte Kategorien leuchten beim nächsten Betreten nach einem Neu-Lesen ebenfalls.
- Work-Lauf 2026-11-20 (budgeting-sx9v5): verlässt man „Targets prüfen“ vor der Antwort auf „übernehmen“, geht die Rückmeldung verloren (auch eine Ablehnung).
- Work-Lauf 2026-11-20 (budgeting-sx9v5): der Satz „wird gleich neu gelesen“ steht auch nach gescheitertem Neu-Lesen noch da.
- Work-Lauf 2026-11-20 (budgeting-sx9v5): eine Ablehnung zu einem Target kann im Sheet einer anderen Kategorie landen, wenn inzwischen gewechselt wurde.
- Review-Lauf 2026-11-20: in Overview stehen `pinSaveNotice` und `pinStep` mit derselben Bedingung (`PinsSaved (Error _)` bei `Pins = Success sent`); die Wurzel könnte `overview'.PinError` nach dem Schritt lesen.
- Work-Lauf 2026-11-21 (budgeting-m5pqn): viele Handler-Tests lesen feste Monate in der geteilten Test-DB; seit es den YNAB-Stand gibt, hängt ein reines Lesen davon ab, welcher Test den Monat zuletzt beobachtet hat (etwa `TargetChangeTests` „Ein in YNAB geändertes Goal …“). Eigene Monate oder Beobachten vor dem Lesen würde es festigen.
- Work-Lauf 2026-11-21 (budgeting-m5pqn): Befehle planen auf YNABs Verfügbar, die Seite zeigt BBs abgeleitetes; weichen Kassenbuch und YNAB ab, kann eine Prüfung auf Verfügbar im Befehl andere Zahlen sehen als die Seite.
- Work-Lauf 2026-11-21 (budgeting-nyx75): Kassenbuch-Filter (`CategoryMultiSelect`) und Bob (`BotApi.getCategories`) bieten Kategorien einer deaktivierten Gruppe weiter an, wie bei einzeln deaktivierten.
- Work-Lauf 2026-11-21 (budgeting-nyx75): ein YNAB-Stand von vor der Spalte `group_id` kennt die Gruppe nicht; bis der Monat neu beobachtet wird, zeigt die Budget-Seite Kategorien einer frisch deaktivierten Gruppe ohne Geld noch (bei alten Monaten womöglich dauerhaft). Kein Geld wird unsichtbar.
- Work-Lauf 2026-11-21 (budgeting-nyx75): der Styleguide zeigt `Button.quietTextFor` weiter mit „Umbenennen“ als Beispieltext; der Satz unter „Was hier nicht passiert“ in der README (Kategorien anlegen oder umbenennen bleibt in YNAB) ist seit budgeting-pscgb überholt.
- Work-Lauf 2026-11-21 (budgeting-yx51n): das erste Festhalten des Rahmens läuft nicht unter `MonthGuard`; liest der Rahmen ohne Stand YNAB, während eine Rückschreibung im letzten Monat das Fenster erweitert, kann das Festhalten die Erweiterung überschreiben (nur direkt nach dem Deploy, das Fenster wird nur kleiner, kein 404).
- Review-Lauf 2026-11-21: eine in BB angelegte oder verschobene Kategorie fehlt bis zum Nachziehen (budgeting-ffjk9) im gehaltenen Katalog des Rahmens; `checkedWrite` ruft nach dem Schreiben ohnehin `RefreshMirror` (`GET /categories`) auf, aus dieser Antwort ließe sich der Katalog ohne weiteren YNAB-Aufruf mit festhalten. Beim Verfeinern von budgeting-ffjk9 mitdenken.
- Work-Lauf 2026-11-21 (budgeting-ffjk9): `markMonthsAfterStaleOn` markiert M+1 unter der Sperre von M; läuft gleichzeitig ein Nachziehen von M+1, behält M+1 bis zum nächsten Öffnen nach 60 s den alten Vortrag (nur Anzeige, Befehle lesen YNAB frisch; schwächt ADR 0101 Punkt 5 für das Merkmal veraltet).
- Work-Lauf 2026-11-21 (budgeting-ffjk9): das Nachziehen des Rahmens läuft ohne Sperre und kann einen Monat, den `monthOpenedBy` gerade geöffnet hat, für bis zu 5 min wieder fallen lassen (nur Navigation).
- Review-Lauf 2026-11-21 (budgeting-ffjk9): beobachtet das Nachziehen in M ein in YNAB geändertes Zugewiesen (`AssignmentChangeObservedInYnab`), ändert sich auch der Vortrag von M+1, M+1 wird aber nicht als veraltet markiert (die 60-s-Frische fängt es ab). `recordObservationOn` könnte dann `markMonthsAfterStaleOn` aufrufen.
- Review-Lauf 2026-11-21 (budgeting-ffjk9): das `try … with` um `markMonthsAfterStaleOn` in `recordWriteBackOn` ist ungetestet (eine gescheiterte Markierung darf den Befehl nicht kippen).
- Review-Lauf 2026-11-21 (budgeting-ffjk9): der Layout-Zustand `budget-ynab-stand-alt` prüft nicht, dass der Hinweis über der Leiste Monatserster steht.
- Work-Lauf 2026-11-30 (budgeting-q8m4z): beim Öffnen des Panels „Minus ausgleichen“ am PC rückt die Seite, damit das haftende Panel unter dem Kopf steht (`PinnedPanel`); die Liste springt dabei.
- Work-Lauf 2026-11-30 (budgeting-q8m4z): das Sheet „Minus ausgleichen“ wird am Handy nur offen gerendert und fährt deshalb nicht aus, sondern verschwindet.
- Work-Lauf 2026-11-30 (budgeting-q8m4z): der gesperrte Knopf „… zurücknehmen“ nutzt die Sperr-Optik des DS (Akzent gedimmt) statt der grauen Fläche der Skizze.
- Review-Lauf 2026-11-30 (budgeting-q8m4z): ein Abbruch im Sheet „Minus ausgleichen“ (`CallLost`, `UndoLost`, `RetryLost`) frischt den Monatsrahmen nicht auf, `MoveCallLost` tut es über `frameDueAfterLostCall`.
- Review-Lauf 2026-12-01 (budgeting-pb4wf): `Domain.underfunded` nimmt `assigned`, `movedAway`, `carryover` und `activity` als vier `Money` nebeneinander, ein Vertauschen merkt der Compiler nicht. Bei der nächsten Änderung die Beträge in einen Record legen.
- Review-Lauf 2026-12-01 (budgeting-pb4wf): kein Test dafür, dass `AssignmentWrittenBackToYnab` für eine nicht mehr offene Verschiebung `ConfirmedMovedAway` nicht setzt (`Assignments.fs`, Open-Prüfung).
- Modeling 2026-12-02 (budgeting-z3we7): war die Kategorie schon auf einem anderen Gerät pausiert, meldet Pausieren aus der Vorschau Erfolg ohne Ereignis, und „Rückgängig“ hebt dann diese fremde Pause auf. Für einen Nutzer hinnehmbar.
- Work-Lauf 2026-12-02 (budgeting-z3we7): Der Layout-Sweep misst seitliches Scrollen nur am Dokument, nicht in einem inneren Scrollbereich (die Liste der Vorschau scrollte 12 px seitlich, gesehen nur im Screenshot).
- Review-Lauf 2026-12-02 (budgeting-z3we7): `Input.checkboxNative` könnte auf `checkboxNativeWhen false` aufsetzen, damit die zwei Bausteine nicht auseinanderlaufen; vorher prüfen, ob `shrink-0` an allen Stellen passt.
- Review-Lauf 2026-12-02 (budgeting-z3we7): Am PC steht zwischen „Zu verteilen danach“ und der Zeile über den Knöpfen etwa 8 px mehr Luft als in der Skizze (`md:min-h-10` plus Abstand des Containers).
- Review-Lauf 2026-12-02 (budgeting-z3we7): `Button.rowIconAction` behält `hover:bg-surface-hover` nach einem Tipp am Handy; die Hover-Fläche hinter `@media (hover: hover)` legen, wie andere Bausteine.
- Review-Lauf 2026-12-04 (budgeting-r6c4t): Die Art einer Vergleichszeile geht als nackter `string` durch Port und Persistenz (`OneStepBacktestKind`), neben dem Monat als zweitem `string`. Spätestens mit der zweiten Art in budgeting-f9m2x ein DU `ComparisonKind` mit Textabbildung in der Persistenz.
- Review-Lauf 2026-12-04 (budgeting-r6c4t): Vergleichszeilen eines Monats, der aus dem 25-Monats-Fenster fällt oder neu 404 liefert, bleiben mit altem `compared_at` in `budget_balance_comparisons` stehen. Bei der Durchsicht mit Roman nach `compared_at` filtern, oder `backtest` löscht vorher die Zeilen der Art außerhalb der Referenzmonate.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Kommt der Saldo aus demselben Kassenbuch, zeigt bei einer fehlenden Buchung nur die Kategorie-Zeile die Abweichung, die Lücke der Kontrollsumme bleibt 0. Das ist gewollt; die spätere Anzeige (budgeting-q2h9k) sollte es erklären.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): `bbMonthsWith` lädt alle Buchungen, die nicht in YNAB sind, ohne Datumsfilter. Reicht, solange es wenige sind.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Liefert `GET /months` eine leere Liste, hält die Referenz kein Kettenende, gilt nie als frisch und wird bei jeder Prüfung neu gelesen. Kommt praktisch nicht vor.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Die Ursache „noch nicht in YNAB“ ist nur per Domain-Test belegt; das Umrechnen der Buchungen in `bbMonthsWith` hat keinen Handler-Test (das Fake-Kassenbuch liefert dort immer eine leere Liste).
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Der README-Bullet „Ketten-Rücktest“ nennt in der Ursachenliste „gleich“ nicht und erwähnt die Zeilen für interne Kategorien mit Aktivität nicht, die `chainMonthRows` auch schreibt.
- Work-Lauf 2026-12-05 (budgeting-f9m2x): Die Gegenprobe im Test „Überziehung im laufenden Monat“ prüft nur die Rechnung `toBeBudgetedAsReported 100000 300000`, sie rechnet keine Kette, die am laufenden Monat endet.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Die Ursache „noch nicht in YNAB“ greift nicht bei Buchungen mit Duplikat-Verdacht. Die Aktivität kommt aus `loadCategoriesEntries` (nur `deleted_in_ynab = 0`), die Erklärung aus `loadEntriesNotLinkedToYnab` (zusätzlich `possible_duplicate IS NULL`). Die Zeile steht dann als abweichend; dasselbe wirkt auf `control-sum`. Braucht einen eigenen Lader im Kassenbuch.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Liefert `BalancesAtMonthEnds` ohne Eintrag für einen Monat, trägt der Monat den Grund „Kontosalden nicht lesbar“ (`QueryHandlers.bbMonthsWith`), obwohl nur der Saldo dieses Monats fehlt.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): `ReferenceWorker` nimmt L per `List.max` über die Schlüssel aus `GET /months` und verlässt sich auf das Format `yyyy-MM-dd`; ein anderes Format endet als `FormatException` im Log.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Wirft `SaveComparisons` (statt `Error` zu liefern), gehen in `saveAll` die restlichen Monate des Rücktests verloren; der `try` je Monat würde das trennen.
- Review-Lauf 2026-12-05 (budgeting-f9m2x): Die Gegenprobe zum Test „… nur bei offener Rückschreibung deren Ursache, sonst abweichend“ (Bedingung auf `s.Open` in `chainMonthRows` streichen) ist nicht ausgeführt, nur durchdacht.
- work-Lauf 2026-12-05 (budgeting-j5v7a): `anchorTotalsWith` lädt beim Anhängen eines Ankers alle Kassenbuch-Buchungen ab der ersten Buchung. Das passiert höchstens einmal am Tag, die Last ist aber nicht gemessen.
- work-Lauf 2026-12-05 (budgeting-j5v7a): Ist der Anker unverändert, steht täglich die Zeile „YNAB-Anker für … unverändert“ im Log. Sie könnte entfallen.
- Review-Lauf 2026-12-05 (budgeting-j5v7a, review-backend): `queryLatestAnchorOn` (`src/Server/Budgeting/Persistence.fs`) lädt und dekodiert jeden Anker aller Monate, jeder trägt alle Kategorien samt Bezugssummen. Heute ohne Aufrufer in der Produktion. Vor dem ersten Request-Pfad (budgeting-q2h9k) auf den jüngsten Anker-Stream begrenzen (`ORDER BY` und `LIMIT` über `events`).
- Review-Lauf 2026-12-05 (budgeting-j5v7a, review-tests): `anchorTotalsWith` grenzt den Ankermonat doppelt ab (Monatsliste bis A und `day <= last` in `total`). Eine der beiden entfernen oder als bewusste Doppelung kommentieren.
- Review-Lauf 2026-12-05 (budgeting-j5v7a): `anchorOf` reicht einen fehlenden Zufluss jetzt als `Error` durch; der Zweig ist heute nicht erreichbar (`endOfMonthToBeBudgeted` liefert vorher `NotComputed`) und hat deshalb keinen Test.
- work-Lauf 2026-12-05 (budgeting-vksa6): Kommt `FrameLoaded` während eines Monatswechsels (Monat gewählt, Antwort steht aus), bleibt die alte Liste bis zur Antwort des Wechsels stehen statt `Loading`. Gewollt, aber ohne eigenen Test außerhalb der Aufzählung aller Folgen.
- work-Lauf 2026-12-05 (budgeting-vksa6, Verifier): Die Aufzählung aller Folgen begrenzt offene Lesen auf drei und beantwortete auf zwei; Antworten auf ältere Lesen darüber hinaus schickt sie nie.
- Review-Lauf 2026-12-05 (budgeting-vksa6, review-design): Der Styleguide §7.13 regelt nur den Fehlerfall (`Feedback.stateHint`). Vorschlag für einen Satz dort: „Liest eine Seite einen gezeigten Stand still neu (Betreten, Rückkehr), bleibt er ohne Ladeanzeige stehen; nur Aktionen, die den neuen Stand brauchen, sind gesperrt; scheitert es, steht der Hinweis“. Deckt budgeting-vksa6 und budgeting-r7t3k ausdrücklich.
- Review-Lauf 2026-12-05 (budgeting-vksa6, review-frontend): `select` und `applyFrameRefreshed` in `src/Client/Components/Budget/Month.fs` geben weiter einen Bool zurück („nichts“ oder „Aufrufer lädt“). Zwei Ausgänge, keine Doppeldeutung; bei einem dritten Ausgang auf einen DU wie `FrameOutcome` umstellen.
- Review-Lauf 2026-12-05 (budgeting-vksa6): Die Aufzählung aller Folgen beim Betreten läuft jetzt über 1396926 Schritte in rund 5 s (vorher 237830). Wird sie zu langsam, den weiterrückenden Rahmen aus dem Alphabet nehmen (dann 553488 Schritte).
- work-Lauf 2026-12-05 (budgeting-q2h9k): Das Lesen der Budget-Seite lädt je Aufruf die Summen bis zum Ankermonat ab der ersten Buchung (`anchorTotalsWith`) und BBs Eingaben für rund 14 Monate samt Salden aller Konten (`bbMonthsWith`; die Salden braucht nur der Vergleich). Die Last ist nicht gemessen; eine Variante ohne Salden für das Lesen spart einen Ladevorgang. Review-Lauf 2026-12-05 (review-backend): Denselben Endpoint `getBudgetMonth` ruft auch die Übersicht auf (`src/Client/Components/Overview/State.fs`), sie liest die beiden BB-Felder nicht und zahlt die Kette trotzdem; ein Weg ohne Kette für die Übersicht spart das.
- work-Lauf 2026-12-05 (budgeting-q2h9k): `budget_balance_comparisons` hat keine Ansicht in BB; die Zeilen `laufend` liest man heute nur in der Datenbank.
- work-Lauf 2026-12-05 (budgeting-q2h9k): Ein Verhaltenstest für `budgetApiWith` mit Kette bräuchte eine eigene Datenbank für `budgetApiWith` (heute fest `Persistence.getConnection`); bis dahin belegt der Strukturwächter `findMissingApiWirings` den Live-Anschluss.
- Review-Lauf 2026-12-05 (budgeting-q2h9k, review-design): Die drei Hinweise „Kassenbuch: x, YNAB: y“, „Vortrag BB: x, YNAB: y“ und „BB rechnet: x“ setzen den Betrag in der Fließschrift ohne `tabular-nums`; Styleguide §1 und §4 wollen Zahlen in Mono (Muster `ReviewCard.fieldNote`: Satz in Sans, Betrag als Mono-Span). Wenn, dann alle drei zusammen.
- Review-Lauf 2026-12-05 (budgeting-q2h9k, review-backend): `runningChainMonths` misst das Fenster ab dem späteren von laufendem und gezeigtem Monat; ein weit künftiger gezeigter Monat verlängert es. Bei Gelegenheit gegen laufender Monat plus `MaxMonthsAfterCurrent` kappen.
- Review-Lauf 2026-12-05 (budgeting-q2h9k, review-backend): `inputsOfBbMonth` setzt im Fehlerfall `Guid.Empty` als Inflow-Id und überschreibt danach `Inflow`; lesbarer wäre `inflowId: Guid option` in `inputsOfBbMonthFor`.
- Bestandsreview 2026-12-05, Gruppe G4 (Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md`): Budget-Ansichten uneinheitlich (13 Befunde, mittel): gewählte Zeile ohne `ListRoles.selectedRow`, Leerzustände ohne `Card.emptyState`, „Abbrechen“ als `Secondary`, Panelköpfe ohne `Detail.sheetHead`, Verfügbar in „Angepinnt“ von Hand, „Ohne Empfänger“ statt „ohne Payee“, „Im Minus“ gegen „Überzogen“, rohe Schriftklassen. Überschneidet sich mit budgeting-wnkgj.
- Bestandsreview 2026-12-05, Gruppe G5: Zustand des Budget-Clients (6 Befunde, niedrig): `MoveInFlight` neben `TabSend`, drei `ReturnPending`-Flags, die Wurzel schreibt `Budget.SheetLine` direkt, `retryTargetToYnab` wird ohne Befehls-Id wiederholt, Kommentare mit „Toast“ und „live aus YNAB“ veraltet.
- Bestandsreview 2026-12-05, Gruppe G6: Tests (12 Befunde, mittel): Quelltext-Teilstrings in `CategoryPickerTests.fs` und `TargetsApplyClientTests.fs:293`, Zuweisen-Schlange ohne Aufzählung der Reihenfolgen, `markFlashMs` als Konstante statt `CmdTiming.expectAfter`, Wortlaut-Asserts auf Literale, doppelter Test zu `ynabErrorText`, Kennung `[tastatur]` an einem Mausklick.
- Bestandsreview 2026-12-05, Gruppe G7: Kleinkram Server (5 Befunde, niedrig): `LocalReadFailed` für einen gescheiterten Schreibvorgang (`Categories.fs:192`), `logReadFailure` für Schreibfehler, `ApplicationId = string Guid.Empty` als Sonderwert, veraltete Kommentare an `budgetApiWith` und `MovePlan`.
- Bestandsreview 2026-12-05, verworfen mangels Regel, zur Erinnerung: stille Rückfälle ohne Log (`Categories.fs:328`, `QueryHandlers.fs:69`, `YnabClient.fs:313`), neuer `HttpClient` je PATCH (`YnabClient.fs:469`), doppelte Helfer (`ReferenceWorker.fs:106`, `Pause.fs:42`, `State.fs:641`), ungenutztes `previewDetailText`.
- Review-Lauf 2026-12-06 (budgeting-vk926, review-frontend): Schließt jemand „Minus ausgleichen“ bei laufendem Aufruf und öffnet es gleich wieder, geht die Antwort des alten Aufrufs laut Task in die Leiste. `routeSheetLine` kennt nur den Kategorie-Inspektor; am Handy prüfen, ob die Leiste unter dem offenen Sheet sichtbar ist, sonst die Meldung in die Ergebniszeile des Sheets setzen oder bis zum Schließen halten.
- Work-Lauf 2026-12-06 (budgeting-wyhhr, Worker): `retryTargetWriteWith` liest den Target-Stream zweimal (`hasTargetStream`, dann `sendOpenDecision`). Ein Lesen reicht, wenn `sendOpenDecision` die Ereignisse übergeben bekommt.
- Work-Lauf 2026-12-06 (budgeting-wyhhr, Worker): Ältere Tests reichen `monthKeyOf now` (UTC) als laufenden Monat. Ein Helfer mit Berliner Monat wäre klarer.
- Review-Lauf 2026-12-06 (budgeting-wyhhr, review-tests): Für Vorschau, Anwenden, Pausieren und Targets prüfen gibt es keinen unterscheidenden Test für `currentMonth` (dort ist nur der laufende Monat zulässig). Den Satz aus `TargetChangeTests.fs` um 281 mit dem Mutanten als Kommentar an die vier Anschlüsse in `Api.fs` setzen.
- Review-Lauf 2026-12-06 (budgeting-wyhhr, Fix-Agent): `getBudgetFrame`, `previewTargets`, `applyTargets`, `moveMoney`, `assignMoney`, `assignMany`, `setTargetPause`, `changeCategoryTarget`, `setCategoryActive` und `setCategoryGroupActive` lesen `today ()` bzw. `currentMonth ()` und `utcNow ()` getrennt. Mit `clock ()` aus `budgetApiWith` je eine Zeile, wie bei `getBudgetMonth` und `syncBudgetMonth`.
- Work-Lauf 2026-12-06 (budgeting-kyxjj, Worker): Targets anwenden kann eine Ablehnung nach dem Senden (`LocalReadFailed` in `reportOf`) nicht vom Fall „nichts geschrieben“ unterscheiden, sie kommt rot als „Nicht angewendet“ an. Dafür bräuchte `ApplyResult` in `src/Shared` einen eigenen Fall.
- Review-Lauf 2026-12-06 (budgeting-kyxjj, review-frontend): Der unklare Ausgang ist bei Targets anwenden und Minus ausgleichen gelb, bei Pause (`pauseCallLostText`), Verschiebung (`applyMoveCallLost`) und Target-Speichern (`formTakeCallLost`) rot. Angleichen auf gelb (`LineWarning`, eigener Fall in `TargetNotice`).
- Review-Lauf 2026-12-06 (budgeting-kyxjj, review-frontend): Pause-Absage, Pause-Abbruch und Abbruch einer Verschiebung gehen verloren, wenn die Seite über die Navigation verlassen wurde: `sheetOpen` kennt das Verlassen nicht (`PageLeft` lässt `Selected` stehen, `enterPage` löscht die Zeile). Abhilfe: Toast beim Verlassen oder merken wie `RejectedAway`. Bestand schon vorher.
- Review-Lauf 2026-12-06 (budgeting-kyxjj, review-frontend, review-design): Der Budget-Client zeigt beim Abbruch eines Aufrufs den rohen Text der Ausnahme (`ex.Message`, etwa „Http error (0) from server occured while making request to …“), an 31 Stellen (`Budget/State.fs` 25, `Budget/Categories.fs` 6). Eine gemeinsame Übersetzung für Transportfehler („Keine Verbindung zum Server“). Bei Targets anwenden ist es behoben.
- Review-Lauf 2026-12-06 (budgeting-kyxjj, review-design): „Nicht verschoben: Die Kategorie ist in YNAB ausgeblendet, nichts verschoben.“ sagt dasselbe zweimal. Servertext kürzen oder den Vorsatz weglassen, wenn der Grund es schon sagt.
- Review-Lauf 2026-12-06 (budgeting-kyxjj, review-design): Aktion und Grund in `SheetLine` getrennt übergeben (`Detail`), statt den ganzen Satz in `Action` halbfett zu setzen (§7.13 Platz 3).
- Review-Lauf 2026-12-06 (budgeting-kyxjj, review-frontend): `applyPauseCallLost` macht dasselbe wie `release` in `TargetsPause.fs` und der Freigabe-Zweig in `applyPauseAnswered`, eine gemeinsame Freigabe genügt.
- Review-Lauf 2026-12-06 (budgeting-kyxjj, Fix-Agent): Eine Absage im Tab Geld, die kam, während die Seite verlassen war (`RejectedAway`), geht ohne Meldung verloren, wenn vor der Rückkehr ein Neu-Lesen die Kategorie wegfallen lässt oder den Monat weiterschiebt (`syncMoneyTab` ersetzt den Tab). Ein Test hält den heutigen Stand fest.
- Work-Lauf 2026-12-06 (budgeting-c4t7k, Worker): YNAB liefert gelöschte Kategorien im vollen Abruf vermutlich nicht mit, nur in Delta-Abfragen. Dann setzt der Upsert der Kategorienliste „in YNAB gelöscht“ praktisch nie, und eine gelöschte Kategorie erscheint in jedem Lauf als „fehlt in YNAB“. Bei der Durchsicht im Januar klären, ob der Upsert solche Zeilen als gelöscht markieren soll.
- Work-Lauf 2026-12-06 (budgeting-c4t7k, Worker): `category_list_comparisons` bekommt in jedem Spiegel-Lauf neue Zeilen für alles, was nur BB kennt. Für die Durchsicht gibt es keine Leseabfrage, die Tabelle wird direkt per sqlite gelesen wie `import_duplicate_comparisons`.
- Work-Lauf 2026-12-06 (budgeting-c4t7k, Worker): Der Name „Uncategorized“ steht als Literal in `Budgeting/CategoryList.fs` und noch einmal in `Budgeting/Domain.fs` (`UncategorizedCategoryName`), weil `Domain.fs` in der Übersetzungsfolge später kommt.
- Review-Lauf 2026-12-06 (budgeting-c4t7k, review-tests): Kleinere Lücken in den Tests der Kategorienliste: `seedList` ohne Fall für eine Kategorie des Monats ohne `group_id` (Rückgriff auf die Platzierung) und ohne Platzierung, eine nur im Kassenbuch bekannte Kategorie in der internen Gruppe, im Decoder keine Gruppe mit `deleted: true`, und die Spalten `recorded_at` und `subject` in `category_list_comparisons` werden gelesen, aber nicht geprüft.
- Review-Lauf 2026-12-06 (budgeting-c4t7k, review-backend): Die reinen Funktionen in `Budgeting/CategoryList.fs` (`assignKinds`, `listOfYnab`, `seedList`, `compareLists`) liegen außerhalb des Domain-Wächters. Aufnehmen oder in eine Datei verschieben, die er erfasst.
- Review-Lauf 2026-12-06 (budgeting-c4t7k, Fix-Agent): `recordComparisonsOn` findet den letzten festgehaltenen Lauf über `recorded_at`. Hätten zwei Läufe genau denselben Zeitpunkt, mischt der nächste Vergleich ihre Zeilen (in der Produktion praktisch ausgeschlossen, in Tests mit fester Uhr möglich).
- Review-Lauf 2026-12-06 (budgeting-c4t7k, Fix-Agent): `livePort.Log` der Kategorienliste schreibt nach stderr, ohne Test (der Mutant `printfn` überlebt). `refreshCategories` in ledger loggt bei einem Wurf im Kategorie-Abruf weiter `ex.Message` per `printfn`.
- Review-Lauf 2026-12-06 (budgeting-c4t7k, review-backend): Die Verdrahtung der Kategorienliste liegt in `Ledger.CommandHandlers.liveMirrorFetchers`. Ein Umzug an eine Kompositionsstelle außerhalb von ledger bräuchte den Umbau von `mirrorYnabBudget` und `triggerMirrorInBackground` samt Wächter-Mustern.
- Work-Lauf 2026-12-06 (budgeting-h5n8x): `YnabApi.getCategories` trägt die nicht mehr gebrauchte Budget-Id (bewusst, der Vertrag mit Client und Fixtures blieb). Mit dem Rückbau (Etappe 4 Punkt 7) streichen.
- Work-Lauf 2026-12-06 (budgeting-h5n8x): Die Seite Kategorien meldet bei nicht lesbarer Liste „BB-Daten nicht lesbar: Kategorienliste nicht lesbar.“, zweimal „nicht lesbar“ in einem Satz.
- Review-Lauf 2026-12-06 (budgeting-h5n8x, review-backend): `categoryPickerWith` in `Api.fs` bestimmt den Berliner Monat selbst. Zöge das nach `Categories.fs` oder `Budgeting/QueryHandlers.fs`, bliebe der Endpunkt ein Einzeiler.
- Review-Lauf 2026-12-06 (budgeting-h5n8x): Zwei Abgleiche der Kategorienliste können weiter in falscher Folge schreiben (ein älterer Abruf überschreibt Namen eines jüngeren bis zum nächsten Lauf). Gelöscht markiert wird dabei nichts mehr fälschlich.
- Work-Lauf 2026-12-06 (budgeting-h5n8x): Zwischen Deploy und erstem Spiegel-Lauf stehen die nur aus `ledger_categories` übernommenen alten Kategorien ohne Gruppe am Ende des Pickers; der erste Lauf markiert sie.
- Work-Lauf 2026-12-06 (budgeting-w6s2a, Worker): `YnabCategoryGroup` und `YnabListedCategory` stehen weiter in `YnabClient.fs`, obwohl sie nur noch die Seitensicht aus der Kategorienliste tragen. Umzug nach `CategoryList` beim Rückbau.
- Work-Lauf 2026-12-06 (budgeting-w6s2a, Worker): Bei unlesbarer Kategorienliste meldet `saveCategory` mit leerem Namen den Lesefehler statt „Bitte einen Namen eingeben.“.
- Work-Lauf 2026-12-06 (budgeting-w6s2a, Verifier): Das Umbenennen einer Gruppe schreibt auch für in YNAB gelöschte Kategorien der Gruppe eine Zeile nach `ledger_categories`.
- Review-Lauf 2026-12-06 (budgeting-w6s2a, Fix-Agent): Die Sperre der Kategorie-Befehle (`CategoryCommandGuard`) ist nur für `saveCategory` per Verhalten belegt, für Gruppe, Aktivieren und Deaktivieren nicht. `setCategoryOrderWith` läuft ohne sie. Der Zähler `waitingCount` ist prozessweit, ein Befehl aus einer parallel laufenden Testliste könnte den Regressionstest gegen den alten Code selten fälschlich grün machen.
- Work-Lauf 2026-12-10 (budgeting-t5ke3, Worker): Eine Kategorie mit Buchungen im Kassenbuch, die in BBs Kategorienliste gar nicht steht, fehlt im Report „Einnahmen und Ausgaben“. Die Liste wird beim Start aus `ledger_categories` befüllt, der Fall sollte nicht auftreten.
- Review-Lauf 2026-12-10 (budgeting-t5ke3, review-tests): Die Fehlerpfade von `incomeExpenseReportWith` haben keinen Test: Kategorienliste nicht lesbar, eine Kassenbuch-Quelle wirft (`IncomeExpenseUnreadableText`), Reihenfolge nicht lesbar (Rückfall auf YNABs Folge).
- Review-Lauf 2026-12-10 (budgeting-t5ke3, review-tests): Zwei Entscheidungen des Workers sind ohne Test: die Rundung des Durchschnitts mit Hälften weg von 0 (kein Fall mit halbem Cent) und die Reihenfolge der Einnahmen bei gleicher Summe (nach Payee-Name, „ohne Payee“ zuletzt).
- Work-Lauf 2026-12-10 (budgeting-jjy6p, Worker): Nach ‹ oder › findet der Zeitraum nicht zur Vorgabe zurück, wenn er ihr wieder gleicht (bleibt „Frei“).
- Work-Lauf 2026-12-10 (budgeting-jjy6p, Worker): Beim Wechsel des Zeitraums zeigt die Seite Reports das Skeleton statt der alten Tabelle (kurzer Sprung).
- Review-Lauf 2026-12-10 (budgeting-jjy6p, review-frontend): Im Kategorien-Menü der Seite Reports schaltet der Gruppenknopf bei aktiver Suche alle Kategorien der Gruppe, auch die von der Suche ausgeblendeten (sichtbar an „1 von 3“). Entweder nur die Treffer schalten oder das Verhalten im Kommentar festhalten.
- Work-Lauf 2026-12-10 (budgeting-rp097, Worker): Layout-Invariante 6 zählt feste Zeilenköpfe, die bei senkrecht gerollter Karte des Reports unter die feste Ecke gleiten (gewollte Stapelung); der Sweep rollt die Karte heute nicht, Playwrights `click()` tat es.
- Work-Lauf 2026-12-10 (budgeting-rp097, Worker und Conductor): `npm run test:sweeps` mit `--test-name-pattern` hing zweimal (budgeting-jjy6p, budgeting-rp097) bei 0 % CPU trotz `--test-timeout`; Kindprozesse ignorierten SIGTERM. Ursache klären.
- Review-Lauf 2026-12-10 (budgeting-rp097, review-design): Die gelbe und die gewählte Monatszeile im Sheet reichen per `-mx-5` an die Kante; das setzt die 20 px Innenrand von `BottomSheet` voraus. Den Wert als Token führen oder an `.sheet-body` koppeln.
- Work-Lauf 2026-12-11 (budgeting-mz7gg, Worker): Eine Kategorie, die nur in der Kette steht und in BBs Kategorienliste fehlt, erscheint nach dem Anker nicht auf der Budget-Seite (in der Produktion zieht der Spiegel jede Kategorie in die Liste). Das Nachziehen mit YNAB-Ziel rechnet die Kette zweimal (Vergleich und Monat).
- Review-Lauf 2026-12-11 (budgeting-mz7gg, review-frontend): `Month.withAssigned` schiebt Zu verteilen beim Zuweisen um delta mit; für einen vergangenen Monat im Plus deckelt BB den Übertrag, die frische Antwort kann dann kurz springen. Ob Zu verteilen in vergangenen Monaten bis zur Antwort stehen bleibt, entscheidet Roman.
- Review-Lauf 2026-12-11 (budgeting-h4r7n, review-backend): `QueryHandlers.categoryHistory` und `budgetHistory` nehmen `ynabTargetActive: bool` wie das Kassenbuch; ein kleiner Typ (etwa passend zu `WriteDestination`) läse sich an den Aufrufern besser. Nur gemeinsam mit ledger sinnvoll.
- Review-Lauf 2026-12-11 (budgeting-m4r3z, review-design): Der lebende Styleguide (`src/Client/Components/Styleguide/View.fs`) zeigt den Fuß von `BottomSheet.inspector` nur mit „Zurücknehmen“; ein Beispiel mit Formular-Hauptknopf und Zeile darüber (§7.13 Platz 2) wie im Tab Target fehlt.
- Review-Lauf 2026-12-12 (ynab-sync-hvgyk, review-design): Leerzustand „Für diesen Monat gibt es keine sichtbaren Kategorien.“ ohne nächsten Schritt (`Budget/MonthView.fs` um 494); ohne YNAB läge `Card.emptyState` mit „Kategorien verwalten“ nahe.
- Review-Lauf 2026-12-12 (ynab-sync-hvgyk, review-frontend): Ist ein YNAB-Filter der Historie gewählt und blendet `runFiltersFor` ihn danach aus, zeigt das Feld weiter dessen Label (`Budget/HistoryView.fs` um 80, 109); auf `AllRuns` zurückfallen.
- Review-Lauf 2026-12-14 (budgeting-px4n7, review-design): Der Sweep-Zustand `budget-kopf-minus` läuft bei 390, 412, 1024 und 1280 px. Den Kopf ohne YNAB von 768 bis 1023 px (Rail, „Kategorien“ ab `md` sichtbar, Zu verteilen im Minus) prüft kein Zustand, obwohl der Styleguide „ab 768 px in einer Zeile“ sagt.
- Review-Lauf 2026-12-14 (budgeting-px4n7, review-frontend): `Button.ghostIconLabelFromMd` legt den Text in das Feld `Icon` (Fragment); `IconPosition = Right` oder `IsBusy` würden ihn mit verschieben oder ausblenden. Beim zweiten Aufrufer ein eigenes Feld `TextFromMd` in `ButtonProps`.
- Review-Lauf 2026-12-15 (budgeting-v7r2k, review-tests): Der Befehlstest „Bei offener Überziehung gehen 70 € und 80 € …“ (`BudgetWithoutYnabTests.fs` um 509) prüft nur Schreiben und Lesen danach, nicht dass Vorschau, Bericht und Veraltet-Prüfung den neuen Deckel lesen; trägt `ApplyReport` Zu verteilen, dort mitprüfen.
- Bestandsreview 2026-12-17, Gruppe G4 (Bericht `.agentheim/knowledge/reviews/2026-12-17-budgeting.md`): Budget-Ansichten uneinheitlich (6 Befunde, mittel), zum Teil schon in G4 vom 2026-12-05 und budgeting-wnkgj; neu: Feld „Name“ auf der Seite Kategorien ohne roten Rand und `aria-invalid` bei Ablehnung (`CategoriesView.fs:331`), Spinner statt Platzhalter in Zeilenform (`View.fs:322`, `TargetsView.fs:291`).
- Bestandsreview 2026-12-17, Gruppe G5 (Bericht `.agentheim/knowledge/reviews/2026-12-17-budgeting.md`): Tests und Meldungen (5 Befunde, mittel): Sweep-Zustand `budget-kopf-bb-rechnet` auf ohne YNAB umstellen, `[flow:report-gruppen]` löschen, gemeinsame Budget-Fixture für die Browser-Tests, Tests zu „Erneut senden“ beim Rückbau mitlöschen, `LocalReadFailed` beim Schreiben (`Categories.fs:351`).
- Work-Lauf 2026-12-17/18: Ist das gehaltene Monatsfenster nicht lesbar, lehnt ein Budget-Befehl ohne YNAB-Ziel jeden Monat außer dem laufenden und dem nächsten mit „Monat nicht offen“ ab; der Lesefehler steht nur im Log. Ehrlicher wäre `LocalReadFailed` (Review-Lauf nach budgeting-wjcqg, `Api.destinationWith`).
- Work-Lauf 2026-12-17/18: Der Anker wird bei jedem Target mit Periodenmonaten gelesen, auch wenn kein Periodenmonat leer ist; ist er unlesbar, rechnet BB auch Fälle nicht, die ihn nicht brauchen (Worker und Review budgeting-wjcqg, `CommandHandlers.loadPeriodAssigned`).
- Work-Lauf 2026-12-17/18: „Erneut senden“ ohne YNAB-Ziel liest Zu verteilen über das Monatsfenster; liegt der Monat der Entscheidung außerhalb, kommt der Bericht ohne Zu verteilen (Worker budgeting-wjcqg).
- Work-Lauf 2026-12-17/18: Die gelbe Sperrzeile sagt „Eine Verschiebung läuft noch.“ auch dann, wenn „Minus ausgleichen“ oder „decken“ läuft; neutraler wäre ein Satz über eine laufende Buchung im Budget (review-design nach budgeting-tzvbs, `Moves.moveBlockedText`).
- Work-Lauf 2026-12-17/18: Das Feld Zugewiesen ist während „Minus ausgleichen“, „decken“ und nach einem abgebrochenen Aufruf nur gedämpft schreibgeschützt, ohne Grund am Feld (review-design nach budgeting-tzvbs).
- Work-Lauf 2026-12-17/18: Nach einem abgebrochenen „Zurücknehmen“ ist der Knopf im Sheet bis zum Neu-Lesen wieder frei, ein zweiter Tipp nähme relativ ein zweites Mal zurück; das war schon vor budgeting-tzvbs so (Worker budgeting-tzvbs).
- Work-Lauf 2026-12-19 (ynab-sync-km6rx, Worker): Ausnahme `budget-kopf-bb-rechnet` @ 1440 (Invariante 13): bei fünfstelligen Beträgen und beiden Überziehungen ragen die Werkzeuge im Budget-Kopf 12 px über die Zeile (`Budget/View.fs` `head`, `grid-cols-[auto_auto_auto_1fr]`).
- Work-Lauf 2026-12-20 (budgeting-tehy1, Worker): `createYnabReferenceSchemaOn` legt `ynab_reference_month*`, `budget_balance_comparisons` und `ynab_reference_chain_end` weiter an, obwohl keiner sie schreibt oder liest; wie bei `category_list_comparison*` nicht mehr anlegen (kein Drop).
- Review-Lauf 2026-12-20 (budgeting-tehy1, Fix-Agent und Conductor beim Regressionstest): Eine Zuweisung in einem Monat vor dem Anker (2026-05 bis 2026-11) trägt sich nicht in den nächsten Monat vor dem Anker vor: der liest seinen Vortrag weiter aus dem YNAB-Stand (`isVisible`-Stand mit BBs Soll obenauf). Erst der erste Monat nach dem Anker sieht sie über `balanceOfAnchor`. Älter als budgeting-tehy1, im Alltag nur sichtbar, wenn Roman alte Monate ändert. Entschieden von Roman am 2026-12-20: kein Ticket, er ändert keine Monate vor dem Anker (Option A); falls doch einmal nötig, Monate bis zum Anker nur lesbar machen (Option C).
- Work-Lauf 2026-12-20 (ynab-sync-h9s8f, Worker): `LineOutcome`-Fälle `Failed`, `ChangedInYnab`, `WithdrawnInBb` mit einem Decoder für gespeicherte Alt-Ergebnisse abbauen (Client-Zweige `outcomeLook`, `failureReason`, `moveLine`).
- Bestandsreview 2026-12-22, Gruppe G1 (Bericht `.agentheim/knowledge/reviews/2026-12-22-budgeting.md`): „Zu verteilen“ und der Monat auf zwei Wegen gerechnet (3 Befunde, mittel): Monat nach dem Anker unverändert aus der Kette, Geld-Befehle ohne Kette planen, Monate ohne Übernahme bis zum Anker. Wird ein Ticket, sobald ein Weg gefunden ist, auf dem „Zu verteilen“ heute falsch wird.
- Bestandsreview 2026-12-22, Gruppe G2 (Bericht `.agentheim/knowledge/reviews/2026-12-22-budgeting.md`): ein gemeinsamer Lauf für „Minus ausgleichen“ und „decken“ (1 Befund, mittel). Spätestens mit der nächsten Änderung an einem der beiden Wege mitdenken.
- Bestandsreview 2026-12-22, Gruppe G3 (Bericht `.agentheim/knowledge/reviews/2026-12-22-budgeting.md`): Reste von YNAB im Budget (4 Befunde, niedrig): alte Ausgänge in den Berichten, `EventMigrationProbe.fs`, Nachlesen des Rahmens im letzten Monat, `targetWrites`.
- Bestandsreview 2026-12-22, Gruppe G4 (Bericht `.agentheim/knowledge/reviews/2026-12-22-budgeting.md`): Target-Formular und Pause doppelt (2 Befunde, niedrig).
- Bestandsreview 2026-12-22, Gruppe G5 (Bericht `.agentheim/knowledge/reviews/2026-12-22-budgeting.md`): Kleinkram (3 Befunde, niedrig): „Inflow: Ready to Assign“ in einer Meldung der Reports, `LocalWriteFailed`, `List.reduce` und `List.exactlyOne`.
- Bestandsreview 2026-12-22, offene Fragen an Roman (Bericht `.agentheim/knowledge/reviews/2026-12-22-budgeting.md`): Blättern im Budget ab Mai 2026? Pausieren in der Vorschau von „Targets anwenden“ streichen? „Anpassen …“ auf „Targets prüfen“ in den Tab Target?
