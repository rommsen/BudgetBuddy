---
id: banking-import-khyrs
title: "Consors im Server: Zugang verschlüsselt, Zustand „TAN nötig“, Depotbestand im Abruflauf"
status: backlog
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
- [ ] Kennung (Ziffern, ohne Leerzeichen) und PIN liegen verschlüsselt in den Einstellungen. Ohne Verschlüsselungsschlüssel speichert BB
      sie nicht. Keine davon steht in `AppSettingsView` oder einem Fehlertext (`SettingsSecretsTests`).
- [ ] „Zugangsdaten speichern“ verwirft Sperre und „TAN nötig“.
- [ ] Verbinden ohne TAN liefert die Depots oder setzt „TAN nötig“. Verbinden mit TAN liefert die Depots, ist schon eines gewählt, auch den Bestand.
- [ ] Bei „TAN nötig“ ruft weder der automatische Abruf noch „Abrufen“ Consors an. Der Lauf zeigt für Consors „TAN nötig“, ING und Comdirect laufen.
- [ ] Eine abgelehnte TAN lässt „TAN nötig“ stehen, eine abgelehnte PIN sperrt wie bei der ING. Je Eingabe genau ein Aufruf.
- [ ] Der Bestand geht wie der der ING ins Kassenbuch: Auffangkonto außerhalb des Budgets, Bestand je Tag, Bewertung einmal im Monat.
- [ ] Reihenfolge ING, Consors, Comdirect. Ein Lauf nur mit Consors ist möglich. Sitzung und Verlauf tragen Consors je Lauf.
- [ ] Dieselbe Depotnummer bei zwei Banken geht, ein Depot der ING nimmt nie einen Bestand von Consors und umgekehrt.
- [ ] Fehlertexte des MT535-Lesers nennen die Bank, von der das Dokument kommt.
- [ ] BBs Leser für Consors unterscheidet an den Vertragsdateien TAN nötig, TAN abgelehnt, PIN abgelehnt und Erfolg (`FintsSidecarContractTests`).
- [ ] Je neuem Endpoint eine Zeile in `RemotingEndpointNegativeTests`, Fixtures in `scripts/*.test.mjs` mitgezogen.
- [ ] READMEs von `banking-import` und `ledger` nachgezogen.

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
