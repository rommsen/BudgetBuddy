---
id: ADR-0111
title: BB führt die Stammdaten; eine Kategorienliste in BB, alle Leser lesen nur sie, YNAB bleibt bis zum Schalter Schreibziel
scope: global
status: accepted
date: 2026-12-06
related_tasks: [budgeting-c4t7k, budgeting-h5n8x, ledger-b3q6w, budgeting-w6s2a, ledger-a7k4t]
related_adrs: ["0106", "0088", "0016", "0101", "0107", "0083", "0097", "0110"]
---

# ADR-0111: BB führt die Stammdaten

## Context
Etappe 4 Punkt 2 (ADR 0106): Ab dem 2. Februar 2027 gibt es YNAB nicht mehr. Stammdaten sind Kategorien, Gruppen,
Payees und Konten.

Bestandsaufnahme am Code vom 2026-12-06 (Orchestrator mit tactical-modeler und architect):

- **Kategorien und Gruppen** liegen in drei Kopien, keine ist vollständig: `ledger_categories` (Id, Name, Gruppenname,
  ohne Gruppen-Id und ohne Zustand), `ynab_category_catalog_placements` (Reihenfolge, ohne Namen) und
  `ynab_month_snapshot_categories` (je Monat mit Namen, Gruppe, ausgeblendet, intern). BB-eigen sind nur
  `budget_category_layout` und `budget_category_group_layout` (deaktiviert, eigene Reihenfolge).
- Kategorie-Picker, Seite Kategorien, Regel-Editor und Bob lesen live aus YNAB und fallen ohne YNAB aus. Alle
  Schreibwege der Seite Kategorien gehen zuerst zu YNAB, YNAB vergibt die Id (ADR 0088 Punkt 1). Das Deaktivieren liest
  das Verfügbare live aus YNAB.
- **Payees:** Die Vorschläge kommen schon aus den Buchungen des Kassenbuchs. `YnabApi.getPayees` hat keinen Aufrufer im
  Client. YNABs Payee-Liste braucht nur noch der Push eines Übertrags (`transfer_payee_id`).
- **Konten:** `ledger_accounts` hält alle Konten, der Spiegel legt sie an. Übertragsziele, die Kontowahl in „Neue
  Buchung“, die Prüfung eines Übertragsziels und die ING-Kontenauswahl in den Einstellungen lesen live aus YNAB.
  Anlegen und Schließen in BB gibt es nicht. `BbOwned` ist modelliert, hat aber keine Instanz.
- Echte Daten (Produktion, gelesen 2026-12-06): 168 Kategorien in 12 Gruppen, 36 in YNAB ausgeblendet, keine davon mit
  Geld, 3 interne („Inflow: Ready to Assign“, „Uncategorized“, „Deferred Income SubCategory“). Kein Name kommt in einer
  Gruppe doppelt vor. Unkategorisierte Buchungen tragen im Kassenbuch keine Kategorie-Id, nie die Id von
  „Uncategorized“.

## Decision
1. **Eine Kategorienliste in BB** (budgeting, Zustand nach ADR 0083, kein Ereignis). Gruppen: Id, Name, Position,
   deaktiviert. Kategorien: Id, Gruppen-Id, Name, Art, Position, deaktiviert, dazu bis zum Schalter die Merkmale „in
   YNAB ausgeblendet“ und „in YNAB gelöscht“. Bis zum Schalter füllen sie Spiegel und Übernahme per Upsert; BB löscht
   nie eine Zeile.
2. **Ids (Roman, 2026-12-06).** BB führt YNABs Kategorie- und Gruppen-Ids als eigene weiter. Solange ein YNAB-Ziel
   aktiv ist, legt BB zuerst in YNAB an und übernimmt dessen Id. Ohne YNAB-Ziel vergibt BB eine Guid in derselben
   Spalte. Eine Zuordnungstabelle gibt es nicht. Der Typ `YnabCategoryId` behält seinen Namen bis zum Rückbau
   (Etappe 4 Punkt 7).
3. **Interne Kategorien über die Art.** Die Liste kennt `Normal`, `ReadyToAssign`, `Uncategorized` und
   `OtherInternal`. `ReadyToAssign` und `Uncategorized` gibt es je genau einmal. Interne Kategorien sind in BB nicht
   änderbar und stehen in keiner Auswahl. Dass die Kette aus ADR 0107 sie an der Art statt an Name und `internal` des
   YNAB-Monats erkennt, kommt mit Punkt 1 Stufe 2.
4. **Schattenvergleich bis zum Termin.** Je Spiegel-Lauf vergleicht BB YNABs Liste mit der eigenen (fehlend,
   überzählig, abweichend in Name, Gruppe, ausgeblendet, Reihenfolge) und schreibt Zeilen in eine Tabelle und eine
   Zeile ins Log, ohne Anzeige, nach dem Muster von ADR 0110. Dasselbe für Konten (Name, geschlossen, fehlend).
5. **Leser sofort umstellen (Roman, 2026-12-06).** Kategorie-Picker, Seite Kategorien, Regel-Editor und Bobs
   Kategorienliste lesen nur noch BBs Liste, ohne YNAB-Aufruf, sobald die Liste steht. Verfügbar und Zu verteilen im
   Picker kommen aus dem Lesepfad der Budget-Seite. Die Budget-Seite selbst zieht ihre Namen und Reihenfolge erst mit
   Punkt 1 Stufe 2 aus der Liste.
6. **Bob liest jetzt, schreibt später (Roman, 2026-12-06).** Bobs Kategorienliste, Vorschau und Commit prüfen gegen
   BBs Liste, sein 5-Minuten-Cache entfällt. Der Push von Bobs Buchungen zu YNAB bleibt Punkt 4. Die Bob-Grenzen aus
   ADR 0068 und die Sperre bei unlesbarem Zustand (ADR 0097 Nachtrag 2026-12-06) bleiben.
7. **Schreibwege.** Solange ein YNAB-Ziel aktiv ist: zuerst YNAB, bei Erfolg die Zeile in BBs Liste in derselben
   Anfrage (statt über das Nachziehen des Spiegels), bei einem YNAB-Fehler nichts lokal. Ohne YNAB-Ziel nur BB. Ob ein
   YNAB-Ziel aktiv ist, entscheidet eine einzige Funktion; bis Punkt 7 hängt sie an Token und Budget in den
   Einstellungen, Punkt 7 hängt sie an den Schalter. Die Regeln der Liste (Name nicht leer, höchstens 50 Zeichen,
   eindeutig je Gruppe ohne Unterschied der Schreibweise, nie in eine deaktivierte Gruppe) prüft BB selbst.
8. **In YNAB ausgeblendet wird deaktiviert (Roman, 2026-12-06).** Beim Schalter werden die in YNAB ausgeblendeten
   Kategorien in BB deaktiviert, „Versteckt“ entfällt als eigener Zustand. Bis dahin führt die Liste das Merkmal mit.
9. **Reihenfolge der Gruppen (Vorschlag, von Roman nicht widersprochen).** YNABs letzte Reihenfolge wird eingefroren,
   neue Gruppen kommen ans Ende. Eine eigene Ordnung der Gruppen baut BB erst, wenn sie fehlt.
10. **Payees bleiben abgeleitet** aus den Buchungen, ohne eigene Liste und ohne Verwaltung. Der tote Endpunkt
    `YnabApi.getPayees` entfällt.
11. **Konten (Roman, 2026-12-06).** Die Kontenwahl liest `ledger_accounts`, ohne YNAB-Aufruf; der Spiegel schreibt die
    `transfer_payee_id` mit, die nur der Push bis Punkt 4 braucht. Neue Konten legt Roman bis zum Termin in YNAB an,
    auch das ETF-Konto, der Spiegel bringt sie. Anlegen und Schließen in BB kommen nach Punkt 4 als eigene Task mit
    Skizze; sie bleibt bis dahin eine Zeile im Fahrplan.

## Consequences
### Positive
- Der Alltag läuft zwei Monate auf dem Lesepfad, der ab Februar allein trägt.
- Ein Id-Raum: kein Push-Weg muss Kategorie-Ids übersetzen.
- Bobs Lücke von bis zu fünf Minuten nach einer Verschiebung in YNAB (ADR 0097 Nachtrag) schließt sich.
- Der Schattenvergleich zeigt bis Januar, ob der Liste etwas fehlt.

### Negative
- Bis zum Schalter gibt es eine vierte Tabelle neben den drei Kopien. Sie verschwinden erst mit Punkt 1 Stufe 2 und dem
  Rückbau.
- Eine Änderung direkt in YNAB erscheint in Picker und bei Bob erst nach dem nächsten Spiegel-Lauf.
- Ist YNAB bis zum Termin nicht erreichbar, scheitert das Anlegen einer Kategorie wie heute.

### Neutral
- `ledger_categories` bleibt als Namensquelle des Kassenbuchs stehen, bis der Rückbau sie ablöst.
- ADR 0088 Punkt 1, ADR 0016 und ADR 0101 Punkt 3 bekommen je einen Nachtrag.

## Alternatives considered
- **Eigene Ids mit Zuordnung zur YNAB-Id.** Verworfen: rund zehn Push-Stellen müssten übersetzen, eine vergessene
  schickt eine fremde Id zu YNAB, der Nutzen reicht acht Wochen.
- **Leser erst mit dem Schalter im Januar umstellen.** Verworfen (Roman): Leser, Schalter und Probelauf fielen in
  denselben Monat.
- **„Versteckt“ als eingefrorener Zustand.** Verworfen (Roman): zwei Zustände für dasselbe, einer davon nicht
  änderbar.
- **Kategorien als Ereignisse.** Bleibt verworfen wie in ADR 0088: Stammdaten sind kein Geld-Fakt (ADR 0083).
- **Payee-Liste mit Umbenennen und Zusammenführen.** Verworfen bis zum Termin, nicht gebraucht.
- **Konto anlegen und schließen vor dem Termin.** Verworfen (Roman): ein BB-eigenes Konto fehlte in YNAB, die
  Kontrollsumme des Vergleichs wiche um seinen Saldo ab, und Buchungen darauf lehnt BB bis Punkt 4 ab.

## Nachtrag 2026-12-06 (budgeting-h5n8x): Was YNAB nicht mehr liefert, gilt als in YNAB gelöscht
### Context
Bis budgeting-h5n8x behielt eine Kategorie, die YNAB im Abruf `GET /categories` nicht mehr lieferte, in der
Kategorienliste `deleted_in_ynab = 0`. Ebenso jede beim Start nur aus `ledger_categories` übernommene Kategorie (alte, in
YNAB längst gelöschte Kategorien aus der Historie). Seit Picker, Seite Kategorien und Regeln die Liste lesen (Punkt 5),
stünden sie dort zur Auswahl. Ihre geteilte `position` (Fund aus dem Review-Lauf zu budgeting-c4t7k) störte zudem die
Reihenfolge.

### Decision
- Nach einem erfolgreichen Abruf mit mindestens einer Gruppe setzt der Upsert `deleted_in_ynab = 1` für jede Gruppe und
  Kategorie der Liste, die im Abruf fehlt (`CategoryList.rowsAfterFetch`). Name, Gruppe, Art und Position bleiben. Liefert
  YNAB sie wieder, gilt YNABs Wert.
- Ein Abruf ohne eine einzige Gruppe markiert nichts, ebenso ein Lauf, in dem BBs eigene Liste nicht lesbar ist. Ein
  kaputter oder leerer Abruf löscht so nicht die ganze Liste.
- Der Schattenvergleich meldet „fehlt in YNAB“ nur für Zeilen, die noch nicht als gelöscht markiert sind: der Lauf, in dem
  eine Zeile zuerst fehlt, meldet sie einmal, spätere nicht mehr.
- Punkt 1 bleibt: BB löscht nie eine Zeile.
- Was in YNAB gelöscht ist, steht in keiner Auswahl (`CategoryList.selectableCategories`) und nicht auf der Seite
  Kategorien.

### Alternatives considered
- **Zeilen löschen.** Verworfen: widerspricht Punkt 1, Namen alter Buchungen gingen verloren.
- **Zeitpunkt „zuletzt in YNAB gesehen“ und Filter beim Lesen.** Verworfen: neue Spalte für dieselbe Aussage.
- **Beim Lesen gegen `ledger_categories` filtern.** Verworfen: die Kopien sollen mit dem Rückbau verschwinden, nicht neue
  Leser bekommen.

### Consequences
- Der erste Spiegel-Lauf nach dem Deploy markiert die nur aus `ledger_categories` übernommenen Kategorien und meldet sie
  einmal als „fehlt in YNAB“.
- Ab dem Schalter (ohne YNAB-Abruf) friert das Merkmal ein; es entfällt mit dem Rückbau (Etappe 4 Punkt 7).
