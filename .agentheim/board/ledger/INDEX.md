# ledger — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `modeling` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 2
- **Todo:** 0
- **Doing:** 0
- **Done:** 240
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (current-month entries live; older months archived verbatim under `done-archive/` — kept for prior-art search, ADR-0039 convention)
<!-- done-list:start -->
- **ledger-s7chc** — "Kassenbuch: „Regeln“ im Kopf sieht aus wie die Knöpfe daneben (am PC mit Rand wie „Abrufen“, am Handy derselbe Symbolknopf)" (feature) — `done/ledger-s7chc-regeln-knopf-wie-die-nachbarn.md`
- **ledger-v8ejy** — "Kassenbuch, Sammelaktionen, „Neue Buchung“ und Entscheidungen im Durchgehen: Ein Abbruch ist gelb und „unklar“, danach liest BB neu" (bug) — `done/ledger-v8ejy-abbruch-gelb-sammelaktionen-und-durchgehen.md`
- **ledger-nhaa2** — "Kassenbuch: sechs kleine Änderungen aus der Prüfliste (Historie der Bewertung, Panel am Depot, doppelte Buchung, Durchgehen, Herkunft, „Neu laden“)" (feature) — `done/ledger-nhaa2-kleine-antworten-pruefliste.md`
- **ledger-y73w7** — "Kassenbuch, einzelne Buchung: Eine Ablehnung ist überall rot, ein Abbruch gelb und „unklar“, danach liest BB die Buchung neu" (bug) — `done/ledger-y73w7-ablehnung-rot-abbruch-gelb.md`
- **ledger-t5qsd** — "Betrag oder Payee öffnen verwirft ein offenes Memo ohne Meldung" (bug) — `done/ledger-t5qsd-payee-oder-betrag-oeffnen-verwirft-memo.md`
- **ledger-k479r** — "Zahlen, Ziele und Schlangen bleiben nach einer Änderung alt" (bug) — `done/ledger-k479r-anzeige-bleibt-nach-aenderung-alt.md`
- **ledger-qbt3r** — "Angefangene Eingaben gehen ohne Meldung verloren" (bug) — `done/ledger-qbt3r-angefangene-eingaben-gehen-verloren.md`
- **ledger-w2gaw** — "Rückfrage und Prüfstand an einer Gegenbuchung, die BB ersetzt oder neu anlegt" (bug) — `done/ledger-w2gaw-rueckfrage-an-ersetzter-gegenbuchung.md`
- **ledger-q8a02** — "Zahl „zu prüfen“ in der Seitenleiste und „n durchgehen“ im Kopf bleiben nach dem Prüfen stehen" (bug) — `done/ledger-q8a02-zahl-zu-pruefen-bleibt-stehen.md`
- **ledger-k5g7c** — "Speichern einer Aufteilung überschreibt das eigene Memo der Gegenbuchung" (bug) — `done/ledger-k5g7c-memo-der-gegenbuchung-geht-verloren.md`
- **ledger-qg85z** — "Depotbewertung: Kopf kündigt einen falschen Betrag an, zwei gelöschte Bewertungen zählen doppelt" (bug) — `done/ledger-qg85z-bewertung-kopf-und-doppeltes-wiederherstellen.md`
- **ledger-xh9mz** — "Rückfragen und Historie nach Romans Prüfung: ein Hauptknopf, Kasten beim Durchgehen, Kürzel nur mit Namen" (feature) — `done/ledger-xh9mz-antworten-zu-rueckfragen-und-historie.md`
- **ledger-fkbqw** — "Nachrichten bei neuen Fragen über Web-Push statt ntfy" (feature) — `done/ledger-fkbqw-nachrichten-ueber-web-push-statt-ntfy.md`
- **ledger-g6jy5** — "„Fragen an dich“ in der Übersicht, eine nach der anderen" (feature) — `done/ledger-g6jy5-fragen-an-dich-in-der-uebersicht.md`
- **ledger-g47hp** — "Nachricht über ntfy bei neuen Fragen" (feature) — `done/ledger-g47hp-benachrichtigung-fuer-lena.md`
- **ledger-p2hd0** — "„<Nutzer> fragen“ löst „Lena fragen“ ab" (feature) — `done/ledger-p2hd0-nutzer-fragen-loest-lena-fragen-ab.md`
- **ledger-t0na2** — "Konten in Übersicht und Kontowahl am Handy: Summe passt nicht zur Liste, Hinweise fehlen" (bug) — `done/ledger-t0na2-konten-in-uebersicht-und-kontowahl-am-handy.md`
- **ledger-etfe2** — "Nach einer Änderung zeigt BB alte Stände: Kontostände, Listen und Übersicht laden nicht überall nach" (bug) — `done/ledger-etfe2-nach-einer-aenderung-zeigt-bb-alte-staende.md`
- **ledger-h5d5q** — "„Neue Buchung“: ungültiges Datum und doppeltes Absenden kommen still durch, Bob bucht auf gesperrte Konten" (bug) — `done/ledger-h5d5q-buchung-anlegen-und-aufteilen-falsches-kommt-durch.md`
- **ledger-p507t** — "Aufteilung: 1 Cent Abweichung lässt sich speichern, alte Aufteilungen mit YNAB-Kennung sind gesperrt" (bug) — `done/ledger-p507t-aufteilung-cent-und-alte-sperre.md`
- **ledger-t7ghn** — "Kassenbuch: Reste von YNAB und Code, den nur Tests rufen, streichen" (refactor) — `done/ledger-t7ghn-reste-von-ynab-und-code-nur-fuer-tests.md`
- **ledger-eaab1** — "Depotbewertung bucht in Randfällen falsche Beträge" (bug) — `done/ledger-eaab1-depotbewertung-bucht-falsche-betraege.md`
- **ledger-agmkp** — "Budget lädt schneller: Monatsaktivität je Kategorie in einem Durchgang statt je Kategorie über alle Buchungen" (refactor) — `done/ledger-agmkp-monatsaktivitaet-in-einem-durchgang.md`
- **ledger-xk67j** — "Vermögen gesamt und Verlauf: Summe aller Konten getrennt nach im Budget und außerhalb, Verlauf je Monatsende aus Kontoständen und Depotbeständen" (feature) — `done/ledger-xk67j-vermoegen-gesamt-und-verlauf.md`
- **ledger-p2pgd** — "Angefangene „Neue Buchung“ und Filter gehen beim Wechsel der Sicht still verloren" (bug) — `done/ledger-p2pgd-eingabe-und-filter-gehen-still-verloren.md`
- **ledger-k4d2r** — "„Alle im Budget“: Liste und Monatssummen nur aus Konten im Budget" (feature) — `done/ledger-k4d2r-alle-im-budget-liste-und-monatssummen-nur-aus-konten-im-budg.md`
- **ledger-hhgab** — "Konto außerhalb des Budgets: keine Kategorien im Picker, und eine Buchung ohne Kategorie erscheint nicht gelb als offener Fall" (bug) — `done/ledger-hhgab-ohne-kategorie-ausserhalb-des-budgets.md`
- **ledger-tfcyr** — "Geldmarkt-ETF und Direkt-Depot glattziehen: Papiere einordnen, Einstand per Übertrag vom Extra-Konto (ING-Tagesgeld) aufs Konto Geldmarkt-ETF, erste Bewertung, danach stimmt der Bankvergleich aller drei Konten" (chore) — `done/ledger-tfcyr-geldmarkt-etf-und-direkt-depot-glattziehen.md`
- **ledger-qj7tk** — "Depot-Ansicht im Kassenbuch: Positionen eines Wertpapierkontos mit Stückzahl, Kurs und Kurszeitpunkt, Wert, Einstand, Gewinn oder Verlust, Marke „neu“ und Papier einordnen" (feature) — `done/ledger-qj7tk-depot-ansicht-mit-positionen.md`
- **ledger-be7st** — "Depot-Ansicht, Server: Lesesicht je Wertpapierkonto aus dem jüngsten Depotbestand, Kauf-Kandidat zu „nicht zugeordnet“ und Endpoint „Papier einordnen“" (feature) — `done/ledger-be7st-depot-lesesicht-und-papier-einordnen-api.md`
- **ledger-nwd34** — "Bewertungsbuchung einmal im Monat: der Kontostand der Depot-Konten folgt dem Marktwert, im Budget wirkt sie wie Zinsen, ein nicht zugeordneter Kauf bucht nur den Kurseffekt" (feature) — `done/ledger-nwd34-bewertungsbuchung-einmal-im-monat.md`
- **ledger-zjh7n** — "Depot einrichten und Papiere einordnen: Depot als Zustand mit Auffangkonto außerhalb des Budgets, Zuordnung ISIN zu Konto, unbekannte ISIN mit Marke „neu“, „Vermögen“ oder „Neues Konto“ ohne Buchung" (feature) — `done/ledger-zjh7n-depot-einrichten-und-positionen-zuordnen.md`
- **ledger-zhcmq** — "Kontenwahl zeigt offene BB-eigene Konten: die Sicht „Übertragsziele“ nimmt die im Budget hinter den gespiegelten nach Name auf (Detail-Picker, Split-Editor, „Neue Buchung“), die Konto-Auswahl von „Neue Buchung“ alle offenen, auch außerhalb des Budgets" (feature) — `done/ledger-zhcmq-kontenwahl-zeigt-bb-eigene-konten.md`
- **ledger-fb961** — "Ein BB-eigenes Konto kann Übertragsziel und Konto einer erfassten Buchung sein: Befehle und Remoting des Einzelübertrags auf Kassenbuch-Konto-Id, Prüfung über die Id, Sperre für BB-eigene Konten beim Erfassen entfällt, Detail-Picker und „Neue Buchung“ aus der Sicht „Übertragsziele“" (feature) — `done/ledger-fb961-bb-eigenes-konto-als-uebertragsziel.md`
- **ledger-pjqs6** — "Split-Übertragszeile auf Kassenbuch-Konto-Id: Diskriminator ledgerTransfer, alte Form transfer per Upcaster, Umschlüsselung der Split-JSON und des Split-Index, Split-Editor wählt aus der neuen Sicht „Übertragsziele“" (refactor) — `done/ledger-pjqs6-split-uebertragszeile-auf-kassenbuch-konto-id.md`
- **ledger-cmd1j** — "YNAB-Rückbau 3b: Kassenbuch ohne YNAB. Push, Rückschreibung, „Erneut senden“, „wartet auf YNAB“ und Weichen mit YNAB-Ziel entfernen, die Wege ohne Ziel werden der einzige Weg" (refactor) — `done/ledger-cmd1j-kassenbuch-ohne-ynab.md`
- **ledger-wy10y** — "YNAB-Rückbau 3a: Kassenbuch ohne Spiegel, Bob ohne Push. Spiegel-Lauf, Beobachtungen, Kontenabgleich und YnabObservations entfernen, Endpoints mirrorYnabBudget und getLastMirrorRun weg, Bob antwortet mit unverändertem Vertrag" (refactor) — `done/ledger-wy10y-kassenbuch-ohne-spiegel-und-bob-ohne-push.md`
- **ledger-bvrw9** — "Einzelübertrag intern auf Kassenbuch-Konto-Id: neue Ereignisversionen, Upcaster für alte, einmalige Umschlüsselung von transfer_account_id, Platzhalter für verwaiste YNAB-Ziele, Spiegel schlüsselt beim Beobachten um" (refactor) — `done/ledger-bvrw9-einzeluebertrag-auf-kassenbuch-konto-id.md`
- **ledger-k4v9p** — "Salden je Monatsende (Kontrollsumme) ohne Konten außerhalb des Budgets" (feature) — `done/ledger-k4v9p-salden-je-monatsende-kontrollsumme-ohne-konten-au-erhalb-des.md`
- **ledger-d3p7v** — "Depots in BB modellieren: ADR 0117 nachziehen (Nachträge zu ADR 0016, 0102, 0103, 0114, Vision, Context-Map, READMEs, Fahrplan); Bau in 13 Tasks" (chore) — `done/ledger-d3p7v-depots-in-bb-modellieren.md`
- **ledger-r1w23** — "Budget-Achse am Konto (im Budget oder außerhalb) und Kontoart Wertpapierkonto ohne „mit Budget-Geld“" (feature) — `done/ledger-r1w23-budget-achse-am-konto.md`
- **ledger-dxxj7** — Kassenbuch Rückweg aus dem Detail („‹ Übersicht“, zweiter Klick wählt ab), kurze Tastenleiste mit „Alle Kürzel“, Gesamtvergleich mit der Skizze (feature) — `done/ledger-dxxj7-kassenbuch-fuehrt-das-auge.md`
- **ledger-rd7gb** — Kassenbuch-Panel ohne Auswahl zeigt die Übersicht des Kontos (Stand, Eingänge und Ausgaben im Monat, Braucht dich, letzter Abruf, Gelöschte), „Abgerufen“ am Handy, rechter Rand bei 1288 px (feature) — `done/ledger-rd7gb-kassenbuch-uebersicht-im-panel.md`
- **ledger-gssdy** — Eingänge grün in allen Buchungslisten, Filter-Chips ohne 0, Kategorie vor Memo am Handy, Kontostand groß im Feld „Konto“ (feature) — `done/ledger-gssdy-eingaenge-gruen-und-handy-zeile.md`
- **ledger-s5ytq** — "Verbundenes Paar: Verwerfen einer Erfassung löst die Verbindung statt die vorhandene Buchung wegzunehmen, und das Memo folgt nicht auf eine vorhandene Buchung (ohne YNAB-Ziel)" (bug) — `done/ledger-s5ytq-verbundenes-paar-verwerfen-und-memo.md`
- **ledger-g4d0b** — "Übertrag mit einer vorhandenen Buchung im Zielkonto verbinden, statt eine neue Gegenbuchung anzulegen (nach dem Schalter „ohne YNAB“)" (feature) — `done/ledger-g4d0b-uebertrag-mit-vorhandener-buchung-verbinden.md`
- **ledger-xbgv2** — "Der Import der anderen Seite ersetzt beim Abruf die Gegenbuchung, die BB für einen Übertrag angelegt hat, statt als „doppelt?“ zu warten; Rückgängig auf der Karte und im Detail (ohne YNAB-Ziel)" (feature) — `done/ledger-xbgv2-import-ersetzt-gegenbuchung-eines-uebertrags.md`
- **ledger-k2p9w** — "„Gelöscht“ nach Ursache benennen: Grund der Löschung im Zustand, je Ursache eigenes Wort in Marke, Sperrtext und Detailleiste, neutral statt rot, „in YNAB gelöscht“ nur bis zum Umschalten" (refactor) — `done/ledger-k2p9w-geloescht-heisst-nicht-in-ynab-geloescht.md`
- **ledger-j7ke3** — "Kassenbuch zeigt bei gewähltem Konto unter dem Kopf „Bank stimmt“ oder die Abweichung mit Bank, bestätigt und noch nicht bei der Bank; am PC „weicht ab“ an der Kontozeile" (feature) — `done/ledger-j7ke3-bankvergleich-im-kassenbuch-zeigen.md`
- **ledger-bvw57** — "Lesesicht Bankvergleich: je Konto mit Bankstand der von der Bank bestätigte Saldo, „noch nicht bei der Bank“, Bankstand mit Zeitpunkt und Differenz" (feature) — `done/ledger-bvw57-lesesicht-bankvergleich-je-konto.md`
- **ledger-s2f8v** — "Übertragszeilen in einem Split bekommen ohne YNAB-Ziel je eine Gegenbuchung in BB und werden bei einer Änderung, beim Löschen und Wiederherstellen des Splits nachgezogen" (feature) — `done/ledger-s2f8v-uebertragszeilen-im-split-mit-gegenbuchung.md`
- **ledger-w4r8t** — "Gelöschten Übertrag ohne YNAB-Ziel wiederherstellen: die mit weggenommene Seite kommt zurück" (feature) — `done/ledger-w4r8t-uebertrag-wiederherstellen-ohne-ynab-ziel.md`
- **ledger-n2c7d** — "Überträge ohne YNAB-Ziel: BB führt beide Seiten allein, die Ablehnungen „ohne YNAB noch nicht“ fallen bis auf Wiederherstellen" (feature) — `done/ledger-n2c7d-uebertrag-ohne-ynab-ziel.md`
- **ledger-g6x1m** — "BB legt die Gegenbuchung eines Übertrags mit YNAB-Ziel selbst an und führt beide Seiten als Paar; der Spiegel verknüpft YNABs Gegenbuchung statt eine zweite anzulegen" (feature) — `done/ledger-g6x1m-gegenbuchung-eines-uebertrags-in-bb.md`
- **ledger-q5p0v** — "Probelauf gegen YNAB: was YNAB bei Übertrag setzen, Ziel wechseln, Aufheben und Löschen an beiden Seiten liefert" (feature) — `done/ledger-q5p0v-probelauf-uebertrag-gegen-ynab.md`
- **ledger-h5d2n** — "Split ohne YNAB-Ziel allein in BB; Übertrag setzen und aufheben lehnen ohne Ziel ausdrücklich ab bis ledger-g6x1m" (feature) — `done/ledger-h5d2n-split-ohne-ynab-ziel-uebertrag-setzen-lehnt-ab.md`
- **ledger-c9j4q** — "Bobs Commit bucht ohne YNAB-Ziel ohne Push und antwortet pushed_to_ynab false ohne push_error" (feature) — `done/ledger-c9j4q-bobs-push-ohne-ynab-ziel.md`
- **ledger-t8k2h** — "Neue Buchung, Verwerfen, Löschen und Wiederherstellen laufen ohne YNAB-Ziel allein in BB" (feature) — `done/ledger-t8k2h-neue-buchung-split-verwerfen-loeschen-ohne-ynab.md`
- **ledger-w3r9d** — "Ohne YNAB-Ziel ist keine Buchung „noch nicht in YNAB“: Marke, Detailleiste, Zu tun, Zähler und Sperren folgen „wartet auf YNAB“" (feature) — `done/ledger-w3r9d-lesesicht-wartet-auf-ynab.md`
- **ledger-p4n7c** — "Eine Entscheidung „YNAB-Ziel“ fürs Kassenbuch: Kategorie, Memo, Payee, Betrag, Prüfvermerk und Lena fragen schreiben ohne YNAB-Ziel nur in BB" (feature) — `done/ledger-p4n7c-ynab-ziel-und-feld-schreibwege-ohne-ynab.md`
- **ledger-b3q6w** — "Bob liest Kategorien aus BBs Kategorienliste: Liste, Vorschau und Commit ohne YNAB-Aufruf und ohne Cache" (feature) — `done/ledger-b3q6w-bob-liest-kategorien-aus-bbs-liste.md`
- **ledger-a7k4t** — "Kontenwahl aus dem Kassenbuch: Übertragsziele, Neue Buchung und ING-Kontenauswahl lesen `ledger_accounts`, ohne YNAB-Aufruf, mit Schattenvergleich der Konten" (feature) — `done/ledger-a7k4t-kontenwahl-aus-dem-kassenbuch.md`
- **ledger-xeza9** — "Bob bucht auf in BB deaktivierte Kategorien" (bug) — `done/ledger-xeza9-bob-deaktivierte-kategorien.md`
- **ledger-dgf6p** — "Späte Antworten: Konten, Stände und Lena-Farbe im Kassenbuch und in der Übersicht ohne Lade-Nummer" (bug) — `done/ledger-dgf6p-lade-nummern-konten-und-uebersicht.md`
- **ledger-y67ys** — "„Geprüft“ für eine Auswahl: nicht verknüpfte Buchung wie im Einzelweg geprüft, mit Hinweis „Prüfvermerk nicht in YNAB“" (bug) — `done/ledger-y67ys-server-wege-und-fehlertexte.md`
- **ledger-rjzht** — "Duplikat-Karte im Durchgehen: Spinner am falschen Knopf" (bug) — `done/ledger-rjzht-speichern-im-kassenbuch-fokus.md`
- **ledger-mmh7k** — "Kassenbuch zeigt nach einer Änderung den alten Stand: Prüfstand im Detail, Summenzeile, Filter" (bug) — `done/ledger-mmh7k-alter-stand-nach-aenderung.md`
- **ledger-nt03p** — "Server-Grenze: deutsche und feste Fehlertexte bei Neue Buchung, Einstellungen und Bob, höchstens zwei Nachkommastellen bei Neue Buchung" (chore) — `done/ledger-nt03p-server-grenze-deutsche-fehlertexte.md`
- **ledger-fp4wn** — "Auswahl außerhalb des geladenen Fensters: Leiste und Panel zählen gewählte, nicht mehr geladene Buchungen mit" (bug) — `done/ledger-fp4wn-auswahl-ausserhalb-des-fensters-mitzaehlen.md`
- **ledger-zqst5** — "Kassenbuch am Handy: Suche, Filter-Knopf und Chips haften oben beim Scrollen" (feature) — `done/ledger-zqst5-suche-und-filter-am-handy-haften.md`
- **ledger-k7e3s** — Nach dem Aufteilen von der Karte führt jeder Ausgang des Split-Editors zurück zur Karte (feature) — `done/ledger-k7e3s-detail-nach-aufteilen-mitschliessen.md`
- **ledger-w3n8d** — Kassenbuch liefert je Monat die Summe unkategorisierter Buchungen und je Monatsende die Summe aller Kontosalden (feature) — `done/ledger-w3n8d-budget-konten-und-unkategorisierte-summen.md`
- **ledger-t7k2w** — Tagesköpfe und Tagessumme entfallen im Kassenbuch. Am PC steht das Datum einmal je Tag mit Trennlinie, am Handy ist die Liste flach. (feature) — `done/ledger-t7k2w-tageskoepfe-entfallen.md`
- **ledger-t4rk8** — "Betrag eines Übertrags in BB ändern (Sperre nach Probelauf aufheben)" (feature) — `done/ledger-t4rk8-betrag-uebertrag-freigeben.md`
- **ledger-jebte** — "Kassenbuch-Ereignis `EntryImportedFromIng` mit Actor `IngImport`, Herkunft „ING-Import“ und `ING:`-Schlüssel überall als BB-eigene import_id" (feature) — `done/ledger-jebte-kassenbuch-ereignis-entry-imported-from-ing.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **ledger-j9a13** — "„Zählt ab“: eine früh gekommene Einnahme wie das Gehalt prüfen und erst ab dem Ersten des nächsten Monats im Budget zählen lassen" (feature) — `backlog/ledger-j9a13-zaehlt-ab-dem-ersten.md`
- **ledger-k4n2s** — "Kann-Sammlung ledger" (chore) — `backlog/ledger-k4n2s-kann-sammlung-ledger.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/ledger/INDEX.md`
