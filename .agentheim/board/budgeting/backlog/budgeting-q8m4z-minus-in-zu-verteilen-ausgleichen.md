---
id: budgeting-q8m4z
title: "Minus in „Zu verteilen“ ausgleichen: Eintrag ganz oben in „Zu tun“ der Übersicht, Tippen aufs Minus öffnet eine Liste aller Kategorien mit Guthaben, Beträge aus mehreren Kategorien auf einmal zurücknehmen"
status: backlog
type: feature
context: budgeting
created: 2026-11-30
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [frontend, budget, uebersicht, zu-verteilen]
related_adrs: [0069, 0087]
related_research: []
prior_art: [budgeting-afd8h, budgeting-c5w2n, budgeting-h2zfn, budgeting-m3x7f]
---

## Why
Ist „Zu verteilen“ im Minus, hat Roman mehr verteilt, als da ist. Die Budget-Seite zeigt das Minus rot, die
Übersicht nur weiter unten im Monatsblock. „Zu tun“ führt es nicht: `todos` in
`src/Client/Components/Overview/Types.fs` kennt für „Zu verteilen“ nur `TodoDistribute`, und der erscheint nur bei
einem Betrag über 0.

Zum Ausgleichen gibt es keinen eigenen Weg. Heute geht es nur über eine einzelne Kategorie: Tab Geld, Abgeben,
„Zu verteilen“ als Gegenseite im Picker, Betrag selbst ausrechnen. Reicht eine Kategorie nicht, das Ganze noch einmal.

## What
1. **Eintrag in „Zu tun“** (Übersicht): ist „Zu verteilen“ im laufenden Monat unter 0, steht ganz oben ein Eintrag,
   vor „neue Buchungen durchgehen“ und vor den Kategorien im Minus. Rote Marke wie `TodoCover`, Knopf
   „Ausgleichen“. Er öffnet das Ausgleichen aus Punkt 2.
2. **Ausgleichen** (Roman, 2026-11-30: „Mehrere auf einmal“): Tippen auf das negative „Zu verteilen“ auf der
   Budget-Seite (und der Eintrag aus Punkt 1) öffnet eine Liste aller aktiven Kategorien mit Verfügbar über 0 €,
   je Zeile mit ihrem Verfügbar und einem Betragsfeld. Oben steht, wie viel noch fehlt, und das sinkt mit jeder
   Eingabe. Ein Knopf nimmt alle eingetragenen Beträge zurück nach „Zu verteilen“.
3. **Quellen** (Roman, 2026-11-30: „Alle mit Guthaben“): jede aktive Kategorie mit Verfügbar über 0 €, Betrag
   sichtbar, oben „Zuletzt verwendet“ wie im heutigen Kategorie-Picker.

Fachlich ist jede Zeile ein Zuweisen mit negativem Betrag (Abgeben an „Zu verteilen“, Gegenseite
`ToBeBudgetedSide`, ADR 0069). Einen neuen Befehl am Server braucht es dafür vermutlich nicht; offen ist, ob es eine
Folge einzelner Befehle wird oder ein Sammelbefehl wie Targets anwenden (siehe Notes).

## Acceptance criteria
- [ ] To be defined during refinement, nach der Freigabe der Skizze.

Vorab feststehend:
- [ ] `todos` liefert bei `ToBeBudgeted < 0` im laufenden Monat einen Eintrag an erster Stelle, bei `>= 0` keinen
      (reine Funktion, Test unter .NET).
- [ ] Bei negativem „Zu verteilen“ entfällt `TodoDistribute` wie heute.

## Notes
- **Skizze (Entwurf, noch nicht freigegeben):** https://claude.ai/artifact/GV9aUafx8ChY1YetYCumoy, vier Ansichten
  (Übersicht, Budget-Kopf, Ausgleichen am Handy bedienbar, Ausgleichen am PC), Annahmen auf der Notiz daneben.
  Abgleich mit dem heutigen Weg (Tab Geld, Abgeben): in der Skizze fehlen die Suche im Kategorie-Picker, die
  Schritt-Knöpfe am Betrag und „Verfügbar danach“ je Kategorie.
- **Skizze vor dem Verfeinern.** Die Liste mit Betragsfeld je Zeile ist eine neue Form in BB. Nach CLAUDE.md
  (Ablauf, Skizzen) braucht sie eine von Roman freigegebene Skizze, abgeglichen mit dem heutigen Weg über den Tab
  Geld (Holen und Abgeben, Kategorie-Picker mit „Zu verteilen“ als erstem Eintrag).
- **Touch bei 412 px:** Betragsfelder ohne Vorzeichen, die Richtung ist fest (zurück nach „Zu verteilen“). Der
  Wechsel von Feld zu Feld darf die Tastatur nicht schließen.
- **Offen fürs Verfeinern:**
  - Teilfehlschlag: eine Folge von Zuweisungen kann halb gelingen. Vorbild für einen Lauf mit Bericht ist Targets
    anwenden (budgeting-h2zfn, Befehls-Id in `TargetPreview`, budgeting-qm5x9). Rückgängig wie nach einer
    Verschiebung (budgeting-y1kkr) für den ganzen Lauf oder gar nicht?
  - Vorbelegung: leer, oder ein Vorschlag (etwa die erste Kategorie mit dem ganzen Minus)?
  - Darf die Summe das Minus übersteigen (Zu verteilen danach positiv), oder sperrt der Knopf dann?
  - Gilt das nur für den laufenden Monat oder auch beim Blättern in einen künftigen Monat?
  - Passt das zur Leiste Monatserster (budgeting-m3x7f, „Überzogene decken und verteilen“), oder soll die Leiste
    denselben Weg öffnen?
- Vorbild auf der Übersicht: `TodoCover` (ledger-s1weh), Kategorie im Minus, „Geld holen“ mit dem Minus vorbelegt.
