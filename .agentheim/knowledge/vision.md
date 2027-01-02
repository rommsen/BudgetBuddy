# Vision: BudgetBuddy

> **Revision 2027-01-02, Sparrate.** BB soll beantworten, wie viel die Familie spart und wie sich Gebundenes und Freies dazu verhalten (Roman).
> Jede Kategorie bekommt dafür eine **Verwendung**, unabhängig von ihrer Gruppe, und „Reports“ einen vierten Tab. Abschnitt „Sparrate · Sind
> wir auf einem guten Weg?“. Gebaut ist davon nichts.
>
> **Revision 2027-01-01, Regeln.** Die Regeln bekommen eine eigene Zielbeschreibung (Roman): Man sieht je Kategorie, was auf ihr landet, BB
> sagt, welche Regel nicht mehr wirkt, und schlägt neue vor. Die Prioritätenliste entfällt, ein Betrag wird Teil einer Regel. Abschnitt
> „Regeln · Sehen, was sie tun“. Bis das gebaut ist, beschreibt das README von `categorization` das heutige Verhalten.
>
> **Revision 2027-01-01.** Geld zählt für das Budget manchmal zu einer anderen Zeit, als es auf dem Konto steht (Roman). Drei Fälle, die
> einzeln gebaut werden: die **erwartete Einnahme** (Kindergeld, zählt schon, bevor es da ist, `budgeting-sctz7` und `budgeting-wht0m`, ADR 0127), **„Zählt ab“** (Gehalt, ist da und
> zählt erst ab dem Ersten, `ledger-j9a13`) und die **offene Auslage** (ist weg und kommt zurück, eine Zeile im Fahrplan).
>
> **Revision 2026-12-22.** Mehrere Nutzer sind jetzt Ziel (Roman). Nutzer werden in den Einstellungen angelegt, jedes Gerät
> merkt sich, wer es benutzt, und jede Entscheidung in Kassenbuch und Budget trägt ihren Urheber. „Lena fragen“ wird zu
> „<Nutzer> fragen“, dazu kommt eine Nachricht von BB über Web-Push. Kein Login, keine Rechte, kein Konfliktmodell. Tasks:
> infrastructure-dt2ta, infrastructure-hndrc, ledger-p2hd0, ledger-g6jy5, ledger-g47hp, ledger-fkbqw. Bis sie gebaut sind, beschreiben
> die Sätze weiter unten das heutige Verhalten.
>
> **Revision 2026-12-20 (ADR 0119, ynab-sync-h9s8f).** YNAB ist ausgebaut: kein Code ruft YNAB, der Kontext `ynab-sync` ist stillgelegt, gespeicherte Ereignisse mit YNAB-Herkunft bleiben lesbar. Sätze weiter unten, die YNAB als Projektion, Spiegel, Fallback, Nachzieh-Ziel oder Ort für Reports nennen, beschreiben die Zeit bis Dezember 2026.
>
> **Revision 2026-12-14.** Erweitert die Vision um die **Steckbriefe**: eine Übersicht aller Verträge und
> Finanzdinge, verankert an der Kategorie, als eigener Kontext `factsheets` und fünfter Ort (ADR 0116). Die Idee
> begann als eigenes Projekt „ContractBuddy“ und gehört zu BB, weil die Kategorien fast 1:1 die Verträge sind. Alles
> Übrige bleibt gültig. Wann die Steckbriefe gegenüber Etappe 4 gebaut werden, ist offen. Am selben Tag: **Nutzer**
> (Lena als zweite Nutzerin) sind eine Richtung ohne Termin, festgehalten am Nicht-Ziel „Multi-User“.
>
> **Revision 2026-12-04.** Roman hat das YNAB-Abo gekündigt. Ab dem 2. Februar 2027 ist YNAB
> nicht mehr nutzbar, letzter Tag ist der 1. Februar. „YNAB abschalten“ hat damit einen Termin:
> Bis dahin läuft BB ohne YNAB. Was dafür fehlt, steht im Fahrplan unter „Etappe 4 · Ohne YNAB“. Termin und
> Umfang hält ADR 0106 fest. Sätze weiter unten, die YNAB
> als Spiegel, Fallback oder Ort für Reports nennen, gelten nur noch bis zum Termin.
>
> **Revision 2026-11-07.** Ziel ist jetzt 95 % des Alltags in BB, als ein Produkt aus einer
> Hand (ADR 0086). Neu: der Fahrplan in drei Etappen, die drei Orte (Übersicht,
> Kassenbuch, Budget), Kategorie-Verwaltung als Ziel. Budget-Stufe 3 rückt nach hinten.
>
> **Revision 2026-10-25.** Erweitert die Vision vom 2026-09-06 um das **Budget** (ADR 0063).
> Das Budget ist die nächste große Fähigkeit, vor der ETF-Bewertung. YNAB abschalten wird
> vom Non-Goal zur Richtung. Kassenbuch, Spiegel und Companion-Teil bleiben unverändert
> gültig.
>
> **Revision 2026-09-06.** Löste die Companion-Vision vom 2026-06-01 ab (ADR 0001 →
> ADR 0012).

## Purpose
BudgetBuddy wird das **führende System für unsere Finanzen**, Fähigkeit für Fähigkeit.
YNAB war bis Dezember 2026 Projektion und Fallback, solange BudgetBuddy eine Fähigkeit noch nicht hatte; seit ADR 0119 ist es ausgebaut, BB führt jede Fähigkeit allein. Der Kern ist ein
eigenes, dauerhaftes **Kassenbuch** über alle Konten, mit einer Historie, die wirklich
auditierbar ist: jede Änderung an einer Buchung ist nachvollziehbar nach Zeitpunkt und
Herkunft (BB-Regel, Roman in BB, Bank-Import; bis Dezember 2026 auch Roman in YNAB und YNAB-Spiegel, in der Historie weiter lesbar).

Kassenbuch und Budget stehen und werden benutzt: Prüfvermerk, Kategorie ändern,
Splits, Lena fragen, Memo, Targets anwenden, Geld verschieben, Budget-Historie. Beides folgt
demselben Muster (**BB entscheidet**; bis Dezember 2026 wurde YNAB nachgezogen).

Das nächste Ziel ist, **95 % des Alltags in BB** zu erledigen, und zwar in einem Produkt
**aus einer Hand**. BB ist Stück für Stück gewachsen (Sync, Regeln, Quick Add, Kassenbuch,
Budget), und das sieht man. Spiegel und Reports in YNAB gibt es seit ADR 0119 nicht mehr.

Gebaut von und für Roman als Daily Driver (Frau nutzt mit). Leitprinzip unverändert:
**fertiges Tool, kein Hobby-Projekt. Was nicht real gebraucht wird, fliegt raus.**

## Users
- **Roman**: primärer Nutzer. Zieht Comdirect-Transaktionen, kategorisiert, pflegt Regeln,
  bearbeitet Buchungen nach, budgetiert. Verteilt am Monatsersten nach seinen Targets,
  verschiebt im Laufe des Monats häufig Geld zwischen Kategorien, auch am Handy. Sucht bei
  größeren Anschaffungen nach Gefühl, aus welchen Kategorien er Geld nehmen kann.
- **Lena** (Frau): erfasst Bar-Ausgaben (Quick Add), bestellt bei Amazon, liest mit.
  Budgetiert praktisch nicht. Sieht dasselbe wie Roman und filtert auf das, was ihr
  zugewiesen ist („Lena fragen“).

Single-User-Modell mit gemeinsamem Konto. Kein Multi-Tenant, keine Rollen, kein Konfliktmodell.

## The problem
1. **Nicht alles unter einem Dach.** YNAB kennt Comdirect, Bar und die ING-Konten, aber
   weder die Depots (ING, Consors) noch das Geld im Geldmarkt-ETF, das Budget-Geld ist.
   Gemildert: der ETF läuft als manuelles YNAB-Konto, BB spiegelt es.
2. **Keine Ownership über die eigenen Daten.** Bis zum Kassenbuch lebte jede Buchung nur
   in YNAB. Für Buchungen ist das gelöst. Für das Budget gilt es weiter: jede Zuweisung,
   jede Verschiebung, jedes Target lebt nur in YNAB.
3. **Abhängigkeit.** YNAB ist das zentrale Tool für die Familienfinanzen; wohin es sich
   entwickelt und was es kostet, ist offen (inzwischen heißt das Budget dort "Plan").
   Seit das Kassenbuch trägt, ist aus dem Versicherungsmotiv eine Richtung geworden.
4. **YNABs Budget kann einiges nicht, was Roman braucht.** Es tut nicht weh, aber Roman
   löst es heute im Kopf, von Hand oder in Excel:
   - **Underfunded** verlangt, jedes Mal alle Kategorien auszuwählen.
   - **"Auffüllen bis"** rechnet mit dem scheinbaren Rest. Zahlungen vom Monatsende, die
     erst am 1. bis 3. abgebucht werden, fehlen dann im neuen Monat. Roman nutzt dieses
     Target deshalb nie.
   - **Rot ist Rot.** Am Ersten verteilt Roman bewusst mehr, als da ist, weil das
     Kindergeld sicher am 15. kommt. YNAB zeigt das genauso wie einen echten Fehlbetrag.
     Geplante Transaktionen helfen nicht, weil die echte Buchung über Comdirect kommt und
     dann doppelt da ist.
   - **Durchspielen geht nicht.** "Hier 200 runter, da 100, wie viel habe ich dann?"
     rechnet Roman von Hand oder macht danach vieles rückgängig.
   - **Leihen kennt YNAB nicht.** Beim Autokauf hat Roman in Excel geführt, aus welchen
     Kategorien er Geld geliehen hat, und es nach und nach zurückgezahlt.
   - **Am Handy** kann man nicht nach einer Kategorie suchen.
   - **Das Gehalt kommt zu früh** (neu 2027-01-01). Es ist etwa eine Woche vor dem Ersten da und für den nächsten Monat gedacht. Roman
     lässt die Buchung so lange ungeprüft liegen.
   - **Auslagen** (neu 2027-01-01). Roman und Lena legen Reisekosten aus, die Erstattung kommt oft erst im nächsten Monat oder
     später. Gedeckt wird die Auslage aus Zu verteilen. Welche schon zurück ist, sieht man nirgends.

5. **Kein Produkt aus einer Hand** (Stand 2026-11-07). Was heute noch zu YNAB zwingt:
   Kategorien bearbeiten und von Hand buchen (ING-Tagesgeld, dabei sind Buchungen liegen
   geblieben und die Zahlen stimmen nicht mehr), dazu ETF-Abgleich und Reports. Was sich
   nicht rund anfühlt, auf drei Ebenen:
   - **Uneinheitlich**: Die Historie sieht im Kassenbuch anders aus als im Budget, die
     Kontowahl am Handy ist mal eine Pillenleiste, mal eine Selectbox, Orange heißt mal
     Warnung, mal Button.
   - **Ungeführt**: große Leerflächen am PC, ein ungeordnetes Seitenpanel im Kassenbuch,
     man sieht nicht sofort, wo was ist.
   - **Zerschnitten**: Import und Quick Add sind eigene Inseln, der Einstieg ist der Sync.

6. **Vertragsangaben liegen verstreut** (neu 2026-12-14). Wann kann ich den Handyvertrag kündigen? Welche
   Risikolebensversicherung habe ich? Bis wann läuft der Stromvertrag? Wie komme ich ins Portal? Die Antworten liegen
   in Anbieterportalen und bei Check24, der erste Schritt ist jedes Mal „bei wem war das nochmal“. BB kennt die
   Verträge schon als Kategorien mit Target, aber nichts über den Vertrag dahinter.

## What success looks like
**Fahrplan · 95 % BB, aus einer Hand** (ADR 0086, kommt vor allem Folgenden).
Mit allen Funktionen würde Roman BB nutzen, auch uneinheitlich. Die Funktionen entscheiden
über die Nutzung, die Einheitlichkeit über das Gefühl. Daher:

- **Etappe 1 · Bedeutungen festlegen.** Die Bedeutungsschicht des Styleguides: welche Farbe
  was heißt (auf ADR 0075 aufbauend) und die Muster, die heute auseinanderlaufen (Auswahl
  aus wenigen Optionen, Historie, Seitenpanel, Liste mit Aktionen, leerer Zustand). Dazu
  der Zuschnitt in drei Orte als Skizze. Klein halten.
- **Etappe 2 · Lücken schließen.** Erst **Buchung erfassen** im Kassenbuch für jedes Konto
  (wenige Klicks, kluge Vorbelegung wie bei Quick Add), dann **Kategorien verwalten**
  (anlegen, umbenennen, Gruppe wechseln, deaktivieren).
- **Etappe 3 · Ein Produkt.** Drei Orte: **Übersicht** als Einstieg, **Kassenbuch** mit
  Import (automatisch und jederzeit von Hand anstoßbar), Durchgehen, Regeln und Erfassen,
  **Budget**. Seite für Seite an einer Skizze, Handy-Macken inklusive, neues Logo.

Woran man merkt, dass es gelungen ist: Roman öffnet YNAB nur noch für Reports. Lena findet
sich ohne Erklärung zurecht. Gleiche Dinge sehen überall gleich aus, eine Farbe heißt
überall dasselbe.

**Vorgehen:** Verfeinert wird nur die nächste Etappe. Ideen für spätere Etappen werden eine
Zeile im Fahrplan, kein Ticket.

Danach, bei Bedarf: Reports, Budget-Stufe 3, ETF-Bewertung, ING-Import.

Die bisherigen Stufen bleiben als Hintergrund. Grundlage, Stufe 1 und Stufe 2 des Budgets
sind gebaut (Stand 2026-11-07). v2 (Ownership der Nachbearbeitung) läuft.

**v1 · Alles unter einem Dach.** Erreicht bis auf die ETF-Bewertung in BB, die nach
hinten rückt. Der ETF bleibt bis dahin ein manuelles YNAB-Konto mit monatlichem Abgleich,
das BB spiegelt (ADR 0016).

**v2 · Ownership der Nachbearbeitung.** Kategorie ändern, Split, Lena fragen und Memo
laufen in BB (ADR 0054). Offen sind Übertrag zusammenführen und die Sicht auf
Abweichungen. Sie haben keinen Termin vor dem Budget.

**Budget · Der Monat entsteht in BB.** Kein langer Lese-Vorlauf: das Kassenbuch hat
gezeigt, dass eine reine Lese-Sicht nicht benutzt wird. Sehen und Handeln kommen zusammen.

- **Grundlage:** Verfügbar pro Kategorie im laufenden Monat, mit Gruppen, am Handy und am
  PC; **Zu verteilen** als eine Zahl; der **Vortrag** in den Folgemonat stimmt ab dem
  ersten Tag; Kategorie-Suche am Handy.
- **Stufe 1, die Handlung, die holt:**
  1. **Targets anwenden** mit einem Knopf am Monatsersten, ohne alle auszuwählen. Die
     Targets kommen zunächst aus YNAB.
  2. **Geld verschieben** zwischen Kategorien, am Handy schnell.
  3. **Kategorie-Detail:** Ausgaben des Monats, Sprung zur Buchung im Kassenbuch.
- **Stufe 2:** **Budget-Historie** (wer hat wann wie viel zugewiesen, verschoben,
  per Targets verteilt), allgemein und pro Kategorie, nach Art filterbar.
- **Stufe 3, besser als YNAB:**
  - ✓ **Erwartete Einnahme** (`budgeting-sctz7`, `budgeting-wht0m`, 2027-01-01): Gelb statt Rot. Ob das Geld da ist, erkennt BB am Payee der Buchung.
  - **„Zählt ab“** (`ledger-j9a13`): das früh gekommene Gehalt ist geprüft und zählt ab dem Ersten.
  - **Offene Auslagen**: sehen, welche Auslage schon erstattet ist und welche nicht.
  - **Leihen und zurückzahlen** zwischen Kategorien.
  - **Entwurf**: Verschiebungen durchspielen, Summe sehen, übernehmen oder verwerfen.
  - **Targets in BB pflegen**, mit **Deckel** ("50 € pro Monat bis 1000 €").

Woran man merkt, dass es gelungen ist: Roman öffnet YNAB am Monatsersten nicht mehr und
verschiebt Geld am Handy in BB. YNAB ist für das Budget nur noch Nachzieh-Ziel.

**Woran man scheitern würde:** Wenn BBs Verfügbar und YNABs Verfügbar sich unerklärt
widersprechen. Wenn Verschieben in BB langsamer ist als in YNAB. Wenn das Budget gebaut
ist, Roman aber weiter in YNAB budgetiert.

**Steckbriefe · Verträge und Finanzdinge an einem Ort** (neu 2026-12-14, ADR 0116, Kontext `factsheets`).
Ein Steckbrief hängt an einer Kategorie, Buchungen sind der Beleg dahinter. Kosten und Rhythmus kommen aus dem
Target. Die Einordnung in den Fahrplan ist offen.

- **Erste Version** (Wochenendgröße, 80 % reichen):
  1. Steckbrief an einer Kategorie anlegen und bearbeiten: Art, Anbieter, Kunden- oder Vertragsnummer, Laufzeit,
     Kündigungsfrist, Portal-Link, Kündigungslink, Notiz und „läuft auf“ (eine Person).
  2. Frühester Kündigungstermin, berechnet aus Laufzeit und Frist.
  3. Übersicht als Karten (Logo, Betrag, Rhythmus, ein Klick zeigt die Details), filterbar nach Art. Eigener Ort
     außerhalb der Budget-Seite. Vorbild für das Bild im Kopf ist Wallos.
  4. Liste „Kategorien ohne Steckbrief“ als Eingangskorb.
  5. Sprung zwischen Steckbrief, Kategorie und Buchungen, in beide Richtungen.
- **Danach, in dieser Reihenfolge gedacht:** Erinnerung vor Fristende per Web-Push (Check24 leistet das heute), Schreibweg
  für Agenten (ein Agent schlägt vor, Roman bestätigt), Abfrage durch Bob, Dokumente aus Paperless-ngx am Steckbrief,
  Daten aus Screenshots und Dokumenten auslesen, Dinge ohne Kategorie (Depots, Hauskredit).

Woran man merkt, dass es gelungen ist: Auf „Wann kann ich kündigen?“ und „Bei wem war das nochmal?“ antwortet BB, ohne
dass Roman ein Portal oder Check24 öffnet.

**Regeln · Sehen, was sie tun** (neu 2027-01-01, Kontext `categorization`).
Die Regeln ordnen gut die Hälfte der importierten Buchungen zu, aber niemand sieht, welche es gibt, welche noch wirken und welche nicht.
Eine Auswertung am 2027-01-01 ergab: 49 von 108 Regeln haben seit Ende Oktober nie gegriffen. Ein Teil ist selten oder überholt, ein
Teil kann nicht greifen, weil das Muster nicht zu dem Text passt, den BB beim Abruf prüft. Gebaut wird in dieser Reihenfolge:

1. **Ein Text für alles** (`categorization-sr0zs`): Abruf, Formular und Anzeige prüfen denselben bereinigten Text. Ohne das führt jede
   Auswertung in die Irre.
2. **Übersicht nach Kategorie**: eine Zeile je Kategorie mit ihren Mustern, aufgeklappt die Regeln mit letztem Treffer, Anzahl und den
   letzten Buchungen. Die Suche findet Händler und Kategorie. Treffer und Korrekturen kommen aus den Ereignissen des Kassenbuchs, BB
   zählt nichts extra mit.
3. **Vorrang statt Prioritätenliste**: Die Pfeile entfallen. Treffen zwei Regeln mit verschiedenen Kategorien dieselben Buchungen, fragt BB
   beim Anlegen, welche gewinnt, und merkt sich das für dieses Paar. Fällt ein Konflikt erst bei einer neuen Buchung auf, rät BB
   nicht, das Durchgehen zeigt beide zur Wahl.
4. **Betrag als Zusatzbedingung**: optional, immer der genaue Betrag. Eine Regel mit Betrag geht demselben Muster ohne Betrag vor. Ändert
   sich der Preis und Roman ordnet die Buchung zu, bietet BB an, den Betrag der Regel anzupassen.
5. **Regeln prüfen**: wie „Targets prüfen“, gerechnet und ohne LLM. BB macht Vorschläge, Roman übernimmt oder lässt es.
   - **Neue Regel?** Derselbe Händler ging mindestens dreimal in dieselbe Kategorie und in keine andere. Amazon und PayPal nur zusammen mit dem
     Betrag. Nachgerechnet an den Bankbuchungen 2026 ohne Regel: 22 Vorschläge, danach 48 Buchungen richtig und 3 falsch. Mit Amazon und
     PayPal nach Händler allein wäre die Hälfte falsch.
   - **Anpassen?** Die Regel wird oft korrigiert, ihr Muster passt nicht mehr, oder ihr Betrag hat sich geändert.
   - **Löschen?** Die Regel ist doppelt, oder sie hat seit mehr als 13 Monaten nicht gegriffen (so sieht ein Jahresbeitrag nicht tot aus).

Dazu an der Buchung: Korrigiert Roman eine Kategorie, die eine Regel vergeben hat, nennt BB die Regel und bietet an, sie zu ändern.

Woran man merkt, dass es gelungen ist: „Was landet alles auf Essen?“ ist in ein paar Sekunden beantwortet, und keine Regel ist kaputt, ohne
dass BB es sagt.

**Sparrate · Sind wir auf einem guten Weg?** (neu 2027-01-02, Kontext `budgeting`, noch nicht gebaut).
Ratgeber nennen Prozentwerte, aber im Budget nach Töpfen ist nicht zu sehen, wo die Familie steht: Alles hat eine Kategorie, Rücklagen sehen
aus wie Sparen, und in einer Kreditrate stecken Tilgung und Zinsen zugleich. Roman müsste es von Hand ausrechnen. Die Prüffrage für
Gespartes: Ist das Geld weg, oder gehört es uns noch in anderer Form? Zinsen sind weg. Tilgung, Bausparen und Depot gehören uns noch. Eine
Rücklage zählt als gespart, bis sie ausgegeben ist.

1. **Verwendung je Kategorie**: Vermögensaufbau, gebunden oder frei. Drei feste Werte, unabhängig von der Kategoriegruppe, die Gruppen
   bleiben, wie sie sind. Eine Kategorie ohne Wert steht unter „Noch nicht eingeordnet“.
2. **Davon Vermögen**: ein fester Betrag im Monat an einer Kategorie, in der beides steckt (Kreditrate mit Tilgung, Bausparen und Zinsen). Von
   Hand, etwa einmal im Jahr aus dem Jahresauszug. Buchungen werden dafür nicht aufgeteilt.
3. **Außerhalb von BB**: ein Monatsbetrag von Hand für das, was nie über ein Konto in BB läuft (betriebliche Altersvorsorge).
4. **Report** als vierter Tab unter „Reports“: die letzten zwölf Monate und daneben das Jahr davor. Gespart (Vermögen aufgebaut und auf den
   Konten geblieben), gebunden, frei und noch nicht eingeordnet, jeweils als Betrag und als Anteil an den Einnahmen. Jede Zeile klappt ihre
   Kategorien auf, größte zuerst.

Zum ersten Einordnen geht Roman einmal eine Liste aller Kategorien durch. Ein Versuch von Hand mit den Zahlen von 2026 hat gezeigt, dass die
drei Werte tragen und dass die Aufteilung der Kreditrate das Ergebnis am stärksten verändert.

Woran man merkt, dass es gelungen ist: „Wie viel sparen wir?“ ist mit einem Blick beantwortet, ohne Tabelle, und Roman schaut ein paar Mal im
Jahr hinein.

## Non-goals
- ~~**YNAB abschalten an einem Datum.** Es ist die Richtung, kein Termin. Abgeschaltet wird
  erst, wenn BB alles führt, was Roman braucht.~~ Seit 2026-12-04 Termin: Ab dem 2. Februar
  2027 ist YNAB nicht mehr nutzbar (Fahrplan, Etappe 4).
- **Eine neue Budget-Methode.** "Nur verteilen, was da ist", Zu verteilen und der Vortrag
  bleiben. BB verbessert YNABs Modell und ersetzt es nicht durch ein anderes.
- **Automatik am Monatsersten.** Ein Knopf, kein Zeitplan. Roman bestätigt.
- **Berechnete Empfehlung, woher Geld kommen kann.** Die Entscheidung "da brauche ich es
  nicht" bleibt Romans Gefühl. BB macht sie leichter (Entwurf, Leihen), trifft sie nicht.
- ~~**Kategorie-Verwaltung** im Budget-Schritt.~~ Seit 2026-11-07 Ziel (Etappe 2, ADR 0086).
  Gelöscht wird nie, nur deaktiviert.
- **Open Source, allgemeiner Bankimport.** Erst mal für Roman. FinTS für Romans eigene Konten ist seit
  2026-11-20 Ziel (banking-import-r28hx), mit eigener Produktnummer, die nicht im Repo steht.
- **Backlog-Flut.** Verfeinert wird nur die nächste Etappe des Fahrplans.
- **Prognosen, Cashflow-Vorschau.** Eine erwartete Einnahme ist eine Ankündigung für den laufenden Monat,
  kein Forecast-Modul. Geplante oder wiederkehrende Buchungen in der Zukunft gibt es auch nicht (Roman, 2027-01-01): Echte
  Buchungen kommen über den Abruf.
- **Lena-Sicht** im Budget als eigenes Feature.
- ~~**Depot-Vermögenssicht** (ING-Depot, Consors): Vermögen, kein Budget-Geld. Kommt als
  eigene Sicht, wenn sie gebraucht wird.~~ Seit 2026-12-18 Ziel (ADR 0117, `ledger-d3p7v`): Depots als
  Wertpapierkonten im Kassenbuch, das ING-Direkt-Depot zuerst, ohne Junior-Depots, Consors erst nach einer Sonde.
- ~~**ING-Bankadapter:** ING-Buchungen kommen weiter über den YNAB-Spiegel.~~ Seit 2026-11-20 Ziel:
  Girokonto und Extra-Konto per FinTS (banking-import-r28hx), zuerst der Spike banking-import-y7m4r.
- **Amazon-Auslesen, lokale LLMs, Finanz-Vorschläge** bleiben geparkt.
- **Reports** nur, wenn real vermisst, dann als Sichten auf die eigene Historie.
- **Multi-User, Konfliktmodell.** Lena braucht keine eigene Identität, ein Filter auf das,
  was ihr zugewiesen ist, reicht. Mobiles Budgetieren ist kein Non-Goal mehr: Verschieben
  und Ansehen am Handy gehören zum Budget.
  Seit 2026-12-14 sind **Nutzer** eine Richtung ohne Termin (Roman): Lena soll Rückfragen selbst beantworten und
  Übersicht und Budget sehen können, auch für den Fall, dass Roman ausfällt. Es ist Komfort und wächst Stück für
  Stück, nichts davon wird vor den Steckbriefen gebaut. Heute nutzt nur Roman die App. Gedachte Reihenfolge:
  1. Zugang: Tailscale auf Lenas Handy, BB auf dem Startbildschirm. Kein Code.
  2. Nachricht bei einer Rückfrage (`ledger-fkbqw`, über Web-Push). Geht ohne
     Identität, solange es genau eine Gefragte gibt.
  3. „Wer bin ich“ in den Einstellungen, ohne Login: Aktionen tragen einen Urheber, „fragen“ bekommt einen
     Empfänger zur Auswahl und löst „Lena fragen“ ab. Heute hält das Kassenbuch nur „ein Mensch in BB“ fest
     (`UserInBb`). Alte Ereignisse lassen sich Roman zuschreiben, solange bis dahin nur er gehandelt hat.
  4. Eigene Bankverbindung je Nutzer: Der Comdirect-Abruf hängt an Romans TAN-Verfahren, Lena hat eigene Zugänge
     zu den gemeinsamen Konten. Der größte Schritt mit dem geringsten Druck.
  Ein Konfliktmodell und Rollen bleiben Nicht-Ziel: Beide sehen und dürfen dasselbe.
- **Companion-Funktionen wegwerfen.** Import, Regeln, Dedup, Push, Quick Add bleiben.
- **Regeln** (2027-01-01): BB legt keine Regel an, ändert und löscht keine ohne Romans Ja. Kein LLM, keine lernende Automatik, keine
  verschachtelten Bedingungen mit Und/Oder, keine eigene Statistikseite.
- **Steckbriefe** (2026-12-14): kein Vergleichsportal und keine Tarifempfehlung, keine automatische Kündigung, keine
  zweite Pflege von Kosten und Rhythmus neben dem Target, keine Erkennung wiederkehrender Abbuchungen.
- **Sparrate** (2027-01-02): keine Rentenplanung und keine Rentenlücke, vorerst kein hinterlegtes Ziel und keine Ampel, keine Kachel auf der
  Übersicht, kein Urteil über einen einzelnen Monat, keine selbst benannten Verwendungen.

### Die Scope-Formel (erweitert 2026-10-25)
**In-Scope = eine Fähigkeit, die bis Dezember 2026 in YNAB lag, in BB führen (nachgezogen wird YNAB seit ADR 0119 nicht mehr). Oder eine Fähigkeit, die YNAB nicht hat und die das Kassenbuch
oder das Budget braucht, weil Roman sie heute im Kopf, von Hand oder in Excel löst.**
Non-Goal = eine Fähigkeit nachbauen, für die es weder einen YNAB-Ablöse-Grund noch einen
gelebten Behelf gibt.

## Ubiquitous language (seed)
Der Companion-Kern (Sync, SyncSession, BankTransaction, SyncTransaction, Rule,
DuplicateStatus, YnabImportStatus, ImportId, Order-ID-Matching, Quick Add) und die
Kassenbuch-Begriffe gelten unverändert; verbindliche Definitionen in den BC-READMEs.

**Kassenbuch** (`ledger`):
- **Kassenbuch**: BBs dauerhaftes Buch aller Buchungen über alle Konten.
- **Konto**: ein Ort, an dem Geld liegt (Bankkonto, Bar, Wertpapierkonto mit Budget-Geld).
- **Buchung**: ein Eintrag mit Datum, Betrag, Konto, Payee, Memo, Kategorie, ggf. Splits;
  trägt Herkunft und Historie.
- **Herkunft**, **Historie**, **Spiegel**, **Abweichung**, **Führung**, **Bewertung**,
  **Gesamtsicht**: wie im `ledger`-README.
- **Übertrag**: zwei Buchungen auf zwei Konten, die eine Bewegung sind. Keine
  Budget-Wirkung. Nicht zu verwechseln mit dem **Vortrag**.

**Budget** (`budgeting`, neu 2026-10-25):
- **Budget**: das Ganze, alle Kategorien mit ihren Beträgen über die Monate. YNAB nennt es
  inzwischen "Plan"; BB bleibt bei "Budget".
- **Kategorie**: der einzelne Topf (Essen, Strom, Haushaltshilfe). Dieselbe Kategorie, an
  der Buchungen hängen. Kein eigenes Wort "Budget" für einen Topf.
- **Kategoriegruppe**: Gruppierung von Kategorien zur Anzeige.
- **Zu verteilen**: Geld, das da ist, aber noch keiner Kategorie gehört (YNABs "Ready to
  Assign"). Darf bewusst negativ werden.
- **Zuweisen**: Geld aus "Zu verteilen" einer Kategorie für einen Monat geben.
- **Verschieben**: Geld von einer Kategorie auf eine andere legen.
- **Verfügbar**: was in einer Kategorie im Monat übrig ist (Vortrag + Zugewiesen +
  Aktivität).
- **Vortrag**: Verfügbares, das am Monatsende in der Kategorie bleibt und im Folgemonat
  weiterzählt.
- **Target**: Romans Vorgabe pro Kategorie. Arten heute: *pro Woche ein Betrag*, *jeden
  Monat ein fester Betrag*, *bis zu einem Datum ansparen*, *auffüllen bis* (ungenutzt).
  Gewünscht: *mit Deckel*.
- **Targets anwenden**: alle Kategorien mit einem Knopf auf das bringen, was ihre Targets
  verlangen (YNABs "Underfunded" ohne Auswählen).
- **Budget-Bewegung**: eine Zuweisung, Verschiebung oder Target-Anwendung mit Zeitpunkt
  und Herkunft. Die **Budget-Historie** ist ihre Folge.
- **Erwartete Einnahme**: eine Ankündigung für jeden Monat ("Kindergeld, Betrag, kommt bis zum 20."), die ein davon gedecktes
  Minus in Zu verteilen gelb statt rot macht und mit der echten Buchung eingelöst wird. Keine Buchung, Zu verteilen ändert sich nicht.
  Angelegt aus einer früheren Buchung, beliebig viele. Erwartet wird nur, was sicher noch im laufenden Monat kommt und für ihn gedacht
  ist, etwa das Kindergeld. Nie das Gehalt, nie eine Erstattung ohne Termin.
- **Zählt ab**: der Monat, in dem eine Einnahme im Budget zählt, wenn er vom Buchungsdatum abweicht (Gehalt). Buchungsdatum und
  Kontostand bleiben.
- **Auslage**: eine Ausgabe, die jemand erstattet (Reisekosten). **Offen**, bis die Erstattung da ist. Ein Merker an der Buchung,
  ohne Wirkung auf Zu verteilen und Budgetstatus.
- **Leihe**: Geld, das aus einer Kategorie genommen wurde und zurück soll. Bleibt offen,
  bis es zurückgezahlt ist.
- **Entwurf**: eine Reihe von Verschiebungen, die noch nicht gilt; zeigt die Summe und
  wird übernommen oder verworfen.
- **Kategorie deaktivieren**: eine Kategorie aus Auswahl und Anzeige nehmen, ohne ihre
  Historie zu verlieren (YNABs „Hide“). Löschen gibt es nicht.

**Produkt** (neu 2026-11-07, ADR 0086):
- **Übersicht**: der Einstieg. Wo stehe ich, was steht an, worauf konzentriere ich mich.
- **Erfassen**: eine Buchung in BB anlegen, für jedes Konto, mit wenigen Klicks und kluger
  Vorbelegung. Quick Add ist kein eigener Ort mehr, das Quick-Add-Konto bleibt die
  Vorbelegung für bar.
- **Durchgehen**: neue Buchungen nach dem Import eine nach der anderen prüfen und bestätigen.
- **Bedeutungsschicht**: was eine Farbe oder ein Muster in BB heißt, überall gleich.
- **Fahrplan / Etappe**: die geordnete Folge der nächsten großen Schritte; nur die nächste
  Etappe wird verfeinert.

**Steckbriefe** (`factsheets`, neu 2026-12-14, ADR 0116):
- **Steckbrief**: die Beschreibung eines Vertrags oder Finanzdings an einer Kategorie (Anbieter, Vertragsnummer,
  Laufzeit, Kündigungsfrist, Portal). Eine Kategorie kann mehrere tragen, der Normalfall ist einer.
- **Art**: Versicherung, Abo, sonstiger Vertrag oder frei (im Grenzfall nur eine Notiz, warum es den Topf gibt).
- **Zustand** eines Steckbriefs: läuft, gekündigt, beendet. Ein beendeter bleibt erhalten.
- **Frühester Kündigungstermin**: berechnet aus Laufzeit und Kündigungsfrist.
- **Kategorien ohne Steckbrief**: der Eingangskorb.
- **Person**: jemand, auf den ein Vertrag läuft (Roman, Lena, ein Kind). Eine kleine Liste in den Einstellungen.
  Nicht dasselbe wie der Nutzer: Die Kinder sind Personen, öffnen BB aber nie.
- **Nutzer** (Richtung, nicht gebaut): jemand, der in BB handelt und auf seinem Gerät wählt, wer er ist. Kommen
  Nutzer dazu, wird eine Person zusätzlich Nutzer, das ist eine Verknüpfung und kein Umbau.
- **Vertrag**: immer die Fachseite (der Handyvertrag). Für Absprachen zwischen Diensten heißt es „Schnittstelle“, im
  Code ist „Vertrag“ für JSON-Verträge belegt.

**Regeln** (`categorization`, neu 2027-01-01, noch nicht gebaut):
- **Vorrang**: welche von zwei Regeln gewinnt, wenn beide auf dieselbe Buchung passen und verschiedene Kategorien vergeben. Gilt für genau
  dieses Paar und ersetzt die **Priority**.
- **Betragsbedingung**: der genaue Betrag, den eine Buchung zusätzlich zum Muster haben muss.
- **Stille Regel**: eine Regel ohne aktuelle Treffer. Sie bleibt, gedämpft, mit dem Datum des letzten Treffers.
- **Regeln prüfen**: die gerechnete Antwort auf „Passen meine Regeln noch?“ mit den Gruppen „Neue Regel?“, „Anpassen?“ und „Löschen?“.

**Sparrate** (`budgeting`, neu 2027-01-02, noch nicht gebaut):
- **Verwendung**: wofür das Geld einer Kategorie da ist. Drei Werte: **Vermögensaufbau** (gehört uns danach noch), **gebunden** (ließe sich in
  drei Monaten nicht einfach abstellen), **frei** (der Rest). Nicht dasselbe wie die Kategoriegruppe.
- **Davon Vermögen**: der Teil einer gebundenen oder freien Kategorie, der Vermögen aufbaut, als Betrag im Monat.
- **Gespart**: Vermögen aufgebaut plus auf den Konten geblieben (das Netto aus „Einnahmen und Ausgaben“).
- **Sparrate**: Gespart geteilt durch die Einnahmen desselben Zeitraums. Nicht die monatliche Rate in einen Sparplan oder Bausparvertrag.

## Open questions
- **Sparrate, Verkäufe:** Was zählt, wenn Geld aus einem Depot außerhalb des Budgets zurückkommt? Der Report „Einnahmen und Ausgaben“ zählt es
  nicht als Einnahme, die Ausgabe daraus aber schon. (open since 2027-01-02)
- **Sparrate, Einmaliges:** Ein Verkaufserlös, der als Gutschrift auf einer Kategorie steht (Auto), und ein Sparplan für die Kinder: gespart
  oder nicht? (open since 2027-01-02)
- **Sparrate, Jahr davor:** „Davon Vermögen“ ändert sich jedes Jahr. Gilt für das Vorjahr der alte Wert, und merkt BB sich dafür, ab wann ein
  Wert gilt? Ebenso für die Beträge außerhalb von BB. (open since 2027-01-02)
- ~~**Regeln prüfen, Ort:** eigene Seite wie „Targets prüfen“ oder ein Bereich oben auf der Seite „Regeln“?~~ Gelöst 2027-01-02
  (`categorization-xy7vk`): eigene Seite, erreichbar über eine Zeile über der Liste.
- ~~**Regeln prüfen, Gedächtnis:** „Targets prüfen“ merkt sich nichts (ADR 0082). Soll ein abgelehnter Vorschlag für eine neue Regel
  wegbleiben?~~ Gelöst 2027-01-02 (`categorization-xy7vk`): ja, bis sich am Grund etwas ändert.
- ~~**Erwartete Einnahme:** Wo wird sie gepflegt, und was zeigt der Block Zu verteilen im Kopf der Budget-Seite?~~ Gelöst 2027-01-01
  (ADR 0127): angelegt aus einer Buchung, Liste in den Einstellungen, der Block wird gelb und nennt die Summe.
- **„Zählt ab“ im Report:** Zählt das Gehalt in „Einnahmen und Ausgaben“ im Monat des Buchungsdatums oder in dem, ab dem es im Budget
  zählt? (open since 2027-01-01)
- **Offene Auslagen:** Reicht eine Kategorie „Auslagen“ mit festem Puffer, auf die auch die Erstattung gebucht wird, oder braucht es den
  Merker an der Buchung? Und wie wird eine Erstattung zugeordnet, die mehrere Auslagen deckt? (open since 2027-01-01)
- **Steckbriefe im Fahrplan:** vor, neben oder nach Etappe 4 (Termin 2. Februar 2027)? YNAB ist seit 2026-12-14
  abgekoppelt, es wird noch nachgezogen. (open since 2026-12-14)
- **Steckbriefe, erste Angaben:** von Hand, zusammengesucht oder mit agentischer Hilfe? Klärt sich beim Benutzen.
  (open since 2026-12-14)
- **Steckbriefe, Arten:** unterscheiden sie sich in ihren Feldern oder dienen sie am Anfang nur zum Filtern?
  Vermutung: Versicherung und Abo teilen fast alle Felder. (open since 2026-12-14)
- **Steckbriefe, tote Kategorien** (0,00 € ohne Target): als beendete Steckbriefe übernehmen oder ignorieren?
  (open since 2026-12-14)
- **Steckbriefe, gebündelte Leistungen:** Was Roman nutzt, mit wem er den Vertrag hat und was abgebucht wird, sind
  drei Dinge. Reicht eine Notiz am Steckbrief? (open since 2026-12-14)
- **Steckbriefe, Kosten im Sammeltopf:** Das Target kennt einen Betrag je Kategorie. Bei mehreren Steckbriefen zeigt
  die erste Version ihn als gemeinsamen Betrag. Eigener Betrag je Steckbrief oder Kategorie teilen?
  (open since 2026-12-14)
- **Steckbriefe und Lena:** nutzt sie die Übersicht mit? Viele Policen laufen auf sie. Befund 2026-12-14: Sie nutzt
  BB heute gar nicht, der erste Schritt ist der Zugang (Non-goals, „Nutzer“ Schritt 1). (open since 2026-12-14)
- ~~**Nutzer und Person:** eine gemeinsame Liste oder zwei?~~ Zwei Listen (2026-12-22).
- **Bankverbindung ohne Roman:** zweiter Zugang je Nutzer, oder FinTS für Comdirect? Ob FinTS dort ohne
  regelmäßige TAN auskommt, ist ungeprüft. (open since 2026-12-14)
- ~~**Kursquelle für den Geldmarkt-ETF:** vertagt (ADR 0016, Research-Spike `ledger-c7j8e`),
  durch ADR 0063 weiter nach hinten gerückt. (open since 2026-09-06)~~ Gelöst 2026-12-18 (ADR 0117 Punkt 6): Kurse nur
  aus dem ING-Abruf (HKWPD), keine externe Kursquelle.
- **Consors-Depot:** BB holt den Bestand per FinTS (`banking-import-nqgt0`, 2026-12-31). Verlangt die Consorsbank eine TAN, gibt Roman sie in den
  Einstellungen ein, bis dahin fragt BB sie nicht. Offen ist, wie lange ein Login nach der ersten TAN ohne weitere geht, also ob der Abruf im
  Hintergrund läuft oder von Hand. (open since 2026-12-18)
- **Wann ist v2 "bewährt"?** Abbruchkriterium aus `docs/idea-ynab-replacement.md`
  (unerklärte Abweichung an 3 Tagen in Folge → Stop) als Vorschlag. (open since 2026-09-06)
- **ING-Adapter:** eigener Adapter in `banking-import` oder Comdirect-Muster
  generalisieren? (verschoben) (open since 2026-09-06)
- **Zugriff der Frau** auf das Kassenbuch: über die bestehende App, keine eigene
  Identität. Bleibt so, bis es stört. (open since 2026-09-06)
- ~~**Liefert die YNAB-API die Targets lesbar** und erlaubt sie, den zugewiesenen Betrag
  pro Kategorie und Monat zu setzen?~~ Gelöst (Spike `budgeting-r4tkq`, 2026-10-25): ja,
  inklusive Fehlbetrag pro Kategorie (`goal_under_funded`); Bericht
  `research/ynab-api-targets-zuweisung-2026-10-25.md`.
- **Wer führt die Targets?** Für die Spiegel-Phase beantwortet (ADR 0072): YNAB führt, BB bearbeitet und zieht nach, die Pause liegt in BB (ADR 0073). Offen ist nur, wie der Wechsel zu BB als führendem System aussieht.
  (open since 2026-10-25)
- **Woher kennt BB Verfügbar und Zu verteilen?** Selbst rechnen aus Kassenbuch und
  Budget-Bewegungen, oder von YNAB übernehmen und abgleichen? Eng verbunden mit
  "unerklärter Widerspruch" als Scheiter-Kriterium. (open since 2026-10-25)
- ~~**Löst BB das "Auffüllen bis"-Problem** über den Monatswechsel (vorgemerkte Umsätze,
  Buchungsdatum)?~~ Nein (Roman, 2026-12-23): zu komplex. Kategorien wie Lebensmittel bekommen jeden Monat einen festen
  Betrag („Zurücklegen“), dafür gibt es die verschiedenen Target-Arten.
- **Gibt es bei YNAB schon ein Target mit Deckel?** Ändert nichts am Wunsch, aber an der
  Frage, ob BB es beim Spiegeln der Targets schon vorfindet. (open since 2026-10-25)
- **Import im Kassenbuch:** läuft er automatisch, und in welchem Takt? Von Hand anstoßen
  muss immer gehen. (open since 2026-11-07)
- **Was zeigt die Übersicht** genau? Klärt die Skizze in Etappe 1. (open since 2026-11-07)
- **Logo und Icon:** die Roboter-Figur mit dem B (Entwurf mit Gemini) als Ausgangspunkt,
  Form und Farben offen. Gehört zu Etappe 3. (open since 2026-11-07)
