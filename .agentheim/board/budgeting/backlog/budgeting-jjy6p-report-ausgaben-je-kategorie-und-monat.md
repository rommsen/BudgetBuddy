---
id: budgeting-jjy6p
title: Seite „Reports“ mit dem Report „Ausgaben je Kategorie und Monat“, Einnahmen nach Payee, Gruppen mit Zwischensumme, Durchschnitt und Summe
status: backlog
type: feature
context: budgeting
created: 2026-12-10
completed:
depends_on: []
blocks: []
tags: [report, aktivitaet, etappe-4]
related_adrs: []
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: []
---

## Why
Etappe 4 Punkt 6 im Fahrplan (Roman, 2026-12-04): Roman öffnet YNAB heute noch für den Report „Income v Expense“.
Ab dem Termin (2. Februar 2027) gibt es YNAB nicht mehr, BB braucht diesen einen Report selbst. Mehr Reports baut BB
bis zum Termin nicht.

## What
Eine neue Seite **Reports** als vierter Punkt der Navigation (nach Übersicht, Kassenbuch, Budget). Darauf der Report
**Ausgaben je Kategorie und Monat**, Vorbild YNABs „Income v Expense“:

- Spalten: die Monate des Zeitraums, dazu **Durchschnitt** (je Zeile der Monatsdurchschnitt im Zeitraum) und
  **Summe** (je Zeile die Summe des Zeitraums).
- Oben ein Block **Einnahmen**: je Payee eine Zeile mit den Zuflüssen auf „Inflow: Ready to Assign“ je Monat, darunter
  die Summe der Einnahmen.
- Darunter die **Ausgaben**: Kategorien unter ihrer Kategoriegruppe, je Gruppe eine Zeile mit der Zwischensumme, Gruppen
  auf- und zuklappbar; darunter die Summe der Ausgaben.
- Ganz unten **Netto**: Einnahmen minus Ausgaben je Monat, Durchschnitt und Summe.
- Zeitraum: letzte 3, 6 oder 12 Monate, letztes Jahr, frei.
- Gewählte Kategorien: der Report zeigt die gewählten Kategorien, die Summen rechnen nur mit ihnen.
- Die Zelle einer Kategorie ist die Aktivität aus dem Kassenbuch, die das Budget schon rechnet
  (`Ledger.QueryHandlers.getMonthlyActivityByCategory`: Split-Anteil, ohne Überträge, ohne gelöschte Buchungen). Das
  Kassenbuch hält die ganze Historie aus YNAB (Vollabruf ab 1900-01-01), der Report braucht YNAB nicht.

## Entscheidungen (Roman, 2026-12-10)
- Ort: eigene Seite „Reports“ in der Navigation, kein Tab im Budget.
- Spalte Durchschnitt: ja. Gruppen mit Zwischensumme: ja. Einnahmen nach Payee mit Netto: ja.
- Kein Kontofilter: es zählen alle Konten im Budget, wie die Aktivität im Budget.
- Ausgaben stehen positiv und ohne Rot. Nur eine Kategorie mit mehr Erstattung als Ausgabe steht im Minus.

- Vorlage für den Aufbau (Roman, 2026-12-10, Screenshot von YNABs „Income v Expense“, echte Daten, nicht im Repo):
  Kopf mit Titel, Zeitraum als `‹ Jan 2026 – Dez 2026 ›` mit Kalender, Auswahl „N Kategorien“; Abschnitt Einnahmen
  (Kopf grün, zuklappbar) mit der Gruppe „Alle Einnahmequellen“, je Payee eine Zeile, auch „ohne Payee“, Summenzeile;
  Abschnitt Ausgaben (Kopf rot, zuklappbar), je Kategoriegruppe ein zuklappbarer Kopf, die Kategorien, eine
  Summenzeile der Gruppe. Monatsspalten in Großbuchstaben rechtsbündig, Zeilen mit feiner Linie. YNAB zeigt Nullen
  als „0,00 €“ und Ausgaben negativ; BB zeigt Ausgaben positiv (Entscheidung oben), Nullen klärt die Skizze.

## Acceptance criteria
Noch offen: kommen mit der Skizze. Beim Verfeinern nach der Freigabe jedes sichtbare Element der Skizze als Kriterium
übernehmen (CLAUDE.md, Ablauf).

## Notes
- Offen für die Skizze: wie Kategorien gewählt werden (alle vorgewählt, Auswahl über `CategoryMultiSelect`?), ob der
  laufende Monat mitzählt (er ist unvollständig), ob Durchschnitt und Netto im Minus rot stehen, wie die Tabelle bei
  412 px aussieht (zwölf Monatsspalten), ob ausgeblendete und deaktivierte Kategorien mit Aktivität erscheinen, ob
  Unkategorisiertes eine Zeile bekommt, Einnahmen ohne Payee.
- Einnahmen je Payee gibt es heute nicht als Abfrage: Buchungen auf der Inflow-Kategorie (`internal`) je Payee und
  Monat, ohne Überträge.
- Bis zum Termin gegen YNABs Report prüfbar: gleicher Zeitraum, gleiche Kategorien, gleiche Zahlen (Prüflistenpunkt
  nach dem Bau).
- Research (2026-12-10, beide mit Review PASS): `.agentheim/knowledge/research/reports-apps-im-vergleich-2026-12-10.md`
  (Apps, Bedienung, Bausteine) und `.agentheim/knowledge/research/reports-muster-handy-nutzerstimmen-2026-12-10.md`
  (laufender Monat, Ausreißer, Drilldown, Handy, Nutzerstimmen).
- Skizze: https://claude.ai/artifact/WSsLp9mZvWhuwJ8Y7GZxag (Boards A bis E), wartet auf Romans Freigabe.
