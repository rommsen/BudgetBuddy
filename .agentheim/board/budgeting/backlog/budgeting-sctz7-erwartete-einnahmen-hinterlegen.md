---
id: budgeting-sctz7
title: "Erwartete Einnahmen hinterlegen: „Jeden Monat erwarten“ an einer Buchung, Liste in den Einstellungen, BB erkennt am Payee, ob das Geld da ist"
status: backlog
type: feature
context: budgeting
created: 2027-01-01
completed:
depends_on: [design-system-001-styleguide]
blocks: [budgeting-wht0m]
tags: [budget, erwartete-einnahme, kassenbuch, einstellungen]
related_adrs: [0127, 0037, 0083]
related_research: []
prior_art: [budgeting-q8m4z]
---

## Why
Am Ersten verteilt Roman bewusst mehr, als da ist, weil das Kindergeld sicher Mitte des Monats kommt. BB zeigt das wie einen
echten Fehlbetrag: Buddy ist rot, „Zu tun“ meldet „Zu verteilen ist im Minus“ und bietet „Ausgleichen“ an. Ein Rot, das keines
ist, nimmt dem echten Rot die Bedeutung. Geplante Buchungen wie in YNAB will Roman nicht: Die echte Buchung kommt über den
Abruf und wäre dann doppelt da.

Diese Task legt die Einnahmen an und erkennt sie. Die gelbe Anzeige folgt mit budgeting-wht0m.

## What
Roman wählt an einem Eingang im Kassenbuch „Jeden Monat erwarten“. Name, Betrag, „kommt bis zum <Tag>“ und der Payee sind aus der
Buchung vorausgefüllt, er bestätigt oder passt an. Das gilt jeden Monat, bis er es entfernt. Regeln: ADR 0127.

Stand einer Einnahme im laufenden Monat, rein berechnet aus Einnahme, Buchungen und heutigem Tag (Europe/Berlin):
- **Passend** ist eine Buchung mit Betrag über 0, Datum im laufenden Monat, auf einem Konto im Budget, kein Übertrag, nicht gelöscht und mit
  demselben Payee (getrimmt, Vergleich wie `bb_lower`, ADR 0037).
- **Gekommen**, sobald es eine passende gibt. Trägt keine davon eine Kategorie oder Aufteilung, merkt der Stand das mit ihrem Betrag
  („gekommen, ohne Kategorie“), budgeting-wht0m braucht es.
- **Offen** bis einschließlich ihres Tags, **ausgeblieben** danach. Der Tag ist im kürzeren Monat der letzte.

### Skizze
Freigegeben von Roman am 2027-01-01. `design/skizzen/budgeting-wht0m/`, hier die sechs Ansichten `buchung`, `buchung-formular`, `einstellungen`,
`einstellungen-leer`, `einstellungen-auswahl`, `einstellungen-formular`:
- `buchung`: Zeile „Jeden Monat erwarten ›“ unter „Regel anlegen“ (`Detail.fieldRowWith` mit `Detail.forwardArrow`).
- `buchung-formular`: am Handy im Sheet, am PC im Panel mit „‹ Buchung“, Titel „Jeden Monat erwarten“, darunter „<Payee>, <Tag. Monat>“.
  Felder Name („So heißt sie in der Liste.“), Betrag und „Kommt bis zum“ nebeneinander („Zuletzt am 12.“), „Kommt von“ fest, der Satz zu
  Payee und Gehalt, Abbrechen und Speichern.
- `einstellungen`: Karte „Erwartete Einnahmen“ direkt unter „Konten“ mit Einleitung, je Zeile Name, Betrag, „bis zum 20.“ (ab 768 px mit „von
  <Payee>“), Marke, Bearbeiten, Entfernen, darunter „Einnahme hinzufügen“. In der Skizze fehlen die übrigen Karten der Seite, in BB bleiben sie.
- `einstellungen-leer`, `einstellungen-auswahl` („Welche Einnahme kommt jeden Monat?“), `einstellungen-formular` (dasselbe Formular in der Karte).

## Acceptance criteria
- [ ] „Jeden Monat erwarten“ steht im Detail einer Buchung mit Betrag über 0 und Payee auf einem Konto im Budget, die kein Übertrag und nicht
      gelöscht ist, sonst nicht. Ist der Payee schon hinterlegt, heißt die Zeile „Wird jeden Monat erwartet“ und öffnet das Bearbeiten.
- [ ] Das Formular ist vorausgefüllt: Name gleich Payee, Betrag der Buchung, Tag der Buchung plus 5, höchstens 31. Der Payee ist nicht änderbar.
- [ ] Die API-Grenze (`src/Server/Validation.fs`) prüft Name nicht leer, Betrag über 0, Tag 1 bis 31, Payee nicht leer und je Payee
      höchstens eine, und meldet alle Fehler zugleich. Im Formular steht ein Fehler am Feld. Eine Ablehnung ist rot, eine fehlende
      Antwort gelb, der Entwurf bleibt in beiden Fällen stehen.
- [ ] Betrag mit `inputmode="decimal"` ohne Vorzeichen. Beim Wechsel zwischen Name und Betrag bleibt die Tastatur am Handy offen.
- [ ] Die Karte listet alle Einnahmen, sortiert nach Tag, dann Name, mit Marke für den laufenden Monat: „offen“ (gelb), „am <Tag>. gekommen“
      (grün), „ausgeblieben“ (rot). Bearbeiten öffnet das Formular in der Karte, Entfernen entfernt ohne Rückfrage wie bei „Personen“.
- [ ] „Einnahme hinzufügen“ zeigt die Eingänge des laufenden und des vorigen Monats nach den Bedingungen der Zeile im Detail, jeder Payee
      einmal mit der jüngsten Buchung, ohne schon hinterlegte, jüngste zuerst. Gibt es keine, steht dort „Keine weiteren Eingänge.“
- [ ] Der Stand folgt den Regeln oben. Tests: am Tag selbst offen, am Tag danach ausgeblieben, Tag 31 im Februar, abweichender Betrag
      gekommen, Payee in anderer Schreibung mit Umlaut gekommen, Übertrag und gelöschte Buchung und Konto außerhalb des Budgets nicht,
      Buchung vom Vormonat nicht, gekommen ohne Kategorie.
- [ ] Zu verteilen, Vortrag und Budget-Historie sind mit und ohne erwartete Einnahme gleich, es entsteht kein Ereignis in `events`.
- [ ] `npm run skizze:vergleich -- budgeting-wht0m <ansicht>` endet für die sechs Ansichten mit Exit 0, Abweichungen nur die genannten.
- [ ] README budgeting, dazu ledger für die Zeile im Detail, beschreiben das heutige Verhalten.

## Notes
- Speicher: eigene Tabelle im Kontext budgeting, Vorbild `budget_pinned_categories` in `src/Server/Budgeting/Persistence.fs`. Betrag in
  Milliunits, Row-Typ mit `[<CLIMutable>]`.
- Schreib- und Lesewege in `BudgetApi` (`src/Shared/Api.fs`). Neue Methoden in den Fixtures von `scripts/*.test.mjs` und
  `scripts/layout-states.mjs` mocken, sonst antworten sie dort mit 500.
- Vorbilder: `ruleFromEntryRow` und `EntryRuleFormSlot` in `src/Client/Components/Ledger/View.fs` (Zeile, Sheet, Panel), `PersonsView.fs`
  (Liste in den Einstellungen), `consorsCardAnchor` in `src/Client/Components/Settings/View.fs` (Anker der Karte, budgeting-wht0m springt dorthin).
- `scripts/layout-states.mjs` hat 66 von 66 erlaubten Zuständen: einen bestehenden erweitern (`einstellungen`, `kassenbuch-detail`), keinen neuen.
- `vergleich.mjs` legt diese Task mit ihren sechs Ansichten an, budgeting-wht0m ergänzt die übrigen.
- Bild je Ansicht für die Prüfliste: Handy 412 px und PC.
- Das Repo ist öffentlich: keine echten Beträge, Namen oder Payees in Tests und Doku.
