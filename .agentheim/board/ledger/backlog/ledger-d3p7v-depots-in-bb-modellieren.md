---
id: ledger-d3p7v
title: "Spike: Depots in BB modellieren (Budget-Geld im Geldmarkt-ETF und Vermögen im selben Depot, Bewertung, Darstellung, Skizzen), mit Research vorab"
status: backlog
type: spike
context: ledger
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [depot, wertpapier, geldmarkt-etf, bewertung, vermoegen, fints, skizze, research]
related_adrs: [0016, 0063]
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
Ein Spike, der vor jedem Bau klärt:

1. **Research vorab** (`/agentheim:research`): Wie lösen andere Werkzeuge Depots neben einem Budget (YNAB, Finanzguru,
   Portfolio Performance und vergleichbare)? Wie wird Geld in einem Geldmarkt-ETF als Tagesgeld-Ersatz geführt
   (Budget-Geld oder Vermögen, Bewertung, Kursschwankung im Budget)?
2. **Budget-Geld und Vermögen im selben Depot:** Der Geldmarkt-ETF ist Budget-Geld, Aktien und Aktien-ETFs sind
   Vermögen. Wie trennt BB das (Art je Position, je ISIN festgelegt von Hand)? Was zeigt dann das Extra-Konto oder ein
   eigenes ETF-Konto?
3. **Bewertung:** Zeigt BB immer den aktuellen Wert (Kurs, Einstand, Gewinn oder Verlust)? Wie oft wird abgerufen?
   Wie verhält sich eine Kursänderung beim Geldmarkt-ETF zum Budget (ADR 0016: Bewertung als Buchung)?
4. **Käufe, Verkäufe, Ausschüttungen als Buchungen** (Roman, 2026-12-18: „Buchung brauche ich doch auch“): Die
   Geldseite kommt als Buchung auf Giro- oder Extra-Konto, die Depotseite nur als geänderter Bestand. Vorschlag zum
   Prüfen: Die Giro-Buchung wird ein Übertrag ins Depot-Konto, der Abruf liefert den Bestand, die Differenz wird eine
   Bewertungsänderung (ADR 0016). Ungeprüft: ob der Verwendungszweck einer Wertpapier-Buchung bei der ING Papier und
   Stückzahl nennt.
5. **Was man damit tun können soll:** nur ansehen, Verlauf über die Zeit (eigene Schnappschüsse, weil die ING keine
   Depotumsätze liefert), Vermögen gesamt („Net Worth“, Fahrplan), Zusammenhang mit Käufen und Sparplänen auf
   Giro- und Extra-Konto.
5b. **Extra-Konto glattziehen** (Roman, 2026-12-18): Roman wickelt bei der ING alles über das Extra-Konto ab, und
   dessen Wert stimmt für ihn nicht. Zuerst klären, ob der Kontostand in BB vom Bankstand abweicht (Bankvergleich,
   `ledger-j7ke3`) oder ob er stimmt und nur der Geldmarkt-ETF fehlt. Im ersten Fall einen neuen Startpunkt
   modellieren: Ereignisse werden nicht gelöscht (ADR 0083), Überträge vom Girokonto sind verknüpfte Paare; denkbar
   ist eine Ausgleichsbuchung auf den Bankstand zum Stichtag, ab dem der ING-Abruf alles liefert. Gehört zum Ergebnis
   des Spikes: Am Ende zeigt das Extra-Konto (samt Depot-Anteil, wie in Punkt 2 entschieden) den tatsächlichen Wert.
6. **Mehrere Depots bei mehreren Banken:** heute drei ING-Direkt-Depots und ein Depot bei der Consorsbank (Roman,
   2026-12-18). Ist ein Depot ein Konto mit einer Art „Depot“, oder etwas eigenes neben den Konten? ADR 0016 kennt
   heute die Art „Wertpapierkonto mit Budget-Geld“ und sagt: „Depots als Vermögen sind kein Konto im Kassenbuch“.
   Wie Consors die Bestände liefert (FinTS, CSV, von Hand), klärt der Research mit.
7. **Wo es lebt:** in `ledger` (Kontenmodell, ETF-Konto) oder im Seed `wealth` der Context-Map. Ereignis oder Zustand
   (ADR 0083): Ein Depotbestand ist voraussichtlich Zustand.
8. **Skizzen** unter `design/skizzen/ledger-d3p7v/` zur Freigabe durch Roman, erst nach den Punkten 1 bis 7.

Ergebnis sind ADRs und verfeinerte Bau-Tasks, kein Code.

Stop-Loss: Zeigt sich mitten im Spike, dass die Lösung schon bekannt und günstig ist, wird sie festgehalten und der
Spike endet.

## Acceptance criteria
- [ ] Research-Bericht unter `.agentheim/knowledge/research/` mit Review, verlinkt in dieser Task.
- [ ] Entscheidung, wie Budget-Geld (Geldmarkt-ETF) und Vermögen im selben Depot getrennt werden, als ADR, von Roman
      freigegeben.
- [ ] Entscheidung zu Bewertung und Abruftakt als ADR (ersetzt oder ergänzt ADR 0016 und die Open question
      „Kursquelle für den Geldmarkt-ETF“ in der Vision).
- [ ] Weg zum Glattziehen des Extra-Kontos entschieden (Ursache der Abweichung geklärt, Startpunkt oder Ausgleich), als
      Bau-Task angelegt.
- [ ] Entscheidung, ob ein Depot ein Konto mit eigener Art ist oder ein eigenes Ding, mit mehreren Depots bei ING
      und Consorsbank als Ausgangslage.
- [ ] Entscheidung, ob `wealth` als eigener Kontext angelegt wird; Context-Map nachgezogen.
- [ ] Skizzen je Ansicht unter `design/skizzen/ledger-d3p7v/`, von Roman freigegeben. [human-eye]
- [ ] Bau-Tasks angelegt; Fahrplan-Zeile „ING-Depot per FinTS … bis dahin kein Ticket“ und Vision-Non-goal
      „Depot-Vermögenssicht“ nachgezogen.

## Notes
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
