# Bestandsreview factsheets, 2026-12-17

Lauf: `/architecture-review budgeting factsheets`, Stand `main` fb95c4c5. Erstes Bestandsreview des BC (Steckbriefe, seit
2026-12-14), 7 erledigte Tasks. Zweiter Bericht desselben Laufs: `2026-12-17-budgeting.md`.
Agents: review-backend (security, semantik Server), review-frontend (semantik Client), review-tests, review-design, je einer
über beide BCs.
Code: 92 Dateien aus den Commits der erledigten Tasks, Kerndateien zuerst.
ADRs: 0116 und die übrigen gültigen mit `scope: global`.

Befunde: hoch 6, mittel 15, niedrig 13 (34), davon einer zum Budget (G1). Die hohen sind am Code nachgelesen, ebenso die
mittleren aus G1 ohne das Sperren der Felder, der Termin aus G2 und der Test zum Bearbeiten aus G5. Die übrigen mittleren sind
nicht einzeln nachgelesen. Kein Test und kein Build gelaufen, nichts im Browser nachgestellt.

Security: kein Befund. Die drei Links nehmen nur absolute http- und https-Adressen, die Logs nennen keine Inhalte.

## G1 Eingaben und Antworten im Formular gehen still verloren (hoch, 7 Befunde, factsheets, budgeting)

Task: factsheets-grmc9

Das Formular ist nur gegen „Abbrechen“ und Schließen geschützt. Andere Wege ersetzen es, und eine Antwort, die danach kommt,
findet ihr Formular nicht mehr.

src/Client/State.fs:468 (Rückgabe 496-497) | ADR 0057 Punkt 3 | hoch | `isInputActive` um ein offenes Steckbrief-Formular ergänzen, mit Fall in `PwaTests`.
  Wartet eine neue App-Version, lädt BB beim Zurückkehren in die App neu. Das halb ausgefüllte Formular zählt nicht als Eingabe und ist weg.
[budgeting] src/Client/Components/Budget/Moves.fs:137 | ADR 0057 Punkt 3 | mittel | `inputActive` um die Entwürfe in Target, Targets prüfen, Kategorien und „Minus ausgleichen“ ergänzen.
src/Client/Components/Factsheets/State.fs:203 (dazu 207, 218-224, Auslöser 156-159, 169-175) | standards/frontend/overview.md „Späte Antworten“ | hoch | `Saved` und `Deleted` an ihr Formular binden, bei fremdem Panel trotzdem neu lesen und Fehler melden, `CardClicked` und `StartNew` während des Speicherns sperren.
  Am PC während des Speicherns eine andere Karte anklicken: Danach liest die Seite nicht neu, und eine Ablehnung verschwindet samt Eingaben. Mit „+ Steckbrief“ landet der Fehler im neuen, leeren Formular.
src/Client/Components/Factsheets/State.fs:85-88, 156-159, 169-175 | Absicht im Code (State.fs:81) | mittel | Bei geändertem Formular nachfragen oder den Entwurf behalten, auf jedem Weg.
  Der Sprung aus dem Budget steht schon in factsheets-y7vwa Punkt 11, Karte und „+ Steckbrief“ noch nicht.
src/Client/Components/Factsheets/State.fs:32 (Aufruf 193-200; Server CommandHandlers.fs:57-61) | standards/frontend/styleguide.md §8, ADR 0084 Punkt 8 sinngemäß | mittel | Beim Anlegen die Id im Client vergeben oder nach fehlender Antwort erst neu lesen.
  Geht nur die Antwort verloren, rät BB zum erneuten Speichern, und der Server legt einen zweiten Steckbrief an.
src/Client/Components/Factsheets/View.fs:635 (Felder bis 832, dazu 999) | standards/frontend/styleguide.md §5 Input `ReadOnly` | mittel | Felder während des Speicherns nur lesend zeigen, „Abbrechen“ im Sheet dämpfen; heute ist danach Getipptes ohne Hinweis weg.
src/Tests/FactsheetsPageTests.fs:671 (dazu 520) | .claude/rules/test-doctrine.md Punkt 20 | mittel | Die Aufzählung um das erneute Betreten während Bearbeiten, Speichern und Löschen erweitern.

## G2 Das Formular und der Termin zeigen Falsches oder verstecken Fehler (hoch, 5 Befunde, factsheets)

Task: factsheets-n5b2z

src/Client/Components/Factsheets/View.fs:706 (Value 701-704) | standards/frontend/styleguide.md §2 „Datumsfeld“ | hoch | `Invalid` aus `form.RunsUntil = InvalidDate _` ableiten wie in den Einstellungen.
  Ein gelöschtes Zeichen in einem gültigen „läuft bis“ leert das ganze Feld, im Formular bleibt die ungültige Eingabe. „Speichern“ meldet dann ein falsches Datum an einem leeren Feld. Mit Fehler steht der Hinweis doppelt.
src/Client/Components/Factsheets/View.fs:638-641 (Text 857) | README factsheets „Kosten und Rhythmus“ | hoch | Das Target auch für Kategorien ohne Steckbrief liefern (`CategoryWithoutFactsheet`) oder den Satz weglassen.
  Beim ersten Steckbrief einer Kategorie steht dort immer „Kategorie ohne Target“, auch wenn sie eines hat.
src/Client/Components/Factsheets/State.fs:201 (dazu 207-208, 224; Anzeige View.fs:860) | standards/frontend/styleguide.md §7.13 Platz 2, §5 `Viewport.focusAndReveal` | hoch | Nach einer Ablehnung das erste Feld mit Fehler ins Bild holen, allgemeine Meldungen beim Speichern-Knopf zeigen.
  Am Handy steht „Speichern“ fest im Kopf, Fehler stehen am Feld oder ganz unten. Liegt die Stelle außerhalb des Bilds, passiert nach dem Tippen sichtbar nichts. Am Gerät ungeprüft.
src/Client/Components/Factsheets/Types.fs:168-170 | README factsheets „Frühester Kündigungstermin“ | mittel | „sonst verlängert bis“ mit `Shared.Factsheets.periodEnd` vom gespeicherten Datum aus rechnen.
  Läuft bis 31.01., Verlängerung ein Monat: Für die Periode bis 28.02. steht „sonst verlängert bis 28.03.“, die Terminregel nennt den 31.03. Betroffen sind nur Enden am 29. bis 31.
src/Server/Validation.fs:1158 | README factsheets, Aggregat Steckbrief | niedrig | Zwischen unbekannter und nicht anheftbarer Kategorie trennen wie `validateNoFactsheetNeeded`.

## G3 Sprünge zwischen Steckbrief, Budget und Kassenbuch (hoch, 2 Befunde, factsheets)

Task: factsheets-rrdhb

src/Client/State.fs:703 und 1221 (Auslöser View.fs:225 und 229, State.fs:1324) | README factsheets „Sprünge zwischen Budget, Steckbriefen und Kassenbuch“ | hoch | Den Sprung an die Stelle im Verlauf binden oder Rückwege von Unterseiten als Schritt zurück ausführen.
  Steckbrief, „Buchungen der Kategorie“, Tab „Regeln“, Tab „Buchungen“: „‹ Steckbriefe“ führt zu „Regeln“. Ebenso über „Kategorien verwalten“ im Budget.
src/Client/Components/Factsheets/Types.fs:858 (Wirkung Budget/State.fs:634-636) | README factsheets „Sprünge“ | mittel | „Kategorie im Budget ›“ nur anbieten, wenn der Monat die Kategorie zeigt, oder im Budget melden, dass sie fehlt.

## G4 Rückmeldung und Zustände der Seite (mittel, 9 Befunde, factsheets)

Task: keine, Kann-Sammlung factsheets (factsheets-y7vwa)

src/Client/Components/Factsheets/View.fs:1126 | standards/frontend/styleguide.md §7.13, ADR 0098 | mittel | Gescheitertes Neulesen als `Feedback.stateHint` mit „Neu laden“ zeigen wie im Budget.
src/Client/Components/Factsheets/View.fs:302 (State.fs:241, 246) | standards/frontend/styleguide.md §7.13 | mittel | Fehler bei „Keiner nötig“ und „Zurückholen“ per `Feedback.rowFailure` an der betroffenen Zeile zeigen.
src/Client/Components/Factsheets/State.fs:218 | standards/frontend/styleguide.md §7.13 | mittel | Nach dem Löschen eine Rückmeldung geben.
src/Client/Components/Factsheets/View.fs:1099 (dazu Types.fs:230) | standards/frontend/styleguide.md §7.12, README factsheets „Übersicht der Steckbriefe“ | mittel | Den Filter auf „Alle“ stellen, wenn sein Chip wegfällt, und einen Leerzustand zeigen; sonst ist die Liste ohne Text leer.
src/Client/Components/Factsheets/View.fs:1117 | standards/frontend/styleguide.md §7.8, ADR 0087 Punkt 18 | mittel | ↑↓ zum Wechseln des Steckbriefs anschließen oder die Ausnahme festhalten.
src/Client/Components/Factsheets/View.fs:870 | standards/frontend/styleguide.md §5 `confirmDanger` | mittel | `ReturnFocus` auf den Knopf „Steckbrief löschen“ setzen.
src/Client/Components/Factsheets/View.fs:282 | standards/frontend/styleguide.md §7.12 | niedrig | Bei leerem Eingangskorb einen Satz zeigen.
src/Client/Components/Factsheets/View.fs:891 | .claude/rules/elmish-state.md „Async State“ | niedrig | Für einen Steckbrief, der im Lesemodell noch fehlt, einen Ladezustand zeigen.
src/Client/Components/Factsheets/View.fs:846 | standards/frontend/styleguide.md §8 | niedrig | „Nochmal laden“ in „Erneut versuchen“ ändern.

## G5 Tests und doppelte Zählweise (mittel, 3 Befunde, factsheets)

Task: keine, Kann-Sammlung factsheets (factsheets-y7vwa)

src/Tests/FactsheetTests.fs:410 | .claude/rules/test-doctrine.md Punkt 6 | mittel | Beim Bearbeiten jedes Feld auf einen anderen Wert setzen und den ganzen Record vergleichen; heute prüft der Test Verlängerung, Kündigungsfrist und Person nicht, die Links nur auf leer.
src/Client/Components/Factsheets/Types.fs:641 (dazu 294, 323, 327; Shared/Factsheets.fs:239; FactsheetTests.fs:437) | .claude/rules/test-doctrine.md Punkt 1 und 4 | mittel | `categoryChoices`, `activeOnCategory` und `endedShown` testen, `FactsheetsOnCategory` entfernen oder nutzen: außer Tests liest es niemand, und es zählt beendete mit.
src/Tests/FactsheetTests.fs:542 | README factsheets „Lesemodell der Steckbriefe“ | niedrig | Einen Fall mit `TargetSet` ab dem laufenden Monat ergänzen.

## G6 Kleinkram (niedrig, 8 Befunde, factsheets)

Task: keine, Kann-Sammlung factsheets (factsheets-y7vwa)

src/Server/Factsheets/CommandHandlers.fs:81 (auch 91) | README factsheets „Person“ | niedrig | Namen einer Person in einer Transaktion prüfen und schreiben (verwandt: factsheets-y7vwa Punkt 2, eindeutiger Index).
src/Server/Factsheets/Persistence.fs:193 | .claude/rules/semantic-messaging.md, sinngemäß | niedrig | `tryLoadFactsheetOn` löschen, kein Aufrufer.
src/Server/Validation.fs:1143 (dazu Client Factsheets/Types.fs `noticeMax`) | README factsheets „Steckbrief“ | niedrig | Höchstwerte der Kündigungsfrist einmal in `Shared.Factsheets` halten.
src/Tests/FactsheetTests.fs:563 (dazu 682) | .claude/rules/test-doctrine.md Punkt 6 | niedrig | Inhalt der fremden Tabellen vergleichen statt der Zeilenzahl.
.agentheim/knowledge/contexts/factsheets/README.md:159 | Muster der übrigen BC-READMEs | niedrig | Abschnitt „Szenarien und Tests“ ergänzen.
src/Client/Components/Factsheets/View.fs:1057 | standards/frontend/styleguide.md §4 und §5 PageHeader | niedrig | Kopf und „+“ am Handy aus `PageHeader` bauen.
src/Client/Components/Factsheets/View.fs:141 (dazu 365) | standards/frontend/styleguide.md §5 „Drift-Definition“ | niedrig | Zeilen für beendete Steckbriefe und „Nächste Termine“ als DS-Varianten anlegen.
src/Client/Components/Factsheets/View.fs:434 (dazu 490) | standards/frontend/styleguide.md §5 Icons | niedrig | `Icons.externalLink` statt „↗“ im Linktext.
