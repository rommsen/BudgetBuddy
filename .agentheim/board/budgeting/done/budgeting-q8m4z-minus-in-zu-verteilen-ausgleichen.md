---
id: budgeting-q8m4z
title: "Minus in „Zu verteilen“ ausgleichen: Eintrag ganz oben in „Zu tun“, Kopf-Knopf auf der Budget-Seite, Sheet mit allen Kategorien mit Guthaben und Betragsfeld je Zeile, ein Sammelbefehl assignMany mit Rückgängig für den ganzen Lauf"
status: done
type: feature
context: budgeting
created: 2026-11-30
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [frontend, backend, budget, uebersicht, zu-verteilen, ynab-write, adr]
related_adrs: [0069, 0083, 0084, 0087, 0098, 0099, 0104]
related_research: []
prior_art: [budgeting-afd8h, budgeting-c5w2n, budgeting-h2zfn, budgeting-m3x7f, budgeting-qm5x9, budgeting-y1kkr, ledger-s1weh]
---

## Why
Ist „Zu verteilen“ im Minus, hat Roman mehr verteilt, als da ist. Die Budget-Seite zeigt das Minus rot, die Übersicht nur
weiter unten im Monatsblock, „Zu tun“ führt es nicht (`todos` kennt nur `TodoDistribute` bei Betrag über 0). Ausgleichen
geht heute nur Kategorie für Kategorie über Tab Geld, Abgeben, Gegenseite Zu verteilen, Betrag selbst ausgerechnet.

## Vorlage: die Skizze
Freigegeben von Roman am 2026-11-30, mit den Annahmen der Notiz: https://claude.ai/artifact/GV9aUafx8ChY1YetYCumoy.
Für Worker und Verifier im Repo: `docs/ux/budget/skizze-ausgleichen/` (Quelltext `*.dc.html`, `canvas.json` mit der
Notiz). Screenshots je Ansicht (Übersicht Handy, Budget-Kopf Handy, Sheet in Eingabe, Gedeckt, Fertig, Teilfehler, Panel am
PC) legt der Conductor vor dem work-Lauf in den Scratchpad und gibt die Pfade mit. Die Logik der Anzeige steht in
`Ausgleichen.dc.html`, `renderVals`. Beträge der Skizze sind erfunden. Jedes sichtbare Element ist ein Kriterium, Abweichungen
nur die unten genannten.

## What

### Übersicht, „Zu tun“ (Skizze `Main.dc.html`)
- Neuer Fall `TodoBalance` (Name frei) in `TodoTarget`. Ist `ToBeBudgeted` des laufenden Monats unter 0, steht er an erster
  Stelle, vor „neue Buchungen durchgehen“ und vor den Kategorien im Minus. Titel „Zu verteilen ist im Minus“, Detail
  „<Betrag> · Geld aus Kategorien zurücknehmen“, rote Marke (`MarkError` wie `TodoCover`), Knopf „Ausgleichen“.
- `TodoDistribute` entfällt bei negativem Zu verteilen wie heute.
- Der Knopf führt wie `TodoCover` über `EnterWithAction` (neue `EntryAction`, etwa `BalanceFromOverview`) auf die Budget-Seite
  im laufenden Monat und öffnet dort das Sheet.

### Budget-Seite, Kopf (Skizze `Budget.dc.html`, `Pc.dc.html`)
- Ist Zu verteilen im gezeigten Monat unter 0, wird die Zahl im Kopf zum Knopf: rote Kante, darunter bzw. daneben
  „Ausgleichen ›“, Treffer mindestens 44 px. Bei 0 oder Plus bleibt der Kopf wie heute. Gilt in jedem gezeigten Monat.
  Während eines Monatswechsels (`monthChanging`) ist er gesperrt. Der Kopf passt am Handy (390 und 412 px) weiter in eine
  Zeile und bei 1024 px wie heute.

### Sheet „Minus ausgleichen“ (Skizze `Ausgleichen.dc.html`, am PC `Pc.dc.html`)
- Am Handy ein Sheet, am PC (Panel-Viewport wie der Inspektor) ein Panel rechts an seiner Stelle. Kopf „Minus ausgleichen“,
  darunter „Geld aus Kategorien nach „Zu verteilen“ zurücknehmen“, rechts ✕ „Schließen“.
- **Status oben** (reine Funktion, Werte aus `renderVals`): „Noch offen <−Rest>“ rot, solange die Summe unter dem Minus liegt;
  „Gedeckt, danach zu verteilen 0,00 €“ grün bei genau gedeckt; „Danach zu verteilen <Betrag>“ neutral, wenn die Summe das
  Minus übersteigt (erlaubt); nach dem Lauf „Zu verteilen jetzt <Betrag>“ aus Zu verteilen vorher plus der Summe der
  geschriebenen Zeilen.
- **Zeilen:** jede Kategorie, die der Picker der Gegenseite heute anbietet (`pickerCategories`, ohne deaktivierte), mit
  Verfügbar über 0 €. Oben „Zuletzt verwendet“ aus `getRecentMoveCategories` (dieselbe Quelle und Grenze wie der Picker,
  `maxRecent` = 5), nur Kategorien der Liste, in den Gruppen dann nicht noch einmal. Darunter die Gruppen in YNABs
  Reihenfolge, leere Gruppen fallen weg. Je Zeile Name, „Verfügbar <Betrag>“, Knopf „Rest“, Betragsfeld (104 px, rechtsbündig,
  Mono). Unter der Liste „Kategorien mit 0,00 € oder Minus stehen nicht in der Liste.“
- **Felder:** starten leer, ohne Vorzeichen, `inputmode="decimal"`, `enterkeyhint="next"`. „Weiter“ springt ins nächste
  Feld, der Wechsel von Feld zu Feld schließt die Tastatur nicht.
- **„Rest“** setzt min(offenes Minus ohne diese Zeile, Verfügbar der Zeile); ist nichts offen, leert es das Feld.
- **Fehler am Feld:** Betrag über Verfügbar → unter dem Namen „Höchstens <Verfügbar>“ rot, rote Feldkante, `aria-invalid`.
  Kein Toast.
- **Knopf unten**, fest über dem Rand: „<Summe> zurücknehmen“, gesperrt als „Zurücknehmen“, solange die Summe 0 ist oder
  ein Feld einen Fehler hat (auch eine ungültige Eingabe). Nach dem Lauf heißt er „Fertig“ und schließt.
- **Ergebnis** als Zeile über dem Knopf (R3, `Feedback.sheetLine`), kein Toast: grün „✓ <Summe> aus <n> Kategorie(n)
  zurückgenommen“ mit „Rückgängig“ rechts. Teilfehler: „✓ <k> von <n> zurückgenommen, <Betrag>“, darunter je gescheiterte
  Zeile „<Kategorie>: <Grund>“ und einmal „Erneut senden“ (`retryFailedTargets` mit der `ApplicationId`). Lehnt der Server
  den ganzen Lauf ab, steht rot „Nicht zurückgenommen: <Grund>“ und die Felder bleiben.
- **Rückgängig:** Angeboten nur, wenn jede Zeile des Berichts `Written` ist. Es sendet `assignMany` mit
  `FromToBeBudgeted`, denselben Zeilen und Beträgen, frischer Befehls-Id, an den Monat des Laufs. Danach steht
  „✓ Rückgängig: <Summe> zurück in <n> Kategorie(n)“ ohne Aktion. Ein Rückgängig des Rückgängig gibt es nicht. Das Angebot
  endet mit Schließen, Monatswechsel, Verlassen der Seite oder einer neuen Eingabe.
- Nach jedem Bericht mit geschriebener Zeile gilt der Monat als veraltet und wird still neu gelesen, wie nach einer
  Verschiebung („Veralteter Monat“).
- Doppeltipp: während des Aufrufs gesperrt; eine Wiederholung nach Status 0 trägt dieselbe Id (`Retry.writing`).

### Ergänzungen zur Skizze (BB kann es heute, Roman hat es nicht gestrichen)
1. **Suche:** ein Suchfeld „Suchen“ zwischen Status und „Zuletzt verwendet“, gleiche Treffer-Regel wie der Picker
   (`CategoryPicker.matchesSearch`). Während der Suche entfällt „Zuletzt verwendet“ (wie im Picker), Treffer stehen in
   ihren Gruppen. Eingetragene Beträge ausgeblendeter Zeilen bleiben und zählen weiter in Status und Summe.
2. **Schritt-Knöpfe:** am Handy (nicht im Panel, wie `assignSteps`) erscheint unter der Zeile, deren Feld zuletzt den Fokus
   hatte, die Reihe −50 −20 −10 +10 +20 +50 (`Button.amountStep`). Ein Schritt ändert nur diese Zeile und geht nicht unter
   0. Mehr als Verfügbar ergibt den Fehler am Feld. Die Knöpfe nehmen dem Feld den Fokus nicht.
3. **Verfügbar danach:** Hat eine Zeile einen gültigen Betrag über 0, lautet ihre zweite Zeile
   „Verfügbar <vorher> · danach <vorher − Betrag>“.

### Server (ADR 0104)
- Vertrag `src/Shared/Budgeting.fs`: `AssignDirection = ToToBeBudgeted | FromToBeBudgeted`,
  `AssignManyLine = { CategoryId; Amount }` (Betrag über 0, ohne Vorzeichen),
  `AssignManyRequest = { Direction; Lines; CommandId: Guid option }`. Endpoint
  `assignMany: string -> AssignManyRequest -> Async<Result<ApplyReport, string>>` in `src/Shared/Api.fs` neben
  `moveMoney`.
- Grenze `src/Server/Validation.fs`: Monat gültig, Liste nicht leer, keine Kategorie doppelt, jeder Betrag über 0 und auf
  den Cent, `Some Guid.Empty` abgelehnt. Alle Fehler gesammelt.
- Domäne `planAssignMany` (rein, `Domain.fs`): relativ zum gelesenen Monat, Neu = Alt ∓ Betrag. Eine fehlende Kategorie
  (`CategoryNotVisibleText`) lehnt den ganzen Lauf ab, alle Gründe gesammelt. Kein Riegel gegen Verfügbar unter 0.
- Handler `assignManyWith` (`CommandHandlers.fs`): `MonthGuard`, `onceFor` mit der Id, ein `preparedMonth`, eine
  Entscheidung `AssignmentChangedInBb` mit N Zeilen (`recordDecisionWith`, Herkunft `MoneyAssigned`), dann `sendAll`,
  Bericht über `reportWith … None` (kein zweites GET).
- Ereignis: `AssignmentChangedInBb` Version 2 mit `Lines`, Version 1 wird beim Lesen zu einer Liste mit einem Eintrag,
  geschrieben wird nur Version 2. Nachziehen: Codec, `Assignments.fs`, `Persistence.fs` (737, 1410), `categoriesOf`,
  `EventMigration.fs`. `belongsTo` vergleicht für `assignMany` die Kategorien in Reihenfolge und die Richtung.

### Abweichungen von der Skizze (nur diese)
1. Die drei Ergänzungen oben (Suche, Schritt-Knöpfe, Verfügbar danach).
2. Farben als Tokens aus `src/Client/DesignSystem/`. Die Hex-Werte der Skizze nur als Abgleich; fehlt ein Token, entsteht er
   nach dem Styleguide.
3. „Erneut senden“ steht einmal unter allen gescheiterten Zeilen, weil `retryFailedTargets` die ganze Anwendung sendet. Die
   Skizze zeigt nur ein Beispiel mit einer Zeile.

## Acceptance criteria
Reine Funktionen (.NET, Expecto):
- [ ] `todos`: bei `ToBeBudgeted < 0` im laufenden Monat genau ein Eintrag `TodoBalance` an erster Stelle (auch vor
      `TodoReview` und `TodoCover`), Titel und Detail wie oben; bei `= 0` und `> 0` keiner; bei `< 0` kein
      `TodoDistribute`. `todoMark` = `MarkError`, `todoActionLabel` = „Ausgleichen“, `todoKey` eindeutig.
- [ ] Zeilenauswahl: Verfügbar über 0 drin, 0 und negativ nicht, deaktivierte nicht; Zuletzt verwendet höchstens 5, nur aus
      der Liste, in den Gruppen nicht doppelt, bei aktiver Suche leer; leere Gruppen fallen weg.
- [ ] Status oben, je Fall ein Test: noch offen, genau gedeckt, über das Minus, nach dem Lauf (nur geschriebene Zeilen
      zählen), Teilfehler.
- [ ] „Rest“: min(offen ohne diese Zeile, Verfügbar); nichts offen → leer; Tabelle mit Fällen.
- [ ] Sperre des Knopfs: Summe 0, Fehler am Feld (über Verfügbar), ungültige Eingabe → gesperrt; sonst aktiv mit
      „<Summe> zurücknehmen“. Eigenschaftstest: aktiv ⇔ Summe > 0 und kein Feld über Verfügbar oder ungültig.
- [ ] Schritte: nie unter 0, nur die aktive Zeile; Verfügbar-danach-Text je Zeile.
- [ ] `undoRequest` für den Lauf: dreht die Richtung, behält Zeilen, Beträge und Monat, Id als Parameter. Angebot nur bei
      allen `Written`; kein Angebot bei Failed, ChangedInYnab, WithdrawnInBb, leerem Bericht und nach „Erneut senden“.
- [ ] Abläufe über mehrere Nachrichten als Aufzählung der Reihenfolgen (Doktrin Punkt 20, Vorbild `moveWays`): öffnen
      (Kopf und Zu tun), eintragen, senden, Rückgängig, Monatswechsel (schließt), Schließen (Angebot endet), Doppeltipp
      (genau ein Auftrag), Antwort nach Monatswechsel wird verworfen.

Server (In-Memory-SQLite, Fake-YNAB-Port):
- [ ] `planAssignMany` rein: Neu = Alt − Betrag (bzw. +), Fehler gesammelt (leer, doppelt, ≤ 0, neben 10 Milliunits,
      fehlende Kategorie), eine ungültige Zeile lehnt alles ab. Rundlauf-Eigenschaft: Lauf und Gegenrichtung ergeben das alte
      Soll aller Zeilen.
- [ ] Ein Lauf mit drei Zeilen: genau ein `FetchMonth`, ein Ereignis mit drei Zeilen und einer `ApplicationId`, drei
      `SetAssigned`. Scheitert Zeile 2: 1 und 3 `Written`, 2 `Failed` mit Grund. 429 bei Zeile 2: Zeile 3 „Rate-Limit“.
- [ ] `retryFailedTargets` mit der `ApplicationId` sendet nur die gescheiterte Zeile.
- [ ] Wiederholung mit derselben Id: kein Ereignis, null `FetchMonth`, null `SetAssigned`, gleicher Bericht. Dieselbe Id
      mit gedrehter Richtung oder anderen Kategorien: „Befehls-Id gehört zu einem anderen Auftrag“, nichts geschrieben.
- [ ] Ereignis Version 1 aus der Datenbank wird gelesen (Historie, `categoriesOf`, Faltung) wie bisher; neue Ereignisse
      sind Version 2. Verschieben und Zuweisen mit einer Zeile verhalten sich unverändert (vorhandene Tests grün).
- [ ] Zuweisungen gehen per `Encode.int` als JSON-Zahl (vorhandener Regressionstest deckt den Weg, sonst ergänzen).
- [ ] `RemotingEndpointNegativeTests`: Zeilen für `assignMany` (ungültiger Monat, leere Liste, negativer Betrag am Rand von
      decimal, `Guid.Empty`); `RemotingPipelineTests`: `assignMany` antwortet über `/api` mit Rumpf.

Browser und Layout:
- [ ] Neuer Flow `minus-ausgleichen` in `FLOWS` (`scripts/browser-usage.mjs`), genau ein Test `[flow:minus-ausgleichen]`:
      Am Handy (412 px, Touch) über „Ausgleichen“ in „Zu tun“ das Sheet öffnen, eine Zeile per „Rest“, eine per Eingabe, mit
      „Weiter“ der Tastatur zwischen den Feldern (Fokus bleibt in einem Eingabefeld), zurücknehmen, über „Rückgängig“
      zurückholen. Der zweite Auftrag an `assignMany` hat `FromToBeBudgeted`, dieselben Zeilen und eine andere `CommandId`.
- [ ] `scripts/layout-states.mjs`: neue Zustände `budget-ausgleichen` (Eingabe mit Fehler am Feld und Schritt-Knöpfen),
      `budget-ausgleichen-ergebnis`, `budget-ausgleichen-teilfehler`, `uebersicht-zu-tun-minus`, `budget-kopf-minus`; bei 390,
      412 und 1280 px. Knopf ohne Scrollen sichtbar, alle Treffer mindestens 44 px, Kopf bei 1024 px in einer Zeile.
- [ ] Bestehende Fixtures in `scripts/*.test.mjs` bleiben gültig (kein bestehender Record ändert sich); falls doch, im
      selben Schritt mitgezogen.

Abschluss:
- [ ] Seite neben der Skizze verglichen, Abweichungen nur die genannten. Im Outcome Screenshots von BB neben den Skizzen-
      Screenshots: Übersicht Handy, Budget-Kopf Handy, Sheet in Eingabe, Gedeckt, Fertig, Teilfehler (412 px) und Panel am PC
      (1280 px), je eine Zeile zum Vergleich.
- [ ] README_DELTA budgeting: Begriffe **Ausgleichen** und **Zurücknehmen**, `assignMany` unter Key commands,
      `AssignmentChangedInBb` „eine oder mehrere Zeilen“, **Rückgängig (Verschiebung)** um den Lauf ergänzt oder eigener
      Begriff, mit `npm run check:readme-delta` geprüft. ADR 0104 im ADRS-Block.
- [ ] `./verify.sh` meldet `VERIFY: PASS`.
- [ ] Am Galaxy S25 Ultra: Feldwechsel schließt die Tastatur nicht, die Zifferntastatur reicht ohne Minus. [human-eye]

## Notes
- Leiste Monatserster (budgeting-m3x7f) bleibt unverändert. Offen für Roman, nicht Teil dieser Task: Feld 4 „verteilen“
  zeigt bei negativem Zu verteilen „✓“.
- Vorbilder: `undoOffer`, `undoRequest`, `sheetLineAction` (`Moves.fs`), `assignSteps`, `previewSlot` (`MovesView.fs`),
  `EnterWithAction`/`CoverFromOverview` (`State.fs:1034`), `applyWithLedger` und `moveMoneyWith`
  (`CommandHandlers.fs`), `Retry.writing`.
- Kein Schnitt in Teil-Tasks: Zu-tun-Eintrag und Kopf-Knopf bringen ohne Sheet nichts, der Server allein auch nicht.
- Abgleich Skizze mit dem heutigen Weg (Tab Geld, Abgeben), 2026-11-30: in der Skizze fehlten Suche, Schritt-Knöpfe und
  „Verfügbar danach“; sie stehen oben als Ergänzungen.
- ADR 0104 Punkt 2 entschieden (Roman, 2026-11-30): Version 2 von `AssignmentChangedInBb` mit `Lines`.

## Verifier note (iteration 1)
REASONS:
- Check 1: Kriterium „Seite neben der Skizze verglichen, Abweichungen nur die genannten“ nicht erfüllt. Die Betragsfelder in Sheet und Panel sind linksbündig. Die Task verlangt „Betragsfeld (104 px, rechtsbündig, Mono)“, die Skizze zeigt rechtsbündige Werte. BalanceView.fs übergibt `Input.amountFieldClass false …` (`w-full input-amount tabular-nums`); `.input-field.input-amount` (src/Client/styles.css:915) setzt nur die Mono-Schrift, `text-align: right` gibt es nur bei `.input-amount-hero`. Zu sehen in bb/ausgleichen-handy-eingabe.png, -fertig.png, -teilfehler.png und bb/ausgleichen-pc.png. Weder Task noch OUTCOME nennen das.
- Check 1: Am Handy (412 px) werden sichtbare Texte mit Ellipse abgeschnitten, wo die Skizze umbricht: Untertitel „Geld aus Kategorien nach „Zu verteilen“ zurückne…“ in allen bb/ausgleichen-handy-*.png, Ergebniszeile „✓ 110,00 € aus 2 Kategorien zurückgeno…“ in bb/ausgleichen-handy-fertig.png. Die Skizze zeigt beides vollständig in zwei Zeilen. Nicht angekündigt, das Wort der Aktion ist abgeschnitten.
- Check 1: Am Handy öffnet das Sheet etwa auf halber Höhe (Oberkante bei y≈345 von 844). Die Liste zeigt nur etwa anderthalb Zeilen, im Teilfehler fast keine (bb/ausgleichen-handy-teilfehler.png). Die Skizze füllt fast den ganzen Bildschirm mit etwa sechs Zeilen. Nicht im OUTCOME, und es behindert den Kern (mehrere Zeilen füllen).
- Check 1, kleiner: „Rest“ ist in BB ein dunkel gefüllter eckiger Chip (`BottomSheet.chipButtonTouch`), die Skizze zeigt eine umrandete runde Pille (412 und 1280 px). Regel: Ein DS-Baustein ersetzt ein Element der Skizze nur, wenn er gleich aussieht, sonst neue DS-Variante. Nicht als Abweichung genannt.
- Beschriftung des gesperrten Knopfs (Summe statt „Zurücknehmen“): annehmbar, folgt `renderVals` und Pc.dc.html, im OUTCOME genannt. Kein Mangel.
SUGGESTED_FIX: Betragsfelder des Sheets rechtsbündig (etwa eine rechtsbündige Nicht-Hero-Variante im DS oder `text-right` über ClassName). Untertitel und Ergebniszeile am Handy umbrechen statt abschneiden. Das Sheet in Skizzenhöhe (fast ganzer Bildschirm), damit mehrere Zeilen sichtbar bleiben. „Rest“ als umrandete Pille wie in der Skizze (neue DS-Variante) oder als Abweichung mit Grund nennen. Danach BB-Screenshots erneuern und `./verify.sh` bis `VERIFY: PASS`.
ITERATION_HINT: likely-fixable

## Verifier note (iteration 2)
REASONS:
- Check 1 (Kriterium „Seite neben der Skizze verglichen, Abweichungen nur die genannten“, dazu die Vorgabe, dass neue DS-Bausteine im Styleguide stehen): `BottomSheet.tallInspector` (src/Client/DesignSystem/BottomSheet.fs, CSS `.bottom-sheet.fixed-height.tall`) hat kein Beispiel in `/styleguide`; `grep tallInspector src/Client/Components/Styleguide/View.fs` findet nichts. Das einzige BottomSheet-Beispiel ist „Feste Höhe (BottomSheet.inspector)“ (View.fs:1674). `Button.pill`, `Input.amountFieldEndClass`, `Feedback.sheetLineWrapping` und `Button.alertFigure` stehen in /styleguide.
- Gleiches Kriterium, geschriebenes UI-Gate: standards/frontend/styleguide.md §5 (Komponenten-Inventar, „wann welche / wann nicht“) nennt keine der neuen Varianten (`alertFigure`, `pill`, `tallInspector`, `sheetLineWrapping`, `amountFieldEndClass`: 0 Treffer). Die BottomSheet-Zeile (Zeile 355) beschreibt die feste Höhe nur als `inspector` („immer gerendert, fährt über IsOpen ein und aus … feste Höhe 500 px“), die neue Variante weicht in beidem ab (nur offen gerendert, Höhe Viewport minus 72 px). Button-Zeile (337) und Feedback-Zeile (343) fehlen `pill`, `alertFigure` und `sheetLineWrapping`. Frühere Varianten kamen im selben Schritt ins Inventar (`amountStep`, `chipButtonTouch`, `Feedback.line`).
- Alle Punkte der Verifier-Notiz aus Iteration 1 sind behoben (je Paar gegen die Skizze geprüft). README_DELTA geprüft (Exit 0), keine `.agentheim/`-Pfade im Diff, ADR 0104 vollständig, `./verify.sh` VERIFY: PASS.
SUGGESTED_FIX: Ein Beispiel `BottomSheet.tallInspector` in /styleguide (src/Client/Components/Styleguide/View.fs, neben „Feste Höhe (BottomSheet.inspector)“). Die neuen Varianten in standards/frontend/styleguide.md §5 eintragen: `tallInspector` in der BottomSheet-Zeile (nur offen gerendert, Höhe Viewport minus 72 px, Untertitel bricht um, für lange Feldlisten), `pill` und `alertFigure` in der Button-Zeile, `sheetLineWrapping` in der Feedback-Zeile, `amountFieldEndClass` in der Input-Zeile. Danach `./verify.sh` bis VERIFY: PASS.
ITERATION_HINT: likely-fixable

## Outcome

Ist „Zu verteilen“ im Minus, nimmt Roman jetzt in einem Sheet Geld aus mehreren Kategorien auf einmal zurück. Dafür gibt es einen Sammelbefehl `assignMany` (ADR 0104) mit Rückgängig für den ganzen Lauf.

**Server (ADR 0104)**
- Vertrag: `AssignDirection`, `AssignManyLine`, `AssignManyRequest` in `src/Shared/Budgeting.fs`, Endpoint `assignMany` in `src/Shared/Api.fs`, verdrahtet in `src/Server/Api.fs` (`assignManyWith`).
- Grenze: `Validation.validateAssignManyRequest` sammelt alle Fehler (Monat, leere Liste, doppelte oder leere Kategorie, EUR, Betrag ≤ 0, zu groß, neben dem Cent, `Guid.Empty`).
- Domäne: `Domain.planAssignMany` rechnet rein und relativ (neu = alt ∓ Betrag). Gründe werden gesammelt, eine fehlende Kategorie lehnt den ganzen Lauf ab, es gibt keinen Riegel gegen Verfügbar unter 0.
- Handler: `CommandHandlers.assignManyWith` mit `MonthGuard`, `onceFor`, einem `preparedMonth`, einer Entscheidung `AssignmentChangedInBb` mit N Zeilen, dann `sendAll` und dem Bericht ohne zweites GET. Eine Wiederholung prüft Kategorien in Reihenfolge und die Richtung (`sameDirection`).
- Ereignis: `AssignmentChange.Lines`, Schema-Version 2 über `Events.schemaVersionOf`. Version 1 wird über `decodeAssignmentV1` als Liste mit einem Eintrag gelesen. Nachgezogen sind `Assignments.decisionLines`, `Persistence.decisionOf` und `decisionEvent` (Zuweisen mit mindestens einer Zeile), `categoriesOf` und `EventMigration` (schreibt jetzt Version 2).

**Client**
- `Components/Budget/Balance.fs` ist rein: Zeilenauswahl (`candidates`, `balanceRows`), Felder (`parseField`, `fieldError`, `availableAfter`), `restText`, `steppedText`, Status (`editingStatus`, `runStatus`), `submitButton`, `submitHint`, `result`, `undoOffered`, `undoRequest`. Dazu `update` mit den Wirkungen `SendRun`, `SendUndo`, `SendRetry` und `MonthStale`.
- `Components/Budget/BalanceView.fs`: am Handy ein `BottomSheet.tallInspector` (fast ganzer Bildschirm, 72 px Abstand oben wie die Skizze, der Untertitel bricht um), das nur offen gerendert wird. Ab 1024 px steht an der Stelle des Inspektors ein `Detail.panelWith`. Status fest oben, Suche, Zuletzt verwendet, Gruppen, „Rest“, Betragsfelder mit `inputmode=decimal` und `enterKeyHint=next`. „Weiter“ springt ins nächste Feld. Am Handy stehen die Schritt-Knöpfe unter der Zeile mit Fokus, Ergebnis und Knopf fest unten.
- Budget-Seite: `Model.Balance`, die Nachrichten `OpenBalance` und `BalanceMsg`, `EntryAction.BalanceFromOverview`. Die Aufrufe laufen über `assignManyCmdWith`, `balanceUndoCmdWith` und `Retry.command` mit derselben Id. `closesBalance` schließt das Sheet bei Monatswechsel, Verlassen der Seite und Kategoriewahl. Nach einer geschriebenen Zeile wird still neu gelesen (`rereadMonth`).
- Kopf: `MonthView.balanceButton` mit dem neuen DS-Baustein `Button.alertFigure` (im Styleguide unter „Kennzahl mit Aufforderung“). Gesperrt während `monthChanging`.
- Übersicht: `TodoBalance` steht an erster Stelle, mit `MarkError`, „Ausgleichen“ und Schlüssel `balance`. Der Betrag in Zeile 2 ist rot in Mono. Die Route führt über `BalanceFromOverview`.
- DS: `Input.TextInputProps` hat neu `EnterKeyHint` und `Id`. Neu sind außerdem:
  - `Input.amountFieldEndClass` (CSS `.input-amount-end`): Betragsfeld rechtsbündig in Mono, ohne Hero-Größe.
  - `Button.pill`: umrandete runde Pille „Rest“, hält den Fokus im Feld.
  - `Feedback.sheetLineWrapping`: die Ergebniszeile bricht um statt zu kürzen.
  - `BottomSheet.tallInspector` (CSS `.bottom-sheet.fixed-height.tall`).

  Pille, rechtsbündiges Feld und umbrechende Zeile zeigt der Styleguide unter „Pille neben einem Betragsfeld“. Der Status oben steht auf `Backgrounds.void'`, dunkler als Sheet und Panel, wie die Skizze.

**Tests**
- `src/Tests/AssignManyTests.fs`: Planung mit Rundlauf-Eigenschaft, Grenze, Abläufe (ein `FetchMonth`, ein Ereignis mit drei Zeilen, drei `SetAssigned`, Teilfehler, 429 → „Rate-Limit“, Erneut senden nur die gescheiterte Zeile), Befehls-Id (gleicher Bericht, fremde Richtung, Reihenfolge, weniger Kategorien), ein Version-1-Ereignis aus der Datenbank in Historie, Anwendung und Antwort auf seine Id.
- Codec: `BudgetEventMigrationTests` liest Version 1 und schreibt Version 2.
- `RemotingEndpointNegativeTests`: eine Zeile `assignMany`. `RemotingPipelineTests`: `assignMany` antwortet über `/api` mit Rumpf.
- `src/Tests/BalanceClientTests.fs` (32 Tests): Zeilen, Status je Fall, Rest-Tabelle, Knopfsperre mit Eigenschaftstest, Schritte, Verfügbar danach, `undoRequest`/`undoOffered`. Dazu die Abläufe als Aufzählung der Reihenfolgen: Doppeltipp, Rückgängig, Ende des Angebots, verworfene Antworten, Erneut senden, Öffnen über Kopf und Zu tun, Monatswechsel, Verlassen, Schließen, Antwort nach dem Monatswechsel.
- `OverviewTodoTests`: Eintrag 0 und die Route dorthin.
- Browser: Flow `minus-ausgleichen` in `FLOWS`, genau ein Test `[flow:minus-ausgleichen]` in `scripts/minus-ausgleichen.test.mjs`. Neue Sweep-Zustände in `scripts/layout-states.mjs`: `budget-kopf-minus` (390, 412, 1024, 1280), `budget-kopf-minus-gross` (1024), `budget-ausgleichen`, `budget-ausgleichen-ergebnis`, `budget-ausgleichen-teilfehler` und `uebersicht-zu-tun-minus` (je 390, 412, 1280).
- Zuweisungen gehen weiter über `SetAssigned` und `Encode.int` (vorhandener Regressionstest, Weg unverändert).
- `./verify.sh` in Iteration 3: `VERIFY: PASS` (dotnet 5683, node 359). In Iteration 1 war ein Lauf rot durch den Ledger-Test `runMirrorInBackground` (geteilter Lauf-Status, außerhalb dieser Task, allein dreimal grün).

**Iteration 2 (Verifier-Note 1)**
- Betragsfelder in Sheet und Panel sind rechtsbündig (`Input.amountFieldEndClass`).
- Untertitel und Ergebniszeile brechen am Handy um.
- Das Sheet steht in Skizzenhöhe: in der Eingabe sind sechs Zeilen sichtbar, im Teilfehler vier.
- „Rest“ ist eine umrandete Pille (`Button.pill`).
- Die Beschriftung des gesperrten Knopfs (Summe) bleibt.

**Iteration 3 (Verifier-Note 2)**
- `/styleguide` zeigt `BottomSheet.tallInspector` live unter „Fast ganzer Bildschirm (BottomSheet.tallInspector)“, neben „Feste Höhe (BottomSheet.inspector)“.
- `standards/frontend/styleguide.md` §5 ist nachgezogen:
  - Button-Zeile: `pill` und `alertFigure`.
  - Input-Zeile: `amountFieldEndClass`.
  - Feedback-Zeile: `sheetLineWrapping`.
  - BottomSheet-Zeile: `tallInspector` (nur offen gerendert, Höhe Viewport minus 72 px, Untertitel bricht um, für lange Feldlisten; Abgrenzung zu `inspector`).
- §7.13 Punkt 2 nennt `sheetLineWrapping` für einen Erfolg, dessen Satz die Aussage ist.

**Geänderte bestehende Fixtures und Zustände**
- `mockOverview`, `uebersicht` und `uebersicht-angepinnt` lesen jetzt einen Monat mit Zu verteilen über 0 (`budgetMonthPositive`). Mit dem Eintrag 0 stünde in „Zu tun“ ein Eintrag mehr als im Platzhalter, und Invariante 9 meldete ein Springen um 83 px. Den Eintrag zeigt `uebersicht-zu-tun-minus`.
- `scripts/budget-page.test.mjs` erwartet am Handy „-12,34 Ausgleichen ›“.
- `OverviewTodoTests` Fall 6: unter null steht jetzt Eintrag 0.

**Vergleich mit der Skizze** (BB-Screenshots in `docs/ux/budget/skizze-ausgleichen/bb/`, Skizze daneben im selben Ordner, Fixtures erfunden)
- Übersicht Handy: `bb/uebersicht-handy.png` neben `uebersicht-handy.png`. Eintrag oben mit roter Marke, Betrag rot, Knopf „Ausgleichen“. Die Zeile 2 bricht beim fünfstelligen Fixture-Betrag um.
- Budget-Kopf Handy: `bb/budget-kopf-handy.png` neben `budget-kopf-handy.png`. Rote Kante, „Zu verteilen“ oben, Betrag mit „Ausgleichen ›“. Wie heute steht Zu verteilen rechts in eigener Zeile unter Monat und Knöpfen; das ist bei 390 und 412 px gemessen und war vorher schon so, weil Historie, Menü und Monatserster dort stehen.
- Sheet in Eingabe: `bb/ausgleichen-handy-eingabe.png` neben `ausgleichen-handy-eingabe.png`. Mit Fehler am Feld und Schritt-Knöpfen.
- Gedeckt: `bb/ausgleichen-handy-gedeckt.png` neben `ausgleichen-handy-gedeckt.png`. Grün „Gedeckt, danach zu verteilen 0,00 €“, „Verfügbar … · danach …“.
- Fertig: `bb/ausgleichen-handy-fertig.png` neben `ausgleichen-handy-fertig.png`. „✓ … zurückgenommen“ mit „Rückgängig“, Knopf „Fertig“.
- Teilfehler: `bb/ausgleichen-handy-teilfehler.png` neben `ausgleichen-handy-teilfehler.png`. Grüne Kopfzeile, rote Zeile mit Grund, einmal „Erneut senden“.
- Panel am PC (1280 px): `bb/ausgleichen-pc.png` neben `ausgleichen-pc.png`.
- Abweichungen: die drei genannten Ergänzungen (Suche, Schritt-Knöpfe, Verfügbar danach), Tokens statt Hex und „Erneut senden“ einmal. Dazu zwei Punkte, die die Task nicht nennt:
  - Am PC steht „Zu verteilen“ im Kopfknopf über dem Betrag statt davor. Sonst bricht der Kopf bei 1024 px mit fünfstelligem Betrag um, und die Task verlangt dort eine Zeile.
  - Der gesperrte Knopf zeigt wie `renderVals` und die PC-Skizze die Summe („2.000,00 € zurücknehmen“), auch bei einem Fehler am Feld. „Zurücknehmen“ steht nur bei Summe 0. Der Task-Text nennt für den Fehlerfall „Zurücknehmen“; die Skizze gilt.
- Der Hinweis „Fehler am Feld sperrt den Knopf, bis der Betrag passt.“ aus der PC-Skizze steht bei einem Fehler am Feld an Handy und PC.
- Nach dem Lauf zeigt der Status bei verbleibendem Minus „Noch offen“ (wie die Skizze im Teilfehler), sonst „Zu verteilen jetzt“.
- Offen [human-eye]: am Galaxy S25 Ultra prüfen, dass der Feldwechsel die Tastatur nicht schließt und die Zifferntastatur ohne Minus reicht.

**README-Delta:** mit `npm run check:readme-delta` geprüft, Exit 0, „Ganz nachlesen: keine Einträge“. Kein `--keep`. ADR 0104 steht im ADRS-Block mit dem Abschnitt „Umsetzung“.

### Für die Kann-Sammlung
- Beim Öffnen des Panels am PC rückt die Seite so weit, dass das haftende Panel unter dem Kopf steht (`PinnedPanel`), sonst läge der Knopf unten unter dem Fensterrand. Die Liste springt dabei.
- Das Sheet „Minus ausgleichen“ wird am Handy nur offen gerendert und fährt deshalb nicht aus, sondern verschwindet.
- Der Name einer Zeile kürzt am Handy mit „…“ (Skizze ebenso), mit `title`.
- Der gesperrte Knopf nutzt die Sperr-Optik des DS (Akzent gedimmt) statt der grauen Fläche der Skizze.
- Ein abgebrochener Aufruf von Rückgängig zeigt „Nicht zurückgeholt: Ob zurückgeholt wurde, ist unklar: …“, der Wortlaut doppelt sich.

## Nachtrag Review-Lauf 2026-11-30
- Abweichung von der Skizze, von Roman entschieden: die Ergebniszeile nach dem Lauf zeigt nach der DS-Regel nur das ✓ grün, den Satz in Textfarbe (Skizze: ganzer Satz grün).
- Review-Fixes: 3e091f9a, 53c01536, 24abf155, c9c0e845, d230520a, 98a1c532; Ticket design-system-r7kfe (Input.Error ohne roten Feldrand).
