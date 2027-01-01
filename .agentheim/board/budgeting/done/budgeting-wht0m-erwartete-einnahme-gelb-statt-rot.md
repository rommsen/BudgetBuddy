---
id: budgeting-wht0m
title: "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"
status: done
type: feature
context: budgeting
created: 2027-01-01
completed:
depends_on: [design-system-001-styleguide, budgeting-sctz7]
blocks: []
tags: [budget, zu-verteilen, uebersicht, buddy, erwartete-einnahme]
related_adrs: [0127, 0075, 0087, 0104, 0107]
related_research: [ynab-funktionen-katalog-2026-12-11]
prior_art: [budgeting-q8m4z, budgeting-xzcnk, budgeting-xq9zb, design-system-de2yr]
---

## Why
Am Ersten verteilt Roman bewusst mehr, als da ist, weil das Kindergeld sicher Mitte des Monats kommt. BB zeigt das wie einen
echten Fehlbetrag: Buddy ist rot, „Zu tun“ meldet „Zu verteilen ist im Minus“ und bietet „Ausgleichen“ an. Ein Rot, das keines
ist, nimmt dem echten Rot die Bedeutung. Geplante Buchungen wie in YNAB will Roman nicht: Die echte Buchung kommt über den
Abruf und wäre dann doppelt da.

## What
Seit budgeting-sctz7 kennt BB die erwarteten Einnahmen und ihren Stand. Decken die noch offenen ein Minus in Zu verteilen, wird es gelb statt rot.
Regeln: ADR 0127.

- **Offene Summe** des laufenden Monats: die Beträge aller offenen Einnahmen (`IncomeOpen`), dazu bei den gekommenen, was noch ohne
  Kategorie ist (`ArrivedIncome.Uncategorized`, es steht noch nicht in Zu verteilen). Gekommene mit Kategorie, ausgebliebene und Buchungen,
  die als mögliches Duplikat warten, zählen nicht.
- **Zu verteilen bleibt, wie es ist.** Nur Farbe und Text ändern sich.
- **Jede Anzeige urteilt über ihren eigenen Betrag** und nennt nur die Summe, bei einer Einnahme gleich wie bei fünf (Roman, 2027-01-01).

### Skizze
Freigegeben von Roman am 2027-01-01. `design/skizzen/budgeting-wht0m/`, hier die sieben Ansichten:
- `uebersicht`: gelbe Zeile „Erwartete Einnahmen decken das Minus“ / „<Minus> · es kommen noch <Summe>“ als letzter Eintrag in „Zu tun“,
  Betrag „Zu verteilen“ in der Karte Monat gelb, Buddy gelb.
- `uebersicht-allein`: dieselbe Zeile ohne weiteren Eintrag, ohne großen ersten Eintrag und ohne Hauptknopf.
- `uebersicht-teil`: roter Eintrag wie heute, Zeile 2 „<Minus> · <Summe> erwartet, <Rest> fehlen“.
- `budget-kopf`: Block Zu verteilen gelb (neue Variante `Button.waitingFigure`, Form wie `alertFigure`), rechts „<Summe> erwartet ›“.
- `ausgleichen`: „Noch offen“ gelb, darunter „Es kommen noch erwartete Einnahmen von <Summe>. Sie decken das Minus, du musst nichts
  ausgleichen.“ (`ErrorDisplay.attentionNote`) und der Link „Erwartete Einnahmen ansehen“.
- `ausgleichen-rot`: wie heute, dazu der Link „Kommt noch Geld? Erwartete Einnahme hinterlegen“.
- `targets-anwenden`: „Zu verteilen danach“ gelb, darunter „Erwartete Einnahmen von <Summe> decken das Minus.“

## Acceptance criteria
- [ ] Budgetstatus des laufenden Monats: gelb statt rot, wenn Zu verteilen plus Überziehung plus offene Summe mindestens 0 ist. Buddy folgt ihm.
      Ohne offene Summe ist der Status wie heute.
- [ ] „Zu tun“, Karte Monat, Block im Budget-Kopf und „Minus ausgleichen“ urteilen nur über Zu verteilen: gelb, wenn es unter 0 und mit der
      offenen Summe mindestens 0 ist. „Zu verteilen danach“ in „Targets anwenden“ urteilt ebenso über den Betrag danach.
- [ ] Eine überzogene Kategorie bleibt ein eigener roter Eintrag in „Zu tun“, auch wenn die Zeile zu den erwarteten Einnahmen gelb ist.
- [ ] Reicht die Summe nicht, bleibt alles rot, und „Zu tun“ nennt Summe und Rest wie in `uebersicht-teil`. Ohne offene Summe steht dort der
      heutige Text.
- [ ] Die passende Buchung ist da, aber ohne Kategorie: ein gedecktes Minus bleibt gelb. Mit der Kategorie Zu verteilen zählt sie einmal, in
      Zu verteilen.
- [ ] Die gelbe Zeile in „Zu tun“ steht immer am Ende, nie groß und nie mit Hauptknopf. Ein Tipp öffnet das Budget mit „Minus ausgleichen“.
      Steht nur sie da, ist „+ Buchung“ die Hauptaktion (`captureQuiet`), und es steht kein „Alles erledigt“ daneben.
- [ ] Der gelbe Block öffnet wie der rote „Minus ausgleichen“, Ausgleichen geht dort weiter wie heute. Auch mit fünfstelligen Beträgen läuft der
      Kopf bei keiner Breite über.
- [ ] Beide Links in „Minus ausgleichen“ öffnen die Einstellungen an der Karte „Erwartete Einnahmen“, der rote dort gleich mit der Auswahl der
      letzten Eingänge. „Zurück“ führt ins Budget.
- [ ] „Zu verteilen danach“ beim Zuweisen und die Zeile „Zu verteilen“ in der Kategorie-Auswahl sind gelb, soweit sie heute rot sind. Das zeigt
      die Skizze nicht, Grund: dasselbe Minus hat sonst zwei Farben.
- [ ] Andere Monate als der laufende sind unverändert, die offene Summe fehlt dort.
- [ ] Nach dem Anlegen, Ändern oder Entfernen einer Einnahme zeigen Buddy, Übersicht und Budget den neuen Stand, ohne dass Roman neu lädt.
- [ ] Ist die Liste der Einnahmen oder das Kassenbuch nicht lesbar, liest sich der Monat trotzdem, ohne offene Summe und damit rot.
- [ ] Der Styleguide nennt Gelb für ein gedecktes Minus, die drei Marken „offen“, „am <Tag>. gekommen“ und „ausgeblieben“ der Karte aus
      budgeting-sctz7 (Design-Review) und `Button.waitingFigure`, `/styleguide` zeigt den Baustein.
- [ ] `npm run skizze:vergleich -- budgeting-wht0m` endet für alle dreizehn Ansichten mit Exit 0, Abweichungen nur die genannten.
- [ ] README budgeting beschreibt das heutige Verhalten.
- [ ] Der gelbe Block wirkt ruhiger als der rote und fällt trotzdem auf. [human-eye]

## Notes
- **Weg zum Client:** ein Optionsfeld mit der offenen Summe an `BudgetMonth` (`src/Shared/Budgeting.fs`), gesetzt nur im laufenden Monat.
  Übersicht, Budget und Buddy lesen schon denselben Monat. Muster für ein Optionsfeld mit älteren Clients: `MonthOverspent`.
- **Abweichung von heute, von Roman freigegeben:** Der Knopf „Ausgleichen“ fällt auf der Übersicht weg, solange die Summe reicht.
- Status: `budgetStatus` in `src/Client/Components/Budget/Status.fs`, Gesicht in `src/Client/BudgetFace.fs`.
- „Zu tun“: `todos`, `TodoBalance`, `todoState` in `src/Client/Components/Overview/Types.fs`, Karte Monat und `captureQuiet` in `View.fs`.
- Budget-Kopf: `toBeBudgetedBlockView` in `src/Client/Components/Budget/MonthView.fs`, `Button.alertFigure` in
  `src/Client/DesignSystem/Button.fs`.
- „Minus ausgleichen“: `editingStatus` in `Balance.fs`, `statusBox` in `BalanceView.fs`. „Targets anwenden“: `toBeBudgetedAfterTone` in
  `Targets.fs`, `afterAmount` in `TargetsView.fs`. Zuweisen: `AssignAfter` in `MovesView.fs`.
- Der Test „Über die BudgetApi hinterlegt ändert sie weder den Monat noch die Historie“ (`src/Tests/ExpectedIncomeTests.fs`) vergleicht den ganzen
  `BudgetMonth`. Das neue Feld dort ausnehmen, Zu verteilen und alle übrigen Zahlen weiter vergleichen.
- Lesen des Monats: `budgetMonthWithoutYnab` in `src/Server/Budgeting/QueryHandlers.fs`, Ladezeit im Blick behalten (`ReadTiming.fs`).
- `scripts/layout-states.mjs` hat 66 von 66 erlaubten Zuständen: bestehende erweitern (`uebersicht-zu-tun-minus`, `budget-kopf-minus`,
  `budget-ausgleichen`, `budget-targets-anwenden`), ohne dass der rote Fall aus der Messung fällt.
- Das Repo ist öffentlich: keine echten Beträge, Namen oder Payees in Tests und Doku.

## Verifier note (iteration 1)
**VERDICT: FAIL**, ITERATION_HINT: likely-fixable

REASONS:
- „`npm run skizze:vergleich -- budgeting-wht0m` endet für alle dreizehn Ansichten mit Exit 0“ gilt nur manchmal: `ausgleichen` scheiterte in 3 von 6, `ausgleichen-rot` in 2 von 3 Läufen mit drei Vergleichen gleichzeitig. Ursache ist ein Wettlauf in `design/skizzen/budgeting-wht0m/vergleich.mjs`: `openBalance` wartet nur auf `balance-expected-link`. Antwortet `getRecentMoveCategories` erst danach, tragen die Zeilen von „Zuletzt verwendet“ ihre Kennung wieder. In BB ist nichts zu sehen.
- „‚Zu verteilen danach‘ beim Zuweisen … gelb“ hat keinen Test. Die Farbe entsteht nur in der Ansicht (`previewSlot`), ebenso die Zeile „von“ (`sideContent`).

SUGGESTED_FIX:
1. In `openBalance` auch auf „Zuletzt verwendet“ warten, beide Ansichten mehrmals laufen lassen, drei gleichzeitig.
2. Das Urteil für beide Stellen als reine Daten (`AssignAfter`, `TransferEnd` in `Moves.fs`), wie `coverAfter`. Prüfen: gedeckt, ein Cent zu wenig, keine offene Summe.

## Outcome

Decken die noch offenen erwarteten Einnahmen ein Minus in Zu verteilen, steht es gelb statt rot. Zu verteilen selbst ändert sich nicht.

**Server**
- `BudgetMonth.OpenExpectedIncome` (`src/Shared/Budgeting.fs`, Option) trägt die offene Summe, nur im laufenden Monat. Gerechnet in `openExpectedIncome` (`src/Server/Budgeting/Domain.fs`), eingetragen in `withOpenExpectedIncome` (`src/Server/Budgeting/ExpectedIncomes.fs`), angeschlossen in `getBudgetMonth` (`src/Server/Api.fs`). Sind Einnahmen oder Kassenbuch nicht lesbar, kommt der Monat ohne sie.
- Ladezeit: Ohne hinterlegte Einnahme kommt eine kleine Abfrage dazu, mit einer hinterlegten das Lesen der Buchungen von zwei Monaten. Die Zeit steckt in `rest_ms` und `gesamt_ms` der Zeile „Budget-Ladezeit“. Mit echten Datenmengen ist sie nicht gemessen.

**Client**
- Eine Regel für alle Anzeigen: `minusVerdict` (`src/Shared/Budgeting.fs`). `AfterTone` in `Targets.fs` ist dadurch entfallen.
- Zeile „Erwartete Einnahmen decken das Minus“: `TodoExpected` und `leadingTodo` in `src/Client/Components/Overview/Types.fs`.
- Gelber Block: `Button.waitingFigure`, im Styleguide und in `/styleguide`. Die drei Marken der Karte und Gelb für ein gedecktes Minus stehen in §2 des Styleguides.
- Die Links in „Minus ausgleichen“ rollen die Karte „Erwartete Einnahmen“ ins Bild (`RevealExpectedIncomesRequested`), der rote zeigt gleich die letzten Eingänge.
- Nach Speichern oder Entfernen liest Buddy neu. Kommt die Antwort erst auf Übersicht oder Budget an, liest auch diese Seite neu.

**Belege**
- Gate: `VERIFY: PASS`, Protokoll `/private/tmp/claude-501/s/804876810799/scratchpad/work/budgeting-wht0m.verify.log`. Nach diesem Lauf hat der Worker keine Datei geändert. Es ist der zweite volle Lauf: der erste war rot, weil `guard:classes` zwei Parameter in Klassen-Strings und eine Bedingung nicht auflösen konnte. Das ist im Code behoben, ohne neue Ausnahme.
- `npm run skizze:vergleich -- budgeting-wht0m` endet für alle dreizehn Ansichten mit Exit 0, je Ansicht einzeln aufgerufen.
- Bilder der sieben Ansichten bei 412 und 1440 px aus BB mit gemockter API: `/private/tmp/claude-501/s/804876810799/scratchpad/work/bilder-budgeting-wht0m/`.
- Die Server-Tests waren vor dem Code rot. Die Client-Tests entstanden zusammen mit dem Code, dass sie greifen, zeigen die Gegenproben: elf Mutanten (Regel deckt nie, genau 0 zählt nicht, Status ohne Überziehung, Zeile nicht am Ende, Zeile groß, ausgebliebene zählen, ohne Kategorie zählt nicht, Summe in jedem Monat, Link in jedem Monat, Übersicht zieht nicht nach, Gesicht liest nicht), jeder macht mindestens einen Test rot.
- Nach Verifier-FAIL in Iteration 1 vom Conductor nachgebessert: Der Skizzenvergleich wartet in „Minus ausgleichen“ auch auf „Zuletzt verwendet“ (vorher endete er unter Last manchmal mit Exit 1, danach zwölfmal mit Exit 0). Das Urteil für „Zu verteilen danach“ beim Zuweisen, die Zeilen „von“ und „nach“ und „Targets anwenden“ steht jetzt als reine Daten in `AssignAfter`, `TransferEnd.Verdict` (`Moves.fs`) und `targetsVerdict` (`Targets.fs`), mit drei Tests. Drei Mutanten, die über Zu verteilen des Monats statt über den Betrag danach urteilen, machen je einen davon rot.
- Sweeps hat diese Task nicht laufen lassen. Die vier erweiterten Zustände liefen einzeln ohne Verletzung, die Zahl der Zustände bleibt 66. Gelb wird bei eigenen Breiten gemessen (413 und 1439 px, im Kopf 413, 768 und 1441 px), Rot bei den bisherigen. Im Sweep darf `deferred.body` jetzt von der Breite abhängen.

**Abweichungen von Skizze und Task**
- „<Summe> erwartet ›“ im gelben Block bricht bei Platzmangel nach dem Betrag um. Mit fünfstelligen Beträgen lief der Kopf sonst bei 320, 360, 768 und 1440 px über. Gemessen von 320 bis 1600 px scrollt die Seite jetzt nirgends seitlich. Bei genau 1440 px mit zwei fünfstelligen Überziehungen ragen die Werkzeuge noch 3 px in den Rand des Kopfs, der bekannte Fall aus `budget-kopf-bb-rechnet`.
- Satz und Link in „Minus ausgleichen“ scrollen mit den Zeilen, in der Skizze stehen sie im festen Bereich. Fest blieben am Handy mit offener Tastatur 20 px für die Felder. In Ruhe sieht es gleich aus.
- Satz und Link richten sich nach Zu verteilen des Monats, nicht nach der Eingabe, sonst sprängen die Felder beim Tippen. Der Betrag „Noch offen“ urteilt über den Rest. Reicht die Summe erst mit eingetippten Beträgen, ist er gelb ohne Satz darunter.
- Der Satz bricht im Panel bei 1024 und 1280 px einmal mehr um als in der Skizze, im Vergleich als Ausnahme der Höhe eingetragen.
- „Targets anwenden“: Gibt es eine offene Summe, steht der Platz des Satzes immer, damit die Knöpfe beim Abwählen nicht springen. Höhe des Dialogs im Vergleich ausgenommen, weil die Skizze den Platz der Pause-Zeile weglässt. Die Skizze zeigt den Dialog auch ohne seine Hülle; der Vergleich setzt deren Fläche dafür auf den Grund der Seite.
- Ebenfalls gelb, obwohl die Task sie nicht nennt (ADR 0127 Punkt 6, jede Anzeige urteilt über ihren Betrag): „Zu verteilen jetzt“ nach „Targets anwenden“, die Zeile „von Zu verteilen“ beim Holen und „Zu verteilen danach“ unter „decken“.
- Der rote Link zeigt die Auswahl der letzten Eingänge nicht, wenn in der Karte noch ein angefangenes Formular offen ist. Das Formular bleibt stehen, damit keine Eingabe verloren geht.
- Nicht gelb: In der Kategorie-Auswahl des Kassenbuchs steht das Minus an „Inflow: Ready to Assign“ weiter rot. Dafür bräuchte `YnabCategory` ein neues Feld.

**Für den Conductor**
- README budgeting: `README_DELTA` trägt nur den neuen Eintrag **Offene Summe**, die Änderungen an bestehenden Einträgen stehen unten als Handänderungen (die Einträge sind zu lang für den Block). Dasselbe als reines Delta mit `replace` liegt in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wht0m.delta-budgeting.iter-1.json`. Nur einen der beiden Wege anwenden.
- README ledger: eigenes Delta `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wht0m.delta-ledger.iter-1.json`. Geprüft mit Exit 0, wegen Prüfung 9 mit `--also budgeting=/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wht0m.delta-budgeting.iter-1.json`.
- Für die Kann-Sammlung budgeting: Bei 768 und 769 px bricht die Zeile Monatserster mit großen Beträgen in zwei Reihen um und schiebt die Liste beim Laden um 24 px, auch mit rotem Block. Im Zustand `budget-kopf-minus` als Ausnahme für 768 px eingetragen.
- Offen für Roman [human-eye]: ob der gelbe Block ruhiger wirkt als der rote und trotzdem auffällt (`budget-kopf-412.png`, `budget-kopf-1440.png`).

Handänderungen in der README von budgeting:
- ALT: „Zu verteilen danach“ steht in der Vorschau im Minus rot (`toBeBudgetedAfterTone`).
  NEU: „Zu verteilen danach“ steht in der Vorschau im Minus rot, von der **Offene Summe** gedeckt gelb mit „Erwartete Einnahmen von <Summe> decken das Minus.“ darunter (`minusVerdict`, budgeting-wht0m).
- ALT: Ein Minus in Zu verteilen zeigt BB heute auch dann rot, wenn sie es deckt; die gelbe Anzeige kommt mit budgeting-wht0m.
  NEU: Decken die noch offenen zusammen ein Minus in Zu verteilen, steht es gelb statt rot (**Offene Summe**).
- ALT: im Minus rot und als Ganzes der Knopf „Ausgleichen ›“ (**Ausgleichen**).
  NEU: im Minus rot und als Ganzes der Knopf „Ausgleichen ›“ (**Ausgleichen**), gelb mit „<Summe> erwartet ›“, wenn die **Offene Summe** es deckt (`Button.waitingFigure`, budgeting-wht0m; fehlt dem Kopf der Platz, bricht der Text nach dem Betrag um).
- ALT: es steht im roten Block.
  NEU: es steht im roten oder gelben Block.
- ALT: (`TodoBalance`, rote Marke, Knopf „Ausgleichen“, `BalanceFromOverview`) und der Kopf
  NEU: (`TodoBalance`, rote Marke, Knopf „Ausgleichen“, `BalanceFromOverview`), bei gedecktem Minus stattdessen die Zeile „Erwartete Einnahmen decken das Minus“ am Ende von „Zu tun“ (`TodoExpected`, budgeting-wht0m), und der Kopf
- ALT: als Ganzes ein Knopf mit „Ausgleichen ›“ (in jedem gezeigten Monat,
  NEU: als Ganzes ein Knopf mit „Ausgleichen ›“, gedeckt ein gelber mit „<Summe> erwartet ›“ (in jedem gezeigten Monat,
- ALT: Oben der Status: „Noch offen“ rot,
  NEU: Oben der Status: „Noch offen“ rot, gelb, wenn die **Offene Summe** den noch offenen Betrag deckt,
- ALT: plus den geschriebenen Zeilen. Die Zeilen:
  NEU: plus den geschriebenen Zeilen. Darunter steht im laufenden Monat, solange Zu verteilen im Minus ist (`Balance.expectedHint`, budgeting-wht0m): gedeckt der gelbe Satz „Es kommen noch erwartete Einnahmen von <Summe>. …“ und der Link „Erwartete Einnahmen ansehen“, sonst der Link „Kommt noch Geld? Erwartete Einnahme hinterlegen“. Satz und Link richten sich nach Zu verteilen des Monats und nicht nach der Eingabe, und sie scrollen mit den Zeilen. Beide Links öffnen die Einstellungen an der Karte „Erwartete Einnahmen“, „Zurück“ führt ins Budget. Die Zeilen:
- ALT: ein negativer Betrag mit Minus und in Rot (`Overspent.coverAfter`)
  NEU: ein negativer Betrag mit Minus und in Rot, von der **Offene Summe** gedeckt in Gelb (`Overspent.coverAfter`)
- ALT: Zu verteilen ist also im Minus oder deckt das Überzogene nicht. **Gelb**: etwas ist überzogen,
  NEU: Zu verteilen ist also im Minus oder deckt das Überzogene nicht, und auch die **Offene Summe** der erwarteten Einnahmen deckt es nicht. **Gelb**: sie deckt es (budgeting-wht0m), etwas ist überzogen,
- ALT: nach einer Ablehnung nicht, nach einem Abbruch schon.
  NEU: nach einer Ablehnung nicht, nach einem Abbruch schon. Dasselbe gilt für Speichern und Entfernen einer erwarteten Einnahme (`ExpectedIncomes.changesBudgetStand`).
- ALT: Diese Summe zeigt BB heute nirgends, budgeting-wht0m braucht sie.
  NEU: Sie geht in die **Offene Summe** ein.
- ALT: Die Einleitung der Karte sagt schon, dass Buddy bei einem gedeckten Minus gelb statt rot ist; das gilt erst mit budgeting-wht0m.
  NEU: Die Links in „Minus ausgleichen“ rollen die Karte ins Bild, der Fokus geht auf ihren Kopf (`RevealExpectedIncomesRequested`, budgeting-wht0m); der rote zeigt gleich die Auswahl der letzten Eingänge, der gelbe die Liste. Kommt die Antwort auf ein Speichern oder Entfernen erst an, wenn die Übersicht oder das Budget offen ist, liest diese Seite neu.

### Nachtrag aus dem Review (2027-01-01)
- Fehler behoben: Stand in der Karte noch ein angefangenes Formular, lud der rote Link die Auswahl dahinter mit, und nach dem Speichern stand sie statt der Liste da.
- Unter 400 px bricht die gelbe Zeile in „Zu tun“ um. Vorher fehlte dem Titel das letzte Wort und bei großen Beträgen Zeile 2 die Summe. Im Skizzenvergleich als Ausnahme der Höhe eingetragen, ab 412 px unverändert.
- In „Minus ausgleichen“ liegt am Handy 12 px mehr Platz unter dem Link als in der Skizze. Seine Trefferfläche lag 4 px auf dem Suchfeld.
- Wo sichtbar nur die Farbe „gedeckt“ sagt, nennt es der Vorleser (`Money.coveredWord`).
- Für die offene Summe liest BB nur noch den laufenden Monat. Die Zeit steht als `einnahmen_ms` in der Zeile „Budget-Ladezeit“, ein Lesefehler als „Offene Summe für <Monat> lesen gescheitert, es geht ohne weiter“.
- Vereinfacht: `expectedHint` und `TransferEnd.Verdict` tragen das Urteil (`MinusVerdict`) selbst, ohne eigenen Typ und ohne Option.
- Bekannte Grenze von Buddy, solange Eingang und Ausgaben beide ohne Kategorie sind: Kann-Sammlung `budgeting-h9c3w`, Punkt 25.
- Fehler aus budgeting-sctz7 behoben, aufgefallen im Gate: Auf einem langsamen Gerät stand der Fokus nach „Einnahme hinzufügen“ manchmal auf „Abbrechen“ statt auf dem ersten Eingang, nach dem letzten Entfernen nirgends. `Persons.focusWhenLost` wartet jetzt, bis das alte Element weg und das Ziel da ist (auch für die Karten Personen und Nutzer). Der `[fokus]`-Test erzeugt das zu frühe Bild selbst und war vorher rot.
