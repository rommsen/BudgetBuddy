---
id: factsheets-n5b2z
title: "Steckbrief-Formular und Termin zeigen Falsches oder verstecken Fehler"
status: done
type: bug
context: factsheets
created: 2026-12-17
completed:
depends_on: [design-system-001, factsheets-grmc9]
blocks: []
tags: [bestandsreview, formular, terminregel]
related_adrs: [0098, 0116]
related_research: []
prior_art: [factsheets-rxszj, factsheets-bzan0, design-system-m7z9q]
---

## Why
G2 aus dem Bestandsreview factsheets vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-factsheets.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Stört im Alltag beim Befüllen der Steckbriefe.

## What
- src/Client/Components/Factsheets/View.fs:706 (Value 701-704) | standards/frontend/styleguide.md §2 „Datumsfeld“ | hoch | `Invalid` aus `form.RunsUntil = InvalidDate _` ableiten wie in den Einstellungen.
  Ein gelöschtes Zeichen in einem gültigen „läuft bis“ leert das ganze Feld, im Formular bleibt die ungültige Eingabe. „Speichern“ meldet dann ein falsches Datum an einem leeren Feld. Mit Fehler steht der Hinweis doppelt.
- src/Client/Components/Factsheets/View.fs:638-641 (Text 857) | README factsheets „Kosten und Rhythmus“ | hoch | Das Target auch für Kategorien ohne Steckbrief liefern (`CategoryWithoutFactsheet`) oder den Satz weglassen.
  Beim ersten Steckbrief einer Kategorie steht dort immer „Kategorie ohne Target“, auch wenn sie eines hat.
- src/Client/Components/Factsheets/State.fs:201 (dazu 207-208, 224; Anzeige View.fs:860) | standards/frontend/styleguide.md §7.13 Platz 2, §5 `Viewport.focusAndReveal` | hoch | Nach einer Ablehnung das erste Feld mit Fehler ins Bild holen, allgemeine Meldungen beim Speichern-Knopf zeigen.
  Am Handy steht „Speichern“ fest im Kopf, Fehler stehen am Feld oder ganz unten. Liegt die Stelle außerhalb des Bilds, passiert nach dem Tippen sichtbar nichts. Am Gerät ungeprüft.
- src/Client/Components/Factsheets/Types.fs:168-170 | README factsheets „Frühester Kündigungstermin“ | mittel | „sonst verlängert bis“ mit `Shared.Factsheets.periodEnd` vom gespeicherten Datum aus rechnen.
  Läuft bis 31.01., Verlängerung ein Monat: Für die Periode bis 28.02. steht „sonst verlängert bis 28.03.“, die Terminregel nennt den 31.03. Betroffen sind nur Enden am 29. bis 31.
- src/Server/Validation.fs:1158 | README factsheets, Aggregat Steckbrief | niedrig | Zwischen unbekannter und nicht anheftbarer Kategorie trennen wie `validateNoFactsheetNeeded`.

## Acceptance criteria

Feld „läuft bis“:

- [ ] Wird in einem gültigen Datum ein Zeichen gelöscht, bleibt der getippte Text stehen, und das Feld zeigt den Hinweis „Datum als TT.MM.JJJJ“ genau einmal, auch nach „Speichern“. Ein Datum außerhalb 1900 bis 2999 zeigt nur seinen eigenen Satz.
- [ ] Der getippte, noch ungültige Text steht auch dann noch im Feld, wenn das Formular neu gezeichnet wird (Kategorie-Auswahl am Handy öffnen und schließen, Seite verlassen und wieder betreten).
- [ ] Regressionstest ohne Browser, vor dem Fix rot: Aus `31.12.2026` wird `31.12.202`; was das Formular dem Datumsfeld übergibt, führt über `DateField.syncedText` zum Text `31.12.202` statt zum leeren Feld.

Target der Kategorie:

- [ ] Der Satz „Betrag und Rhythmus kommen aus dem Target der Kategorie“ nennt Betrag und Rhythmus auch bei einer Kategorie ohne Steckbrief und bei „Keiner nötig“. „Kategorie ohne Target“ steht nur, wenn sie im laufenden Monat keines hat. Ohne gewählte Kategorie fehlt der Satz.
- [ ] Das Lesemodell liefert das Target dafür an `CategoryWithoutFactsheet`. Regressionstest, vor dem Fix rot: Kategorie im Eingangskorb mit Target 120 € im Jahr, „+ Steckbrief“, der Satz nennt 120,00 € im Jahr.

Fehler nach dem Speichern:

- [ ] Lehnt der Client oder der Server das Speichern ab, bekommt das erste Feld mit Fehler in der Folge des Formulars den Fokus, und seine Meldung steht im Bild (`Viewport.focusAndReveal`). Das gilt am Handy und im Panel.
- [ ] Meldungen ohne Feld (keine Antwort, gescheitertes Löschen) stehen beim Speichern-Knopf: am Handy als erste Zeile unter dem Kopf des Sheets, am PC über der Knopfleiste, jeweils außerhalb des rollenden Inhalts und damit immer sichtbar. Ablehnung rot, fehlende Antwort gelb wie heute. Gibt es beides, bleibt der Fokus beim Feld.
- [ ] Regressionstests: unter .NET, welches Feld nach einer Ablehnung angesteuert wird (Anbieter fehlt; Kategorie und Portal-Link fehlerhaft ergibt Kategorie; nur allgemeine Meldung ergibt kein Feld). Dazu ein Browser-Test `[fokus]` bei 412 px: nach unten rollen, „Speichern“ ohne Anbieter, danach liegt der Fokus im Feld Anbieter und die Meldung im Bild.

Termin:

- [ ] „sonst verlängert bis“ nennt das Ende der nächsten Periode nach der Terminregel, gerechnet vom gespeicherten „läuft bis“ (`Shared.Factsheets.periodEnd`). Regressionstest, vor dem Fix rot: läuft bis 31.01.2027, Verlängerung ein Monat, Periode bis 28.02.2027 ergibt 31.03.2027 statt 28.03.2027.

Server:

- [ ] `validateFactsheet` meldet bei einer Kategorie aus BBs Liste, an die kein Steckbrief darf, `FactsheetCategoryNotAnchorableText`, und nur bei einer unbekannten `FactsheetCategoryUnknownText`, wie `validateNoFactsheetNeeded`. Test für beide Fälle, beide Sätze stehen am Feld Kategorie.
- [ ] Am Handy (412 px) den ersten Steckbrief einer Kategorie ohne Anbieter speichern: Es ist sofort zu sehen, was fehlt. [human-eye]
- [ ] `npm run test:sweeps` ist grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Refinement 2026-12-17: Alle fünf Befunde am Code nachgelesen, sie gelten.

- `DateField` schreibt den Hinweis bei `Invalid = true` selbst unter das Feld. Die Gruppe darf ihn deshalb nicht noch einmal zeigen (Vorbild: Stichtag der ING in `Settings/View.fs:1090`), und `Invalid` hängt an `InvalidDate _`, nicht an jeder Meldung des Felds.
- Beim neuen Zeichnen beginnt `DateField` mit dem Text aus `Value`, bei `InvalidDate` also leer. `InvalidDate` trägt den getippten Text; der Baustein braucht einen Weg, ihn anzunehmen. Andere Nutzer des Bausteins dürfen sich nicht ändern.
- `CategoryWithoutFactsheet` bekommt ein neues Feld: Fixtures in `scripts/` mitziehen. `categoryChoices` baut denselben Typ aus vorhandenen Steckbriefen und hat deren Target schon.
- Platz der allgemeinen Meldung: Styleguide §7.13 Platz 2 sagt „über dem Hauptknopf“. Am Handy steht der Hauptknopf in diesem Sheet im Kopf, deshalb direkt darunter.
- Der Fokus-Effekt liegt hinter einem Port, damit `update` unter .NET prüfbar bleibt.
- Hängt an factsheets-grmc9 (Eingaben gehen verloren), weil beide Tasks Formular, `State.fs` und den Vertrag ändern.
- Keine Skizze nötig, vorhandene Bausteine.
- README beim Integrieren nachziehen: **Steckbrief**, **Kosten und Rhythmus**, **Lesemodell der Steckbriefe**, **Kategorien ohne Steckbrief**.

## Verifier note (iteration 1)

**REASONS:**
- Der neue DS-Baustein `BottomSheet.withHeadPinned` (src/Client/DesignSystem/BottomSheet.fs:343) steht nicht im Komponenten-Inventar (standards/frontend/styleguide.md §5, Zeile BottomSheet) und wird auf /styleguide nicht gezeigt.
- Styleguide §7.13 Platz 2 sagt „eine Zeile im Sheet über dem Hauptknopf, nie darüber“. Am Handy stehen die Meldungen ohne Feld jetzt unter dem Kopf mit „Speichern“. Die Task begründet das, der Styleguide nennt die Ausnahme nicht.
- `DateFieldProps.Text` und `DateField.initialText` fehlen im Absatz „Datumsfeld“ in styleguide.md §2.
- Alles andere ist in Ordnung: VERIFY: PASS, Sweeps 63/63, README-Delta Exit 0, Fixtures, Formular aus factsheets-grmc9 intakt, Regressionstests vor dem Fix rot.

**SUGGESTED_FIX:** Zeile BottomSheet in §5 um `withHeadPinned` ergänzen (hinter dem abgeschlossenen Eintrag `withHead`, Regel im letzten Absatz von .claude/rules/skizze-abgleich.md, danach `git diff --word-diff` prüfen). In §7.13 Platz 2 die Ausnahme „Hauptknopf im Kopf des Sheets: direkt unter dem Kopf (Formular eines Steckbriefs, factsheets-n5b2z)“ ergänzen, im Absatz Datumsfeld in §2 `Text` beschreiben. Auf /styleguide `withHeadPinned` mit einer Meldung im festen Bereich zeigen. Danach das volle Gate.

**ITERATION_HINT:** likely-fixable

## Outcome

Fünf Befunde aus G2 des Bestandsreviews behoben, auf factsheets-grmc9 aufgebaut (Schnappschuss, Rückfrage, Sperre, `FactsheetSaveTarget`, `SaveFailure` unverändert).

- **„läuft bis“:** `runsUntilInput` (`src/Client/Components/Factsheets/Types.fs`) leitet `Invalid` aus `InvalidDate` ab, reicht den getippten Text als `Text` weiter und lässt den Hinweis „Datum als TT.MM.JJJJ“ aus der Gruppe weg (er steht im Datumsfeld selbst); ein Jahr außerhalb 1900 bis 2999 zeigt nur seinen Satz an der Gruppe. Das Datumsfeld hat das neue Feld `DateFieldProps.Text` und `DateField.initialText` (`src/Client/DesignSystem/DateField.fs`): beim neuen Zeichnen beginnt es mit dem getippten Text. Alle anderen Aufrufer übergeben `Text = None`, ihr Verhalten bleibt gleich (Einstellungen ING, Kassenbuch Filter und Erfassen, Target-Formular, Styleguide).
- **Target:** `CategoryWithoutFactsheet` trägt `Target: FactsheetTarget option` (`src/Shared/Factsheets.fs`), das Lesemodell füllt es für Eingangskorb und „Keiner nötig“ (`targetOf` in `src/Server/Factsheets/QueryHandlers.fs`), `categoryChoices` übernimmt das Target vorhandener Steckbriefe. Der Satz im Formular kommt aus `targetSentence` (`NoCategoryChosen`, `CategoryWithoutTarget`, `CategoryTarget`); ohne Kategorie fehlt er. Fixture `scripts/factsheet-fixture.mjs`: `cat` trägt `Target`, „Hausrat“ hat 120 € im Jahr (`HAUSRAT_TARGET`), ein gespeicherter Steckbrief übernimmt das Target seiner Kategorie.
- **Fehler nach dem Speichern:** `firstErrorField` (Folge `formFieldOrder`), `formFieldId`, `errorTarget` (Types.fs). `update` ruft nach einer Ablehnung durch Client oder Server den neuen Port `RevealField` (live `Viewport.focusAndReveal`) mit dem ersten Feld mit Meldung; nur Meldungen ohne Feld steuern nichts an. Bei „läuft bis“ mit ungültiger Eingabe rollt die Hülle `factsheet-field-runs-until-box`. Meldungen ohne Feld (`generalMessages`, `data-testid="factsheet-general-errors"`) stehen am Handy im neuen festen Bereich unter dem Kopf (`BottomSheet.withHeadPinned`, `.sheet-pinned`), am PC zwischen rollendem Inhalt und Knopfleiste; gelb ohne Antwort, sonst rot wie bisher.
- **Termin:** `deadlineBlock` rechnet „sonst verlängert bis“ mit `nextPeriodEnd` über `Shared.Factsheets.periodEnd` vom gespeicherten „läuft bis“ aus.
- **Server:** `validateFactsheet listedCategories anchorCategories knownPersons raw` (`src/Server/Validation.fs`) meldet `FactsheetCategoryNotAnchorableText` für eine Kategorie aus BBs Liste ohne Steckbrief-Recht, `FactsheetCategoryUnknownText` nur für eine unbekannte; `CommandHandlers` übergibt `listedCategoryIds`. Beide Sätze ordnet `fieldOfError` schon dem Feld Kategorie zu (bestehender Test).

Regressionstests, vor dem Fix rot (jeweils gelaufen):
- `Steckbriefe: Formular und Termin zeigen Richtiges / Ein gelöschtes Zeichen in „läuft bis“ lässt den getippten Text stehen`: rot mit „Text bleibt. String actual was shorter than expected“ (syncedText ergab "").
- `… / Nach „Speichern“ steht „Datum als TT.MM.JJJJ“ nur im Datumsfeld …`: rot mit „die Gruppe nicht noch einmal. Expected None, was Some("Datum als TT.MM.JJJJ")“.
- `… / Der Satz zum Target nennt Betrag und Rhythmus auch bei einer Kategorie ohne Steckbrief`: rot, `targetSentence` lieferte `CategoryWithoutTarget` statt 120,00 € im Jahr.
- `… / Lehnt der Client ab, kommt das erste Feld mit Fehler in den Fokus`, `… / Lehnt der Server ab, zählt die Folge des Formulars …`, `… / Nur eine Meldung ohne Feld steuert kein Feld an …`: rot, kein Aufruf von `RevealField`.
- `… / „sonst verlängert bis“ rechnet vom gespeicherten „läuft bis“ aus`: rot mit „expected … 31.03.2027“, war 28.03.2027.
- `Steckbriefe über FactsheetApi / Kategorien ohne Steckbrief und in „Keiner nötig“ tragen das Target der Kategorie`: rot, Target war leer.
- `Prüfung eines Steckbriefs an der Grenze / eine Kategorie aus BBs Liste ohne Steckbrief meldet „bekommt keinen Steckbrief“ …`: rot, die Grenze meldete „Die Kategorie gibt es in BBs Kategorienliste nicht.“
- Browser `[fokus] Speichern ohne Anbieter holt das Feld Anbieter mit seiner Meldung ins Bild` (`scripts/steckbriefe.test.mjs`, 412 px, Touch): mit abgeschaltetem Port rot (Fokus kam nie ins Feld), mit Fix grün; prüft auch die Vorbedingung, dass Anbieter nach dem Rollen ans Ende außerhalb des Bilds liegt, und die Zeile „120,00 € im Jahr“ aus dem Fixture.

Läufe: `./verify.sh` im Worktree: VERIFY: PASS (dotnet 7734 grün, node 542 grün, dotnet build, npm run build, guard:classes, guard:tokens grün). `npm run check:readme-delta -- --bc factsheets`: Exit 0, „Ganz nachlesen: keine Einträge“. `npm run test:sweeps` in Iteration 1 nicht gelaufen (Verifier: 63/63).

Vom Worker entschieden, weil die Task es offen ließ (Kandidaten für die Prüfliste, Punkt b):
- Der feste Bereich für Meldungen ohne Feld ist ein neuer optionaler Platz in `BottomSheet` (`withHeadPinned`, nutzt das vorhandene `.sheet-pinned`), `withHead` bleibt gleich. Abstand oben 12 px (`pt-3`), am PC `px-5 pt-3` über der Knopfleiste.
- Der Satz zum Target ist bei einer Kategorie, die nicht mehr in BBs Liste steht, weiter aus ihrem Steckbrief gelesen.
- Für das neu gezeichnete Feld „läuft bis“ gibt es keinen eigenen Browser-Test; abgedeckt ist es unter .NET über `runsUntilInput` und `DateField.initialText`. Das Kriterium mit Kategorie-Auswahl am Handy und Seitenwechsel ist damit nur über den Code-Weg belegt.

Iteration 2 (Verifier-FAIL nur zur Dokumentation):
- `standards/frontend/styleguide.md` §5, Zeile BottomSheet: Eintrag `withHeadPinned` hinter dem abgeschlossenen Eintrag `withHead` (Anwendungsfall: Meldungen zum Hauptknopf im Kopf, immer sichtbar; nicht für Fehler zu einer Eingabe und nicht ohne Hauptknopf im Kopf), mit `git diff --word-diff` geprüft.
- §7.13 Platz 2: Ausnahme ergänzt, steht der Hauptknopf im Kopf des Sheets, steht die Zeile direkt unter dem Kopf (`BottomSheet.withHeadPinned`, Formular eines Steckbriefs).
- §2, Absatz „Datumsfeld“: `Text` und `initialText` beschrieben (wer `InvalidDate` hält, gibt den getippten Text mit, sonst leert ein neu gezeichnetes Feld die Eingabe); der Hinweis steht nur im Feld.
- `/styleguide` (`src/Client/Components/Styleguide/View.fs`): Karte „Fester Bereich unter dem Kopf (BottomSheet.withHeadPinned)“ mit Kopf „Abbrechen · Neuer Steckbrief · Speichern“ und der gelben Meldung „Keine Antwort vom Server …“ im festen Bereich (`.sheet-pinned`), nach dem Muster der Karte `withHead`.
- Läufe: `./verify.sh` VERIFY: PASS (dotnet 7734 grün, node 542 grün, dotnet build, npm run build, guard:classes, guard:tokens grün); `npm run test:sweeps` 63/63 grün.

Offen: das Kriterium [human-eye] (412 px, erster Steckbrief ohne Anbieter speichern, sofort zu sehen, was fehlt) braucht Romans Blick.
