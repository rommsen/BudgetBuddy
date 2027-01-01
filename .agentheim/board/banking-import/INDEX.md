# banking-import — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `model` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 3
- **Todo:** 0
- **Doing:** 0
- **Done:** 51
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
<!-- doing-list:end -->

### Done (current-month entries live; older months archived verbatim under `done-archive/` — kept for prior-art search, ADR-0039 convention)
<!-- done-list:start -->
- **banking-import-nqgt0** — "Consors-Depot in BB abrufen: Bestand per FinTS, TAN-Eingabe nur, wenn die Bank eine verlangt" (feature) — `done/banking-import-nqgt0-consors-depot-in-bb-abrufen.md`
- **banking-import-khyrs** — "Consors im Server: Zugang verschlüsselt, Zustand „TAN nötig“, Depotbestand im Abruflauf" (feature) — `done/banking-import-khyrs-consors-im-server.md`
- **banking-import-x8aj9** — "FinTS-Sidecar: Consors als zweite Bank mit TAN, dazu der Egress" (feature) — `done/banking-import-x8aj9-sidecar-consors-als-zweite-bank.md`
- **banking-import-krjey** — "Spike: Consors-Depot-Sonde mit Roman und der Consors-App klärt, ob die Consorsbank HKWPD und HKWDU anbietet und wie oft eine TAN nötig ist" (spike) — `done/banking-import-krjey-consors-depot-sonde.md`
- **banking-import-r9tfx** — "Verlust der Bankverbindung per Web-Push melden" (feature) — `done/banking-import-r9tfx-verlust-der-bankverbindung-per-web-push-melden.md`
- **banking-import-rrvwj** — "Depotabruf im Abruflauf: nach den ING-Konten je gewähltem Depot `/v1/holdings`, Depotbestand je Tag an das Kassenbuch, unbekannte Papiere ins Auffangkonto, Summe der Positionswerte als Bankstand der Depot-Konten" (feature) — `done/banking-import-rrvwj-depotabruf-im-abruflauf.md`
- **banking-import-h6qw5** — "Depot in der Karte ING der Einstellungen wählen: Block „Depots“ unter „Konten für den Import“, je Depot Häkchen und Feld „Name im Kassenbuch“, „Konten speichern“ richtet das Depot im Kassenbuch ein, Depotnummer nur maskiert am Client" (feature) — `done/banking-import-h6qw5-depot-in-den-ing-einstellungen.md`
- **banking-import-h71zn** — "YNAB-Rückbau 2: Import ohne YNAB-Code. ImportId, Memo mit Referenz, Payee und Zukunftsfilter aus YnabClient in ein BB-Modul, Push, ImportingToYnab und NotInYnab aus dem Abruf entfernen, tote YNAB-Duplikatprüfung löschen" (refactor) — `done/banking-import-h71zn-import-ohne-ynab-code.md`
- **banking-import-g8j9q** — "MT535 lesen: Depotbestand (Positionen mit ISIN, Stückzahl, Kurs, Kurszeitpunkt, Wert, Einstand) aus dem rohen Dokument der Bank" (feature) — `done/banking-import-g8j9q-mt535-leser-depotbestand.md`
- **banking-import-vypb5** — "FinTS-Sidecar: Depotbestand per HKWPD als rohes MT535 über einen eigenen Endpunkt /v1/holdings" (feature) — `done/banking-import-vypb5-sidecar-depotbestand-per-hkwpd.md`
- **banking-import-fw53m** — "Karten Comdirect und ING: Stand nach dem Speichern nachlesen, verlorene Antworten gelb statt rot" (bug) — `done/banking-import-fw53m-bankkarten-stand-nach-speichern-und-verlorene-antworten.md`
- **banking-import-w70sb** — "Abruf im Server: Sitzungsende nach „Trennen“ in der Historie, Fehlernamen nach Fachbegriff, keine stillen Defaults" (bug) — `done/banking-import-w70sb-sitzungsende-nach-trennen-und-stille-defaults.md`
- **banking-import-gc66m** — "Karte ING: ungültiger Stichtag zeigt den Fehlerzustand, Formularfelder einheitlich und zugänglich" (bug) — `done/banking-import-gc66m-stichtag-ing-fehlerzustand-und-formularfelder.md`
- **banking-import-zm271** — "Ergebnis von „Abrufen“: kein „Nichts Neues“ bei nicht abgerufener Bank, einheitliche Wörter und feste deutsche Sätze" (bug) — `done/banking-import-zm271-abruf-ergebnis-ehrlich-und-einheitlich.md`
- **banking-import-t76d4** — "Daten aus der Bank und Zugangsdaten schützen: Kartennummer aus dem öffentlichen Repo, Comdirect-Kennung verschlüsselt" (bug) — `done/banking-import-t76d4-kartendaten-und-comdirect-kennung-schuetzen.md`
- **banking-import-m7b3z** — "Abruf bucht ohne YNAB-Ziel ohne Push: Comdirect und ING schreiben nur ins Kassenbuch, nichts zählt als nicht in YNAB, „Ist neu“ bucht ohne Push" (feature) — `done/banking-import-m7b3z-import-push-ohne-ynab-ziel.md`
- **banking-import-rw1j5** — "Abruf prüft Duplikate und Order-ID nur gegen das Kassenbuch und bucht auch, wenn YNAB nicht erreichbar ist" (feature) — `done/banking-import-rw1j5-abruf-prueft-nur-gegen-das-kassenbuch.md`
- **banking-import-xmn6m** — "Comdirect-Abruf wiederholt eine Anfrage nach HTTP 429 (Ratenlimit) nach kurzer Pause, statt den Abruf scheitern zu lassen; bleibt es bei 429, steht ein verständlicher deutscher Satz im Ergebnis" (bug) — `done/banking-import-xmn6m-comdirect-429-wiederholen.md`
- **banking-import-hgnck** — "Der ING-Abruf holt im selben FinTS-Dialog per HKSAL den Saldo jedes Importkontos und legt ihn als Bankstand ab" (feature) — `done/banking-import-hgnck-ing-bankstand-beim-abruf.md`
- **banking-import-xg30v** — "Der Abruf holt bei Comdirect den Saldo des Girokontos mit und legt ihn als Bankstand des Kassenbuch-Kontos ab (Zustand, mit Zeitpunkt)" (feature) — `done/banking-import-xg30v-comdirect-bankstand-beim-abruf.md`
- **banking-import-sw1zc** — "Duplikatprüfung gegen das Kassenbuch läuft im Abruf im Schatten mit, Abweichungen zum YNAB-Urteil stehen in einer Tabelle" (feature) — `done/banking-import-sw1zc-schattenpruefung-duplikate-gegen-das-kassenbuch.md`
- **banking-import-gjm4f** — "Farben bei unsicherem Ausgang: „Der Abruf läuft noch“ blau, „Antwort fehlt“ gelb, fremder Abbruch öffnet das Sheet nicht" (bug) — `done/banking-import-gjm4f-farben-bei-unsicherem-ausgang.md`
- **banking-import-kqj13** — "Bankeinstellungen und Sheet nicht nach DS-Muster: Sync-Karte zeigt immer „Verbunden“" (bug) — `done/banking-import-kqj13-bankeinstellungen-nach-ds-muster.md`
- **banking-import-kksz1** — "Tote Typen und tautologische Tests rund um Comdirect und Duplikate" (chore) — `done/banking-import-kksz1-tote-typen-tautologische-tests.md`
- **banking-import-j1jy8** — "Invarianten der README ohne Test: Konto-Id und Transaktion der Sync-Sitzung" (chore) — `done/banking-import-j1jy8-invarianten-ohne-test.md`
- **banking-import-bf3v9** — "Laufende Aufrufe nicht gebunden: Sheet „Abrufen“ hängt, Karte Comdirect startet eine zweite Push-TAN" (bug) — `done/banking-import-bf3v9-laufende-aufrufe-nicht-gebunden.md`
- **banking-import-c7y43** — "Rohe Ausnahmetexte erreichen Client und Historie" (bug) — `done/banking-import-c7y43-rohe-ausnahmetexte.md`
- **banking-import-kxjj1** — "Abrufen-Ergebnis, Meldungsplatz, Kopfzeile der Übersicht und „Zu tun“ zeigen beide Banken: Zahlen je Bank, übersprungene Bank, ING-Ablehnung" (feature) — `done/banking-import-kxjj1-abrufen-ergebnis-und-uebersicht-je-bank.md`
- **banking-import-n4z2a** — "Karte ING in den Einstellungen: Zugangsdaten, Verbindungstest, zwei Konten mit YNAB-Ziel und Stichtag, Sperrhinweis; „Automatisch abrufen“ gilt für beide Banken" (feature) — `done/banking-import-n4z2a-karte-ing-in-den-einstellungen.md`
- **banking-import-q7vd2** — "confirmTan: Transportfehler vom fachlichen Fehler trennen und den Serverzustand bis zum Ende nachlesen" (bug) — `done/banking-import-q7vd2-confirmtan-transportfehler-vom-fachlichen-fehler-trennen-und.md`
- **banking-import-qyasr** — "Netz „Bei der ING geändert?“: eine neue ING-Buchung mit Tag und Betrag einer verschwundenen wartet als unsicheres Duplikat, jeder Abruf zählt verschwundene Schlüssel" (feature) — `done/banking-import-qyasr-bei-der-ing-geaendert.md`
- **banking-import-t7adz** — "Ein Abruflauf für beide Banken: „Abrufen“ und „Automatisch abrufen“ holen erst die ING, dann Comdirect, mit Zahlen je Bank" (feature) — `done/banking-import-t7adz-ein-abruflauf-fuer-beide-banken.md`
- **banking-import-pf5n2** — "ING-Abruf mit Buchen je Konto: Sidecar, CAMT, Stichtag, 89 und 365 Tage, ein Anmeldeversuch je Lauf, keine Anmeldung nach Ablehnung" (feature) — `done/banking-import-pf5n2-ing-abruf-mit-buchen-je-konto.md`
- **banking-import-jjwms** — "ING-Einstellungen im Server: Zugangsdaten verschlüsselt, Verbindungstest über den Sidecar mit Kontenliste, zwei Importkonten mit YNAB-Ziel und Stichtag, Sperre nach Anmeldeablehnung" (feature) — `done/banking-import-jjwms-ing-zugangsdaten-verbindungstest-und-konten-server.md`
- **banking-import-pg8ba** — "CAMT.052-Leser und ING-Importschlüssel in reinem F# (`ING:` plus 28 Hex aus der kanonischen Zeile v1), festgehalten an synthetischen Beispieldokumenten" (feature) — `done/banking-import-pg8ba-camt052-leser-und-ing-importschluessel.md`
- **banking-import-qtta4** — "Abruf mit Buchen wird quellneutral (ImportScheme, ImportCandidate, BankFetchFailed ohne ComdirectError), Comdirect verhält sich unverändert" (refactor) — `done/banking-import-qtta4-quellneutraler-abruf-mit-buchen.md`
- **banking-import-xhvs8** — "FinTS-Sidecar `fints-sidecar/` mit python-fints 5.0.1, Endpunkte /v1/accounts, /v1/statements, /health und Vertrag als Beispiel-JSON, getestet ohne echte Bank" (feature) — `done/banking-import-xhvs8-fints-sidecar-mit-vertrag.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **banking-import-ckk0h** — "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist" (feature) — `backlog/banking-import-ckk0h-karten-ing-und-consors-gelb-ohne-auswahl.md`
- **banking-import-k8j3r** — "ING: ein Depotabruf ohne Dokument ist ein Fehler, kein leeres Depot" (bug) — `backlog/banking-import-k8j3r-ing-depotabruf-ohne-dokument-ist-ein-fehler.md`
- **banking-import-w5k8r** — "Kann-Sammlung banking-import" (chore) — `backlog/banking-import-w5k8r-kann-sammlung-banking-import.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/banking-import/INDEX.md`
