---
id: ledger-tfcyr
title: "Geldmarkt-ETF und Direkt-Depot glattziehen: Papiere einordnen, Einstand per Übertrag vom Extra-Konto (ING-Tagesgeld) aufs Konto Geldmarkt-ETF, erste Bewertung, danach stimmt der Bankvergleich aller drei Konten"
status: backlog
type: chore
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-zhcmq, banking-import-rrvwj, ledger-nwd34, ledger-qj7tk]
blocks: []
tags: [kassenbuch, depot, glattziehen, extra-konto]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Das Kassenbuch-Konto des Extra-Kontos weicht vom Bankstand genau um den Einstand des Geldmarkt-ETF ab (Befund 2026-12-18, ADR 0117 Punkt 9).

## What
Roman macht das in BB selbst, nach dem Deploy von ledger-qj7tk (Depot-Ansicht); kein Worker, kein Code. Der Conductor
schreibt die Anleitung in die Prüfliste und prüft danach an einer Lesekopie der Produktion.

1. Depot-Ansicht des Direkt-Depots (Auffangkonto) öffnen. Den Geldmarkt-ETF über „Neues Papier im Depot“ als „Neues
   Budget-Konto“ einordnen (Name „Geldmarkt-ETF“), jedes übrige Papier als „Vermögen“.
2. „Neue Buchung“: Ausgabe auf dem Extra-Konto (ING-Tagesgeld), Übertrag auf „Geldmarkt-ETF“, Betrag = Einstand des
   Geldmarkt-ETF (Σ Stück × Einstandskurs, steht nach Schritt 1 in der Depot-Ansicht unter „Einstand“), Datum der Tag
   des ersten Depotabrufs, Memo „Einstand Geldmarkt-ETF übernommen“. Auf „Geldmarkt-ETF“ gibt es keine
   Buchung, mit der der Übertrag sich verbinden könnte; BB legt die Gegenbuchung an.
3. „Abrufen“ (oder auf den nächsten Abruf warten). Die Bewertungen schreibt „Depotbestand beobachten“ von selbst.

Die Reihenfolge von 2 und 3 ist unkritisch: Bis der Übertrag steht, gilt der Geldmarkt-ETF als „Kauf nicht zugeordnet“
ohne Basis-Bewertung, die Bewertung ergibt 0 Cent und entsteht nicht (ledger-nwd34, `valueAccount`). Mit dem Übertrag
bucht die nächste Bewertung Marktwert minus Einstand (Ausgleich `Full`) nach „Zu verteilen“. Das Direkt-Depot braucht
keine Anfangsbuchung und keinen Übertrag: seine erste Bewertung bucht den ganzen Marktwert der eingeordneten Papiere ohne
Budget-Wirkung (ADR 0117 Nachtrag 2026-12-21 Punkt 4).

## Acceptance criteria
- [ ] Alle Papiere des Depots sind eingeordnet, keins trägt mehr die Marke „neu“.
- [ ] Der Bankvergleich des Extra-Kontos zeigt „Bank stimmt“.
- [ ] Nach dem nächsten Abruf: „Geldmarkt-ETF“ und „Direkt-Depot“ haben je eine Bewertung, ihr Bankvergleich zeigt
      „Bank stimmt“ (Stand = Summe der Positionswerte am Kurszeitpunkt der Bewertung).
- [ ] „Zu verteilen“ ändert sich nur um die erste Bewertung des Geldmarkt-ETF (Marktwert minus Einstand); die
      Bewertung des Direkt-Depots wirkt nicht aufs Budget.
- [ ] Ein Punkt (d) in der Prüfliste mit der Anleitung oben.
- [ ] Stößt Roman dabei an eine Grenze der Oberfläche (etwa: Übertragsziel fehlt, Datum nicht wählbar), wird sie eine
      eigene Task; diese bleibt bis dahin offen.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Anfangsbuchung des Direkt-Depots (2026-12-20): `ledger-fb961` lässt die Buchung ohne Ziel auf einem BB-eigenen Konto
außerhalb des Budgets zu (Handler-Test, ohne Anteil an „ohne Kategorie“), `ledger-zhcmq` bietet das Konto in der
Konto-Auswahl von „Neue Buchung“ an.

Nachtrag 2026-12-21 (Verfeinerung ledger-nwd34, Blick in eine Lesekopie der Produktion): die Abweichung des Extra-Kontos
ist genau der Einstand des Geldmarkt-ETF; die Aktienkäufe ins Direkt-Depot stehen schon als Ausgaben „Depot“ auf dem
Extra-Konto. Die Anfangsbuchung des Direkt-Depots entfällt (Roman). Alle Papiere tragen heute die Marke „neu“; sie
zählen in der Bewertung nicht, bis Roman sie einordnet, deshalb hängt diese Task an ledger-qj7tk.

Verfeinert 2026-12-21 abends gegen `main` (e45b8653): Anfangsbuchung des Direkt-Depots aus dem Text genommen (entfällt
seit dem Nachtrag vom Vormittag). Am Code geprüft: „Papier einordnen“ stellt das neue Konto in die Sicht
„Übertragsziele“ (`classifySecurity`), „Neue Buchung“ bietet es damit als Übertragsziel an; die Bewertung eines
Budget-Kontos ohne Basis und ohne Übertrag ergibt 0 (`Ledger.Depot.valueAccount`, Zweig `PriceEffectOnly` ohne Basis).
Kein `./verify.sh`-Kriterium mehr, weil kein Code entsteht. Bleibt in `backlog/`, bis ledger-qj7tk deployt ist: `work`
würde sonst einen Worker darauf ansetzen, der weder die Produktion noch Romans Oberfläche erreicht.
