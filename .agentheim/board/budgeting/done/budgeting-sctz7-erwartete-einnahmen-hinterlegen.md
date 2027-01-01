---
id: budgeting-sctz7
title: "Erwartete Einnahmen hinterlegen: „Jeden Monat erwarten“ an einer Buchung, Liste in den Einstellungen, BB erkennt am Payee, ob das Geld da ist"
status: done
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

## Outcome

Erwartete Einnahmen lassen sich hinterlegen, und BB erkennt am Payee, ob das Geld im laufenden Monat da ist. Die gelbe Anzeige ist nicht gebaut, sie kommt mit budgeting-wht0m (gelbe Anzeige).

**Server**
- Typen und Sätze: `src/Shared/Budgeting.fs` (`ExpectedIncome`, `ExpectedIncomeState`, `ExpectedIncomeView`, `IncomeCandidate`, `ExpectedIncomeSave`). Vier neue Endpoints in `BudgetApi`: `getExpectedIncomes`, `getIncomeCandidates`, `saveExpectedIncome`, `removeExpectedIncome`.
- Stand und Auswahl rein in `src/Server/Budgeting/Domain.fs` (`expectedIncomeViews`, `incomeCandidates`), Tabelle `budget_expected_incomes` in `src/Server/Budgeting/Persistence.fs`, Handler in `src/Server/Budgeting/ExpectedIncomes.fs`, Grenze in `src/Server/Validation.fs` (`validateExpectedIncome`).
- „Gekommen, ohne Kategorie“ trägt der Stand als Summe der passenden Buchungen (`ArrivedIncome.Uncategorized`), für budgeting-wht0m. Gibt es mehrere passende, nennt die Marke den Tag der ersten.

**Client**
- `src/Client/Components/Settings/ExpectedIncomes.fs` und `ExpectedIncomesView.fs`: Karte und das eine Formular. An der Buchung zeigt es das Kassenbuch im selben Platz wie „Regel anlegen“. Der Typ dafür heißt jetzt `EntryForm` statt `EntryRuleForm`, weil er zwei Formulare trägt.
- Die Id einer neuen Einnahme vergibt der Client beim Öffnen. Ein zweites Speichern nach fehlender Antwort legt deshalb keine zweite an (Muster factsheets-grmc9).
- Das Knopfpaar „Abbrechen“ und Speichern ist aus `Settings/View.fs` nach `Form.buttonPair` gezogen, im Styleguide und in der Galerie eingetragen.
- Anker der Karte für budgeting-wht0m: `expectedIncomesCardAnchor` in `src/Client/Components/Settings/View.fs`.

**Belege**
- Gate: `VERIFY: PASS`, Protokoll `/private/tmp/claude-501/s/804876810799/scratchpad/work/budgeting-sctz7.verify.log`. Danach ist keine Datei geändert.
- `npm run skizze:vergleich -- budgeting-wht0m <ansicht>` endet für alle sechs Ansichten mit Exit 0 (`design/skizzen/budgeting-wht0m/vergleich.mjs`).
- Bilder je Ansicht bei 412 und 1440 px aus BB mit gemockter API: `/private/tmp/claude-501/s/804876810799/scratchpad/work/bilder-budgeting-sctz7/`.
- Einmal von Hand gegen den echten Server mit leerer Datenbank durchgespielt (anlegen in der Karte und an der Buchung, Ablehnung, ändern, entfernen): `events` blieb leer.
- Sweeps hat diese Task nicht laufen lassen. Die erweiterten Zustände `einstellungen`, `einstellungen-fehler` und `kassenbuch-detail` (neu bei 413 und 1439 px) liefen einzeln ohne Verletzung, die Zahl der Zustände bleibt 66.

**Abweichungen von Skizze und Task**
- Auswahl „jüngste zuerst“ wie in der Task. Die Skizze zeigt den 12., 21. und 23. Dezember aufsteigend.
- Schließen rechts neben „‹ Buchung“ heißt für den Screenreader „Formular schließen“. In der Skizze steht noch „Detail schließen“, es führt aber zur Buchung zurück.
- Am PC steht der Fokus beim Öffnen in „Name“ (Rand im Akzent), die Skizze zeigt den Ruhezustand. Der Vergleich nimmt den Fokus vor dem Messen weg.
- Höhe des Formulars im Panel bei 1024 und 1280 px: Das Panel ist dort in BB schmaler als in der Skizze, der Satz zu Payee und Gehalt bricht einmal mehr um. Im Vergleich als Ausnahme der Höhe eingetragen.
- Enter im Betrag speichert nur am PC. Am Handy schließt „Fertig“ die Tastatur, weil der Tag noch darunter steht.
- Ergänzt nach Styleguide §7.13: Die Zeile leuchtet nach dem Speichern kurz, sonst bliebe ein Ändern an der Buchung ohne Bestätigung.
- Zusätzliche Grenzen beim Betrag: EUR, auf den Cent, höchstens 1.000.000,00 € (wie bei den übrigen Budget-Befehlen, sonst liefe die Umrechnung in Milliunits über).

**Für den Conductor**
- Die Einleitung der Karte steht wie in der Skizze: „Deckt es ein Minus in „Zu verteilen“, ist Buddy gelb statt rot.“ Das stimmt erst mit budgeting-wht0m. Ein Deploy dazwischen zeigt den Satz zu früh.
- `context-map.md` nennt erwartete Einnahmen noch als Zukunft und sagt, der Abruf (`banking-import`) löse sie ein. Das widerspricht ADR 0127 (erwartete Einnahmen als Zustand). Ein Worker darf dort nur anhängen, deshalb nur der Hinweis.
- README ledger: eigenes Delta `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-sctz7.delta-ledger.iter-1.json`, geprüft mit Exit 0. „Ganz nachlesen“: `EntryDetailsChangeObservedInYnab` passt (nur mit dem Buchungs-Detail im selben Bullet genannt, Verhalten unverändert).

Handänderungen in der README von budgeting (kein eindeutiger Anker für `replace`):
- ALT: Später auch das, was YNAB nicht kann: erwartete Einnahmen, Leihen zwischen
  NEU: Seit budgeting-sctz7 lassen sich erwartete Einnahmen hinterlegen, die YNAB nicht kennt. Später auch: Leihen zwischen
- ALT: - **Customer of:** `banking-import` (künftig: Einlösen erwarteter Einnahmen beim Import).
  NEU: - **Lese-Naht zu `ledger` für erwartete Einnahmen** (budgeting-sctz7, ADR 0127): ob das Geld da ist, leitet das Budget aus den Buchungen des laufenden Monats ab (`Ledger.Persistence.loadEntriesBetween`, nur Konten im Budget). Der Abruf (`banking-import`) löst nichts ein.

**Nach dem Review (2027-01-01)**
- Was ohne Kategorie ist, zählt je Buchung (ADR 0127 Punkt 4), auch wenn eine andere schon eine Kategorie hat. Eine als mögliches Duplikat
  wartende Buchung zählt nicht zur Summe. Das ersetzt die Regel im Abschnitt „What“.
- Abweichungen von der Skizze: 8 px zwischen Bearbeiten und Entfernen am Handy, die Marke unter 412 px in einer eigenen Zeile.
- Nach Auswahl und Stift steht der Fokus am Handy auf der Überschrift des Formulars, sie rollt ins Bild.
