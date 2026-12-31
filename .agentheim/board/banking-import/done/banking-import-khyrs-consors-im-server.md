---
id: banking-import-khyrs
title: "Consors im Server: Zugang verschlüsselt, Zustand „TAN nötig“, Depotbestand im Abruflauf"
status: done
type: feature
context: banking-import
created: 2026-12-31
completed:
depends_on: [banking-import-x8aj9]
blocks: [banking-import-nqgt0]
tags: [consors, depot, tan, abruf, einstellungen, backend]
related_adrs: [0126, 0102, 0103, 0114, 0117]
related_research: []
prior_art: [banking-import-krjey, banking-import-h6qw5, banking-import-rrvwj]
---

## Why
Zweiter Teil von banking-import-nqgt0 (Consors-Depot in BB abrufen): Zugang, Zustand und Abruf ohne Oberfläche.

## What
Einstellungen, Endpoints und Abruflauf für Consors nach ADR 0126 Punkte 3 bis 7. Der Client bekommt nur, was der Compiler verlangt (neuer Fall in
`ImportBank`), die Karte kommt mit banking-import-nqgt0.

## Acceptance criteria
- [x] Kennung (Ziffern, ohne Leerzeichen) und PIN liegen verschlüsselt in den Einstellungen. Ohne Verschlüsselungsschlüssel speichert BB
      sie nicht. Keine davon steht in `AppSettingsView` oder einem Fehlertext (`SettingsSecretsTests`).
- [x] „Zugangsdaten speichern“ verwirft Sperre und „TAN nötig“.
- [x] Verbinden ohne TAN liefert die Depots oder setzt „TAN nötig“. Verbinden mit TAN liefert die Depots, ist schon eines gewählt, auch den Bestand.
- [x] Bei „TAN nötig“ ruft weder der automatische Abruf noch „Abrufen“ Consors an. Der Lauf zeigt für Consors „TAN nötig“, ING und Comdirect laufen.
- [x] Eine abgelehnte TAN lässt „TAN nötig“ stehen, eine abgelehnte PIN sperrt wie bei der ING. Je Eingabe genau ein Aufruf.
- [x] Der Bestand geht wie der der ING ins Kassenbuch: Auffangkonto außerhalb des Budgets, Bestand je Tag, Bewertung einmal im Monat.
- [x] Reihenfolge ING, Consors, Comdirect. Ein Lauf nur mit Consors ist möglich. Sitzung und Verlauf tragen Consors je Lauf.
- [x] Dieselbe Depotnummer bei zwei Banken geht, ein Depot der ING nimmt nie einen Bestand von Consors und umgekehrt.
- [x] Fehlertexte des MT535-Lesers nennen die Bank, von der das Dokument kommt.
- [x] BBs Leser für Consors unterscheidet an den Vertragsdateien TAN nötig, TAN abgelehnt, PIN abgelehnt und Erfolg (`FintsSidecarContractTests`).
- [x] Je neuem Endpoint eine Zeile in `RemotingEndpointNegativeTests`, Fixtures in `scripts/*.test.mjs` mitgezogen.
- [x] READMEs von `banking-import` und `ledger` nachgezogen.

## Notes
`IngSettings` und `IngImport` sind auf die ING zugeschnitten (Konten, Stichtage, CAMT). Für Consors ein eigenes schmales Modul, geteilt wird nur, was gleich ist
(Sperre, Anmelde-Gate, Ablegen des Bestands).

**Aus banking-import-x8aj9 (Sidecar, Vertrag in `fints-sidecar/README.md`, „TAN bei Consors“):**
- `tanRequired` ohne 9xxx bei `stage` `tan`: TAN nötig. Mit 9xxx dort: TAN abgelehnt. Ohne `tanRequired` und 9xxx bei `sync`, `init` oder `tan`: Anmeldung abgelehnt.
  `loginRejectionCodes` kennt die Stufe `tan` noch nicht.
- Das Consors-Depot kommt mit `iban` `null`, `judgeAccounts` verlangt eine IBAN. Consors braucht einen eigenen Leser.
- Lehnt die Bank HKWPD ab, ist `depotFound` `false` und die 9xxx steht in `order`: erst `order` lesen, dann `depotFound`. Verlangt sie für HKWPD selbst eine TAN, ist es
  `bank-dialog-failed`.
- Der Sidecar arbeitet Aufrufe beider Banken nacheinander ab (Sperre in `app.py`). Hängt Consors, wartet ein Aufruf der ING mit; BB gibt nach 5 Minuten auf.
- Der Kommentar zu `Stage` in `FintsSidecarClient.fs` nennt die Stufe `tan` noch nicht.
- Die TAN muss 4 bis 9 Ziffern haben, sonst 400. BB prüft das vor dem Aufruf mit einem eigenen Satz.

## Outcome

Consors im Server gebaut nach ADR 0126 Punkte 3 bis 7, ohne Oberfläche. Kern ist `src/Server/Consors/ConsorsDepot.fs`. Der Abruflauf ist angeschlossen, aber bis zur Karte aus banking-import-nqgt0 (Consors-Depot in BB abrufen) kann niemand Zugangsdaten eintragen. Kein Aufruf dieses Codes lief gegen die echte Consorsbank.

**Vertrag für banking-import-nqgt0** (`src/Shared/Domain.fs`, `src/Shared/Api.fs`)
- `AppSettingsView.Consors` (`ConsorsSettingsView`): Kennung und PIN gesetzt ja/nein, gewähltes Depot (`ChosenDepot`), Sperre, `TanNeededSince`, `SidecarConfigured`. Steht eine Sperre, geht sie „TAN nötig“ vor. Ein unlesbar gespeicherter Zustand kommt mit Jahr 1.
- `saveConsorsCredentials`, `testConsorsConnection` („Verbindung testen“), `connectConsorsWithTan` („Mit TAN anmelden“), `saveConsorsDepot` (`None` wählt ab).
- `ConsorsConnection`: `ConsorsConnected` (Depots ohne Depotnummer, Ausgang des Bestands), `ConsorsTanNeeded`, `ConsorsTanRejected`. Sperre, unklarer Ausgang und Eingabefehler kommen als `SettingsError`.
- Das letzte Ergebnis steht je Lauf in `SyncSession.Banks`.
- Consors bucht nichts, der Client behandelt es aber noch wie eine buchende Bank. nqgt0 muss diese Stellen anfassen: `bankLines` („0 neu“ statt „Bestand aktuell“), `resultSentence` („Von Consors gibt es keine neuen Umsätze.“), `fetchSubtitle`, `lastImportByBank` (Übersicht) und `lastSuccessfulFetches` (Kassenbuch).

**Entscheidungen**
- **TAN mit gewähltem Depot:** Der eine Aufruf holt den Bestand (`/v1/holdings`), die Depots zur Auswahl kommen aus der gespeicherten Liste. Ein zweiter Aufruf bräuchte eine zweite TAN oder die ungemessene Ausnahme. Ohne gewähltes Depot holt er die Kontenliste.
- **Genau ein Depot** ist wählbar, aus demselben Grund.
- **Unklarer Ausgang** (Zeitlimit, Dialog abgebrochen, Dienst weg, unlesbar) wie bei der ING: keine Sperre, „TAN nötig“ unverändert, keine Wiederholung, der Satz nennt die Unklarheit. Der nächste fällige Lauf fragt wieder, sofern „TAN nötig“ nicht steht.
- **Abweichung von der ING:** „Abrufen“ von Hand hebt bei Consors auch eine Sperre ohne 9942 nicht auf. Es ruft alle Banken ab und schickte sonst jedes Mal dieselbe abgelehnte PIN mit. Aufheben können sie ein gelungener Verbindungstest, eine gelungene Anmeldung mit TAN und neue Zugangsdaten.
- **Neue Zugangsdaten** heißt wie bei der ING: eine eingegebene PIN oder eine andere Kennung. Speichern mit leeren Feldern lässt Sperre und „TAN nötig“ stehen.
- **„TAN nötig“ im Lauf** ist `BankSkipped TanNeeded`, auch in dem Lauf, in dem die Bank die TAN verlangt. So wird die Zeile nie rot. War Consors die einzige gefragte Bank eines automatischen Laufs, steht dieser Lauf nicht in der Historie.
- Lehnt die Bank nach der Anmeldung nur den Depotabruf ab, gilt die Anmeldung als gelungen und „TAN nötig“ endet.

Falls gewünscht als Nachtrag zu ADR 0126: die Abweichung bei „Abrufen“ (Punkt 5), ein Aufruf je TAN mit Bestand statt Kontenliste und genau ein Depot (Punkt 2 und 7).

**Geteilt mit der ING**
- `src/Server/Ing/FintsSettings.fs`: Sperre, gespeicherte JSON-Werte, Depotsicht. `src/Server/Ing/DepotHoldings.fs`: MT535 lesen und ins Kassenbuch geben. Beides aus `IngSettings` und `IngImport` herausgezogen.
- Was beide nutzen, heißt nicht mehr nach der ING, etwa `BankLoginBlock`, `BankLoginGate`, `WrongPassword`, `DepotOffer`, `validateDepotChoices`. Das macht einen großen Teil des Diffs in den Tests aus. Gespeicherte Werte sind unverändert, ein Test liest den alten Text der Sperre.
- Ein vor dem Deploy geöffneter Client kann nach dem ersten neuen Lauf die Historie nicht lesen (neuer Fall `Consors`), bis er neu lädt.

**Sichtbar schon jetzt:** Im Sheet „Abrufen“ steht je Lauf eine graue Zeile „Consors, übersprungen, nicht eingerichtet“, wie bei jeder nicht eingerichteten Bank. Im Client sonst nur, was der Compiler verlangte. Fixtures in `scripts/` tragen `Consors` und die Zeile in `Banks`; die Sweeps sind nicht gelaufen.

**Belege**
- Gate: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-khyrs.gate.log`, `VERIFY: PASS` (dotnet 8074 grün, node 604 grün). Danach keine Datei geändert.
- Neu: `src/Tests/ConsorsDepotTests.fs` (40 Fälle, zählt die Aufrufe an den Dienst). Erweitert: `FintsSidecarContractTests`, `FetchRunTests` (Aufzählung über Consors, 200 Läufe), `SettingsSecretsTests`, `RemotingEndpointNegativeTests` (4 Zeilen), `StructureGuardTests`, `NetworkCallGuardTests`, `IngMt535Tests`, `IngImportTests`, `FetchSheetTests`, `IngSettingsTests`.
- Die neuen Tests entstanden nach dem Code, nicht davor. Gegenprobe deshalb mit 23 Mutanten in einer Kopie: 22 rot. Der eine Überlebende (Satz bei zwei Depots mit denselben letzten vier Ziffern) bekam einen Test und ist damit rot.

**README-Deltas**, alle durch `check:readme-delta` mit Exit 0 (banking-import und ledger mit `--unwired banking-import-nqgt0`), ohne Ausnahmen:
- banking-import im Block, Handänderungen auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-khyrs.hand-banking-import.md`
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-khyrs.delta-ledger.iter-1.json` mit `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-khyrs.hand-ledger.md`
- infrastructure (Satz zum Egress „bis banking-import-khyrs“): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-khyrs.delta-infrastructure.iter-1.json`
- Ganz nachlesen: ledger *PapiereAusDemAbrufZuordnen* passt, *PapierEinordnen* passt. banking-import und infrastructure ohne Einträge.


**Kann-Sammlung banking-import**
- Scheitert das Speichern von „TAN nötig“, fragt der nächste Lauf die Bank noch einmal. Ein Fehlversuch ist das nicht, anders als bei der Sperre merkt sich BB den Zustand aber nicht im Speicher.
- Speichert Roman neue Zugangsdaten, während ein Aufruf mit den alten läuft, setzt dessen Ablehnung danach wieder die Sperre. Bei der ING ist es genauso.

**Verifier:** PASS in Iteration 1, dazu fünf eigene Mutanten, alle rot. Der README-Satz zu den Fehlern im **Consors-Abruf** wurde vor der Integration genauer gefasst. Die drei Abweichungen
vom Wortlaut von ADR 0126 stehen dort als Nachtrag, die zu „Abrufen“ und der Sperre braucht noch Romans Bestätigung. `check:readme-delta` für ledger und infrastructure braucht
`--also banking-import=<delta>`, weil Prüfung 9 sonst die alten Namen in der README von banking-import meldet.

**Nach dem Review (2026-12-31):**
- „TAN nötig“ ist ein Ja oder Nein, `TanNeeded` ersetzt `TanNeededSince`, `ConsorsTanNeeded` und `ConsorsTanRejected` tragen keinen Zeitpunkt mehr.
- Sperre und „TAN nötig“ schließen sich aus. Eine Antwort ohne Dokument ist kein leeres Depot (`HoldingsNotDelivered`). Die gespeicherte Depotliste liest BB vor dem Aufruf, ein Schreibfehler
  danach kostet weder das Urteil der Bank noch den Bestand.
- Elf fehlende Tests ergänzt, drei umgeschrieben. Gegenprobe mit 13 Mutanten, alle rot.
