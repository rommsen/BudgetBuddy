---
id: budgeting-wht0m
title: "Erwartete Einnahme: Kindergeld einmal hinterlegen, ein davon gedecktes Minus in Zu verteilen ist gelb statt rot"
status: backlog
type: feature
context: budgeting
created: 2027-01-01
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, zu-verteilen, uebersicht, buddy, erwartete-einnahme]
related_adrs: [0063, 0075, 0083, 0087, 0107]
related_research: [ynab-funktionen-katalog-2026-12-11]
prior_art: [budgeting-q8m4z, budgeting-xzcnk, design-system-de2yr]
---

## Why
Am Ersten verteilt Roman bewusst mehr, als da ist, weil das Kindergeld sicher Mitte des Monats kommt. BB zeigt das wie einen
echten Fehlbetrag: Buddy ist rot, „Zu tun“ meldet „Zu verteilen ist im Minus“ und bietet „Ausgleichen“ an. Ein Rot, das keines
ist, nimmt dem echten Rot die Bedeutung. Geplante Buchungen wie in YNAB will Roman nicht: Die echte Buchung kommt über den
Abruf und wäre dann doppelt da.

## What
Roman hinterlegt einmal in den Einstellungen: Name, Betrag, „kommt bis zum <Tag>“ und den Payee, an dem BB die Buchung erkennt. Das
gilt jeden Monat, bis er es beendet. Es ist eine Ankündigung und keine Buchung. Es gibt höchstens eine.

- **Zu verteilen bleibt, wie es ist.** Betrag, Vortrag, Kette und Historie ändern sich nicht, nur das Urteil über das Minus.
- **Offen** ist die Einnahme im laufenden Monat bis einschließlich ihres Tags, solange keine passende Buchung mit Kategorie da ist.
- **Passend** ist ein Eingang auf einem Konto im Budget mit Buchungsdatum im laufenden Monat und demselben Payee (getrimmt, ohne
  Groß- und Kleinschreibung), nicht gelöscht. Der Betrag darf abweichen.
- **Eingelöst** ist sie mit einer passenden Buchung, die eine Kategorie hat. Ohne Kategorie zählt die Buchung noch nicht in Zu
  verteilen, die Einnahme bleibt dann offen.
- **Ausgeblieben** ist sie nach ihrem Tag ohne passende Buchung. Dann zählt sie nicht mehr, und alles ist wieder rot.

Stand des Gesprächs vom 2027-01-01: Roman hat nur diese eine Einnahme, das Kindergeld. Das Gehalt ist für den nächsten Monat
gedacht und gehört nie hierher, es würde jedes Minus decken (dafür ledger-j9a13, „Zählt ab“). Auslagen gehören auch nicht
hierher, weil ihr Termin offen ist.

### Skizze
`design/skizzen/budgeting-wht0m/`, neun Ansichten. **Freigabe durch Roman steht aus.** Sichtbare Elemente:

- `uebersicht`: gelbe Zeile „Kindergeld kommt bis zum 20.“ / „Deckt das Minus von <Betrag> in Zu verteilen“ als letzter Eintrag in „Zu
  tun“, Betrag „Zu verteilen“ in der Karte Monat gelb, Buddy gelb.
- `uebersicht-allein`: dieselbe Zeile ohne weiteren Eintrag, ohne großen ersten Eintrag und ohne Hauptknopf.
- `uebersicht-teil`: roter Eintrag wie heute, Zeile 2 „<Minus> · nach Kindergeld fehlen noch <Rest>“.
- `budget-kopf`: Block Zu verteilen gelb (neue Variante `Button.waitingFigure`, Form wie `alertFigure`), rechts „Kindergeld bis 20. ›“.
- `ausgleichen`: „Noch offen“ gelb, darunter der Hinweis „Kindergeld (<Betrag>) kommt bis zum 20. und deckt das Minus. Du musst nichts
  ausgleichen.“ Alles andere wie heute.
- `targets-anwenden`: „Zu verteilen danach“ gelb, darunter „Kindergeld (<Betrag>) kommt bis zum 20. und deckt das Minus.“
- `einstellungen-leer`, `einstellungen`, `einstellungen-bearbeiten`: Karte „Erwartete Einnahme“ unter „Konten“.

## Acceptance criteria
**Hinterlegen und erkennen**
- [ ] Die Karte „Erwartete Einnahme“ legt an, ändert und beendet: Name, Betrag über 0, Tag 1 bis 31 (im kürzeren Monat gilt der letzte
      Tag), Payee aus der Payee-Auswahl. Die API-Grenze meldet alle Fehler zugleich.
- [ ] Die Karte zeigt für den laufenden Monat „offen“ (gelb), „gekommen am <Tag>.“ (grün) oder „ausgeblieben“ (rot) und darunter, wann
      zuletzt eine passende Buchung kam. Im Formular steht dasselbe Datum mit Betrag unter dem gewählten Payee, ohne Treffer „Von diesem
      Payee kam noch nichts.“
- [ ] Zu verteilen, Vortrag und Historie sind mit und ohne erwartete Einnahme gleich.
- [ ] Eine passende Buchung mit Kategorie löst die Einnahme ein, auch bei abweichendem Betrag. Ab dann zählt sie in diesem Monat nicht
      mehr zusätzlich, im nächsten ist sie wieder offen.
- [ ] Ist die passende Buchung da, aber noch ohne Kategorie, bleibt ein gedecktes Minus gelb.
- [ ] Am Tag selbst ist die Einnahme noch offen, am Tag danach ausgeblieben (Europe/Berlin, die Zeit kommt als Parameter).

**Anzeigen**
- [ ] Budgetstatus des laufenden Monats: gelb statt rot, wenn Zu verteilen plus Überziehung plus offene Einnahme mindestens 0 ist.
      Buddy folgt ihm.
- [ ] Eintrag in „Zu tun“, Karte Monat, Block im Budget-Kopf und „Minus ausgleichen“ urteilen nur über Zu verteilen: gelb, wenn es mit der
      offenen Einnahme mindestens 0 ist. „Zu verteilen danach“ in „Targets anwenden“ urteilt ebenso über den Betrag danach.
- [ ] Reicht die Einnahme nicht, bleibt alles rot, und „Zu tun“ nennt den Rest wie in `uebersicht-teil`.
- [ ] Die gelbe Zeile in „Zu tun“ steht immer am Ende, nie groß und nie mit Hauptknopf. Ein Tipp öffnet wie heute das Budget mit „Minus
      ausgleichen“. Steht nur sie da, ist „+ Buchung“ die Hauptaktion (`captureQuiet`).
- [ ] Der gelbe Block im Budget-Kopf öffnet wie der rote „Minus ausgleichen“, Ausgleichen geht dort weiter. Ein langer Name kürzt im
      Block, der Kopf läuft bei keiner Breite über.
- [ ] Auch „danach“ beim Zuweisen und die Zeile „Zu verteilen“ in der Kategorie-Auswahl sind dann gelb statt rot, soweit sie heute rot
      sind (nicht in der Skizze, damit dasselbe Minus nirgends zwei Farben hat).
- [ ] Andere Monate als der laufende bleiben unverändert.
- [ ] `npm run skizze:vergleich -- budgeting-wht0m` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Der gelbe Block wirkt ruhiger als der rote und fällt trotzdem auf. [human-eye]

## Notes
**Entschieden beim Verfeinern (2027-01-01)**
- **Zustand, kein Ereignis** (ADR 0083): Die Hinterlegung ändert keinen Betrag, sie steht bei den Einstellungen. Offen, eingelöst und
  ausgeblieben werden bei jedem Lesen aus dem Kassenbuch abgeleitet und nicht gespeichert. Ein Target ist dagegen Ereignis, weil es
  Beträge vergangener Monate bestimmt.
- **Payee statt Muster:** Gewählt wird ein vorhandener Payee. Erkennt BB die Buchung nicht, zählt die Einnahme bis zu ihrem Tag doppelt
  und verdeckt ein echtes Minus, deshalb zeigt die Karte, ob und wann zuletzt etwas kam.
- **Weg zum Client:** `BudgetMonth` bekommt ein Optionsfeld mit Name, Tag und Betrag, gesetzt nur im laufenden Monat und nur solange die
  Einnahme offen ist. Übersicht, Budget und Buddy lesen schon denselben Monat. Fixtures in `scripts/*.test.mjs` im selben Schritt prüfen.
- Die Entscheidungen werden nach der Freigabe eine ADR.

**Abgleich mit BB heute**
- Der Knopf „Ausgleichen“ fällt auf der Übersicht weg, solange die Einnahme reicht. Der Weg bleibt über die Zeile und den Block.
- Sonst fehlt keine Funktion der heutigen Seiten.

**Vor dem Promoten**
- Freigabe der Skizze durch Roman.
- Teilen in zwei Tasks: erst Server und Karte in den Einstellungen, danach die Anzeige. Zusammen ist es für einen Worker viel.

**Fundstellen (Stand a9b9ca23)**
- Status: `budgetStatus` in `src/Client/Components/Budget/Status.fs`, Gesicht in `src/Client/BudgetFace.fs`.
- „Zu tun“: `todos`, `TodoBalance`, `todoState` in `src/Client/Components/Overview/Types.fs`, Karte Monat und `captureQuiet` in `View.fs`.
- Budget-Kopf: `toBeBudgetedBlockView` in `src/Client/Components/Budget/MonthView.fs`, `Button.alertFigure` in
  `src/Client/DesignSystem/Button.fs`.
- „Minus ausgleichen“: `editingStatus` in `Balance.fs`, `statusBox` in `BalanceView.fs`. „Targets anwenden“: `toBeBudgetedAfterTone` in
  `Targets.fs`, `afterAmount` in `TargetsView.fs`. Zuweisen: `AssignAfter` in `MovesView.fs`.
- Zufluss im Monat: `inputsOfBbMonthFor` und `stepMonth` in `src/Server/Budgeting/Domain.fs`.

Das Repo ist öffentlich: keine echten Beträge in Tests, Skizze und Doku.
