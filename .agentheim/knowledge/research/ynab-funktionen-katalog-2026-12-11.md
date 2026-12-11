---
topic: Katalog der YNAB-Funktionen (Stand Dezember 2026) mit Fokus auf Planen und Budgetieren, zum Abgleich mit BB
date: 2026-12-11
requested_by: user
related_tasks: []
---

# Research: Katalog der YNAB-Funktionen, Stand Dezember 2026

## Question

Welche Funktionen hat YNAB Ende 2026 (Web, iOS, Android), besonders rund um Planen und Budgetieren über das
Grundgerüst hinaus? Für jede Funktion: Mechanik, seit wann (falls belegbar), Plattform, Quelle. Anlass ist
„Cost to Be Me“ mit „Enter your expected income“, das Roman bisher nicht kannte.

## Summary

- **Expected income ist nach den Quellen ein Planungswert (Mechanik gefolgert, nicht ausdrücklich belegt).** Man
  trägt einmal ein, was man im Monat erwartet. Der Wert wird in die Folgemonate übernommen und steht neben „Cost to
  Be Me“ (Summe aller Targets des laufenden Monats). ⚠️ UNVERIFIED: Dass dabei keine Buchung entsteht und Ready to
  Assign unverändert bleibt, sagen weder Help Center noch What's New; beide erwähnen Buchungen und Ready to Assign
  nicht. Prüfbar in der App: Wert eintragen, dann Register und Ready to Assign beobachten. Trifft die Folgerung zu,
  ändert der Wert nichts daran, dass man nur vorhandenes Geld zuweisen kann. Eingeführt am
  26.02.2025 [1][2]. Er löst Romans geplanten Fall (Kindergeld am 15., am Ersten mehr verteilen) daher nicht.
- **„Next month's targets“** ist eine Vorschau, die nur erscheint, wenn die Targets des Folgemonats in Summe höher
  sind als die des laufenden. Jährliche und eigene Targets gehen nur mit dem noch fehlenden Rest ein [1].
- **Zuweisen hat in YNAB deutlich mehr Werkzeuge als BB heute:** sechs Auto-Assign-Varianten (Underfunded,
  Assigned Last Month, Spent Last Month, Average Assigned, Average Spent, Reduce Overfunding), auf dem Web zwei
  Reset-Varianten, seit November 2026 ein neuer Assign-Modus mit „Fund Group“ und „Add Half“, dazu Snooze je
  Monat (in BB als „Pausiert“ vorhanden) und fünf feste plus bis zu 12 eigene „Focused Views“ [3][4][5][6][7].
- **Neu 2025 und 2026** (Auswahl): Cost to Be Me (Feb. 2025), Undo von Geldbewegungen auf Mobil (Mai 2025),
  neuer Home-Tab mit Prioritäten und Monatsfortschritt (Sep. 2025), Recent Moves mit Person (Feb. 2026),
  Fotos an Buchungen, Net Worth teilen, Beträge ausblenden, Card Mode, Batch-Filter, Plan Reset auf iOS,
  ein MCP-Server für Claude und ChatGPT (19.11.2026) [8][9][10][11].
- **Was YNAB nicht kann** (belegt): keine Mehrwährung in einem Plan [12], keine Benachrichtigungen zu Targets oder
  geplanten Buchungen (die Hilfe nennt nur Import, Freigabe, Einnahme, Überziehung) [13], Undo auf Mobil nur für
  Zuweisungen und Verschiebungen [14], Monatsnotizen nur im Web [15].
- **Toolkit for YNAB** (Browser-Erweiterung, seit 2026 im Wartungsmodus) zeigt, was Nutzern beim Planen fehlt:
  Pacing-Spalte, Fortschrittsbalken mit Monatsmarke, „Days of Buffering“, „Live on Last Month's Income“,
  Verfügbar nach Abzug geplanter Buchungen, Summe der Monatstargets, Reconcile-Helfer [16][17].

## Findings

### 1. Cost to Be Me und Expected Income

Mechanik laut Help Center [1]:

- „Cost to Be Me is the total of all your targets for the current month.“ Kategorien ohne Target zählen nicht,
  gesnoozte Targets zählen mit, Kreditkarten nur über ein Target auf der Credit-Card-Payment-Kategorie.
- Der Wert ändert sich beim Anlegen, Ändern oder Löschen eines Targets, „It doesn't change with assigning or
  spending.“ Er beschreibt also den Bedarf des Plans, nicht den Stand des Monats.
- Expected Income: man gibt alle erwarteten Einnahmen des Monats ein. „It carries over from month to month, so you
  can update it whenever your income changes.“ Zweck ist der Vergleich mit Cost to Be Me (deckt das Einkommen den
  Bedarf der Targets?).
- Ort: auf iOS und Android oben in „Edit Plan“ und als „Total Targets“ im Monatsüberblick des Home-Tabs; im Web
  im Monatsüberblick der rechten Seitenleiste, nur sichtbar, solange keine Kategorie angehakt ist. Laut Glossar
  bzw. FAQ nur im aktuellen Monat (Suchtreffer-Auszug, nicht vollständig gelesen) [18].
- Next month's targets: erscheint nur, wenn die Summe für den Folgemonat höher ist. Web: „Next month's targets
  could increase your total to [amount]“, Mobil: „Up to [amount] next month“. Wöchentliche und monatliche Targets
  gehen voll ein; jährliche und eigene Targets werden um bereits zugewiesenes Geld gemindert, wenn ihr Fälligkeitstag
  außerhalb des laufenden Monats liegt. Nimmt man Geld wieder heraus, steigt der Wert.
- Ready to Assign und Buchungen: der Artikel erwähnt beides nicht, What's New [2] auch nicht. ⚠️ UNVERIFIED: Die
  Aussagen „Expected Income erzeugt keine Buchung“ und „Expected Income beeinflusst Ready to Assign nicht“ sind
  Folgerungen aus dem Schweigen der Quellen, kein Zitat. Prüfbar in der App: Wert eintragen, dann Register und
  Ready to Assign beobachten.
- Release: What's-New-Beitrag vom 26.02.2025, alle Plattformen. Dort zusätzlich: YNAB schlägt Target-Beträge aus
  vergangenen Ausgaben vor (nur diese eine Quelle) [2].
- Der Mobile-Report „Income vs. Spending“ und der Home-Tab zeigen laut Reflect-Artikel, „whether your expected income
  fully funds your categories“ [19].
- Sekundär (Reddit r/ynab, nur per Suchtreffer-Auszug, Seite nicht abrufbar): ein Nutzer kritisiert, dass Cost to Be
  Me rot erscheint, wenn das erwartete Einkommen kleiner ist; eine Antwort sagt, es sei für einen typischen Plan
  gedacht, nicht für Entscheidungen von Monat zu Monat [18]. Das von Roman beschriebene Rot bei „mehr verteilt als da
  ist“ ist dagegen ein negatives Ready to Assign, ein anderer Mechanismus [20].

### 2. Targets

Arten und Verhalten [21]:

- **Wöchentlich** (an einem Wochentag; bei fünf Wochentagen im Monat wird mehr verlangt), **monatlich**,
  **jährlich** (mit Datum „By“; zählt das über die ganze Periode Zugewiesene), **eigene Periode** („Custom“, mit
  „Due on“; ohne Wiederholung ergibt das ein einmaliges Target). Zweiwöchentlich gibt es nicht.
- Verhalten: **„Set aside another …“** (jedes Mal der volle Betrag, auch wenn Rest übrig ist), **„Refill up to …“**
  (nur Verbrauchtes ersetzen; Rest zählt erst ab dem neuen Monat), **„Have a balance of …“** (nur bei Custom, nicht
  wiederholbar, Geld soll bis Periodenende nicht ausgegeben werden).
- Ein Target zu ändern ändert es „in _all_ instances … in prior and future months“. Eine Änderung nur für einen Monat
  gibt es nicht.
- **Snooze** [4]: Target fragt im laufenden Monat nicht mehr nach Geld, Verfügbar wird grün oder grau statt gelb,
  Symbol „Zz“. Gilt nur für den Monat, in dem man es setzt, und nur im laufenden Monat. Gesnoozte Targets fallen aus
  der Underfunded-Summe, unterfinanzierte geplante Buchungen zählen weiter. Web, iOS, Android. Zählt weiter zu Cost
  to Be Me [1].
- **Underfunded** [22]: gelber Hinweis an einer Kategorie mit nicht voll finanziertem Target. Reihenfolge beim
  Auffüllen: (1) überzogene Kategorien, (2) geplante Buchungen und wöchentliche/monatliche Targets mit Tag, nach
  Fälligkeit, (3) monatliche Targets „End of Month“, (4) Custom-Targets mit Fälligkeit in späteren Monaten,
  (5) Kreditkarten. Bei Gleichstand von oben nach unten in der Kategorieliste.
- **Overfunded**: mehr zugewiesen als das Target braucht, eigene Focused View [7].
- Neue Target-Arten 2024 bis 2026: keine belegt. Der Credit-Card-Interest-Beitrag (07.10.2026) schlägt ein Target für
  Zinsen vor, das ist keine neue Art [9].

### 3. Zuweisen: Auto-Assign, Reset, neuer Assign-Modus

Auto-Assign [3] (Web, iOS, Android, sechs Varianten; ohne Auswahl für den ganzen Plan, mit Auswahl nur für die
angehakten Kategorien):

- **Underfunded**: füllt Targets nach Priorität, dazu geplante Buchungen und Überziehung.
- **Assigned Last Month**: gleicher Betrag wie im Vormonat.
- **Spent Last Month**: Betrag der Ausgaben des Vormonats.
- **Average Assigned**: gleitender Schnitt der Zuweisungen über bis zu 12 Monate, ohne laufenden Monat.
- **Average Spent**: Schnitt der Ausgaben über bis zu 12 Monate, ohne laufenden Monat.
- **Reduce Overfunding**: gibt Überschuss über Target und geplante Buchungen an Ready to Assign zurück, nur
  sichtbar, wenn etwas überfinanziert ist.
- Nur Web: **Reset Available Amount** (alles Verfügbare zurück an Ready to Assign, „not a good option for future
  months“) und **Reset Assigned Amount** (Zugewiesen auf null, beim ganzen Plan mit Rückfrage).
- Mobil erscheint eine Vorschau vor „Save Assignments“, aber nicht, wenn Ready to Assign rot ist. Im Web gibt es
  bei ausgewählten Kategorien keine Vorschau, die Beträge stehen auf den Knöpfen.

Neuer Assign-Modus [5][8] (Sneak Peek 18.11.2026; neue Nutzer auf iOS und Android ab Mitte Oktober 2026 nur noch
diesen Modus, bestehende iOS-Nutzer können wechseln):

- **Fund Group**: eine ganze Gruppe auf einmal finanzieren, nur möglich, wenn das Geld für alle Kategorien der
  Gruppe reicht.
- **Add [Betrag]** (voll) und **Add Half** (jeder Tipp die Hälfte des Restbedarfs: bei 100 Target und 50 zugewiesen
  ergibt der nächste Tipp 25).
- Der Modus springt automatisch zur nächsten Kategorie mit Target, geplanter Buchung oder Überziehung und
  überspringt Kategorien ohne Bedarf.
- Undo-Pfeil oben, Neustart über Auto-Assign und „Reset Assigned Amounts“. Rote Warnung, wenn mehr zugewiesen ist,
  als da ist. App-Version 26.47 (Dezember 2026): Monat im Assign-Blatt umschaltbar [23].

### 4. Monat voraus und Zukunftsmonate

- YNAB empfiehlt, erst den laufenden Monat zu decken (Überziehung ausgleichen, Kategorien bis Monatsende
  finanzieren) und dann in künftige Monate zuzuweisen. Eine Sperre beschreibt der Artikel nicht [24]. ⚠️ UNVERIFIED:
  Ob YNAB das Zuweisen in einen künftigen Monat technisch sperrt, solange der laufende unterfinanziert ist, ist
  offen (in der App prüfbar). Mobil braucht man eine Zuweisung in mindestens einer Kategorie des künftigen Monats nur,
  damit dieser Monat im Home-Tab erscheint, das ist keine allgemeine Voraussetzung. Im Web kann man beliebig weit
  voraus zuweisen, sofern im Vormonat mindestens eine Kategorie eine Zuweisung hat [24].
- Ist man voraus, steht das aktuelle Ready to Assign im Zukunftsmonat, der laufende Monat zeigt 0,00. Bereich
  „Assigned in Future Months“ (Home-Tab bzw. rechte Seitenleiste) zeigt Beträge, negatives Ready to Assign dort rot
  [24].
- Neue Einnahmen landen immer zuerst im Ready to Assign des laufenden Monats und werden von dort in den nächsten
  Monat zugewiesen. Die früher empfohlene Kategorie „Next Month's Money“ wird nicht mehr empfohlen [24].
- In-App-Hilfe für „Get a Month Ahead“ seit 02.04.2025 (Titel aus Suchtreffer, Beitrag nicht gelesen) [25].
- Eine echte Simulation oder Szenarien („was wäre, wenn“) für das Budget gibt es laut keiner gefundenen Quelle.
  Szenarien gibt es nur im Loan Planner (Abschnitt 8).

### 5. Plan-Ansicht: Focused Views, Notizen, Home-Tab, Geld verschieben, Historie

- **Focused Views** [7]: feste Ansichten Underfunded, Overfunded, Snoozed, Money Available (alle Plattformen) und
  Overspent (nur Web, nur sichtbar, wenn etwas überzogen ist; gelb bei reiner Kreditüberziehung, rot bei Bargeld).
  Mobil ersetzt ein Banner „[#] overspent categories“ die Overspent-Ansicht. Bis zu **12 eigene Ansichten** mit Name
  und frei gewählten Kategorien; gehören zum Plan (alle Nutzer sehen dieselben), die gewählte Ansicht gilt je Gerät.
  Feste Ansichten lassen sich umsortieren, nicht ändern. Einführungsdatum nicht gefunden.
- **Notizen** [15]: an Kategorien (alle Plattformen, gilt in jedem Monat), an Konten (alle Plattformen), an Monaten
  (nur Web, „Enter a note“ unter dem Monatsnamen).
- **Home-Tab** (Mobil, Redesign 15.09.2025) [10]: wichtigste Hinweise, selbst gewählte Prioritätskategorien,
  Fortschritt der Monatstargets und des Monats voraus, Schnellerfassung. Monatsüberblick mit „Total Targets“ [1].
- **Geld verschieben** [26]: per Klick auf Verfügbar (Web), Wischen (iOS) bzw. Ziel antippen (Android). Ziehen aus
  einer Kategorie mit Target führt zu Gelb oder Rot; der Artikel schlägt dann Snooze vor.
- **Recent Moves** [26][11]: Verschiebungen und Zuweisungen der letzten 34 Tage über alle Monate, Filter All, Moved,
  Assigned, im Web zusätzlich je Person (YNAB Together, seit 25.02.2026). Symbole unterscheiden Auto-Assign,
  Verschiebung, Ready to Assign, anderer Monat, gelöschte Kategorie. Ursprung 05.05.2021.
- **Historie je Kategorie** [26]: Zuweisungen des Monats, künftiger Monate und bis zu drei Monate zurück.
- **Undo/Redo** [14][27]: Web für Plan und Register über Knöpfe und Cmd/Ctrl+Z, Cmd/Ctrl+Y, verloren nach Reload.
  iOS und Android nur für Zuweisen und Verschieben (seit 01.05.2025). Zurücksetzen auf einen Zeitpunkt gibt es nicht.
- **Emoji** in Kategorienamen, Kategorien ausblenden (Hilfe-Artikel vorhanden, nicht gelesen) [28].

### 6. Plan Reset, Fresh Start, mehrere Pläne

- **Plan Reset** [29] (iOS-Funktion seit 16.09.2026 [8]): behält Historie; im laufenden Monat geht nicht ausgegebenes
  Geld an Ready to Assign, Zukunftsmonate komplett. Web über Auto-Assign-Resets von hinten nach vorn.
- **Fresh Start** [29]: neuer Plan ab heute mit Konten, Kategorien, Targets, geplanten Buchungen, Expected Income,
  Notizen und Payees; Buchungen und Planwerte nicht. Der alte Plan wird mit Datum archiviert und bleibt nutzbar.
- **Mehrere Pläne**, schnelleres Umschalten (08.12.2026, iOS und Web) [8].

### 7. Konten, Age of Money, Abgleich

- **Age of Money** [30]: mittleres Alter des Geldes der letzten zehn Bargeld-Ausgaben (inkl. Kartenzahlungen, ohne
  Transfers und Anfangssalden). Erst ab zehn Ausgaben sichtbar. Reflect-Tab bzw. Web-Seitenleiste.
- **Reconcile** [31]: YNABs „cleared balance“ gegen den Bankstand ohne Vormerkungen; bei Abweichung eine
  „Reconciliation Balance Adjustment“-Buchung. Abgeglichene Buchungen bekommen ein Schloss, dauerhaft. Kreditkonten
  ohne Knopf (Darlehen haben einen eigenen Weg).
- **Kreditkarte** (kurz): Payment-Kategorie je Karte; seit 13.08.2026 automatische Verknüpfung beider Seiten einer
  Kartenzahlung bei gleichem Betrag innerhalb weniger Tage [32]; seit 07.10.2026 wählt man beim Kategorisieren
  von Kartenzinsen „Credit Card Interest“, damit die Zinsen nicht als überzogene Kategorie im Plan landen, dazu
  kommt eine Aufforderung, ein Target für die Zinsen zu setzen [9].
- **Darlehen, Loan Planner** [33][34]: Kategorie mit Darlehenskonto koppeln, dann Simulator für höhere oder
  zusätzliche Zahlungen mit Tilgungskurve, eingesparten Zinsen und Schuldenfrei-Datum. Zinsen werden bei der Zahlung
  vom Betrag abgezogen. Laut Titel des Hilfe-Artikels nur Web. Hypothek mit Treuhand-Anteil: keine Quelle gefunden.
- **Tracking-Konten** (Vermögen außerhalb des Budgets): in Net Worth enthalten, nur Transfers zählen in Spending
  Trends [35][36].
- **Mehrwährung**: nicht vorhanden; Empfehlung je Währung ein eigener Plan [12].

### 8. Buchungen: geplant, Splits, Payees, Flags, Import, Prüfen

- **Geplante Buchungen** [37]: 12 Rhythmen (täglich bis alle zwei Jahre, „Twice a month“ = 15 Tage danach). Wirken
  nicht auf den Plan, bis sie fällig sind; dann fett im Register. Automatischer Abgleich mit importierten Buchungen.
  Unterfinanzierte geplante Buchung macht die Kategorie gelb und zählt in Underfunded. „Upcoming“ je Kategorie in
  den Details bzw. im Inspector. Erinnerungen oder Push zu fälligen Buchungen: im Artikel nicht erwähnt.
- **Splits**; für Bestellungen bei Großhändlern (Amazon, Costco u. a.) seit 29.04.2025 ein Weg über „Bank Import
  Details“ zur Bestellseite (Suchtreffer-Auszug, nicht vollständig gelesen) [38].
- **Payee-Umbenennungsregeln** [39]: „IS“ (exakt, wird beim Umbenennen automatisch angelegt) und „CONTAINS“
  (Teilstring, ohne Groß/Klein, nur Web anzulegen); keine Platzhalter; mehrere Regeln je Payee mit ODER; je Plan.
  Seit 18.11.2026 vereinfacht YNAB importierte Payee-Namen nur noch bei Roh-Beschreibung [9]. Ausgeblendete Payees
  im Web seit 22.09.2026 (nur Changelog) [8].
- **Flags** [40]: Farben, im Web per Ziffern-Taste, umbenennbar (eigene Namen statt Farbe), Suche und Sortierung
  nach Flag.
- **Prüfen neuer Buchungen**: Card Mode (Wischen, Buchung für Buchung, iOS Sep. 2026, Android Okt. 2026) und
  List Mode [8][9]; Batch-Filter nach Payee, Transfers/Zahlungen, unkategorisiert (23.11.2026) [9]; Filter
  „Matched“ (Sep. 2026) [8]; Transfers nur einmal freigeben (29.04.2026) [8].
- **Fotos an Buchungen** (20.04.2026) [8]. **Dateiimport** CSV bevorzugt (12.08.2026), QFX/OFX/QIF auf iOS
  (07.12.2026) [8].
- **Suche** im Register und Spending-Tab mit Filtern wie „is: Uncleared“ und „Flag is: …“ [31][40].

### 9. Reports (Reflect)

- **Spending Breakdown** [41]: Kategorien nach Ausgabenanteil, Abschnitt für Kategorien mit Netto-Zufluss,
  Filter Kategorien und Zeitraum (Vorgaben 3, 6, 12 Monate, YTD, Vorjahr, alles, Einzelmonat; Web frei),
  Drilldown bis Buchung. Alle Plattformen. Seit 18.11.2026 Suche und „Select All“ auf Mobil [9].
- **Spending Trends** [36]: nur Web, Balken je Kategoriegruppe über die Zeit, Drilldown Gruppe, Kategorie, Buchung,
  Export. Kein Durchschnitt erwähnt. Ersetzt mit Breakdown den alten Spending Report.
- **Income v Expense** [42]: nur Web, Einnahmen je Payee, Ausgaben je Gruppe, Spalten je Monat, Durchschnitt, Summe,
  Netto grün/rot, Drilldown. Roman hat das nachgebaut.
- **Income vs. Spending** [42][8]: Mobil seit 18.02.2026, sechs Monate, nicht filterbar, eine von drei Aussagen
  (Ausgaben im Schnitt innerhalb 5 % des Einkommens, darunter, darüber).
- **Net Worth** [35]: Kontostände je Monatsende, Filter Zeitraum und Konten, Export je Konto. **Teilen** als Bild,
  im Web vier Formate, Beträge ausblendbar (23.03.2026) [8].
- **Age of Money** als Report [19].
- **Export** von Plan- und Reflect-Daten (Artikel vorhanden, nicht gelesen) [28].

### 10. Mobil und Komfort

- **Widgets** [43]: iOS Kategorie-Widgets klein/mittel/groß (1, 3, 7 Kategorien) und „Add Transaction“-Widget;
  Android klein und scrollbare Liste. Tippen öffnet die Erfassung mit vorbelegter Kategorie. Kein Web.
- **Siri, Spotlight, Shortcuts** [44]: „Add new transaction“, „How much is available for [category]“, „Open plan“;
  Spotlight-Suche nach Kategorie zeigt das Verfügbare (Kategoriestand braucht iOS 26). Nur iOS.
- **Apple Watch**: App existiert (App Store nennt watchOS 9 oder neuer), Funktionsumfang in keiner erreichbaren
  Primärquelle beschrieben [23].
- **Benachrichtigungen** [13]: Push nur Mobil: neue Buchungen zum Import, zu prüfen oder kategorisieren, Einnahme oder
  Erstattung eingegangen, Bargeld-Überziehung durch eine Buchung, Kontoverbindung, App-Updates. Badges im Web.
  Keine Benachrichtigung zu Targets, Monatswechsel oder fälligen geplanten Buchungen erwähnt.
- **Beträge ausblenden** (Web 10.06.2026, auf iOS für Net Worth erwähnt) [8][35].
- **Apple Wallet**-Anbindung (29.07.2025, nur Suchtreffer-Auszug) [45].

### 11. Teilen: YNAB Together

[46]: Gruppe aus 2 bis 6 Personen (ein Manager plus bis zu fünf). Jeder Plan eines Mitglieds ist für den Manager
sichtbar; Teilen mit anderen entscheidet der Besitzer. Geteilte Mitglieder haben Schreibrechte auf Konten und
Buchungen, können aber Teilen, Löschen und Fresh Start nicht. Eine reine Leseberechtigung wird nicht beschrieben.
Bankverbindungen bleiben beim jeweiligen Mitglied. Recent Moves zeigt seit Feb. 2026, wer was verschoben hat [11].

### 12. KI

YNAB MCP-Server seit 19.11.2026, opt-in, für Claude und ChatGPT, wahlweise nur lesen oder auch ändern. Laut
Release Note kann das Werkzeug den Monat zusammenfassen, Targets sehen, Geld zuweisen und verschieben, Splits anlegen
und ändern [9]. Eine Drittquelle vom Juli 2026 sagt, YNAB habe keinen eigenen MCP-Server; sie ist älter als die
Ankündigung [47].

### 13. Toolkit for YNAB (Browser-Erweiterung, sekundär)

Status: laut Repo „officially in maintenance mode“, nur noch Fehlerbehebungen, Betreuer gesucht. Chrome, Firefox,
Edge, nicht Safari [16]. Funktionen mit Bezug zum Planen aus der Feature-Liste [17]:

- **Add Pacing**: Spalte, die den Rest des Budgets gegen den Rest des Monats stellt. **Budget Rows Progress Bars**:
  Fortschrittsbalken mit Marke für den Monatsfortschritt.
- **Add Days of Buffering**: wie lange das Geld ohne neue Einnahmen reicht, nach Durchschnittsausgaben.
- **Live on Last Month's Income**: Einnahmen des Vormonats gegen die Zuweisung des laufenden Monats.
- **Add Total Monthly Targets**: Summe der Monatstargets mit Einnahmen und Ausgaben (heute ähnlich zu Cost to Be Me).
- **Show Upcoming Transaction Total** und **Subtract Upcoming Transactions from Available Balance**: geplante
  Buchungen je Kategorie zeigen bzw. vom Verfügbaren abziehen.
- **Show Available After Savings**: Verfügbares ohne Sparkategorien.
- **Add Fund Half** (heute nativ als „Add Half“), **Add Custom Average Month Quick Budget** (Durchschnitt mit
  wählbarer Monatszahl), **Add Target Indicator**, **Display Target and Emphasize Overbudget** (Target-Spalte),
  **Show Total Overspent**, **Add Category Filter** (Textfilter), **Add Master Category Toggle** (alle Gruppen auf/zu).
- **Enable Markdown in Notes**, größere Popups für Monatsnotizen und Aktivität.
- Konten: **Reconciliation Assistance** (findet ungeklärte Buchungen, die die Differenz ergeben), **Show Reconciled
  Balance**, Bulk-Bearbeiten von Datum, Memo, Payee, Splits automatisch mit Restbetrag füllen.
- Reports: kompaktere Income v Expense, Null-Zellen ausblenden.

### 14. Tabelle

„BB heute“ nach der Liste im Auftrag. „nicht in Liste“ heißt: die Auftragsliste sagt dazu nichts, nicht geprüft.

| Funktion | was sie tut (ein Satz) | BB heute | Quelle |
|---|---|---|---|
| Cost to Be Me | Summe aller Targets des laufenden Monats, unabhängig von Zuweisen und Ausgeben. | fehlt (nicht in Liste) | [1] |
| Expected Income | Planungswert für das erwartete Monatseinkommen neben Cost to Be Me, wird übernommen (ohne Buchung: gefolgert, ⚠️ UNVERIFIED). | geplant, aber BBs Plan meint etwas anderes (Zuweisen vor Eingang) | [1][2] |
| Next month's targets | Vorschau, wenn die Targets des Folgemonats in Summe höher sind. | fehlt | [1] |
| Target-Vorschlag aus Ausgaben | Schlägt Target-Beträge aus vergangenen Ausgaben vor. | fehlt | [2] (eine Quelle) |
| Target-Arten wöchentlich, monatlich, jährlich, Custom | Rhythmus und Fälligkeitstag eines Targets. | hat (Umfang je Art nicht geprüft) | [21] |
| Set aside / Refill up to / Have a balance of | Voller Betrag je Periode, Auffüllen bis, Saldo bis Datum halten. | hat Targets; „Auffüllen bis“ nutzt Roman nicht; Deckel geplant | [21] |
| Snooze | Target fragt im laufenden Monat nicht nach Geld, fällt aus Underfunded. | hat (Pausiert) | [4] |
| Underfunded / Auto-Assign Underfunded | Füllt Targets und geplante Buchungen nach fester Priorität. | hat (Targets anwenden am Monatsersten, Reihenfolge nicht geprüft) | [3][22] |
| Assigned Last Month / Spent Last Month | Zuweisung wie Vormonat bzw. wie Ausgaben des Vormonats. | fehlt | [3] |
| Average Assigned / Average Spent | Zuweisung nach Schnitt der letzten bis zu 12 Monate. | fehlt | [3] |
| Reduce Overfunding | Gibt Überschuss über Target an Ready to Assign zurück. | fehlt | [3] |
| Reset Available / Reset Assigned | Alles Verfügbare bzw. Zugewiesene auf null (Web). | fehlt | [3] |
| Neuer Assign-Modus (Fund Group, Add Half) | Gruppe auf einmal finanzieren, halben Restbedarf zuweisen, automatisch zur nächsten Kategorie. | fehlt | [5] |
| Monat voraus | Zuweisen in Zukunftsmonate, Ready to Assign wandert in den Zukunftsmonat. | nicht in Liste | [24] |
| Focused Views (fest) | Ansichten Underfunded, Overfunded, Snoozed, Money Available, Overspent. | fehlt | [7] |
| Focused Views (eigene) | Bis zu 12 benannte Kategorie-Auswahlen je Plan. | teilweise (angepinnte Kategorien) | [7] |
| Notizen an Kategorie, Konto, Monat | Freitext je Kategorie (alle Monate), Konto, Monat (Web). | nicht in Liste | [15] |
| Home-Tab mit Prioritäten | Hinweise, Prioritätskategorien, Targetfortschritt, Monat voraus. | teilweise (Übersicht mit Monatsbalken, angepinnte Kategorien) | [10] |
| Geld verschieben | Betrag von einer Kategorie in eine andere. | hat | [26] |
| Recent Moves | Liste aller Zuweisungen und Verschiebungen der letzten 34 Tage, mit Person. | hat (Budget-Historie, Umfang nicht verglichen) | [26][11] |
| Undo/Redo | Letzte Änderungen zurücknehmen (Mobil nur Zuweisen/Verschieben). | fehlt (nicht in Liste) | [14] |
| Leihen zwischen Kategorien | In YNAB keine eigene Funktion gefunden. | geplant | keine |
| Szenario / Entwurf von Verschiebungen | In YNAB nur im Loan Planner gefunden. | geplant | [33] |
| Plan Reset | Zuweisungen zurück an Ready to Assign, Historie bleibt. | fehlt | [29] |
| Fresh Start | Neuer Plan ab heute mit Struktur, alter Plan archiviert. | fehlt | [29] |
| Mehrere Pläne | Getrennte Pläne je Nutzer, schnelles Umschalten. | fehlt | [8] |
| Age of Money | Mittleres Alter des Geldes der letzten zehn Ausgaben. | fehlt | [30] |
| Reconcile | Cleared-Saldo gegen Bank, Ausgleichsbuchung, Schloss an Buchungen. | hat (Bankvergleich; Schloss und Ausgleichsbuchung nicht geprüft) | [31] |
| Loan Planner | Simulator für Zusatzzahlungen mit Zinsersparnis und Enddatum (Web). | fehlt | [33][34] |
| Tracking-Konten | Konten außerhalb des Budgets, in Net Worth. | nicht in Liste; Konto anlegen/schließen geplant | [35] |
| Mehrwährung | Gibt es in YNAB nicht. | nicht in Liste | [12] |
| Geplante Buchungen und Upcoming | Wiederkehrende künftige Buchungen, Abgleich mit Import, zählen in Underfunded. | fehlt (Roman nutzt sie nicht) | [37] |
| Splits | Eine Buchung auf mehrere Kategorien. | hat | [38] |
| Großhändler-Bestellungen | Weg zur Bestellseite für Splits großer Bestellungen. | fehlt | [38] (Auszug) |
| Payee-Umbenennungsregeln | IS- und CONTAINS-Regeln benennen importierte Payees um. | teilweise (Regeln aus rules.yml kategorisieren; Umbenennen nicht geprüft) | [39] |
| Ausgeblendete Payees | Payees im Web ausblenden. | nicht in Liste | [8] (nur Changelog) |
| Flags mit Namen | Farbflags, umbenennbar, suchbar. | teilweise (Lena-Flag) | [40] |
| Card Mode, Batch-Filter | Neue Buchungen einzeln wischen oder gruppiert freigeben. | hat (Durchgehen neuer Buchungen; Gruppierung nicht geprüft) | [8][9] |
| Transfer einmal freigeben | Gegenbuchung eines Transfers wird mit freigegeben. | hat (Übertrag mit Gegenbuchung) | [8] |
| Fotos an Buchungen | Foto beim Erfassen anhängen. | fehlt | [8] |
| Dateiimport CSV, OFX, QIF | Import aus Bankdateien. | nicht in Liste (BB importiert per Bank-API) | [8] |
| Spending Breakdown | Ausgaben je Kategorie als Rangliste mit Zeitraum und Drilldown. | fehlt | [41] |
| Spending Trends | Ausgaben je Gruppe über die Zeit mit Drilldown (Web). | fehlt | [36] |
| Income v Expense | Einnahmen je Payee, Ausgaben je Gruppe, je Monat mit Schnitt. | hat | [42] |
| Income vs. Spending (Mobil) | Sechs Monate Einnahmen gegen Ausgaben mit einem Urteil. | teilweise (Übersicht mit Monatsbalken) | [42] |
| Net Worth und Teilen | Kontostände je Monatsende, als Bild teilbar. | fehlt | [35] |
| Export | Plan- und Reflect-Daten exportieren. | nicht in Liste | [28] |
| Beträge ausblenden | Beträge im Web verbergen. | fehlt | [8] |
| Widgets | Kategoriestände und Schnellerfassung auf dem Homescreen. | fehlt | [43] |
| Siri, Spotlight, Shortcuts | Buchung per Sprache, Kategoriestand abfragen (iOS). | fehlt | [44] |
| Apple Watch | App vorhanden, Umfang unbelegt. | fehlt | [23] |
| Benachrichtigungen | Push zu Import, Freigabe, Einnahme, Überziehung. | geplant | [13] |
| YNAB Together | Bis 6 Personen, geteilte Pläne mit Schreibrecht, Moves mit Person. | nicht in Liste (Single-User, Frau nutzt mit) | [46][11] |
| MCP für Claude/ChatGPT | KI liest den Plan und darf wahlweise zuweisen, verschieben, splitten. | teilweise (Bob über REST, nur Barbuchungen, kein Lesezugriff) | [9] |

## Sources

1. [Plan and Adjust with Edit Plan and Cost to Be Me](https://support.ynab.com/en_us/plan-and-adjust-with-edit-plan-and-cost-to-be-me-ByR7vpqPyx.md): Help Center, Hauptquelle zu Cost to Be Me, Expected Income, Next month's targets. Abgerufen 2026-12-11.
2. [What's it cost to be you?](https://www.ynab.com/whats-new/whats-it-cost-to-be-you): What's New, 26.02.2025, Release von Cost to Be Me.
3. [Auto-Assign: A Guide](https://support.ynab.com/en_us/auto-assign-a-guide-r1gBNbBJo.md): Help Center, alle Auto-Assign-Varianten.
4. [Snooze a Target](https://support.ynab.com/en_us/snooze-a-target-HyS4E5rZT.md): Help Center.
5. [The New Assign Mode](https://support.ynab.com/en_us/the-new-assign-mode-BktwNdoAze.md): Help Center, Stand 19.11.2026.
6. [Underfunded: A Guide](https://support.ynab.com/en_us/underfunded-a-guide-BJwPhQO09.md): siehe [22].
7. [Focused Views](https://support.ynab.com/en_us/focused-views-a-guide-BksnNYqLh.md): Help Center.
8. [Updates to YNAB](https://support.ynab.com/en_us/updates-to-ynab-S1f4aRLeC.md): Help-Center-Changelog 14.01. bis 08.12.2026.
9. [YNAB Release Notes](https://www.ynab.com/release-notes): Seite 1, 22.09. bis 03.12.2026 (MCP, Assign Mode, Card Mode, Batch-Filter, Kartenzinsen).
10. [The Great YNAB Remodel](https://www.ynab.com/whats-new/the-great-ynab-remodel): What's New, 15.09.2025, Home-Tab.
11. [Who moved the money?](https://www.ynab.com/whats-new/who-moved-the-money): What's New, 25.02.2026, Recent Moves mit Person.
12. [Using Multiple Currencies in YNAB](https://support.ynab.com/en_us/using-multiple-currencies-in-ynab-a-guide-SyBF6PHno.md): Help Center.
13. [Managing Notifications](https://support.ynab.com/en_us/managing-notifications-a-guide-HySdCwtCc.md): Help Center.
14. [How to Fix Mistakes with Undo and Redo](https://support.ynab.com/en_us/how-to-fix-mistakes-with-undo-and-redo-HJzO5CfA9.md): Help Center.
15. [How to Add Notes](https://support.ynab.com/en_us/how-to-add-notes-Byytt_YC9.md): Help Center.
16. [toolkit-for-ynab (GitHub)](https://github.com/toolkit-for-ynab/toolkit-for-ynab): Repo, Status Wartungsmodus. Sekundär. Datum des letzten Commits nicht sichtbar.
17. [Toolkit for YNAB feature list](https://raw.githubusercontent.com/toolkit-for-ynab/toolkit-for-ynab/main/docs/feature-list.md): Feature-Liste. Sekundär.
18. Suchtreffer-Auszüge zu Cost to Be Me: [YNAB Glossary](https://support.ynab.com/en_us/ynab-glossary-a-guide-BJd80SORq.md), [Getting Started FAQ](https://support.ynab.com/en_us/getting-started-frequently-asked-questions-r1EiQk75Ml.md), Reddit-Thread „Usefulness of Cost to Be Me“ (r/ynab, über Redlib-Spiegel gefunden, nicht abrufbar). Nur Auszüge, Reddit sekundär.
19. [Reflect in YNAB](https://support.ynab.com/en_us/reflect-in-ynab-B1GJsrWkj.md): Help Center, Übersicht der Reports.
20. [Negative Amounts in the Assigned Column](https://support.ynab.com/en_us/negative-amounts-in-the-assigned-column-an-overview-rJ2fMFzyo.md) und [Getting a Month Ahead](https://support.ynab.com/en_us/getting-a-month-ahead-HJidy13C5.md): Help Center; rotes Ready to Assign bei Überzuweisung. Ersteres nur als Suchtreffer.
21. [How to Use Targets](https://support.ynab.com/en_us/how-to-use-targets-rk5kkI9ks.md): Help Center.
22. [Underfunded: A Guide](https://support.ynab.com/en_us/underfunded-a-guide-BJwPhQO09.md): Help Center, Prioritätsreihenfolge.
23. [YNAB im App Store (DE)](https://apps.apple.com/de/app/ynab/id1010865877): Version 26.47, Dezember 2026; Watch-Kompatibilität. Herstellertext.
24. [Getting a Month Ahead](https://support.ynab.com/en_us/getting-a-month-ahead-HJidy13C5.md): Help Center.
25. Suchtreffer „Get a Month Ahead, now with in-app support“, 02.04.2025, ynab.com/whats-new: nur Auszug.
26. [Moving Money in Your Plan](https://support.ynab.com/en_us/moving-money-in-your-plan-ryyCKbBJi.md): Help Center, Recent Moves, Historie; dazu [See your recent money moves](https://www.ynab.com/whats-new/see-your-recent-money-moves), 05.05.2021.
27. [Undo Money Movements, now on iOS and Android](https://www.ynab.com/whats-new/undo-money-movements--now-on-ios-and-android): 01.05.2025, nur Suchtreffer-Auszug.
28. [support.ynab.com/llms.txt](https://support.ynab.com/llms.txt): Artikelverzeichnis (Export, Emoji, Plan Template). Nur Existenz der Artikel belegt.
29. [Plan Resets and Fresh Starts](https://support.ynab.com/en_us/plan-resets-and-fresh-starts-HkXYR_c0q.md): Help Center.
30. [Age of Money](https://support.ynab.com/en_us/age-of-money-H1ZS84W1s.md): Help Center.
31. [Reconciling Accounts](https://support.ynab.com/en_us/reconciling-accounts-a-guide-BJFE3fHys.md): Help Center.
32. [Credit card payments, now smarter](https://www.ynab.com/blog/credit-card-payments-now-smarter): Blog, 13.08.2026.
33. [Loan Planner and Payoff Simulator on Web](https://support.ynab.com/en_us/loan-planner-and-payoff-simulator-on-web-S11hI0drzg): Help Center, nur Kurzbeschreibung.
34. [Introducing YNAB's Loan Planner](https://YNAB.com/whats-new/introducing-ynabs-loan-planner) und [Loan Accounts](https://support.ynab.com/en_us/loan-accounts-a-guide-HkNSkPHJi.md): nur Suchtreffer-Auszüge (Kopplung Kategorie, Zinsabzug). Teils Marketing.
35. [Net Worth](https://support.ynab.com/en_us/net-worth-BkwQO5WA5.md): Help Center, inkl. Teilen.
36. [Spending Trends](https://support.ynab.com/en_us/spending-trends-H1inlhzAc.md): Help Center.
37. [Scheduled Transactions](https://support.ynab.com/en_us/scheduled-transactions-a-guide-BygrAIFA9.md): Help Center.
38. [An Easier Way to Categorize Big-Box Orders](https://www.ynab.com/whats-new/an-easier-way-to-categorize-big-box-orders) und [Big box stores](https://support.ynab.com/en_us/big-box-stores-Bkp2C7Vykl.md): 29.04.2025, nur Suchtreffer-Auszüge.
39. [How to Rename Payees](https://support.ynab.com/en_us/how-to-rename-payees-BkotNUSyo.md): Help Center.
40. [Flags](https://support.ynab.com/en_us/flags-a-guide-Skh8Xb4kj.md): Help Center.
41. [Spending Breakdown](https://support.ynab.com/en_us/spending-breakdown-H1H7YxmD0.md): Help Center.
42. [Income vs. Spending and Income v Expense](https://support.ynab.com/en_us/income-v-expense-Byu1BYWRq.md): Help Center.
43. [YNAB Widget for Mobile](https://support.ynab.com/en_us/ynab-widget-for-mobile-a-guide-HJPEEQYR9.md): Help Center.
44. [Using Siri and Spotlight with YNAB](https://support.ynab.com/en_us/using-siri-and-spotlight-with-ynab-B1Me9dj5ge.md): Help Center, Stand 21.10.2026.
45. [Apple Wallet Connections in YNAB](https://support.ynab.com/en_us/apple-connections-rkShEfrUh.md): nur Titel und Suchtreffer-Datum 29.07.2025.
46. [YNAB Together](https://support.ynab.com/en_us/ynab-together-B1nS78Cki.md): Help Center.
47. [ChatGPT Personal Finance vs YNAB vs Monarch (dev.to)](https://dev.to/tobydowns/chatgpt-personal-finance-vs-ynab-vs-monarch-money-which-budgeting-app-wins-in-2026-3j7o): Drittquelle Juli 2026, widerspricht [9], vermutlich veraltet. Nur Suchtreffer.

## Open questions

- **Expected Income und Ready to Assign**: Keine Primärquelle sagt ausdrücklich, dass Expected Income Ready to Assign
  nicht beeinflusst; die Folgerung beruht darauf, dass [1] und [2] es nicht erwähnen und [24] Einnahmen erst bei
  Eingang in Ready to Assign führt. In YNAB selbst prüfbar: Wert eintragen und Ready to Assign beobachten.
- **Rote Darstellung bei Cost to Be Me**: nur aus einem Reddit-Auszug, nicht in der Primärquelle.
- **Einführungsdaten** für Focused Views, Snooze, Notizen, Target-Verhalten: in den gelesenen Quellen nicht genannt.
  Die What's-New-Archive vor September 2026 waren nicht seitenweise abrufbar (Seite 2 lieferte 404).
- **Apple Watch**: Funktionsumfang nicht belegt; der Blogbeitrag zur Watch-App lieferte 404.
- **Loan Planner**: Kontoarten, Hypothek mit Treuhand, Mobil-Verfügbarkeit unklar.
- **Szenarien und Leihen zwischen Kategorien**: in keiner Quelle als YNAB-Funktion gefunden. Ob es sie nicht gibt oder
  sie nur anders heißen, ist nicht sicher.
- **Reddit allgemein**: r/ynab war über WebFetch nicht abrufbar; Nutzermeinungen stammen nur aus Suchtreffer-Auszügen.
