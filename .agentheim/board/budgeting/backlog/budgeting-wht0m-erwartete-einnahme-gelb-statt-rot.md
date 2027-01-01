---
id: budgeting-wht0m
title: "Ein Minus in Zu verteilen, das erwartete Einnahmen decken, ist gelb statt rot: Buddy, „Zu tun“, Budget-Kopf, „Minus ausgleichen“ und „Targets anwenden“"
status: backlog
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
