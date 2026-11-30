---
id: budgeting-q8m4z
title: "Minus in „Zu verteilen“ ausgleichen: Eintrag ganz oben in „Zu tun“, Kopf-Knopf auf der Budget-Seite, Sheet mit allen Kategorien mit Guthaben und Betragsfeld je Zeile, ein Sammelbefehl assignMany mit Rückgängig für den ganzen Lauf"
status: backlog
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
