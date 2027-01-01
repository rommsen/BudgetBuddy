---
id: budgeting-wht0m
title: "Erwartete Einnahmen: an einer Buchung wie dem Kindergeld „Jeden Monat erwarten“ wählen, ein davon gedecktes Minus in Zu verteilen ist gelb statt rot"
status: backlog
type: feature
context: budgeting
created: 2027-01-01
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, zu-verteilen, uebersicht, buddy, erwartete-einnahme, kassenbuch, einstellungen]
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
Roman wählt an einem Eingang im Kassenbuch „Jeden Monat erwarten“. Name, Betrag, „kommt bis zum <Tag>“ und der Payee sind aus der
Buchung vorausgefüllt, er bestätigt oder passt an. Das gilt jeden Monat, bis er es entfernt. Es ist eine Ankündigung und keine
Buchung. Es kann beliebig viele geben (Roman, 2027-01-01: „das soll ja schon generisch sein“), je Payee höchstens eine. Die Liste
steht in den Einstellungen.

- **Zu verteilen bleibt, wie es ist.** Betrag, Vortrag, Kette und Historie ändern sich nicht, nur das Urteil über das Minus.
- **Offen** ist die Einnahme im laufenden Monat bis einschließlich ihres Tags, solange keine passende Buchung mit Kategorie da ist.
- **Passend** ist ein Eingang auf einem Konto im Budget mit Buchungsdatum im laufenden Monat und demselben Payee (getrimmt, ohne
  Groß- und Kleinschreibung), nicht gelöscht. Der Betrag darf abweichen.
- **Eingelöst** ist sie mit einer passenden Buchung, die eine Kategorie hat. Ohne Kategorie zählt die Buchung noch nicht in Zu
  verteilen, die Einnahme bleibt dann offen.
- **Ausgeblieben** ist sie nach ihrem Tag ohne passende Buchung. Dann zählt sie nicht mehr.
- **Mehrere offene** zählen zusammen. Jede Anzeige außer der Liste nennt nur die Summe, nie einen Namen oder Tag, und lautet bei einer
  Einnahme gleich wie bei fünf (Roman, 2027-01-01: „keine große Komplexität“). Aufgeschlüsselt wird nur in den Einstellungen.

Stand des Gesprächs vom 2027-01-01: Heute ist es nur das Kindergeld. Das Gehalt ist für den nächsten Monat
gedacht und gehört nie hierher, es würde jedes Minus decken (dafür ledger-j9a13, „Zählt ab“). Auslagen gehören auch nicht
hierher, weil ihr Termin offen ist.

### Skizze
`design/skizzen/budgeting-wht0m/`, dreizehn Ansichten, dritte Fassung. **Freigabe durch Roman steht aus.** Sichtbare Elemente:

- `uebersicht`: gelbe Zeile „Erwartete Einnahmen decken das Minus“ / „<Minus> · es kommen noch <Summe>“ als letzter Eintrag in „Zu
  tun“, Betrag „Zu verteilen“ in der Karte Monat gelb, Buddy gelb.
- `uebersicht-allein`: dieselbe Zeile ohne weiteren Eintrag, ohne großen ersten Eintrag und ohne Hauptknopf.
- `uebersicht-teil`: roter Eintrag wie heute, Zeile 2 „<Minus> · <Summe> erwartet, <Rest> fehlen“.
- `budget-kopf`: Block Zu verteilen gelb (neue Variante `Button.waitingFigure`, Form wie `alertFigure`), rechts „<Summe> erwartet ›“.
- `ausgleichen`: „Noch offen“ gelb, darunter der Hinweis „Es kommen noch erwartete Einnahmen von <Summe>. Sie decken das Minus, du musst
  nichts ausgleichen.“ Alles andere wie heute.
- `targets-anwenden`: „Zu verteilen danach“ gelb, darunter „Erwartete Einnahmen von <Summe> decken das Minus.“
- `buchung`: Zeile „Jeden Monat erwarten ›“ unter „Regel anlegen“.
- `buchung-formular`: das Formular am Handy im Sheet, am PC im Panel mit „‹ Buchung“. Name (Hinweis „So heißt sie in der
  Liste.“), Betrag, „Kommt bis zum“ (Hinweis „Zuletzt am 12.“), „Kommt von“ fest, Satz zu Payee und Gehalt, Abbrechen und Speichern.
- `einstellungen`: Karte „Erwartete Einnahmen“ unter „Konten“, je Zeile Name, Betrag, „bis zum 20.“ (ab 768 px „von <Payee>“), Marke,
  Bearbeiten und Entfernen, darunter „Einnahme hinzufügen“.
- `einstellungen-leer`, `einstellungen-auswahl` („Welche Einnahme kommt jeden Monat?“ mit den letzten Eingängen), `einstellungen-formular`.
- `ausgleichen-rot`: „Minus ausgleichen“ wie heute, dazu der Link „Kommt noch Geld? Erwartete Einnahme hinterlegen“ zur Auswahl in den
  Einstellungen. In `ausgleichen` heißt er „Erwartete Einnahmen ansehen“.

## Acceptance criteria
**Hinterlegen und erkennen**
- [ ] „Jeden Monat erwarten“ steht im Detail einer Buchung mit Betrag über 0 und Payee auf einem Konto im Budget, die kein Übertrag und
      nicht gelöscht ist, sonst nicht. Ist der Payee schon hinterlegt, heißt die Zeile „Wird jeden Monat erwartet“ und öffnet das Bearbeiten.
- [ ] Das Formular ist vorausgefüllt: Name gleich Payee, Betrag der Buchung, Tag der Buchung plus 5, höchstens 31. Payee fest.
- [ ] Die API-Grenze prüft Name, Betrag über 0, Tag 1 bis 31 (im kürzeren Monat gilt der letzte Tag) und je Payee höchstens eine und
      meldet alle Fehler zugleich.
- [ ] Die Karte in den Einstellungen listet alle, sortiert nach Tag, mit Marke für den laufenden Monat: „offen“ (gelb), „am <Tag>.
      gekommen“ (grün), „ausgeblieben“ (rot). Bearbeiten öffnet das Formular, Entfernen entfernt die Einnahme.
- [ ] „Einnahme hinzufügen“ zeigt die Eingänge der letzten zwei Monate nach denselben Bedingungen, jeder Payee einmal mit der jüngsten
      Buchung, ohne schon hinterlegte. Gibt es keine, steht dort ein Satz statt einer leeren Liste.
- [ ] Der Link aus „Minus ausgleichen“ öffnet die Karte mit dieser Auswahl, „Zurück“ führt ins Budget.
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
- [ ] Der gelbe Block im Budget-Kopf öffnet wie der rote „Minus ausgleichen“, Ausgleichen geht dort weiter. Auch mit fünfstelligen
      Beträgen läuft der Kopf bei keiner Breite über.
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
- **Anlegen nur aus einer Buchung** (Roman, 2027-01-01: „man könnte es auch aus einer Buchung heraus machen“). So stimmt der Payee, und
  es braucht keine Payee-Auswahl und kein Muster. Erkennt BB die Buchung nicht, zählt die Einnahme bis zu ihrem Tag doppelt und verdeckt
  ein echtes Minus, deshalb zeigt die Karte die Marke je Monat.
- **Nur monatlich.** Einmalige Einnahmen sind nicht dabei, bis Roman sie braucht.
- **Weg zum Client:** `BudgetMonth` bekommt die Summe der offenen Einnahmen, gesetzt nur im laufenden Monat. Die Liste lesen nur
  die Einstellungen. Übersicht, Budget und Buddy lesen schon denselben Monat. Fixtures in `scripts/*.test.mjs` im selben Schritt prüfen.
- Die Entscheidungen werden nach der Freigabe eine ADR.

**Abgleich mit BB heute**
- Der Knopf „Ausgleichen“ fällt auf der Übersicht weg, solange die Einnahme reicht. Der Weg bleibt über die Zeile und den Block.
- Sonst fehlt keine Funktion der heutigen Seiten.

**Vor dem Promoten**
- Freigabe der Skizze durch Roman.
- Teilen: erst Server, Formular an der Buchung und Karte in den Einstellungen, danach die gelbe Anzeige. Zusammen ist es für einen
  Worker viel. Berührt die READMEs von `budgeting` und `ledger`.

**Fundstellen (Stand a9b9ca23)**
- Status: `budgetStatus` in `src/Client/Components/Budget/Status.fs`, Gesicht in `src/Client/BudgetFace.fs`.
- „Zu tun“: `todos`, `TodoBalance`, `todoState` in `src/Client/Components/Overview/Types.fs`, Karte Monat und `captureQuiet` in `View.fs`.
- Budget-Kopf: `toBeBudgetedBlockView` in `src/Client/Components/Budget/MonthView.fs`, `Button.alertFigure` in
  `src/Client/DesignSystem/Button.fs`.
- „Minus ausgleichen“: `editingStatus` in `Balance.fs`, `statusBox` in `BalanceView.fs`. „Targets anwenden“: `toBeBudgetedAfterTone` in
  `Targets.fs`, `afterAmount` in `TargetsView.fs`. Zuweisen: `AssignAfter` in `MovesView.fs`.
- Buchungsdetail: `ruleFromEntryRow` und `EntryRuleFormSlot` in `src/Client/Components/Ledger/View.fs` als Vorbild für Zeile und Formular.
- Einstellungen: `view` in `src/Client/Components/Settings/View.fs`, Liste nach `PersonsView.fs`.
- Zufluss im Monat: `inputsOfBbMonthFor` und `stepMonth` in `src/Server/Budgeting/Domain.fs`.

Das Repo ist öffentlich: keine echten Beträge in Tests, Skizze und Doku.
