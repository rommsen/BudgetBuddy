---
id: ledger-zjh7n
title: "Depot einrichten und Papiere einordnen: Depot als Zustand mit Auffangkonto außerhalb des Budgets, Zuordnung ISIN zu Konto, unbekannte ISIN mit Marke „neu“, „Vermögen“ oder „Neues Konto“ ohne Buchung"
status: done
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

## Verifier note (iteration 1)

REASONS:
- Check 5 (README-Abgleich über BCs): `.agentheim/knowledge/contexts/budgeting/README.md:142` (Bullet **Übertrag über die Budget-Grenze**) sagt noch „Wie BB einem Übertrag eine Kategorie gibt, ist offen (ADR 0118, ledger-zjh7n).“ und „Heute legt niemand ein Konto außerhalb an (erst mit ledger-zjh7n), …“. Beides ist nach dieser Task falsch (ADR 0117 Nachtrag 2026-12-20; das erste Konto außerhalb kommt erst mit banking-import-h6qw5). Die ledger-README wird im Delta nachgezogen, die budgeting-README nicht; nach der Integration widersprechen sich beide.
- Kleiner Punkt im ledger-Body **Budget-Grenze**: der neue letzte Satz „Die Regeln oben greifen nur, wenn ein gespiegeltes Konto außerhalb des Budgets einen alten Übertrag trägt.“ beschreibt einen Fall, den es in der Produktion nicht gibt (Migration und Spiegel setzten jedes gespiegelte Konto auf „im Budget“, nur `Ledger.Depot.setUpDepot` legt ein `OutsideBudget`-Konto an). Umformulieren oder streichen.
- Bestanden: `./verify.sh` PASS (dotnet 6562, node 465), `check:readme-delta` Exit 0, Diff nur `src/Server/**` und `src/Tests/**`, jedes Kriterium hat einen Test, `checkTransferTargetInLedger` unverändert, Dapper-Zeilen `[<CLIMutable>]`, keine echten ISINs.

SUGGESTED_FIX: Ein zweites Delta für budgeting (`.worktrees/.results/ledger-zjh7n.delta-budgeting.iter-2.json`, im OUTCOME genannt), das den Bullet **Übertrag über die Budget-Grenze** ersetzt, passend zum ledger-Body **Budget-Grenze** (kein Übertrag mit Kategorie, dauerhaft nach dem Nachtrag, erstes Konto außerhalb erst mit banking-import-h6qw5), geprüft mit `npm run check:readme-delta -- --bc budgeting … --unwired banking-import-h6qw5`. Den letzten Satz des ledger-Bodys **Budget-Grenze** umformulieren oder streichen. Code und Tests bleiben; ändert sich nur der RESULT-Block, gilt nach CLAUDE.md das `VERIFY: PASS` der Iteration 1 weiter.

ITERATION_HINT: likely-fixable

## Outcome

Depot einrichten und Papiere einordnen gebaut, nur Server, ohne Änderung an `src/Shared` und ohne Endpoint (die Oberfläche kommt mit ledger-qj7tk).

- Reines Modell `src/Server/Ledger/Depot.fs` (neu, `Ledger.Depot`): `Depot` (Bank `IngBank`, Depotnummer ohne Leerzeichen, Name, `CatchAllAccountId`), `SecurityAssignment` (ISIN, Konto, Name des Papiers aus dem Abruf, Marke `IsNew`), `DepotState`. Entscheidungen `setUpDepot` (Depot und Auffangkonto: BB-eigenes Wertpapierkonto außerhalb des Budgets, Name des Depots), `assignUnknownSecurities` (unbekannte ISIN ins Auffangkonto mit Marke „neu“, bekannte bleibt, doppelte ISIN im Abruf einmal) und `classifySecurity` (`KeepAsWealth` nimmt die Marke weg, `OpenBudgetAccount name` legt ein BB-eigenes Wertpapierkonto im Budget an und ordnet die ISIN zu). Ablehnungen gesammelt: Depotnummer derselben Bank doppelt, Papier unbekannt, schon eingeordnet (kein Umhängen), Name unter allen Konten vergeben (auch geschlossene, ohne Rücksicht auf Schreibweise).
- Prüfung an der Grenze in `src/Server/Validation.fs`: `validateDepotSetUp` (Depotnummer, Name) und `validateSecurityClassification` (ISIN mit Prüfziffer über `Server.Ing.Mt535.isValidIsin`, Name bei „Neues Konto“), je alle Fehler gesammelt. Der Kommentar an `transferAccountNotBudgetText` sagt jetzt „dauerhaft“ (Nachtrag 2026-12-20); `checkTransferTargetInLedger` ist unverändert.
- Persistenz in `src/Server/Ledger/Persistence.fs`: Tabellen `ledger_depots` (`UNIQUE (bank, depot_number)`) und `ledger_depot_securities` (Schlüssel Depot und ISIN), `loadDepots`, `loadDepotState`, `saveDepotSetUp` und `saveSecurityAssignments` (neues Konto und Zuordnung in einer Transaktion). Zustand ohne Ereignis (ADR 0083), keine Buchung.
- Befehle in `src/Server/Ledger/CommandHandlers.fs` unter der Schreib-Sperre: `setUpDepot`, `recordDepotSecurities` (für den Depotabruf), `classifySecurity`; unbekanntes Depot meldet „Das Depot ist nicht bekannt.“.
- Tests `src/Tests/LedgerDepotTests.fs` (18): rein je Invariante und Ablehnung, Validierung mit gesammelten Fehlern, Befehle gegen die In-Memory-DB (Depot und Auffangkonto gespeichert ohne Buchung, zweite Depotnummer abgelehnt, Papier aus dem Abruf und zweiter Abruf, „Neues Konto“ steht in `getTransferTargets`, das Auffangkonto nicht, Übertrag auf und vom Auffangkonto bleibt über `checkTransferTargetInLedger` abgelehnt, jede Ablehnung mit eigenem Fall und unverändertem Zustand danach).
- Eigene Festlegungen, die die Task offen ließ: der Name ist auch bei „Depot einrichten“ eindeutig (gleiche Regel wie bei „Neues Konto“, das Auffangkonto ist ein Konto); die Depotnummer wird ohne Leerzeichen verglichen und gespeichert; der Name des Papiers aus dem Abruf steht an der Zuordnung (Vorbelegung für „Neues Konto“ in ledger-qj7tk).
- `./verify.sh`: VERIFY: PASS (dotnet 6562 grün, node 465 grün) aus Iteration 1. Iteration 2 ändert nur den RESULT-Block und die Delta-Dateien, kein Pfad im Worktree; das `VERIFY: PASS` aus Iteration 1 gilt weiter (CLAUDE.md, Ausnahme für eine Wiederholung nach Verifier-FAIL).
- README_DELTA: `npm run check:readme-delta -- --bc ledger --delta .worktrees/.results/ledger-zjh7n.delta-ledger.iter-2.json --unwired banking-import-h6qw5 --unwired banking-import-rrvwj --unwired ledger-qj7tk` endet mit Exit 0. Nachgezogen sind die Sätze „erst mit ledger-zjh7n“ in **Konto**, **Unkategorisiertes je Monat**, **Saldo der Konten im Budget zum Monatsende** und **Budget-Grenze** (dort auch die erledigte Frage „Übertrag mit Kategorie“), der Actor Roman (Kauf ins Vermögen als Ausgabe, Nachtrag 2026-12-20) und das Aggregat **Konto** (Depot-Regeln; ein eigener Aggregat-Bullet geht per Delta nicht, Prüfung 4). Ganz nachlesen: `## Key commands` DepotEinrichten: passt (der neue Eintrag selbst). Delta-Dateien: `.worktrees/.results/ledger-zjh7n.delta-ledger.iter-2.json` (gleich dem Block README_DELTA; gegenüber Iteration 1 ist im Body **Budget-Grenze** der letzte Satz über ein gespiegeltes Konto außerhalb ersetzt durch „Die Regeln oben werten damit nur Überträge aus, die es auf einem Konto außerhalb schon gibt; heute gibt es keinen.“, Exit 0 mit den drei `--unwired`) und `.worktrees/.results/ledger-zjh7n.delta-budgeting.iter-2.json` für den BC budgeting (Verifier-Note Iteration 1): ersetzt im Bullet **Übertrag über die Budget-Grenze** den Satz „Wie BB einem Übertrag eine Kategorie gibt, ist offen (ADR 0118, ledger-zjh7n).“ (BB legt einen solchen Übertrag nie an, Sperre dauerhaft nach ADR 0117 Nachtrag 2026-12-20) und „Heute legt niemand ein Konto außerhalb an (erst mit ledger-zjh7n) …“ (erstes Konto außerhalb erst mit banking-import-h6qw5, „Depot einrichten“ bis dahin ohne Aufrufer in der Produktion); `npm run check:readme-delta -- --bc budgeting --delta … --unwired banking-import-h6qw5` endet mit Exit 0, Prüfung 7 ohne Treffer, ganz nachlesen: keine Einträge. Suche nach „ledger-zjh7n“ und „Übertrag mit Kategorie“ in allen READMEs unter `.agentheim/knowledge/contexts/` und in der Context-Map: Treffer nur in ledger (im Delta nachgezogen) und budgeting (eigenes Delta), kein weiterer BC.
- Kann-Kandidat (kein Ticket): der Nutzersatz „Ein Konto außerhalb des Budgets kann noch an keinem Übertrag teilnehmen.“ trägt noch das „noch“, obwohl die Sperre nach dem Nachtrag 2026-12-20 dauerhaft ist; unverändert gelassen, weil er in der README an zwei Stellen zitiert ist und die Task keine Textänderung verlangt.
