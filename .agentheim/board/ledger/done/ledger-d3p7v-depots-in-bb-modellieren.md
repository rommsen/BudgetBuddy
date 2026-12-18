---
id: ledger-d3p7v
title: "Depots in BB modellieren: ADR 0117 nachziehen (Nachträge zu ADR 0016, 0102, 0103, 0114, Vision, Context-Map, READMEs, Fahrplan); Bau in 13 Tasks"
status: done
type: chore
context: ledger
created: 2026-12-18
completed:
depends_on: []
blocks: [banking-import-vypb5, banking-import-g8j9q, ledger-fb961, ledger-r1w23, budgeting-wbvzn, ledger-zjh7n, banking-import-h6qw5, banking-import-rrvwj, ledger-nwd34, ledger-tfcyr, ledger-qj7tk, ledger-xk67j, banking-import-krjey]
tags: [depot, wertpapier, geldmarkt-etf, bewertung, vermoegen, fints, skizze, research]
related_adrs: [0117, 0016, 0063, 0102, 0103, 0114]
related_research: [ing-fints-anbindung-2026-11-06, depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-zm0zx]
---

## Why
Roman will die Depots in BB holen, zuerst das ING-Direkt-Depot, später auch Consors. Anlass: Das Extra-Konto zeigt
nicht den Wert, mit dem Roman rechnet. Er nutzt den Geldmarkt-ETF als Ersatz für Tagesgeld, also ist das Geld darin
Budget-Geld, es liegt aber im Depot. Heute läuft der ETF als manuelles YNAB-Konto, das BB spiegelt (Vision, „The
problem“ Punkt 1).

Roman (2026-12-18): Ein Depot ist eine neue Kategorie in BB, das braucht tiefere Modellierung mit Skizzen. Offen
ist, wie die Informationen sinnvoll dargestellt werden und was man damit überhaupt tun können soll.

## What
Verfeinert am 2026-12-18 mit Roman: Research (zwei Berichte, Review PASS), Entscheidungen in ADR 0117 (Depots als
Wertpapierkonten im Kassenbuch, Bestand aus dem Bankabruf, Bewertung einmal im Monat als Buchung), Bau in 13 Tasks.
Diese Task zieht nur noch die Texte nach, damit kein Dokument dem ADR widerspricht. Kein Code.

Bau-Tasks (Reihenfolge: A und B parallel, dann C, dann D; die Consors-Sonde läuft unabhängig):
- A: `banking-import-vypb5` (Sidecar HKWPD), `banking-import-g8j9q` (MT535 lesen)
- B: `ledger-fb961` (BB-eigenes Konto als Übertragsziel), `ledger-r1w23` (Budget-Achse am Konto),
  `budgeting-wbvzn` (Übertrag über die Budget-Grenze), `ledger-zjh7n` (Depot einrichten und Positionen zuordnen)
- C: `banking-import-h6qw5` (Depot in den ING-Einstellungen, Skizze), `banking-import-rrvwj` (Depotabruf im
  Abruflauf), `ledger-nwd34` (Bewertungsbuchung einmal im Monat)
- D: `ledger-tfcyr` (Glattziehen mit Roman), `ledger-qj7tk` (Depot-Ansicht, Skizze), `ledger-xk67j` (Vermögen und
  Verlauf, Skizze)
- unabhängig: `banking-import-krjey` (Consors-Sonde)

Nachzuziehen:
1. ADR 0016: Nachtrag mit Verweis auf ADR 0117 (Art „Wertpapierkonto mit Budget-Geld“ fällt weg, Budget-Achse,
   Kursquelle und `StückzahlPflegen` entfallen, Nachtrag 2026-12-06 zu `BbOwned` aufgehoben).
2. ADR 0102 Punkt 2: Endpunkt `/v1/holdings`. ADR 0103: Reihenfolge Konten, Depots, Comdirect. ADR 0114 Punkt 1:
   Depot-Konten mit Bankstand. Je ein datierter Nachtrag mit Verweis.
3. Vision: Non-goal „Depot-Vermögenssicht“ wird Ziel (ohne Junior-Depots, Consors erst nach Sonde); Open question
   „Kursquelle für den Geldmarkt-ETF“ gelöst (nur HKWPD); neu „Consors-Depot: Sonde offen“.
4. Context-Map: Seed `wealth` streichen; „ledger → Kursquelle (extern)“ ersetzen durch „banking-import → ledger:
   Depotbestand“; Zweck von `banking-import` um Depotbestände (ING HKWPD) ergänzen.
5. README `ledger`: Eintrag „Konto“ mit Arten Bankkonto, Bar, Wertpapierkonto und der Budget-Achse; Actor
   „Kursquelle“ und „Roman pflegt die Stückzahl“ fallen weg (per README_DELTA, mit `npm run check:readme-delta`).
6. Fahrplan: Zeile „ING-Depot per FinTS … bis dahin kein Ticket“ ersetzen durch die Kette oben; „Stand“ nachziehen.

## Acceptance criteria
- [x] Research-Bericht unter `.agentheim/knowledge/research/` mit Review, verlinkt in dieser Task.
- [x] Entscheidung, wie Budget-Geld (Geldmarkt-ETF) und Vermögen im selben Depot getrennt werden: ADR 0117 Punkt 1 bis 3.
- [x] Entscheidung zu Bewertung und Abruftakt: ADR 0117 Punkt 5 und 6.
- [x] Entscheidung, ob ein Depot ein Konto ist: Wertpapierkonto, ADR 0117 Punkt 1 und 2.
- [x] Entscheidung zu `wealth`: entfällt, alles in `ledger` und `banking-import`.
- [x] Weg zum Glattziehen des Extra-Kontos entschieden, Bau-Task `ledger-tfcyr`.
- [x] Bau-Tasks angelegt (13, siehe oben). Die Skizzen gehören in die Bau-Tasks `banking-import-h6qw5`,
      `ledger-qj7tk` und `ledger-xk67j` (Ablage unter deren Id), nicht in diese Task.
- [x] Nachträge in ADR 0016, 0102, 0103 und 0114 mit Verweis auf ADR 0117.
- [x] Vision und Context-Map wie unter „Nachzuziehen“ 3 und 4.
- [x] README `ledger` per README_DELTA, `npm run check:readme-delta -- --bc ledger --delta <datei>` endet mit Exit 0.
- [x] Fahrplan-Zeile ersetzt, `grep -n "bis dahin kein Ticket" .agentheim/knowledge/fahrplan.md` findet die alte Zeile nicht mehr.
- [x] `grep -rn "Depots als Vermögen sind kein Konto" .agentheim/knowledge` trifft nur noch ADR 0016 mit Nachtrag.

## Notes
**Ursprünglicher Spike** (bis 2026-12-18): Research, Struktur, Bewertung, Glattziehen, mehrere Depots, Ort im Kontextmodell und Skizzen. Die Fragen sind beantwortet, siehe ADR 0117 und die Befunde unten.

**Befund der Depot-Sonde vom 2026-12-18** (HKWPD, python-fints 5.0.1, eine Anmeldung, ohne TAN; Sonde und Rohdaten
außerhalb des Repos unter `<DATA_DIR>/fints-probe/`, Ergänzung zu `banking-import-y7m4r`):
- Drei Direkt-Depots (Roman und zwei Junior-Depots; dass beide Junior-Depots denselben Bestand haben, ist richtig).
- Je Position: ISIN, WKN, Kurzname, Stückzahl (auch Bruchstücke aus Sparplänen), davon frei verfügbar, Kurs mit
  Währung, Handelsplatz (Tradegate) und Kurszeitpunkt sekundengenau, Positionswert, Einstandskurs je Stück. Dazu der
  Gesamtwert des Depots.
- Keine Wertpapierart oder Klassifikation: ETF, Geldmarkt-ETF und Aktie sehen gleich aus. Die Art müsste BB je ISIN
  selbst führen.
- Keine Depotumsätze: Die ING bietet HKWDU nicht an. Käufe, Sparpläne und Ausschüttungen kommen nur als Buchung auf
  Giro- oder Extra-Konto.
- python-fints übernimmt den Kurszeitpunkt nicht (`valuation_date` leer), er steht im rohen MT535 (`:98C::PRIC`).
  Der Einstandskurs steht in `:70E::HOLD` mit führendem Kennzeichen.

**Befund Extra-Konto (2026-12-18):** Der Bankvergleich des Extra-Kontos weicht ab, und die Abweichung entspricht auf
den Cent Stückzahl × Einstandskurs des Geldmarkt-ETF. Das Konto im Kassenbuch (aus YNAB gespiegelt) enthält also
Extra-Konto plus ETF zum Kaufpreis; der Kauf wurde nie als Abgang gebucht. Kein Fehler im Kassenbuch, kein Neuaufsetzen
nötig: Glattziehen ist ein Übertrag in Höhe des Einstands ins ETF- oder Depot-Konto (Ziel je nach Punkt 2), danach eine
Bewertungsänderung auf den Kurswert. Punkt 5b ist damit im Kern beantwortet.

**Research Depots neben einem Budget** (`research/depots-neben-budget-2026-12-18.md`, Review PASS): Budget-Werkzeuge
führen ein Depot als Konto mit Saldo und buchen die Wertänderung als Abgleich; Depot- und Buchhaltungswerkzeuge führen
Positionen und berechnen Marktwert und unrealisierten Gewinn, gebucht wird erst der realisierte Gewinn. In Envelope-
Werkzeugen liegt das Depot außerhalb des Budgets, ein Kauf ist ein kategorisierter Übertrag. Wie Geldmarkt- und
Aktienteil im selben Depot getrennt werden, beschreibt keine Quelle.

**Research Consorsbank und Kursquellen** (`research/consors-depot-und-kursquellen-2026-12-18.md`, Review PASS): Die
Consorsbank verlangt beim FinTS-Log-in eine TAN aus der App, ein Abruf ohne Roman wie bei der ING geht damit nach den
Quellen nicht. Ob sie HKWPD und HKWDU anbietet, zeigt nur ein eigener Dialog-Init (Roman mit der App zur Hand). Keine
Depot-API, XS2A deckt keine Depots ab. Keine kostenlose Kursquelle mit klaren Bedingungen für europäische ETFs per ISIN;
EODHD persönlich 19,99 € im Monat. Für ING-Positionen liefert HKWPD den Kurs mit.

**YNAB:** nur Tracking-Konten mit von Hand nachgeführtem Saldo, ohne Positionen und Kurse
(`research/ynab-funktionen-katalog-2026-12-11.md`).

**Bezüge:** ADR 0016 (Kontenmodell, Bewertung als Buchung, ETF-Konto), ADR 0063 (Budget vor der ETF-Bewertung),
`ledger-zm0zx` (Kontenmodell und Bewertung), verworfenes `ledger-nb4tv` (setzte ein YNAB-Konto voraus),
Context-Map-Seed `wealth`, Fahrplan „Etappe 4 Punkt 5“ (Abgleich und ETF) und „Net Worth“.

Keine echten Bestände, ISINs oder Beträge ins Repo (öffentlich).

## Outcome

Erledigt 2026-12-19 vom Conductor (reine `.agentheim/`-Texte, kein Code, kein Worker).
- Nachträge mit Verweis auf ADR 0117 in ADR 0016 (Kontenmodell, Bewertung, Nachtrag 2026-12-06 aufgehoben), 0102
  (Endpunkt `/v1/holdings`), 0103 (Reihenfolge Konten, Depots, Comdirect) und 0114 (Depot-Konten mit Bankstand).
- Vision: Non-goal „Depot-Vermögenssicht“ gestrichen und als Ziel vermerkt; Open question Kursquelle gelöst; neue Open
  question „Consors-Depot“ (Sonde banking-import-krjey).
- Context-Map: Seed `wealth` gestrichen; „ledger → Kursquelle (extern)“ ersetzt durch „banking-import → ledger:
  Depotbestand“; Actor Kursquelle beim Kassenbuch ersetzt.
- README `ledger`: Konto-Eintrag und „Upstream of“ schon mit ledger-r1w23; hier zehn Handänderungen (Purpose, Actors,
  Bewertung, KontoBewerten, StückzahlPflegen, Beziehung zu banking-import, Open question Kursquelle).
  `node scripts/readme-delta-check.mjs --bc ledger --delta [] --hand <pairs>` endet mit Exit 0, „Ganz nachlesen“ ohne Einträge.
- Fahrplan: Zeile „ING-Depot per FinTS … bis dahin kein Ticket“ ersetzt durch die Kette der Bau-Tasks; Net-Worth-Zeile
  verweist auf ledger-xk67j.

Handänderungen:
- ALT: die YNAB nicht führen kann (Wertpapierkonto mit Budget-Geld). Es ist das Gedächtnis, das
  NEU: die YNAB nicht führen kann (Wertpapierkonten, ADR 0117). Es ist das Gedächtnis, das
- ALT: - **Roman** — liest pro Konto und gesamt, bearbeitet Buchungen nach (v2), pflegt die
  NEU: - **Roman** — liest pro Konto und gesamt, bearbeitet Buchungen nach (v2), ordnet Käufe und
- ALT:   Stückzahl des Wertpapierkontos.
  NEU:   Verkäufe von Wertpapieren als Übertrag zu (ADR 0117 Punkt 8).
- ALT: - **Kursquelle** — liefert den Kurs für die Bewertung (monatlich reicht).
  NEU: - **Depotbestand aus `banking-import`** — liefert Stückzahl, Kurs und Kurszeitpunkt für die Bewertung (ADR 0117 Punkt 4 und 6); eine externe Kursquelle gibt es nicht. Übergeben wird er erst mit banking-import-rrvwj, heute kommt noch kein Depotbestand an.
- ALT: - **Bewertung** — Wert eines Wertpapierkontos mit Budget-Geld: **Stückzahl mal Kurs**.
  NEU: - **Bewertung** — Wert eines Wertpapierkontos: **Stückzahl mal Kurs** aus dem Depotbestand des Bankabrufs.
- ALT:   Stückzahl wird von Hand gepflegt (v1), Kurs kommt von der Kursquelle. Eine
  NEU:   Einmal im Monat gleicht eine Bewertungsbuchung den Kontostand an (ADR 0117 Punkt 5); geschrieben erst mit ledger-nwd34. Eine
- ALT: - *KontoBewerten* — Kurs holen, Bewertungs-Buchung schreiben.
  NEU: - *KontoBewerten* — Bewertungsbuchung aus dem Depotbestand schreiben, einmal im Monat (ADR 0117 Punkt 5); den Befehl gibt es erst mit ledger-nwd34.
- ALT: - *StückzahlPflegen* — Stückzahl eines Wertpapierkontos setzen.
  NEU: - *StückzahlPflegen* — entfällt (ADR 0117 Punkt 6): die Stückzahl kommt aus dem Depotbestand des Bankabrufs.
- ALT: - **Anticorruption layer zu:** Kursquelle (extern, klein).
  NEU: - **Downstream of (Depotbestand):** `banking-import` liest das MT535 der Bank und übergibt den Bestand per Befehl (ADR 0117 Punkt 4), erst ab banking-import-rrvwj.
- ALT: - **Kursquelle** — *gelöst (ADR 0016, ledger-zm0zx):* Schnittstelle mit Handeingabe und späterem automatischem Abruf, konkrete Quelle als Research-Spike im Backlog.
  NEU: - **Kursquelle** — *gelöst (ADR 0117 Punkt 6, ersetzt ADR 0016):* keine externe Kursquelle, Kurse nur aus dem ING-Abruf (HKWPD).
