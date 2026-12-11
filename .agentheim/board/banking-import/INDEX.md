# banking-import — Index

Catalog of everything in this bounded context: tasks by status, ADRs scoped to this BC,
research touching this BC, and concept synthesis pages.

> Updated by: `model` (tasks), `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).

---

## Tasks by status

<!-- task-counts:start -->
- **Backlog:** 3
- **Todo:** 0
- **Doing:** 1
- **Done:** 35
<!-- task-counts:end -->

### Todo
<!-- todo-list:start -->
<!-- todo-list:end -->

### Doing
<!-- doing-list:start -->
- **banking-import-m7b3z** — "Abruf bucht ohne YNAB-Ziel ohne Push: Comdirect und ING schreiben nur ins Kassenbuch, nichts zählt als nicht in YNAB, „Ist neu“ bucht ohne Push" (feature) — `doing/banking-import-m7b3z-import-push-ohne-ynab-ziel.md`
<!-- doing-list:end -->

### Done (current-month entries live; older months archived verbatim under `done-archive/` — kept for prior-art search, ADR-0039 convention)
<!-- done-list:start -->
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
- **banking-import-r28hx** — "Alle Konten per FinTS selbst abrufen (zuerst ING), damit YNABs eigener Abruf und Abgleich wegfallen" (feature) — `done/banking-import-r28hx-fints-fuer-alle-konten.md`
- **banking-import-y7m4r** — "Spike: FinTS-Sonde gegen die ING klärt Konten, MT940-Referenzen, Depot und Bibliothek, bevor banking-import-r28hx verfeinert wird" (spike) — `done/banking-import-y7m4r-fints-sonde-gegen-die-ing.md`
- **banking-import-ns4re** — "Abrufen ohne Toast (R3): Meldungen im Sheet, solange es offen ist; Ergebnis und Fehler nach geschlossenem Sheet in der Meldungsleiste" (feature) — `done/banking-import-ns4re-abrufen-ohne-toast.md`
- **banking-import-vwhfm** — "Einstellungen ohne Toast (R3): „✓ Gespeichert“ am Abschnitt oder Feld, Fehler rot unter dem Feld, Bankstatus und Push-TAN im Abschnitt, alle Texte deutsch" (feature) — `done/banking-import-vwhfm-einstellungen-und-abrufen-ohne-toast.md`
- **banking-import-pknvp** — "Ein YNAB-Übertrag mit gleichem Betrag und Tag gilt beim Import nicht als mögliches Duplikat, weil der Payee nicht passt (DuplicateDetection.fs)" (bug) — `done/banking-import-pknvp-uebertrag-als-moegliches-duplikat.md`
- **banking-import-t4raw** — "Automatisch abrufen im Intervall: ein Hintergrunddienst bucht neue Umsätze direkt ins Kassenbuch, Vorgabe an, alle 360 Minuten, in den Einstellungen abschaltbar, nie eine Push-TAN" (feature) — `done/banking-import-t4raw-zeitgesteuertes-vorbereiten-zur-pruefung.md`
- **banking-import-d0fey** — "Import direkt ins Kassenbuch: „Abrufen“ bucht neue Umsätze ohne Prüfsitzung sofort in Kassenbuch und YNAB als „zu prüfen“, unsichere Duplikate warten im Kassenbuch, der Sync-Ablauf schrumpft auf das Sheet „Abrufen“" (feature) — `done/banking-import-d0fey-import-direkt-ins-kassenbuch.md`
- **banking-import-bftq0** — "Status der Bankverbindung sichtbar, Bank trennen" (feature) — `done/banking-import-bftq0-status-bankverbindung-und-verlustmeldung.md`
- **banking-import-v8n3k** — "Verbindungstest bei Connected prüft über den Umsatzabruf, der Kontenabruf fliegt raus" (bug) — `done/banking-import-v8n3k-verbindungstest-bei-connected-scheitert-vermutlich-am-konten.md`
<!-- done-list:end -->

### Backlog
<!-- backlog-list:start -->
- **banking-import-tjdjg** — "Recherche: Comdirect per FinTS statt REST-API? Liefert FinTS dieselbe Reference wie die REST-API, und wie oft verlangt Comdirect per FinTS eine TAN?" (spike) — `backlog/banking-import-tjdjg-comdirect-per-fints-recherche.md`
- **banking-import-asr13** — "Kann-Sammlung banking-import" (chore) — `backlog/banking-import-asr13-kann-sammlung-banking-import.md`
- **banking-import-r9tfx** — "Verlust der Bankverbindung per Web-Push melden" (feature) — `backlog/banking-import-r9tfx-verlust-der-bankverbindung-per-web-push-melden.md`
<!-- backlog-list:end -->


## Pointers

- Knowledge half (ADRs / research / concepts / BC README) for this BC: `../../knowledge/contexts/banking-import/INDEX.md`
