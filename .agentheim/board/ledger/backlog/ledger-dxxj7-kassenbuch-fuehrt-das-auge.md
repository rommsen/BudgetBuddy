---
id: ledger-dxxj7
title: Kassenbuch führt das Auge (Eingänge grün, Panel mit Kontoübersicht, Rückweg aus dem Detail, Kategorie vor Memo am Handy)
status: backlog
type: feature
context: ledger
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [kassenbuch, frontend, skizze, farbe, panel]
related_adrs: [0049, 0087]
related_research: []
prior_art: [ledger-cnaz3]
---

## Why
Roman am 14.12.2026 im Vergleich mit YNAB: Am PC gehe ohne gewählte Buchung viel Fläche verloren (das Panel
zeigt nur „Buchung wählen, um Details zu sehen.“), und er frage sich, ob eigene Spalten für Eingang und
Ausgang helfen würden. Befund: Die Richtung steht in BB nur als Plus oder Minus vor dem Betrag, das muss man
lesen. Zwei Spalten kosten rund 110 px und gehen am Handy nicht. Am Handy wird die Kategorie zu „Be…“ oder
„EnP…“ gekürzt, während das Bank-Memo den Platz bekommt.

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansichten „Kassenbuch am PC, nichts
gewählt“ (`KassenbuchPc.dc.html`), „Kassenbuch am PC, Buchung gewählt“ (`KassenbuchPcDetail.dc.html`) und
„Kassenbuch am Handy“ (`KassenbuchHandy.dc.html`), Stand 14.12.2026 mit Romans Antworten.

Von Roman entschieden (14.12.2026):
- **Eingänge grün und halbfett** im gedämpften Grün der Budget-Pille (`#78dc90`, Token aus
  budgeting-me13q), Ausgaben bleiben neutral mit Minus. Das lockert ADR 0049 für Eingänge.
- **Panel ohne Auswahl (PC)**: Name und Stand des gewählten Kontos groß, Eingänge und Ausgaben des laufenden
  Monats, „Braucht dich“ (zu prüfen, ohne Kategorie, Konto weicht ab; ist nichts offen, steht „✓ alles
  geprüft“ und „✓ keine“), letzter Abruf je Bank.
- **„n gelöschte Buchungen zeigen“** als Link unten im Panel. Die Zeile über der Tabelle entfällt.
- **Rückweg aus dem Detail**: oben im Panel ein Knopf „‹ Übersicht“, daneben weiter ✕; Esc wie heute; ein
  zweiter Klick auf die gewählte Zeile wählt sie ab.
- **Filter-Chips ohne Zahl**, solange sie 0 ist.
- **Tastenleiste**: eine Zeile mit den wichtigsten Kürzeln, rechts „Alle Kürzel“ mit Chevron, das die
  übrigen aufklappt.
- **Handy**: die Kategorie hat in der zweiten Zeile Vorrang vor dem Memo und kürzt erst bei 62 % der
  Zeilenbreite. Der Kontostand steht groß im Feld „Konto“.

Gilt weiter und ist in der Skizze nicht gezeichnet: Inhalt und Aktionen des Details, Mehrfachauswahl,
Sortieren, die Statuskante „zu prüfen“, die Marke „Lena“, „Gelöschte zeigen“ am Handy (dort bleibt der
heutige Ort).

## Acceptance criteria
- [ ] Noch offen, beim Verfeinern: jedes sichtbare Element der drei Ansichten als Kriterium übernehmen
      (CLAUDE.md, Abschnitt Ablauf), dazu das Kriterium „Seite neben der Skizze verglichen, Abweichungen nur
      die genannten“ mit Screenshot-Vergleich im Outcome.

## Notes
- Eingänge und Ausgaben des Monats rechnet das Kassenbuch heute nicht als Summe. Beim Verfeinern klären:
  eigene Abfrage oder aus dem Report Einnahmen und Ausgaben, und ob Überträge mitzählen (in der Skizze sind
  die Zahlen Beispiele).
- Welche Kürzel „die wichtigsten“ sind, steht in der Skizze: bewegen, Enter, G, L, Leertaste, „/“. Der Rest
  (ungeprüft, Esc, Zusätze) steht hinter „Alle Kürzel“.
- Am PC kürzen Payee, Kategorie und Memo weiter wie heute, das gefüllte Panel ändert daran nichts.
- In Romans Screenshots vom 14.12. sind am rechten Rand „+ Buchung“ und „geprüft“ abgeschnitten. Ob das vom
  Zuschnitt kommt oder ein Layoutfehler ist, ist ungeklärt: beim Verfeinern bei seiner Fensterbreite
  (rund 1288 px) nachstellen.
- Das zweite Symbol im Kopf am Handy (Spiegeln) fehlt in der Skizze, weil es ohne YNAB nichts zu spiegeln
  gibt. Ob es heute ohne YNAB noch erscheint, beim Verfeinern prüfen.
- Die Skizze ist nicht gerendert geprüft worden (der Conductor konnte die Leinwand nicht öffnen), Roman hat
  sie gesehen und freigegeben („gefällt mir“). Vor der Arbeit Dateien und je Ansicht einen Screenshot in den
  Scratchpad legen.
- Der Token für das gedämpfte Grün entsteht mit budgeting-me13q. Wird diese Task zuerst gebaut, legt sie
  ihn an. Beim Verfeinern als `depends_on` oder gemeinsame Vorarbeit im design-system entscheiden.
