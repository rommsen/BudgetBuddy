---
id: budgeting-me13q
title: Budget-Liste führt das Auge (Verfügbar als Pille, Gruppenkopf mit Summen, Zu verteilen als Block, Panel mit Monatsübersicht)
status: backlog
type: feature
context: budgeting
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, frontend, skizze, farbe, panel]
related_adrs: [0049, 0087]
related_research: []
prior_art: [budgeting-vksa6]
---

## Why
Roman am 14.12.2026 nach dem Umschalten auf „ohne YNAB“, im Vergleich mit YNAB: BB fühle sich an einigen
Stellen weniger angenehm an, vor allem im Führen des Auges. Befund aus dem Vergleich der Screenshots: BB
zeigt Farbe nur bei Ausnahmen (ADR 0049, Ruhige Listen). Im Budget ist „hier liegt Geld“ aber die
Hauptinformation, und die steht weiß wie alles andere. Der Gruppenkopf ist 10 px klein und ohne Summen,
Zu verteilen steht klein oben rechts und noch einmal als Kachel, und das Panel am PC zeigt ohne Auswahl nur
„Kategorie wählen“.

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansichten „Budget am PC, nichts
gewählt“ (`Main.dc.html`) und „Budget am Handy“ (`Handy.dc.html`), Stand 14.12.2026 mit Romans Antworten.

Von Roman entschieden (14.12.2026):
- **Verfügbar als Pille** in der Stufe „gedämpft“: Geld da in Grün (Schrift `#78dc90`, getönte Fläche, 1 px
  Kante im selben Grün), 0 in Grau, überzogen in Rot (Schrift in voller Stärke, getönte Fläche, feine Kante).
  Das Grün ist ein neuer Token neben `success` (Vorbild `attention-soft` neben `attention`). Das lockert
  ADR 0049 für die Spalte Verfügbar. „getönt“ (volles `success`) war zu intensiv, die erste gedämpfte
  Fassung (`#9fd8ad` ohne Kante) zu verwaschen.
- **Gruppenkopf**: eigene Fläche, Name halbfett, Summen für Zugewiesen, Aktivität und Verfügbar (am Handy
  Zugewiesen und Verfügbar). Gruppen lassen sich einklappen (neu).
- **Zu verteilen als Block** neben dem Monat: getönte grüne Fläche, Betrag groß, Knopf „Verteilen“ in Grün.
  Das ist eine Ausnahme zur Regel „Hauptaktion im Akzent“ und kommt in den Styleguide.
- **Monatserster als eine Zeile** statt vier Kacheln. Die Kachel „verteilen“ entfällt, der Block trägt sie.
- **Panel ohne Auswahl (PC)**: Monat, vier Summen (Zugewiesen, Aktivität, Verfügbar, Targets im Monat) und
  die Liste „Braucht dich“ (überzogen, fehlt, Targets prüfen), jede Zeile führt zur Kategorie oder Seite.
- **Rückweg aus dem Detail**: oben im Panel ein Knopf „‹ Dezember 2026“ (der gezeigte Monat), daneben weiter
  ✕; Esc wie heute; ein zweiter Klick auf die gewählte Zeile wählt sie ab.
- **Handy-Zeile bleibt dreizeilig** wie heute (Zugewiesen und Aktivität, darunter Target). Roman: „das soll
  so bleiben mit Target und Aktivität“. Neu sind dort nur die Pille, der Gruppenkopf und der Block.

Gilt weiter und ist in der Skizze nicht gezeichnet: „Ausgleichen ›“ bei Zu verteilen im Minus
(budgeting-q8m4z), „pausiert“ an der Zeile, „fehlt“ in Gelb mit Wort, der Inspektor mit seinen Tabs, das
Kalender-Symbol im Kopf, Handy-Zeilen am PC unter rund 1340 px Fensterbreite (Styleguide §7.6).

## Acceptance criteria
- [ ] Noch offen, beim Verfeinern: jedes sichtbare Element der beiden Ansichten als Kriterium übernehmen
      (CLAUDE.md, Abschnitt Ablauf), dazu das Kriterium „Seite neben der Skizze verglichen, Abweichungen nur
      die genannten“ mit Screenshot-Vergleich im Outcome.

## Notes
- Die Zustände in der Skizze sind Beispiele: „Essen auswärts“ überzogen und „Kleidung“ mit „fehlt“ sind
  erfunden, damit Rot und Gelb zu sehen sind.
- Der Kopf der Skizze zeigt „Historie“ und „Kategorien verwalten“ als Knöpfe. Den Knopf baut
  budgeting-px4n7 (Kategorien verwalten als Knopf, am 14.12. in Arbeit): beim Verfeinern mit deren Ergebnis
  abgleichen, am Handy bleibt es dort beim Symbolknopf.
- Die Summen im Panel und im Gruppenkopf lassen sich aus den Kategorien des geladenen Monats rechnen. Ob
  `BudgetMonth` sie schon trägt, beim Verfeinern klären.
- Die Skizze ist nicht gerendert geprüft worden (der Conductor konnte die Leinwand nicht öffnen), Roman hat
  sie gesehen und freigegeben („gefällt mir“). Vor der Arbeit Dateien und je Ansicht einen Screenshot in den
  Scratchpad legen.
- ADR 0049 und Styleguide §2 (Farbsemantik, Ruhige Listen) brauchen einen Nachtrag: Verfügbar im Budget
  zeigt seinen Zustand immer, der Knopf „Verteilen“ ist grün.
- Schwesteraufgabe im Kassenbuch: ledger-dxxj7.
