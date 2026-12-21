---
id: ledger-be7st
title: "Depot-Ansicht, Server: Lesesicht je Wertpapierkonto aus dem jüngsten Depotbestand, Kauf-Kandidat zu „nicht zugeordnet“ und Endpoint „Papier einordnen“"
status: backlog
type: feature
context: ledger
created: 2026-12-21
completed:
depends_on: [banking-import-rrvwj, ledger-zjh7n, ledger-nwd34]
blocks: [ledger-qj7tk]
tags: [kassenbuch, depot, server, api]
related_adrs: [0117]
related_research: [depots-neben-budget-2026-12-18]
prior_art: [ledger-zjh7n, ledger-nwd34]
---

## Why
Die Depot-Ansicht (ledger-qj7tk) braucht Daten und einen Weg, „Papier einordnen“ auszulösen. Heute gibt es dafür keinen
Endpoint: `classifySecurity` und `loadDepotSnapshots` haben keinen Aufrufer in der Produktion, `unassignedTrade` liest nur
die Bewertung. Abgetrennt aus ledger-qj7tk beim Verfeinern am 2026-12-21, damit Server und Oberfläche je für sich prüfbar
sind.

## What
Eine Remoting-Lesesicht je Wertpapierkonto, der Kauf-Kandidat zum Befund „Kauf oder Verkauf nicht zugeordnet“ und ein
Endpoint für „Papier einordnen“. Keine Oberfläche; die baut ledger-qj7tk.

## Acceptance criteria
- [ ] Remoting-Lesesicht der Depot-Ansicht je Wertpapierkonto aus dem jüngsten Depotbestand des Depots, gefiltert auf die ISINs des Kontos (ein frisch eingeordnetes Papier erscheint sofort im neuen Konto, ohne neuen Abruf): je Position Name, WKN, ISIN, Stück, Kurs (je Stück oder in Prozent) mit Kurszeit, Wert, Einstand, Gewinn/Verlust absolut und in Prozent, Marke „neu“; dazu Summen, Datum der letzten nicht gelöschten Bewertung, Kurswert gegenüber Stand, Abruf mit den letzten vier Ziffern der Depotnummer (nie die ganze Nummer), und bei einem Konto im Budget der Befund „Kauf oder Verkauf nicht zugeordnet“ (`Ledger.Depot.unassignedTrade`, Papier, Stückdifferenz, Datum der Basis oder keins, Kauf-Kandidat oder keiner). `loadDepotSnapshots` hat damit seinen Aufrufer. Endpoint-Test über die Remoting-Pipeline.
- [ ] Einstand = Stück × Einstandskurs (`HoldingPosition.CostPrice`), bei Kurs in Prozent Nennwert × Einstandskurs / 100. Fehlt der Einstandskurs, zeigen Einstand und Gewinn/Verlust „–“ und die Summe lässt die Position dort aus.
- [ ] Endpoint „Papier einordnen“ ruft `Ledger.CommandHandlers.classifySecurity` (Validierung `validateSecurityClassification` an der API-Grenze, alle Fehler gesammelt); eine Ablehnung kommt als Liste konkreter Meldungen zurück. Endpoint-Test: „Vermögen“ nimmt die Marke weg, „Neues Konto“ legt ein Budget-Konto an, das danach in der Kontenliste (mit Budget-Achse) und in der Lesesicht mit seiner Position steht.
- [ ] Die Fable.Remoting-Fixtures in `scripts/*.test.mjs` sind im selben Schritt nachgezogen (neue Pflichtfelder, neue Endpoints).
- [ ] **Kauf-Kandidat** (rein, Server, Expecto): BB sucht seit der Basis-Bewertung (ohne Basis: alle Buchungen) auf Konten im Budget außer dem Depot-Konto selbst eine nicht gelöschte Buchung ohne Übertrag und ohne Split, deren Betrag in Gegenrichtung zu Stückdifferenz × aktuellem Wert je Stück passt, mit höchstens 2 % Abstand. Genau ein Treffer: die Lesesicht liefert Buchung und Konto, sonst keinen Kandidaten. Tests: ein Treffer, zwei Treffer, keiner, Treffer knapp über 2 %, Buchung mit Übertrag zählt nicht, Buchung vor der Basis zählt nicht.
- [ ] README ledger: „Papier einordnen“ und das Lesen des Depotbestands haben ihren Aufrufer (Endpoint), Sätze ohne Oberfläche sagen „angezeigt erst mit ledger-qj7tk“; „Kauf oder Verkauf nicht zugeordnet“ nennt Lesesicht und Kauf-Kandidat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117, ledger-zjh7n (Papier einordnen), ledger-nwd34 (Bewertung, `Ledger.Depot.unassignedTrade`).
Entscheidung Roman 2026-12-21: „Zur Buchung ›“ nur bei genau einem Kandidaten, Toleranz 2 %. Keine echten Bestände,
ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich), ISINs in Tests mit Land XX und
gültiger Prüfziffer.
