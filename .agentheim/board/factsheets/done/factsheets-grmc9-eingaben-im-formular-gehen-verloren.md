---
id: factsheets-grmc9
title: "Eingaben und Antworten im Steckbrief-Formular gehen still verloren"
status: done
type: bug
context: factsheets
created: 2026-12-17
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, client, formular]
related_adrs: [0057, 0083, 0116]
related_research: []
prior_art: [factsheets-rxszj, factsheets-zpdet, factsheets-bzan0]
---

## Why
G1 aus dem Bestandsreview factsheets vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-factsheets.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Daten gehen verloren oder werden doppelt angelegt.

## What
Das Formular ist nur gegen „Abbrechen“ und Schließen geschützt. Andere Wege ersetzen es, und eine Antwort, die danach kommt,
findet ihr Formular nicht mehr.

- src/Client/State.fs:468 (Rückgabe 496-497) | ADR 0057 Punkt 3 | hoch | `isInputActive` um ein offenes Steckbrief-Formular ergänzen, mit Fall in `PwaTests`.
  Wartet eine neue App-Version, lädt BB beim Zurückkehren in die App neu. Das halb ausgefüllte Formular zählt nicht als Eingabe und ist weg.
- [budgeting] src/Client/Components/Budget/Moves.fs:137 | ADR 0057 Punkt 3 | mittel | `inputActive` um die Entwürfe in Target, Targets prüfen, Kategorien und „Minus ausgleichen“ ergänzen.
- src/Client/Components/Factsheets/State.fs:203 (dazu 207, 218-224, Auslöser 156-159, 169-175) | standards/frontend/overview.md „Späte Antworten“ | hoch | `Saved` und `Deleted` an ihr Formular binden, bei fremdem Panel trotzdem neu lesen und Fehler melden, `CardClicked` und `StartNew` während des Speicherns sperren.
  Am PC während des Speicherns eine andere Karte anklicken: Danach liest die Seite nicht neu, und eine Ablehnung verschwindet samt Eingaben. Mit „+ Steckbrief“ landet der Fehler im neuen, leeren Formular.
- src/Client/Components/Factsheets/State.fs:85-88, 156-159, 169-175 | Absicht im Code (State.fs:81) | mittel | Bei geändertem Formular nachfragen oder den Entwurf behalten, auf jedem Weg.
  Der Sprung aus dem Budget steht schon in factsheets-y7vwa Punkt 11, Karte und „+ Steckbrief“ noch nicht.
- src/Client/Components/Factsheets/State.fs:32 (Aufruf 193-200; Server CommandHandlers.fs:57-61) | standards/frontend/styleguide.md §8, ADR 0084 Punkt 8 sinngemäß | mittel | Beim Anlegen die Id im Client vergeben oder nach fehlender Antwort erst neu lesen.
  Geht nur die Antwort verloren, rät BB zum erneuten Speichern, und der Server legt einen zweiten Steckbrief an.
- src/Client/Components/Factsheets/View.fs:635 (Felder bis 832, dazu 999) | standards/frontend/styleguide.md §5 Input `ReadOnly` | mittel | Felder während des Speicherns nur lesend zeigen, „Abbrechen“ im Sheet dämpfen; heute ist danach Getipptes ohne Hinweis weg.
- src/Tests/FactsheetsPageTests.fs:671 (dazu 520) | .claude/rules/test-doctrine.md Punkt 20 | mittel | Die Aufzählung um das erneute Betreten während Bearbeiten, Speichern und Löschen erweitern.

## Acceptance criteria

Rückfrage „Eingaben verwerfen?“ (Entscheidung Roman 2026-12-17: auf jedem Weg, auch bei „Abbrechen“):

- [ ] Ein Formular gilt als geändert, wenn ein Feld vom Stand beim Öffnen abweicht (neu: leer mit vorbelegter Kategorie; bearbeiten: der gespeicherte Steckbrief beim Öffnen). Zurückgetippte Werte zählen nicht als Änderung.
- [ ] Bei geändertem Formular fragt BB, bevor es ersetzt oder geschlossen wird: andere Karte, „+ Steckbrief“ (Kopf und Eingangskorb), Sprung aus dem Budget (ein Steckbrief, Sammeltopf, „+ Steckbrief anlegen“), „Abbrechen“, ✕, Esc und Wischen. Titel „Eingaben verwerfen?“, Text „Was du geändert hast, ist danach weg.“, Knöpfe „Abbrechen“ und „Verwerfen“.
- [ ] „Verwerfen“ führt genau das aus, was angefragt war (die Karte, das neue Formular, das Sprungziel oder Schließen). „Abbrechen“ und Esc in der Rückfrage lassen das Formular mit allen Eingaben stehen, das Ziel verfällt.
- [ ] Ohne Änderung fragt BB nie. Ein Seitenwechsel ohne Sprungziel fragt nicht, das Formular bleibt wie heute stehen.
- [ ] Die Rückfrage nutzt die vorhandenen Bausteine wie „Steckbrief löschen?“: am PC `Modal.confirmDanger`, im Sheet `BottomSheet.confirmDanger`. Sie steht am Handy nach dem Öffnen im Bild, auch wenn das Formular nach oben gerollt ist.

Speichern und Löschen:

- [ ] Solange ein Speichern oder Löschen läuft, bleibt das Formular stehen: Karte, „+ Steckbrief“ und Schließen tun nichts. Ein Sprung aus dem Budget wartet auf die Antwort: gelingt sie, öffnet sich das Sprungziel; scheitert sie, bleibt das Formular mit Eingaben und Fehler stehen und das Ziel verfällt.
- [ ] Jede Antwort auf Speichern und Löschen führt zum Neu-Lesen, wenn sie etwas geschrieben hat oder der Ausgang offen ist, und jeder Fehler steht in dem Formular, das ihn ausgelöst hat.
- [ ] Während Speichern oder Löschen läuft, sind alle Felder nur lesend (`Input.ReadOnly`, `DateField.ReadOnly`, Umschalter und Auswahl gesperrt), `update` ändert in dieser Zeit kein Feld, und „Abbrechen“ im Kopf des Sheets ist gedämpft.

Kein doppelter Steckbrief:

- [ ] Die Id eines neuen Steckbriefs entsteht beim Öffnen des Formulars im Client und geht mit jedem Speichern dieses Formulars hinaus. Der Server legt unter dieser Id an; gibt es sie schon, ersetzt er den Steckbrief mit den geschickten Werten und antwortet mit derselben Id. Der Zeitpunkt der Anlage bleibt dabei stehen.
- [ ] Regressionstest am Handler, vor dem Fix rot: denselben neuen Steckbrief zweimal speichern ergibt eine Zeile; beim zweiten Mal mit geändertem Anbieter steht der neue Anbieter. Eine leere Id lehnt die Grenze ab. Intakt: Bearbeiten eines gelöschten Steckbriefs meldet weiter `FactsheetUnknownText`.

Neuladen der App (ADR 0057 Punkt 3):

- [ ] Ein geändertes Steckbrief-Formular und ein laufendes Speichern oder Löschen zählen als Eingabe (`State.isInputActive`), ein unverändertes nicht. Je ein Fall in `PwaTests`.
- [ ] Ebenso zählen im Budget (`Moves.inputActive`): eine Eingabe im Tab Target, ein gegenüber der Vorbelegung geändertes „Anpassen …“ auf Targets prüfen, ein geändertes oder speicherndes Formular unter „Kategorien verwalten“ und ein Betrag im Sheet „Minus ausgleichen“. Die bloße Vorbelegung und ein offenes, unverändertes Formular zählen nicht.

Tests:

- [ ] Aufzählung aller Reihenfolgen nach Doktrin Punkt 20 in `FactsheetsPageTests.fs`: Tippen, Karte, „+ Steckbrief“, Sprung, Schließen, Rückfrage annehmen und ablehnen, Speichern, Löschen, Antworten (gut, abgelehnt, keine), erneutes Betreten. Orakel: Eine getippte Eingabe verschwindet nur nach „Verwerfen“ oder nach gelungenem Speichern oder Löschen. Vor dem Fix rot.
- [ ] `npm run test:sweeps` ist grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Refinement 2026-12-17: Alle Befunde am Code nachgelesen, sie gelten.

- Vertrag: `FactsheetSave.Id` unterscheidet heute mit `None` und `Some` zwischen Anlegen und Bearbeiten. Mit der Id aus dem Client braucht es diese Unterscheidung ausdrücklich, sonst würde ein gelöschter Steckbrief beim Bearbeiten still neu angelegt. Vorschlag: ein DU mit den Fällen neu und vorhanden, je mit Id. Fixtures in `scripts/` (`factsheet-fixture.mjs`, `remoting-roundtrip.test.mjs`) und `RemotingEndpointNegativeTests.fs` im selben Schritt mitziehen.
- `CancelForm` kommt heute von „Abbrechen“, ✕ und Wischen, `CloseDetail` von Esc. Esc bei offener Kategorie-Auswahl schließt weiter nur die Auswahl.
- Der Stand beim Öffnen gehört ins Formular, nicht aus dem Lesemodell abgeleitet: Das liest während des Bearbeitens neu.
- Das Anlegen der Id liegt hinter den Ports (Doktrin Punkt 17).
- `BottomSheet.headAction` kennt nur beschäftigt (mit Spinner), nicht gesperrt. Für „Abbrechen“ braucht es eine gesperrte Variante ohne Spinner, mit Eintrag im Styleguide.
- Nicht in derselben Welle wie budgeting-tzvbs (Zugewiesen nach „Minus ausgleichen“) bauen: Beide ändern `Moves.inputActive`. Eine fachliche Abhängigkeit gibt es nicht.
- Keine Skizze nötig: nur vorhandene Bausteine, Texte wie oben.
- Erledigt factsheets-y7vwa (Kann-Sammlung) Punkt 11.
- README beim Integrieren nachziehen: **Steckbrief**, **Sprünge zwischen Budget, Steckbriefen und Kassenbuch**, Aggregat **Steckbrief**, Key commands (`saveFactsheet`).

## Outcome

Gebaut nach den Kriterien der Task und Romans Entscheidung (Rückfrage auf jedem Weg, auch bei „Abbrechen“, nur nach einer Änderung). `./verify.sh` endet mit `VERIFY: PASS (dotnet 7708 grün, node 540 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Das README_DELTA samt Handänderung besteht `npm run check:readme-delta -- --bc factsheets --delta … --hand …` mit Exit 0, „Ganz nachlesen“: keine Einträge. `npm run test:sweeps` läuft der Verifier.

**Kein doppelter Steckbrief (Vertrag und Server)**
- `Shared.Factsheets.FactsheetSaveTarget` mit `NewFactsheet of Guid` und `ExistingFactsheet of Guid` ersetzt `FactsheetSave.Id: Guid option` (Feld `Target`), dazu `saveTargetId` und `FactsheetIdEmptyText`. `newFactsheetSave` nimmt das Ziel als ersten Parameter.
- `Server.Factsheets.CommandHandlers.saveFactsheetWith` (ohne `newId`): `NewFactsheet id` ersetzt per `updateFactsheetOn`, wenn es die Id schon gibt (Anlagezeitpunkt bleibt), sonst `insertFactsheetOn`; `ExistingFactsheet` lehnt einen unbekannten mit `FactsheetUnknownText` ab. `Server.Validation.validateFactsheet` lehnt eine leere Id ab. `Server.Api.factsheetApiWith` angepasst.
- Regressionstests in `src/Tests/FactsheetTests.fs`, vor dem Fix rot: „denselben neuen Steckbrief zweimal speichern ergibt eine Zeile mit den Werten des zweiten Speicherns“ (rot: „erstes Speichern unter der Id des Clients“, der Server vergab eine eigene Id), „eine leere Id lehnt die Grenze ab, beim Anlegen wie beim Bearbeiten, nichts gespeichert“ (rot: `Ok` statt `Error ["Der Steckbrief hat keine Id."]`), intakt „Bearbeiten eines gelöschten Steckbriefs legt ihn nicht neu an“. Zeile `FactsheetApi.saveFactsheet` in `RemotingEndpointNegativeTests.fs` um die leere Id erweitert. Fixture `scripts/factsheet-fixture.mjs` liest die Id aus `Target`; `RemotingProbe` (Rundlauf in `remoting-roundtrip.test.mjs`) schickt `NewFactsheet`.

**Formular (Client)**
- `Components/Factsheets/Types.fs`: `FormValues` und im Formular `Opened` (Stand beim Öffnen) und `Target`; `formChanged`, `existingId`, `newForm id categoryId`, `formOf`. Modell: `Leaving: FormLeave option` (`ToCard`, `ToNewForm`, `ToEntry`, `ToClosed`) und `AfterWrite: EntryTarget option`; Nachrichten `DiscardChanges`, `KeepChanges`, `Saved (formId, …)`, `Deleted (formId, …)`; `inputActive`.
- `Components/Factsheets/State.fs`: Port `NewId` (Doktrin Punkt 17), `tryLeave` (gesperrt beim Schreiben, Rückfrage bei Änderung, sonst sofort) für Karte, „+ Steckbrief“, „Abbrechen“/✕/Wischen und Esc, `Entered` mit Sprungziel fragt bei Änderung und wartet beim Schreiben (`AfterWrite`). `Saved` und `Deleted` gelten nur ihrem Formular (`isWaiting`), sonst nur Neu-Lesen; ein `Saved` ohne Antwort liest jetzt auch neu. `FormChanged` und `CategoryPicked` ändern während Speichern oder Löschen nichts.
- `Components/Factsheets/View.fs`: Rückfrage am PC `Modal.confirmDanger`, am Handy `BottomSheet.confirmDanger` oben im Formular-Sheet; Felder während des Schreibens `ReadOnly`, Umschalter `Disabled`, Auswahl `Locked`, „läuft auf“ gesperrt; „Abbrechen“ im Kopf des Sheets über das neue `BottomSheet.headActionLocked`.
- DS: `BottomSheet.headActionLocked` (gesperrt ohne Spinner, `disabled:opacity-50`), `Input.TextareaProps.ReadOnly`; beide im Styleguide-Inventar (Zeilen BottomSheet und Input) und auf der Route `/styleguide` (Kopfzeile im Laufzustand zeigt „Abbrechen“ gesperrt). Geprüft mit `git diff --word-diff -- standards/frontend/styleguide.md`.
- `src/Client/State.fs`: `isInputActive` zählt `Components.Factsheets.Types.inputActive`.

**Budget-Entwürfe (`Moves.inputActive`)**: eine Eingabe im Tab Target (`TargetFormCore.hasInput`), „Anpassen …“ geändert gegenüber der Vorbelegung (`sameInput` gegen `panelForm`), `Categories.inputChanged` (speichernd oder gegenüber Liste bzw. Vorbelegung geändert), ein Betrag im Sheet „Minus ausgleichen“. `panelForm` und die Zeile (`checkRowOf`) liegen dafür jetzt in `TargetFormCore.fs` (vor `Moves.fs` kompiliert), `TargetCheck.fs` nutzt sie von dort.

**Tests**
- `FactsheetsPageTests.fs`, Liste „Steckbriefe: Eingaben gehen nicht still verloren“: Aufzählung aller Folgen der Länge 4 über 15 Ereignisse (Tippen, Zurücktippen, Karte, „+ Steckbrief“, Sprung, erneutes Betreten, Abbrechen, Esc, Verwerfen, Rückfrage abbrechen, Speichern, Löschen, Antwort gut, abgelehnt, keine) aus drei Startständen, mit eigenem Orakel (Panel, Eingabe, Status, Rückfrage, Fehler im Formular, Zahl der Speicher-, Lösch- und Leseaufrufe, gleiche Id je neuem Formular). Dazu „Ein geändertes Formular fragt vor jedem Weg, ein unverändertes nie“ (alle drei Sprungziele, zurückgetippt) und „Während Speichern oder Löschen ändert update kein Feld“. Rot vor dem Fix gezeigt, indem die Rückfrage in `tryLeave` ausgeschaltet wurde: „In jeder Folge …“ meldet „Panel OForm … erwartet, bekam Reading …: A unverändert, [TypeNew; ClickOther; …], Schritt 1“, „Ein geändertes Formular fragt …“ ebenfalls rot. Weitere Gegenproben, jede rot: kein Neu-Lesen nach `Saved` ohne Antwort, `FormChanged` beim Speichern erlaubt, Sprung beim Speichern wartet nicht, Speichern lässt die Rückfrage offen. Der alte Test „Schließen und Abbrechen während des Speicherns …“ ist in der Aufzählung aufgegangen und entfernt.
- `PwaTests.fs`: geändertes, speicherndes, löschendes Steckbrief-Formular zählt, unverändertes nicht (vor dem Fix drei rot: „isInputActive ist true bei: ein geändertes Steckbrief-Formular“ u. a.). `TargetCheckClientTests.fs`: „Ein gegenüber der Vorbelegung geändertes Anpassen und eine Eingabe im Tab Target zählen als Eingabe“, `MoveMoneyClientTests.fs`: „Ein Betrag in Minus ausgleichen und ein geändertes oder speicherndes Kategorie-Formular zählen, offen und leer nicht“; beide mit `Moves.fs` vom Stand vor der Task rot.
- `scripts/steckbriefe.test.mjs`: „[scroll] Die Rückfrage Eingaben verwerfen steht am Handy im Bild, auch nach dem Rollen ans Ende des Formulars“ (412 px, Touch).

Vom Worker entschieden, weil die Task es offen ließ (Kandidaten für die Prüfliste, Punkt b):
- Am Handy steht die Rückfrage oben im Formular-Sheet; das Fokussieren von „Abbrechen“ beim Öffnen rollt sie ins Bild. Am PC ist sie ein Dialog über dem Panel.
- „Speichern“ und „Löschen“ ersetzen eine offene Rückfrage (höchstens eine Rückfrage zugleich, am Handy bleiben beide Knöpfe neben der Rückfrage bedienbar). Ein erneutes Betreten der Seite ohne Sprungziel schließt eine offene Rückfrage, das Formular bleibt.
- Eine Antwort auf Speichern oder Löschen, deren Formular nicht mehr offen ist, liest nur neu. Wegen der Sperren kann das heute nicht eintreten.
- Im Tab Target zählt jede Eingabe als Entwurf, auch wenn sie dem gelesenen Wert gleicht. Unter „Kategorien verwalten“ wird ein neues Formular gegen die Vorbelegung verglichen (leerer Name, erste aktive Gruppe, aktiv).
- `BottomSheet.headActionLocked` als eigene Funktion statt eines dritten Zustands in `headAction`, damit die übrigen Aufrufer unverändert bleiben.

Handänderungen:
- ALT: `saveFactsheet` (anlegen ohne Id oder als Ganzes bearbeiten)
  NEU: `saveFactsheet` (anlegen unter der Id aus dem Client, `NewFactsheet`, oder als Ganzes bearbeiten, `ExistingFactsheet`, factsheets-grmc9)
