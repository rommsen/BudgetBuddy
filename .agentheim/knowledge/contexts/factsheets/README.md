# factsheets

## Purpose
Die **Steckbriefe**: an einem Ort sehen, welche Verträge und Finanzdinge es gibt, mit Anbieter, Vertragsnummer,
Laufzeit, Kündigungsfrist und dem Weg ins Portal. Der Kontext besitzt nur den Steckbrief. Kategorie und Target liest
er aus `budgeting`, Buchungen aus `ledger` (ADR 0116).

Stand 2026-12-16: Tabellen, Vertrag `FactsheetApi`, Terminregel und Lesemodell gebaut (factsheets-bzan0, „Keiner nötig“ mit factsheets-aa7y2). In der Produktion rufen die Seite Steckbriefe, der fünfte Ort „Steckbrief“ (factsheets-rxszj), und die Karte „Personen“ der Einstellungen (factsheets-pqk6h) den Vertrag auf. Seit factsheets-zpdet führen die Zeile im Kategorie-Detail des Budgets zum Steckbrief und das Detail eines Steckbriefs zur Kategorie im Budget und zu ihren Buchungen im Kassenbuch.

## Classification
supporting

Die Steckbriefe hängen am Budget und am Kassenbuch und kommen ohne sie nicht aus. Sie führen kein Geld.

## Actors
- **Roman**: legt Steckbriefe an, pflegt sie, schlägt Kündigungstermine und Portale nach.
- **Lena**: viele Policen laufen auf sie. Sie nutzt BB heute nicht (Stand 2026-12-14), der Zugang ist der erste
  Schritt (Vision, Non-goals, „Nutzer“).
- Später: ein Agent, der Steckbriefe vorschlägt (Roman bestätigt), und Bob mit Abfragen.

## Ubiquitous language
- **Steckbrief**: die Beschreibung eines Vertrags oder Finanzdings an einer Kategorie. Felder: Art, Zustand, Anbieter,
  Kunden- oder Vertragsnummer, „läuft bis“ (Datum), „verlängert sich um“ (Monate), Kündigungsfrist (Zahl und Einheit
  Tage, Wochen oder Monate), Portal-Link, Kündigungslink, Unterlagen-Link, Notiz, „läuft auf“. Der Unterlagen-Link
  (factsheets-kc3gf, `DocumentsUrl`) ist eine freie Adresse zu den Dokumenten des Vertrags, etwa die Ablage in Paperless;
  im Detail steht er am PC als Zeile „Unterlagen“, am Handy als dritter Knopf „Unterlagen“ neben „Portal“ und „Kündigen“.
  Angelegt und bearbeitet wird der Steckbrief im Formular
  der Seite Steckbriefe (factsheets-rxszj) über `saveFactsheet`: Alle Felder außer Art und Kategorie dürfen fehlen, bei
  den vertragsartigen Arten ist der Anbieter Pflicht, und Links gelten nur als absolute `http`- oder `https`-Adresse
  (`Server.Validation.validateFactsheet`). Die Sätze der Prüfung stehen in `Shared.Factsheets`, damit die Seite jeden an
  sein Feld stellt; das Formular prüft dieselben Regeln vorab und zeigt alle Fehler auf einmal, die Eingaben bleiben.
  Lehnt der Client oder der Server das Speichern ab, bekommt das erste Feld mit Meldung in der Folge des Formulars den
  Fokus, und seine Meldung kommt ins Bild (`Viewport.focusAndReveal`, factsheets-n5b2z). Meldungen ohne Feld (keine
  Antwort, gescheitertes Löschen) stehen beim Speichern-Knopf, außerhalb des rollenden Inhalts: am Handy als erste Zeile
  unter dem Kopf des Sheets, am PC über der Knopfleiste; ohne Antwort gelb, sonst rot. Im Feld „läuft bis“ bleibt eine ungültige Eingabe stehen, auch wenn das Formular neu gezeichnet wird, und der Hinweis
  „Datum als TT.MM.JJJJ“ steht nur einmal, im Datumsfeld selbst. Steht an der Gruppe eine andere Meldung (ein Jahr
  außerhalb 1900 bis 2999), ist das Feld trotzdem rot und verweist per `aria-describedby` auf sie (`DateField.Flagged`).
  Die Meldungen ohne Feld stehen in `ErrorDisplay.pinnedMessages`. Ein
  freier Steckbrief ohne Anbieter heißt wie seine Kategorie.
- **Person**: jemand, auf den ein Vertrag läuft (Roman, Lena, ein Kind), gewählt im Feld „läuft auf“ des Formulars der Seite
  Steckbriefe (factsheets-rxszj, Auswahl der Personen und „niemand“). Die Liste (Name, Reihenfolge) gehört dem Kontext
  `factsheets` (Tabelle `factsheet_persons`). Gepflegt wird sie in den Einstellungen, Karte „Personen“ (factsheets-pqk6h):
  je Person eine Zeile mit der Zahl ihrer Steckbriefe („1 Steckbrief“, „4 Steckbriefe“, ohne Steckbrief keine Zahl),
  darunter das Feld „Neue Person“ mit „Hinzufügen“. Umbenannt wird in der Zeile, Enter speichert, Esc bricht ab.
  Anlegen, umbenennen und löschen gehen über `FactsheetApi`, der Name hat dort 1 bis 80 Zeichen und ist eindeutig.
  Lehnt der Server einen Namen beim Anlegen oder Umbenennen ab, steht der Grund am Feld und die Eingabe bleibt. Das
  Löschen ist in der Karte gesperrt, solange Steckbriefe auf die Person zeigen; ein Tipp darauf zeigt gelb „<Name> steht
  an 3 Steckbriefen. Erst dort eine andere Person wählen, dann löschen.“ Auch der Server lehnt das Löschen dann ab, mit
  deren Zahl; ein abgelehntes Löschen steht rot unter der Liste, danach liest die Karte die Liste neu. Die Zahl je Person liest die Karte aus dem
  Lesemodell der Steckbriefe. Nicht dasselbe wie ein Nutzer: Die Kinder sind Personen, öffnen BB aber nie. Personen und Nutzer sind
  zwei getrennte Listen (ADR 0121), wer beides ist, steht in beiden.
- **Art**: Versicherung, Abo, sonstiger Vertrag oder frei. Die vertragsartigen tragen das Ganze. Der freie Steckbrief
  ist Beiwerk, im Grenzfall nur eine Notiz, warum es den Topf gibt.
- **Zustand**: läuft, gekündigt oder beendet. Jeder Steckbrief hat seinen eigenen. Ein beendeter bleibt erhalten
  (Anbieterwechsel: die Kategorie „Strom“ bleibt, der Vertrag dahinter wechselt).
- **Anker**: die Kategorie, an der ein Steckbrief hängt. Eine Kategorie kann mehrere tragen (Sammeltopf „AI“ mit
  mehreren Abos), der Normalfall ist einer.
- **Frühester Kündigungstermin**: berechnet, nicht eingegeben, von der reinen Terminregel `Shared.Factsheets.deadlineOf`
  mit dem Berliner Kalendertag als „heute“, aufgerufen vom Lesemodell. Die Zeile „Ergibt“ im Formular der Seite Steckbriefe (factsheets-rxszj) rechnet beim
  Tippen mit derselben Regel aus den Feldern (`deadlineFor`), beide zeigen denselben Termin. Die Seite zeigt ihn auf der
  Karte, unter „Nächste Termine“ und im Detail; ein Kündigungstag in den nächsten 30 Tagen steht gelb. Im Detail nennt
  er dazu „sonst verlängert bis“ mit dem Ende der nächsten Periode nach derselben Regel, vom gespeicherten „läuft bis“
  aus gerechnet über die Nummer der Periode (`Shared.Factsheets.nextPeriodEnd`: läuft bis 31.01., Verlängerung ein Monat,
  nach der Periode bis 28.02. der 31.03., factsheets-n5b2z).
  Bei läuft: Stichtag ist „läuft bis“ minus Frist (ohne Frist das Ende selbst); ist er verpasst, zählt die erste
  Periode „läuft bis“ plus n mal Verlängerung, deren Stichtag heute oder später liegt, immer vom gespeicherten Datum
  aus gerechnet. Der Stichtag heute zählt noch. Ohne Verlängerung „endet am“ oder „abgelaufen am“, ohne „läuft bis“
  mit Frist jederzeit kündbar zu heute plus Frist, ohne beides kein Termin. Bei gekündigt ist „läuft bis“ das Ende,
  bei beendet gibt es keinen Termin. Das gespeicherte „läuft bis“ ändert die Regel nie.
- **Kosten und Rhythmus**: kommen aus dem Target der Kategorie. Der Steckbrief pflegt sie nicht. Das Formular nennt sie
  für die gewählte Kategorie im Satz „Betrag und Rhythmus kommen aus dem Target der Kategorie“, auch für eine Kategorie
  ohne Steckbrief und eine mit „Keiner nötig“ (`targetSentence`, factsheets-n5b2z). „Kategorie ohne Target“ steht nur,
  wenn sie im laufenden Monat keines hat; ohne gewählte Kategorie fehlt der Satz.
- **Übersicht der Steckbriefe**: der fünfte Ort „Steckbrief“ (`#/steckbriefe`, ADR 0116, factsheets-rxszj). Karten mit
  Kachel, Anbieter, „Kategorie · Art“, Betrag und Rhythmus aus dem Target, Zustand und Termin, nach Art filterbar (Chips
  mit Zahl, ohne Chip mit 0) und sortiert nach Kategorie (Vorgabe, Gruppen in der Folge der Budget-Seite) oder nach
  nächster Kündigung (früheste zuerst, ohne Termin am Ende). Zwei oder mehr gezeigte Steckbriefe an einer Kategorie
  stehen als Sammeltopf mit dem Betrag einmal. Beendete stehen unten eingeklappt unter „Beendet (N)“. Ein Klick zeigt
  die Details im Panel (am Handy als Sheet), ein zweiter Klick oder Esc wählt ab; von dort „Bearbeiten“, Löschen fragt
  nach. Unter den Feldern stehen „Kategorie „<Name>“ im Budget ›“ (nur bei einer aktiven Kategorie, sie fehlt bei
  einer in BB deaktivierten, in YNAB gelöschten oder in BBs Liste fehlenden, factsheets-rrdhb) und „Buchungen der
  Kategorie ›“ (factsheets-zpdet, siehe **Sprünge zwischen Budget, Steckbriefen und Kassenbuch**).
- **Kategorien ohne Steckbrief**: der Eingangskorb, im Lesemodell die Kategorien der Seite Kategorien ohne die in BB
  deaktivierten, ohne die mit Steckbrief und ohne die als „Keiner nötig“ markierten. Die markierten stehen im Lesemodell
  in der eigenen Liste `NoFactsheetNeeded` (Id, Name, Gruppe, Target), damit die Seite sie zeigen und zurückholen kann.
  Auch jede Kategorie im Eingangskorb trägt das Target der Kategorie im laufenden Monat (`CategoryWithoutFactsheet.Target`,
  ohne Target leer, factsheets-n5b2z). Die Seite
  Steckbriefe zeigt den Korb im Panel (am Handy als Sheet über die Zeile „Kategorien ohne Steckbrief“) je Gruppe
  einklappbar mit „Keiner nötig“ und „+ Steckbrief“ (öffnet „Neuer Steckbrief“ mit vorbelegter Kategorie), darunter
  „Ausgeblendet (N)“ mit „Zurückholen“ (factsheets-rxszj). Eine Erkennung
  wiederkehrender Abbuchungen gibt es nicht.
- **Vertrag**: immer die Fachseite (der Handyvertrag). Für Absprachen zwischen Diensten heißt es „Schnittstelle“. Im
  Code ist „Vertrag“ für JSON-Verträge belegt.
- **Lesemodell der Steckbriefe**: `FactsheetApi.getFactsheetOverview` liefert alle Steckbriefe mit Name und Gruppe der Kategorie, dem Target der Kategorie im laufenden Monat (Betrag,
  Rhythmus, Monatswert über `monthlyValue`, ohne Target kein Betrag), dem Namen der Person, dem Kündigungstermin für
  heute, dazu die Kategorien ohne Steckbrief und die als „Keiner nötig“
  markierten, je mit dem Target der Kategorie (factsheets-n5b2z). Jeder Steckbrief
  trägt dort den Zustand seiner Kategorie (`AnchorState`: aktiv, in BB deaktiviert, in YNAB gelöscht, nicht in BBs
  Liste), und ohne Eintrag in BBs Liste fehlt der Name der Kategorie. In der Produktion lesen es die Seite Steckbriefe (factsheets-rxszj), die Karte
  „Personen“ der Einstellungen (factsheets-pqk6h, dort nur für die Zahl der Steckbriefe je Person) und die Wurzel der
  App bei jedem Betreten der Budget-Seite für die Zeile im Kategorie-Detail (factsheets-zpdet).
- **Keiner nötig**: die Markierung einer Kategorie, die nie einen Steckbrief braucht (Essen, Friseur), als Zustand in
  der Tabelle `factsheet_not_needed` mit Kategorie-Id und Zeitpunkt der Markierung. Gesetzt wird sie mit „Keiner nötig“
  im Eingangskorb der Seite Steckbriefe, zurückgenommen mit „Zurückholen“ (factsheets-rxszj).
  Markieren über `markNoFactsheetNeeded` geht nur an einer Kategorie, an die ein Steckbrief dürfte, und lehnt
  unbekannte und nicht anheftbare Kategorien mit konkreter Meldung ab (`Server.Validation.validateNoFactsheetNeeded`).
  Zweimal markieren und `unmarkNoFactsheetNeeded` an einer nicht markierten Kategorie enden ohne Fehler. Wird an einer
  markierten Kategorie ein Steckbrief gespeichert, entfällt die Markierung im selben Schreibvorgang.
- **Zeile im Kategorie-Detail**: im Budget zwischen Kopf und Tabs des Kategorie-Details (Panel am PC, Sheet am Handy,
  factsheets-zpdet), kein eigener Tab. Gezählt werden die nicht beendeten Steckbriefe der Kategorie. Einer: Ausweis-Symbol,
  Anbieter (ein freier ohne Anbieter heißt wie die Kategorie), rechts der kurze Termin (`shortDeadline`: „kündigen bis
  31.12.“, in den nächsten 30 Tagen gelb, „jederzeit kündbar“, „endet 31.01.“, „abgelaufen“, ohne Termin nichts; das
  Jahr nur außerhalb des laufenden Kalenderjahrs) und „›“, führt zum Steckbrief. Mehrere: „N Steckbriefe: A, B ›“, führt
  zur Übersicht nach Kategorie ohne Filter, die zum Sammeltopf rollt und ihn kurz hervorhebt. Keiner, auch nur beendete:
  „+ Steckbrief anlegen“, öffnet „Neuer Steckbrief“ mit vorbelegter Kategorie. Ohne Zeile: „Keiner nötig“, eine
  Kategorie, an die kein Steckbrief darf, ein gescheitertes Lesen und eine in BB deaktivierte Kategorie ohne Steckbrief
  (das Lesemodell führt sie nicht, sein Eingangskorb nennt nur aktive Kategorien). Solange das Lesemodell lädt, hält ein Platzhalter
  ihren Platz. Rein gerechnet in `inspectorRowOf` und `inspectorRow` (`Components.Factsheets.Types`).
- **Sprünge zwischen Budget, Steckbriefen und Kassenbuch**: die Zeile im Kategorie-Detail führt zu den Steckbriefen, das
  Detail eines Steckbriefs ins Budget (laufender Monat, Kategorie-Detail im Tab Geld, `EntryAction` `OpenFromFactsheet`)
  und ins Kassenbuch (factsheets-zpdet). Jeder Sprung legt einen Eintrag im Browser-Verlauf an und kommt auf einen
  Stapel (`State.Linking`); über dem Kopf der Zielseite steht dann „‹ Budget“ oder „‹ Steckbriefe“
  (`PageHeader.backButtonNamed`). Der Knopf führt auf die Seite, die er nennt, auch nach einem Umweg (factsheets-rrdhb): liegt
  sie im Verlauf direkt davor, mit einem Schritt zurück, nach Umwegen („Regeln“ im Kassenbuch, „Kategorien verwalten“) mit einem neuen
  Eintrag. Dafür führt die App die Seiten vor und hinter dem aktuellen Eintrag mit (`HistoryTrail`, `trailAfter`); ist die
  Stelle nach Browser-Zurück oder Vorwärts nicht eindeutig, nimmt der Knopf den neuen Eintrag. Zurück-Geste und
  Browser-Zurück gehen einen Schritt im Verlauf; unter 1024 px schließt die Zurück-Geste zuerst ein offenes Sheet (design-system-b4k7r). Wer so oder mit dem Knopf vom Ziel an den Ausgangspunkt kommt, nimmt
  den Sprung vom Stapel; der Ausgangspunkt steht wieder da (im Budget Monat, Kategorie und Tab, auf der Seite Steckbriefe
  gewählter Steckbrief, Sortierung und Filter nach Art). Ein Tipp in der Navigation (Orte, Konten der Seitenleiste, Marke,
  Zahnrad) leert den Stapel. Trifft ein Sprung aus dem Budget auf der Seite Steckbriefe
  ein geändertes Formular, fragt BB erst (**Eingaben verwerfen?**); läuft dort Speichern oder Löschen, wartet der Sprung auf
  die Antwort und öffnet sein Ziel nur, wenn sie gelingt (factsheets-grmc9).
- **Eingaben verwerfen?**: die Rückfrage, bevor BB ein geändertes Formular eines Steckbriefs ersetzt oder schließt
  (factsheets-grmc9): andere Karte, „+ Steckbrief“ (Kopf und Eingangskorb), Sprung aus dem Budget (ein Steckbrief,
  Sammeltopf, „+ Steckbrief anlegen“), „Abbrechen“, ✕, Esc und Wischen. Geändert heißt: ein Feld weicht vom Stand beim
  Öffnen ab (neu leer mit vorbelegter Kategorie, bearbeiten der gespeicherte Steckbrief); zurückgetippte Werte zählen
  nicht. Text „Was du geändert hast, ist danach weg.“, Knöpfe „Abbrechen“ und „Verwerfen“, am PC als Dialog
  (`Modal.confirmDanger`), am Handy im Sheet am Ende des Formulars wie „Steckbrief löschen?“ (`BottomSheet.confirmDanger`); nach „Abbrechen“, ✕, Esc oder Wischen steht der Fokus nach „Abbrechen“ in der Rückfrage wieder auf „Abbrechen“ im Kopf des Sheets. „Verwerfen“ führt genau
  den angefragten Weg aus, „Abbrechen“ und Esc lassen das Formular mit allen Eingaben stehen; „Speichern“ und „Löschen“
  ersetzen eine offene Rückfrage. Ohne Änderung fragt BB nie, ein Seitenwechsel ohne Sprungziel lässt das Formular stehen.
  Solange Speichern oder Löschen läuft, sind alle Felder nur lesend, Karte, „+ Steckbrief“ und Schließen tun nichts und
  „Abbrechen“ im Kopf des Sheets ist gedämpft (`BottomSheet.headActionLocked`), beim Löschen auch „Speichern“. Jede Antwort gehört zu ihrem Formular:
  ihr Fehler steht dort, und hat sie etwas geschrieben oder ist der Ausgang offen, liest die Seite neu. Ein geändertes
  Formular und ein laufendes Speichern oder Löschen zählen beim Neuladen der App als Eingabe (`State.isInputActive`,
  ADR 0057 Punkt 3).

## Aggregates
- **Steckbrief**: gehört zu genau einer Kategorie und hat genau eine Art und einen Zustand. Zustand und kein Ereignis
  (ADR 0083): eine Zeile in der Tabelle `factsheets` mit Anlage- und Änderungszeitpunkt. Anlegen, als Ganzes
  bearbeiten (kein Feld-Patch) und löschen gehen über `saveFactsheet` und `deleteFactsheet`, aufgerufen von der Seite Steckbriefe (factsheets-rxszj),
  und zwar nur an eine Kategorie aus BBs Kategorienliste mit Art `Normal`, die in YNAB nicht gelöscht ist. Eine Kategorie aus BBs Liste, an die kein Steckbrief darf,
  lehnt der Server mit `FactsheetCategoryNotAnchorableText` ab, nur eine unbekannte mit `FactsheetCategoryUnknownText`,
  wie bei „Keiner nötig“ (factsheets-n5b2z); beide stehen am Feld Kategorie. Das Ende
  eines Vertrags ist der Zustand beendet. Eine abgelehnte Eingabe meldet alle Gründe auf einmal und speichert nichts;
  die Seite stellt jeden Grund an sein Feld. `factsheets` schreibt in keine Tabelle von `budgeting` oder `ledger`
  und hängt nichts an `events`.
  Die Id eines neuen Steckbriefs vergibt die Seite beim Öffnen des Formulars (`FactsheetSaveTarget.NewFactsheet`,
  factsheets-grmc9), jedes Speichern dieses Formulars schickt sie mit; gibt es sie schon, ersetzt der Server den
  Steckbrief mit den geschickten Werten und antwortet mit derselben Id, der Anlagezeitpunkt bleibt. So legt ein zweites
  Speichern nach einer verlorenen Antwort keinen zweiten Steckbrief an. Bearbeiten (`ExistingFactsheet`) eines Steckbriefs,
  den es nicht mehr gibt, lehnt der Server ab, statt ihn neu anzulegen; eine leere Id lehnt die Grenze ab
  (`FactsheetIdEmptyText`).
- **Markierung Keiner nötig**: eine Zeile je Kategorie in `factsheet_not_needed`, Zustand und kein Ereignis
  (ADR 0083), geschrieben über `markNoFactsheetNeeded`, `unmarkNoFactsheetNeeded` und `saveFactsheet`, aufgerufen von „Keiner nötig“, „Zurückholen“ und
  dem Formular der Seite Steckbriefe (factsheets-rxszj). Auch diese Wege schreiben in keine Tabelle von `budgeting` oder
  `ledger` und hängen nichts an `events`.

## Key events
Keine. Ein Steckbrief bewegt kein Geld (ADR 0083).

## Key commands
Im Vertrag `FactsheetApi` (factsheets-bzan0 und factsheets-aa7y2): `addPerson`, `renamePerson`, `removePerson`, aufgerufen von der Karte „Personen“ der Einstellungen (factsheets-pqk6h). `saveFactsheet` (anlegen unter der Id aus dem Client, `NewFactsheet`, oder als Ganzes bearbeiten, `ExistingFactsheet`, factsheets-grmc9), `deleteFactsheet`, `markNoFactsheetNeeded` und `unmarkNoFactsheetNeeded`, aufgerufen von der Seite Steckbriefe (factsheets-rxszj).

## Relationships with other contexts
- **Liest `budgeting`**: Kategorienliste und Target (Betrag, Rhythmus). Schreibt dort nichts. Die Zeile zum Steckbrief im
  Kategorie-Detail des Budgets rechnet die Wurzel der App aus dem Lesemodell und reicht sie fertig hinein; das Budget
  kennt die Steckbriefe nicht (factsheets-zpdet).
- **Liest `ledger`**: Sprung von der Kategorie zu den Buchungen: „Buchungen der Kategorie ›“ öffnet das Kassenbuch in
  „Alle im Budget“ mit dem Filter auf genau diese Kategorie, ohne Zeitraum (factsheets-zpdet). Schreibt dort nichts.
- **`design-system`**: Jede UI-Task hängt am Styleguide-Gate (`design-system-001`). Die Karte mit Logo gibt es im
  Design System noch nicht.
- Details in `context-map.md`.

## Nicht-Ziele
- Kein Vergleichsportal, keine Tarifempfehlung.
- Keine automatische Kündigung.
- Keine zweite Pflege von Kosten und Rhythmus neben dem Target.

## Danach, in dieser Reihenfolge gedacht
1. Erinnerung vor Fristende per Web-Push (Kanal aus ADR 0124) (Check24 leistet das heute).
2. Schreibweg für Agenten: ein Agent schlägt Steckbriefe vor, Roman bestätigt.
3. Abfrage durch Bob („Welche Autoversicherung habe ich?“). Das wäre der erste Leseweg unter `/bot/` und braucht eine
   eigene Entscheidung neben ADR 0068.
4. Dokumente aus Paperless-ngx am Steckbrief (Dokumenttyp „Vertrag“, Korrespondenten).
5. Daten aus Screenshots und Dokumenten auslesen lassen.
6. Dinge ohne Kategorie: Depots, Hauskredit. Dafür muss der Anker auch fehlen dürfen.

## Security-Hinweis
Das Repo ist öffentlich. Kunden- und Vertragsnummern, Anbieter und Portal-Links aus echten Steckbriefen gehören weder
in Code noch in Tests, Fixtures, Doku oder Commits.

## Open questions
- Wie kommen die Angaben am Anfang hinein: von Hand, zusammengesucht oder mit agentischer Hilfe? Klärt sich beim
  Benutzen. (open since 2026-12-14)
- Unterscheiden sich die Arten in ihren Feldern, oder dienen sie am Anfang nur zum Filtern? Vermutung: Versicherung
  und Abo teilen fast alle Felder. (open since 2026-12-14)
- Tote Kategorien (0,00 € ohne Target, etwa abgelaufene Streaming-Abos): als beendete Steckbriefe übernehmen oder
  ignorieren? (open since 2026-12-14)
- Gebündelte Leistungen (ein Streaming-Dienst läuft über das Paket eines anderen Anbieters): Was Roman nutzt, mit wem
  er den Vertrag hat und was abgebucht wird, sind drei Dinge. Reicht eine Notiz am Steckbrief? (open since 2026-12-14)
- Sammeltopf mit mehreren Steckbriefen: Das Target kennt nur einen Betrag für die Kategorie. Die erste Version zeigt
  ihn als gemeinsamen Betrag. Braucht der einzelne Steckbrief einen eigenen Betrag (weicht das Nicht-Ziel auf), oder
  teilt man dann die Kategorie? (open since 2026-12-14)
- Nutzt Lena die Übersicht mit? Befund 2026-12-14: Sie nutzt BB heute gar nicht. (open since 2026-12-14)
- Steckbriefe einer deaktivierten, in YNAB gelöschten oder nicht mehr gelisteten Kategorie bleiben lesbar und tragen im Lesemodell den Zustand der Kategorie (`AnchorState`). Die Seite Steckbriefe (factsheets-rxszj) zeigt sie ohne eigenes Merkmal wie alle anderen; fehlt die Kategorie in BBs Liste, steht „Kategorie fehlt“. Ob die Seite den Zustand der Kategorie zeigen soll, ist offen.
