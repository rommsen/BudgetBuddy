---
id: ledger-zjh7n
title: "Depot einrichten und Papiere einordnen: Depot als Zustand mit Auffangkonto außerhalb des Budgets, Zuordnung ISIN zu Konto, unbekannte ISIN mit Marke „neu“, „Vermögen“ oder „Neues Konto“ ohne Buchung"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-r1w23]
blocks: []
tags: [kassenbuch, depot, wertpapierkonto, zuordnung, backend]
related_adrs: [0117, 0016, 0083]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Ein Bank-Depot speist ein Auffangkonto außerhalb des Budgets (Vermögen) und je Budget-Papier ein eigenes Konto im
Budget. Welche ISIN ins Budget gehört, entscheidet Roman einmal, wenn das Papier neu auftaucht (ADR 0117 Punkt 2,
Nachtrag 2026-12-19 „ein Konto je Budget-Papier“, Nachtrag 2026-12-20 „kein Übertrag über die Budget-Grenze“).

## What
Zustand **Depot** (Bank, Depotnummer nur maskiert angezeigt, Name) mit seinen Wertpapierkonten: genau ein
**Auffangkonto** außerhalb des Budgets und beliebig viele **Budget-Konten**, je eines für genau eine ISIN. Alle Konten
sind `BbOwned`, Art Wertpapierkonto, Anfangssaldo 0, mit Budget-Achse aus `ledger-r1w23`.

- Befehl **„Depot einrichten“** (Bank, Depotnummer, Name): legt Depot und Auffangkonto an (Kontoname = Depotname).
- **Zuordnung ISIN → Konto**: eine ISIN gehört genau einem Konto ihres Depots. Eine unbekannte ISIN kommt ins
  Auffangkonto mit der Marke „neu“ (Funktion für den Depotabruf aus `banking-import-rrvwj`).
- Befehl **„Papier einordnen“** für eine ISIN mit Marke „neu“:
  - „Vermögen“ nimmt die Marke weg, die ISIN bleibt im Auffangkonto.
  - „Neues Konto“ (Name aus der Eingabe, vorbelegt mit dem Namen des Papiers) legt ein Budget-Konto im selben Depot an,
    ordnet ihm die ISIN zu und nimmt die Marke weg. **Keine Buchung**: den Stand bekommt das Konto aus dem Kauf, den
    Roman auf dem Giro als Übertrag auf dieses Konto setzt (geht seit `ledger-fb961`), und aus der Bewertung
    (`ledger-nwd34`).
- Eine eingeordnete ISIN wechselt das Konto nicht. Umhängen und „Zurück ins Vermögen“ gibt es nicht (Nachtrag
  2026-12-20).

Zustand oder Ereignis (ADR 0083): Depot, Konten (Anfangssaldo 0, keine Buchung), Zuordnung und Marke sind Zustand. Die
Task schreibt kein Ereignis.

BB hat heute keinen Befehl, der ein Konto anlegt (Konten entstehen nur über die Einfügungen in `Ledger.Persistence`).
Die Depot-Konten entstehen nur über „Depot einrichten“ und „Neues Konto“. Ein allgemeines „Konto anlegen“ gehört nicht
in diese Task.

Anschluss (für das README_DELTA, Prüffrage „wer ruft das in der Produktion auf?“):
- „Depot einrichten“ ruft erst `banking-import-h6qw5` (Depot in den ING-Einstellungen wählen) auf; bis dahin ohne
  Aufrufer in der Produktion.
- Eine unbekannte ISIN kommt erst mit `banking-import-rrvwj` (Depotabruf) an; bis dahin ohne Aufrufer.
- „Papier einordnen“ bekommt seine Oberfläche mit `ledger-qj7tk` (Dialog „Neues Papier im Depot“); bis dahin ohne
  Aufrufer.

## Acceptance criteria
- [ ] Invarianten rein getestet: eine ISIN gehört genau einem Konto, genau ein Auffangkonto je Depot (außerhalb des
      Budgets), ein Budget-Konto des Depots hält genau eine ISIN, alle Konten eines Depots gehören zu dessen Bank.
- [ ] „Depot einrichten“ legt Depot und Auffangkonto an (`BbOwned`, Wertpapierkonto, außerhalb des Budgets, ohne
      Buchung); dieselbe Depotnummer derselben Bank ein zweites Mal wird abgelehnt.
- [ ] Unbekannte ISIN: landet im Auffangkonto mit Marke „neu“; eine bekannte ISIN bleibt, wo sie ist (beide Fälle getestet).
- [ ] „Vermögen“ nimmt nur die Marke weg; „Neues Konto“ legt Budget-Konto (im Budget, `BbOwned`, Wertpapierkonto) und
      Zuordnung in einem Befehl an und nimmt die Marke weg. Danach ist das Konto in der Sicht „Übertragsziele“
      (`getTransferTargets`) und bekommt keine Buchung.
- [ ] Ablehnung je Regel mit eigenem Fall: ISIN unbekannt, ISIN schon eingeordnet (ohne Marke „neu“), Name leer, Name
      schon vergeben (unter allen Konten des Kassenbuchs).
- [ ] Die Validierung an der API-Grenze sammelt alle Fehler (`src/Server/Validation.fs`).
- [ ] Keine Lockerung von `Validation.checkTransferTargetInLedger`: ein Übertrag auf das Auffangkonto bleibt
      abgelehnt (vorhandener Test bleibt grün, ein Fall mit einem Auffangkonto aus „Depot einrichten“ kommt dazu).
- [ ] README_DELTA nennt jede Fähigkeit ohne Aufrufer in der Produktion mit der Task-Id ihres Anschlusses
      (`npm run check:readme-delta` mit `--unwired banking-import-h6qw5 --unwired banking-import-rrvwj
      --unwired ledger-qj7tk` endet mit Exit 0).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten) mit den Nachträgen vom 19. und 20.12., Spike `ledger-d3p7v`. Keine
echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Verfeinert 2026-12-20 abends gegen `main` (06a0e1fb), Entscheidung Roman: kein Umhängen, kein Übertrag über die
Budget-Grenze. Kauf ins Direkt-Depot ist eine Ausgabe mit Kategorie „Depot“, Verkauf eine Einnahme, Geld zum
Geldmarkt-ETF ein normaler Übertrag zwischen Budget-Konten. Damit entfallen „Position umhängen“, „Zurück ins Vermögen“,
das Übertragspaar beim Umhängen und die offene Frage „Übertrag mit Kategorie“. Abhängigkeiten `ledger-fb961` und
`budgeting-wbvzn` entfallen (beide erledigt, für diese Task ohne Bedeutung).

Kann-Sammlung `ledger-k4n2s`, Zeile zum Zuletzt-Chip mit Ziel außerhalb (Review ledger-fb961): mit dem Auffangkonto
gibt es das erste Konto außerhalb, ein Chip kann es aber nur als Ziel tragen, wenn vorher ein Übertrag dorthin ging,
und den gibt es nicht. Bleibt ohne Wirkung.
