---
id: budgeting-jjy6p
title: Seite „Reports“ mit dem Report „Ausgaben je Kategorie und Monat“, Einnahmen nach Payee, Gruppen mit Zwischensumme, Durchschnitt und Summe
status: doing
type: feature
context: budgeting
created: 2026-12-10
completed:
depends_on: [budgeting-t5ke3]
blocks: [budgeting-rp097]
tags: [report, aktivitaet, etappe-4]
related_adrs: []
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: []
---

## Why
Etappe 4 Punkt 6 im Fahrplan (Roman, 2026-12-04): Roman öffnet YNAB heute noch für den Report „Income v Expense“.
Ab dem Termin (2. Februar 2027) gibt es YNAB nicht mehr, BB braucht diesen einen Report selbst. Mehr Reports baut BB
bis zum Termin nicht; die Seite ist aber die Vorlage für spätere Reports (Roman, 2026-12-10).

## What
Eine neue Seite **Reports** (`#/reports`) als vierter Punkt der Navigation nach Übersicht, Kassenbuch und Budget, in
der Seitenleiste am PC und in der unteren Leiste am Handy. Bis zum Termin öffnet sie direkt den Report **Einnahmen und
Ausgaben**; eine Übersicht mit Kacheln kommt erst mit einem zweiten Report. Die Zahlen liefert `getIncomeExpenseReport`
(budgeting-t5ke3). Die Buchungen zu einem Betrag kommen mit budgeting-rp097.

Vorlage ist die von Roman am 2026-12-10 freigegebene Skizze https://claude.ai/artifact/WSsLp9mZvWhuwJ8Y7GZxag,
Board A (PC), C (Handy 412 px) und E (Zeitraum und Kategorien), mit den Änderungen aus der Freigabe (Nullen als „0,00“,
kein CSV-Export). Vorbild für den Aufbau ist YNABs „Income v Expense“ (Screenshot von Roman, echte Daten, nicht im Repo).

## Entscheidungen (Roman, 2026-12-10)
- Ort: eigene Seite „Reports“ in der Navigation, kein Tab im Budget.
- Spalte Durchschnitt, Gruppen mit Zwischensumme, Einnahmen nach Payee mit Netto: ja.
- Kein Kontofilter: es zählen alle Konten im Budget, wie die Aktivität im Budget.
- Ausgaben stehen positiv und ohne Rot. Eine Kategorie mit mehr Erstattung als Ausgabe steht im Minus, gedämpft, ohne Rot.
- Der laufende Monat steht gedämpft als „<Monat> · läuft“ da und zählt nicht in den Durchschnitt.
- Ausreißer: ein voller Monat ab dem 1,5-Fachen des eigenen Ø und mindestens 50 € darüber ist gelb hinterlegt.
- Handy: Tabelle mit fester Kategoriespalte, wischen für ältere Monate.
- Nullen stehen als „0,00“ (gedämpft). Kein CSV-Export.

## Acceptance criteria
Kopf (Board A, PC):
- [ ] Titel „Einnahmen und Ausgaben“ (Display-Schrift wie Seitentitel in BB), darunter eine Zeile: Knopf ‹ „Früherer
      Zeitraum“, Knopf „<Zeitraum> · <Mon Jahr> – <Mon Jahr>“ mit Pfeil nach unten, Knopf › „Späterer Zeitraum“, daneben
      Knopf „Alle Kategorien“ bzw. „<n> Kategorien“ mit Pfeil. Kein Export-Knopf.
- [ ] Darunter gedämpft 12 px: „Beträge in €. Ø über die <n> vollen Monate <Mon> bis <Mon>, <Monat> läuft und zählt
      nicht mit. Gelb: deutlich über dem eigenen Ø.“ Der Satz zum Klick auf einen Betrag kommt erst mit budgeting-rp097.
      Ohne laufenden Monat im Zeitraum entfällt der Teil zum laufenden Monat, ohne vollen Monat der Teil zum Ø.
- [ ] Start beim Betreten: „Letzte 6 Monate“ (der laufende und die fünf davor), alle Kategorien.
- [ ] ‹ verschiebt den Zeitraum um seine Länge nach vorn, der Knopf zeigt dann „Frei · <Mon Jahr> – <Mon Jahr>“;
      › verschiebt zurück und ist gesperrt, solange der Zeitraum den laufenden Monat enthält.

Tabelle (Board A):
- [ ] Spalten: Kategorie, je Monat „<Mon> <Jahr>“ (der laufende als „<Mon> · läuft“ mit leicht getönter Spalte und
      gedämpften Beträgen), dann mit Trennlinie links „Ø <n> Mon.“ und „Summe“. Ohne vollen Monat steht nur „Ø“ und die
      Spalte bleibt leer.
- [ ] Abschnitt „Einnahmen“ (Kopf mit Pfeil, zuklappbar, ohne Farbe): je Payee eine Zeile, darunter „Summe Einnahmen“
      auf getönter Zeile, halbfett.
- [ ] Abschnitt „Ausgaben“ (Kopf mit Pfeil, zuklappbar, ohne Farbe; Abweichung von YNAB: dort rot, in BB heißt Rot
      Fehler und Minus): je Gruppe eine Zeile mit Pfeil und der Zwischensumme halbfett, darunter eingerückt ihre
      Kategorien; Gruppen auf- und zuklappbar; „Ohne Kategorie“ als eigene Zeile, wenn vorhanden (nicht in der Skizze,
      sonst fehlten diese Beträge in den Summen); am Ende „Summe Ausgaben“ auf getönter Zeile, halbfett.
- [ ] Letzte Zeile „Netto“ auf getönter Zeile: je Monat, Ø und Summe; positiv grün mit „+“, negativ rot mit „−“.
- [ ] Beträge in Mono mit gleich breiten Ziffern, rechtsbündig, ohne €-Zeichen, deutsches Format („1.150,00“). Null als
      „0,00“ gedämpft. Ø auf Kategoriezeilen gedämpft. Kategorie mit Netto-Erstattung: „−120,00“ gedämpft, ohne Rot.
- [ ] Ausreißer (aus `getIncomeExpenseReport`): Zelle gelb hinterlegt, Betrag hell-gelb. Nur Ausgabenzeilen
      (Kategorien und „Ohne Kategorie“), Einnahmen nie: Abweichung von Board A (dort Finanzamt Sep gelb), Entscheidung
      Roman 2026-12-10, eine hohe Einnahme ist keine Warnung und Gelb heißt in BB „ansehen“.
- [ ] Am PC sind beim Start alle Abschnitte und Gruppen offen. Kopfzeile und erste Spalte bleiben beim Scrollen stehen.
- [ ] Zeile 34 px, Linien nur waagerecht; Tabelle in einer Karte mit Rand.

Handy 412 px (Board C):
- [ ] Titel 20 px, darunter ‹ [Zeitraum ▾] › in einer Zeile (je 44 px hoch), darunter „Alle Kategorien ▾“ volle Breite,
      darunter gedämpft „<Mon> – <Mon Jahr>, Beträge in €. Nach rechts wischen für ältere Monate.“
- [ ] Tabelle mit fester Kategoriespalte (136 px, Schatten zur Seite), dann Ø, dann die Monate neueste zuerst (der
      laufende zuerst, „· läuft“), am Ende Summe; nach rechts wischen zeigt ältere Monate, die angeschnittene Spalte am
      Rand zeigt, dass mehr kommt. Abweichung von Board C: das Board zeigt nur fünf Monate und keine Summe, gemeint sind
      alle Monate und am Ende die Summe.
- [ ] Beim Start sind Einnahmen und alle Gruppen zu (je eine Zeile mit Summe), aufklappbar per Tipp auf den Pfeil.
- [ ] Zeilen 44 px, Beträge 12 px Mono; „Summe Ausgaben“ und „Netto“ wie am PC.

Zeitraum und Kategorien (Board E):
- [ ] Zeitraum-Menü (PC Popover unter dem Knopf, Handy Sheet): Auswahl „Letzte 3 Monate“, „Letzte 6 Monate“, „Letzte 12
      Monate“, „Dieses Jahr“, „Letztes Jahr“, „Alles“ (ab dem ersten Monat mit Buchung), „Frei“ mit „Von“ und „Bis“ als
      Monatsauswahl; rechts je der Zeitraum gedämpft („Jul – Dez“). Die Vorgaben bleiben relativ und rücken am
      Monatsersten weiter.
- [ ] Kategorien-Menü (PC Popover, Handy Sheet): Suchfeld, „Alle“, „Keine“, „<n> von <m>“, je Gruppe ein Kästchen mit
      Zahl, darunter eingerückt ihre Kategorien; abgewählte grau. Abgewählte Kategorien fehlen in Zeilen und Summen.
- [ ] Der Zustand (Zeitraum, Kategorien, offene Gruppen) gilt, solange die Seite offen ist.

Allgemein:
- [ ] Navigation: „Reports“ als vierter Punkt mit Symbol in Seitenleiste und unterer Leiste, aktiv markiert wie die anderen.
- [ ] Laden mit Skeleton der Tabelle, Fehler mit „Erneut laden“ (Styleguide), späte Antworten nach einem Wechsel des
      Zeitraums gelten nicht (Lade-Nummer).
- [ ] Seite neben der Skizze verglichen (Board A, C, E), Abweichungen nur die genannten, Screenshot-Vergleich im Outcome.
- [ ] Layout-Sweep: Zustände Reports PC und Handy 412 px, Zeitraum-Menü offen; welcher Zustand dafür wegfällt oder
      warum keiner, steht im Outcome. Der Tasten-Sweep erreicht alle Knöpfe und Menüs.

## Notes
- Research (2026-12-10, beide mit Review PASS): `.agentheim/knowledge/research/reports-apps-im-vergleich-2026-12-10.md`
  (Apps, Bedienung, Bausteine) und `.agentheim/knowledge/research/reports-muster-handy-nutzerstimmen-2026-12-10.md`
  (laufender Monat, Ausreißer, Drilldown, Handy, Nutzerstimmen).
- Skizzen-Dateien: `/private/tmp/claude-501/s/261758140715/scratchpad/skizze-jjy6p/project/Main.dc.html`,
  `Handy-Tabelle.dc.html`, `Steuerung.dc.html`; Screenshots je Board (A bis E) liegen unter
  `/private/tmp/claude-501/s/311465107859/scratchpad/skizze-jjy6p/static/` (Kopie der Dateien unter `../project/`).
- Farben der Skizze sind BBs Tokens (Karte, Rand, Text, gedämpft, Akzent, Gelb `attention`, Grün, Rot); Tönungen
  (laufender Monat, Ausreißer, Summenzeilen) kommen aus dem Token-Layer, fehlt einer, wird er dort angelegt.
- Vorlage für spätere Reports: Kopf mit Zeitraum und Kategorien, Tabelle mit Abschnitten und Gruppen als DS-Bausteine
  anlegen, nicht nur in der Seite.
- Vertrag aus budgeting-t5ke3 nach dem Review (01a2aa0d): `ReportMonth.Kind: MonthKind` statt `IsRunning`. „Läuft“ ist
  `CurrentMonth`, volle Monate sind `PastMonth`, künftige Monate zählen weder in den Ø noch als Ausreißer.
- Der Anfangssaldo eines neuen Kontos (Payee „Starting Balance“) steht bewusst als Einnahme-Zeile im Report
  (Roman, 2026-12-10, README budgeting).
- Prüfliste nach dem Bau: Zahlen gegen YNABs „Income v Expense“ für denselben Zeitraum vergleichen (Roman, echte Daten).
