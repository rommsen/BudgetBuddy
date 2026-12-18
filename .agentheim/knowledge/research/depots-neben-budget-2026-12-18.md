---
topic: Wie Budget- und Finanzwerkzeuge Depots neben einem Budget führen, und wie Envelope-Nutzer einen Geldmarkt-ETF als Tagesgeld-Ersatz behandeln
date: 2026-12-18
requested_by: user
related_tasks: [ledger-d3p7v]
---

# Research: Depots neben einem Budget

## Question

1. Wie führen Budget- und Finanzwerkzeuge ein Depot neben dem Budget? Je Werkzeug: Konto oder eigenes Objekt, Positionen (ISIN, Stückzahl) oder nur Saldo, Kurse automatisch oder von Hand, Einstand und Gewinn/Verlust, Verlauf, Buchung eines Kaufs, Kursänderung als Buchung oder als berechneter Wert, Depot im Budget oder nur im Vermögen.
2. Wie behandeln Nutzer von YNAB und ähnlichen Envelope-Werkzeugen einen Geldmarkt-ETF oder Geldmarktfonds als Tagesgeld-Ersatz?

## Summary

- Zwei Lager. Reine Budget-Werkzeuge (YNAB, Actual Budget, Firefly III, Lunch Money) führen ein Depot als Konto mit einem einzigen Saldo, ohne Positionen und ohne Kurse; die Wertänderung kommt als Buchung herein (Abgleich oder Korrektur). Depot- und Buchhaltungswerkzeuge (Portfolio Performance, GnuCash, Beancount, hledger, Monarch mit Holdings) führen Positionen mit Stückzahl und einer Kursreihe und berechnen Marktwert und unrealisierten Gewinn zur Laufzeit, ohne Buchung.
- In allen gefundenen Werkzeugen mit Envelope-Budget liegt das Depot außerhalb des Budgets (YNAB „Tracking“, Actual „Off budget“). Ein Kauf ist dort ein Übertrag vom Budgetkonto ins Depot, der das Geld aus dem Budget nimmt; Kursgewinne erscheinen nur im Vermögen (Net Worth) und nie als Einnahme im Budget [1][4].
- Portfolio Performance trennt sauber zwischen Verrechnungskonto (Geld) und Depot (Stücke): Ein Kauf belastet das Verrechnungskonto und erhöht den Bestand; eine „Einlieferung“ bucht Stücke ohne Geldseite ein, etwa beim Start mit vorhandenem Bestand [8][9][10].
- Für Geldmarkt-ETFs als Tagesgeld-Ersatz gibt es keine Herstellerdoku von YNAB oder Actual. Aus Nutzerberichten (Reddit 2024, MetaFilter, Einzelquellen) ergeben sich zwei Muster: (a) als Tracking-Konto führen und das Ziel zusätzlich als Kategorie im Budget spiegeln, (b) das Konto on-budget führen und Wertänderung wie Zinsen als Zufluss in „Ready to Assign“ abgleichen. Keines ist dokumentierte Empfehlung des Herstellers.
- Geldmarkt-ETFs schwanken wenig, aber nicht null, haben keine Einlagensicherung, und ein Verkauf braucht einige Tage bis zur Gutschrift [17][18][19]. Bei thesaurierenden Fonds steckt der Ertrag im Kurs; es gibt keinen Zinszufluss, der sich als Einnahme buchen ließe.

## Findings

### YNAB

- **Konto oder Objekt:** Depot ist ein Konto vom Typ „Asset“ (unverbunden), ein sogenanntes Tracking-Konto. Alternativ führt man es gar nicht und bucht Sparraten als Ausgabe einer Kategorie [1].
- **Positionen:** Keine. Die Hilfe beschreibt nur einen Kontosaldo; Positionen, Stückzahl oder Kurse kommen nicht vor [1].
- **Kurse und Wertänderung:** Von Hand. „Update the account balance by clicking the Reconcile button as it changes.“ Der Abgleich erzeugt eine „Reconciliation Balance Adjustment“-Buchung über die Differenz [1][2]. Ein Nutzerbericht (Mustachian Post, Feb. 2026) macht das einmal im Monat und trennt bei einem Broker zwei Tracking-Konten: „Cash“ (Überträge, Käufe/Verkäufe, Dividenden) und „Investments“ (nur eine Abgleichsbuchung pro Monat) [3]. Einzelquelle.
- **Einstand, Gewinn/Verlust, Verlauf:** Nicht vorhanden; der Verlauf ergibt sich aus den Abgleichsbuchungen im Net-Worth-Bericht [1].
- **Kauf:** Übertrag vom Budgetkonto ins Tracking-Konto, kategorisiert auf eine Spar-/Investitionskategorie, damit das Geld das Budget verlässt [1].
- **Budget oder Vermögen:** Nur Vermögen. „These amounts are informational only — they don't affect your plan categories.“ Tracking-Konten zählen zu Net Worth, nicht zu Spending oder Income v Expense [1][4].
- **Abgleich auf Budgetkonten:** Auf einem Budgetkonto (Cash) geht eine Abgleichskorrektur in „Ready to Assign“ ein [2]. Das ist der Mechanismus, den on-budget geführte Geldmarktkonten nutzen (siehe unten).

### Actual Budget

- Depot ist ein Konto mit Häkchen „Off budget“. „Off budget accounts don't affect the budget and are meant to track stuff like investments and mortgages.“ Buchungen darin lassen sich nicht kategorisieren; das Konto führt nur einen Saldo über die Zeit [5].
- Positionen, Kurse, Einstand: in der Doku nicht erwähnt [5]. Ein Vergleich von beancount.io sagt ebenfalls, Actual kenne keine Holdings, Lots oder Preise [6] (Anbieter eines Konkurrenzprodukts, daher nur als Bestätigung gewertet).
- Wie die Wertänderung eingetragen wird, beschreibt die Kontoseite nicht; naheliegend ist ein Abgleich wie bei YNAB, das ist aber nicht belegt.

### Firefly III

- Ausdrücklich keine Depotverwaltung: „Unfortunately you won't be able to manage your stocks or portfolio with Firefly III.“ Empfohlen wird Portfolio Performance. Als Behelf: „you can consider creating an asset account and adding profit and losses as transactions.“ [7]
- Damit ist das Depot ein normales Vermögenskonto mit Saldo, die Kursänderung eine Buchung.

### Lunch Money

- Investment- und Krypto-Konten sind Vermögenskonten mit Saldo; sie fließen in Net Worth ein. Am Monatsende speichert Lunch Money einen Schnappschuss aller Salden, auch der Investment-Konten. Verbundene Konten werden synchronisiert, historische Salden sind nachträglich von Hand änderbar [11].
- Krypto: je Coin ein Konto, Kurs wird mindestens täglich aktualisiert [12] (Hersteller-Blog).
- Positionen für Wertpapiere: in der gefundenen Doku nicht beschrieben. Offen.
- Der Verlauf ist hier eine Reihe von Monats-Schnappschüssen statt Buchungen.

### Monarch Money

- Investment-Konten führen Positionen: Man legt ein manuelles Investment-Konto an und trägt Ticker und Stückzahl ein, „so that your personal portfolio value can be tracked over time“; Kurse kommen automatisch für rund 20.000 Titel [13] (Hersteller-Blog, Okt. 2022).
- Laut Hilfe-Center (nur über Suchauszug gelesen, die Seite selbst war gesperrt): Preise werden im Handelstag aktualisiert, sofern der Datenanbieter den Titel kennt; ein von Hand eingetragener Preis bleibt fest und hat keine Historie. Einstand und Gewinn/Verlust je Position und je Lot gibt es im Tab „Gains & Losses“ (Bezahlstufe Monarch Plus); Broker liefern den Einstand nur in etwa der Hälfte der Fälle, sonst trägt man ihn selbst ein. Manuelle Dividenden werden nicht unterstützt [14][15]. Diese Punkte sind nicht vollständig geprüft.
- Monarch ist ein Budget- und Vermögenswerkzeug ohne Envelope-Prinzip; das Depot steht in der Vermögensansicht.

### Finanzguru

- Depots werden über die Bankverbindung angebunden (Häkchen für Depotkonten setzen). Die App zeigt den Wertpapierbestand und „lediglich an, was Sie auch im Online-Banking Ihrer Bank sehen würden“; Depotanbindung ist in der Grundversion enthalten [16] (Drittquelle ftd.de, Feb. 2025).
- Ob Einstand, Gewinn/Verlust oder Kursverlauf gezeigt werden, ließ sich ohne offizielle Hilfe von Finanzguru nicht belegen. Offen.

### Portfolio Performance

- Zwei Kontoarten: Konto (Geld, „deposit account“) und Depot („securities account“). Jedes Depot hat ein Verrechnungskonto („reference account“), über das Käufe und Verkäufe laufen [8][9].
- **Kauf:** belastet das Verrechnungskonto und erhöht den Bestand im Depot; jede Kaufbuchung hat eine Gegenbuchung auf einem Konto [8][10].
- **Einlieferung:** bucht Stücke ohne Geldseite ein, gedacht etwa für den Aufbau eines Bestands nach den ursprünglichen Käufen oder wenn das Geldkonto nicht in PP geführt wird. Kauf und Einlieferung lassen sich ineinander umwandeln [10][20].
- **Depotansicht:** Vermögensaufstellung mit Stückzahl, Name, ISIN, letztem Kurs, Einstandswert und Marktwert; Diagramm mit Marktwert, investiertem Kapital und Differenz. Marktwert ist „shares multiplied by Quote“, also berechnet [9].
- **Kurse:** aus konfigurierten Kursquellen (u. a. Yahoo Finance, Alpha Vantage, EZB) als historische Kursreihe [8].
- Keine Buchung für Kursänderungen; Performance-Kennzahlen werden aus Buchungen und Kursreihe berechnet [8][9].
- Kein Budget.

### GnuCash, Beancount, hledger (doppelte Buchführung mit Commodities)

- **GnuCash:** Ein Aktienkonto führt nur die Stückzahl; der Wert steht in einer Preisdatenbank, Kurse von Hand oder über Finance::Quote abrufbar [21][22]. Unrealisierte Gewinne zeigen Berichte über den Preis zum Stichtag; dass sie dafür aktuelle Kurse brauchen, ist Doku plus Mailingliste [21].
- **Beancount:** Ein Kauf bucht Stücke zum Einstand als Lot (`10 IBM {160.00 USD}`), Kurse sind `price`-Einträge. Beancount holt keine Kurse selbst. Der Marktwert wird beim Bericht aus Stückzahl mal letztem Kurs berechnet, der unrealisierte Gewinn ist Marktwert minus Buchwert und wird nicht gebucht. Erst beim Verkauf entsteht ein realisierter Gewinn als Buchung auf ein Ertragskonto [23]. Ein früheres Plugin „unrealized“, das Buchungen für unrealisierte Gewinne erzeugte, gibt es laut Mailingliste (2024) nicht mehr; empfohlen wird die Marktwertansicht in Fava [24] (Einzelquelle).
- **hledger:** Bewertung zur Berichtszeit (`-V`, `--value`), `--gain` zeigt Wert minus Einstand; Preise stehen als `P`-Einträge in Preisdateien [25].
- Gemeinsames Muster: Bestand und Einstand sind Buchungen, Kurse sind eine eigene Zeitreihe, Marktwert und unrealisierter Gewinn sind berechnet.

### Querschnitt: Muster

| Werkzeug | Depot ist | Positionen | Kurse | Einstand / G+V | Kursänderung | Budget |
|---|---|---|---|---|---|---|
| YNAB | Konto (Tracking) | nein | von Hand per Abgleich | nein | Abgleichsbuchung | nur Vermögen |
| Actual Budget | Konto (Off budget) | nein | von Hand | nein | Saldo-Buchung (nicht dokumentiert) | nur Vermögen |
| Firefly III | Vermögenskonto (Behelf) | nein | von Hand | nein | Buchung Gewinn/Verlust | kein Envelope |
| Lunch Money | Konto mit Saldo | nicht belegt | Sync bzw. Schnappschuss | nicht belegt | Monats-Schnappschuss | nur Vermögen |
| Monarch | Konto mit Holdings | ja | automatisch | ja (Plus) | berechnet | Vermögensansicht |
| Finanzguru | angebundenes Konto | ja (Bankdaten) | von der Bank | nicht belegt | von der Bank | Vermögensansicht |
| Portfolio Performance | Depot plus Verrechnungskonto | ja, mit ISIN | automatisch, Kursreihe | ja | berechnet | kein Budget |
| GnuCash / Beancount / hledger | Konto mit Commodity | ja, Lots | Preisdatenbank | ja | berechnet | kein Envelope |

Zwei Grundformen der Kursänderung: als Buchung (Abgleich, Korrektur) in den Saldo-Werkzeugen, als berechneter Wert aus Stückzahl mal Kurs in den Positions-Werkzeugen. Wer Positionen führt, braucht Kurse aus einer Quelle; wer keine Kurse holt, bucht den Wert von Hand nach.

### Geldmarkt-ETF als Tagesgeld-Ersatz im Envelope-Budget

**Herstellerseite.** YNAB und Actual haben keine Doku zu Geldmarktfonds oder -ETFs. Die YNAB-Hilfe ordnet Investmentfonds allgemein außerhalb der Kategorien ein [1]. Für Tagesgeld (High-Yield Savings) rät YNAB, das Konto im Budget zu führen und Zinsen als Zufluss in „Ready to Assign“ zu kategorisieren [26]. Eine Abgleichskorrektur auf einem Budgetkonto landet in „Ready to Assign“ [2].

**Nutzermuster** (Reddit r/ynab, Mai und Juli 2024, gelesen über Suchauszüge, da die Spiegel-Seiten gesperrt waren; MetaFilter ohne Datum):

1. *Tracking-Konto plus Spiegelkategorie.* Das Geld liegt im Tracking-Konto, im Budget gibt es trotzdem eine Kategorie (Notgroschen) in derselben Höhe. Begründung: YNAB interessiert, wofür Geld bestimmt ist, nicht auf welchem Konto es liegt. Nachteil, den ein Nutzer nennt: Kategorie und Konto laufen auseinander, sobald eine Ausgabe von einem anderen Konto bezahlt wird [27][28].
2. *Tracking-Konto ohne Budgetbezug.* Großer Notgroschen als Tracking-Konto, Zinsen und Wertänderungen per Abgleich nachgezogen; einige führen ihn gar nicht in YNAB [27][28].
3. *On-budget.* Das Brokerage- oder Geldmarktkonto wird als Budgetkonto geführt und auf Kategorien verteilt, aus denen nicht ausgegeben wird; Einzahlungen, Entnahmen, Gewinne und Verluste müssen dann Kategorien zu- oder abgezogen werden [29] (Einzelquelle, über Suchauszug). Eine Drittseite behauptet, auf Reddit überwiege „on-budget“ für Geld, das man aktiv bespart oder entnimmt [30]; nicht gegengeprüft.
4. *Getrenntes Konto beim Broker.* Ein eigenes Brokerage-Konto nur für Budgetgeld, in YNAB als unverbundenes Budgetkonto [27].

Ein Nutzer weist darauf hin, dass Geldmarktfonds kaum schwanken und der Abgleich deshalb einfach sei [28]. Bei US-Brokern (Fidelity) wird der Geldmarktfonds als Kernposition wie Bargeld behandelt und für Lastschriften automatisch verkauft [27][31]; das gilt laut demselben Thread nicht für jeden Fonds und hat in Deutschland kein bekanntes Gegenstück.

**Behandlung des Ertrags.** In den gefundenen Quellen gibt es keine eigene Behandlung für thesaurierende Geldmarkt-ETFs. Aus den YNAB-Mechaniken folgt: on-budget erscheint der Wertzuwachs als Abgleichskorrektur in „Ready to Assign“ (wirkt wie Zinsen) [2][26], im Tracking-Konto nur im Vermögen [1]. Das ist eine Ableitung aus der Doku, kein dokumentierter Nutzerbericht.

**Produkteigenschaften, die das Modell betreffen** (deutsche Quellen):
- Ertrag nahe dem Euro-Kurzfristzins (€STR) abzüglich geringer Kosten (oft um 0,10 % p. a.) [17].
- Keine Einlagensicherung, leichte Kursschwankungen möglich [18][19].
- Verkauf bis Gutschrift laut Forenbericht bis zu drei Tage [32] (Einzelquelle).
- Thesaurierende Varianten: Ertrag im Kurs, steuerlich über die Vorabpauschale jährlich im Januar belastet, wenn der Freibetrag nicht reicht; ausschüttende Varianten zahlen Erträge aus [17][33]. Die Steuerdetails stammen aus Medien- und Forenquellen, nicht aus Gesetzestext.
- Vergleich.de beschreibt den Geldmarkt-ETF als „Parkplatz für Kapital, das Sie ansonsten auf Ihrem Verrechnungskonto vorhalten würden“ [34]. Mehrere Quellen sehen ihn als Ergänzung, nicht als Ersatz für den Notgroschen [35].

**Abgrenzung zu Aktien-ETFs.** In den Nutzerberichten wird der Geldmarktanteil getrennt vom langfristigen Depot behandelt (eigenes Konto beim Broker [27], getrenntes Cash- und Investments-Konto [3]). Ein Muster, Geldmarkt-ETF und Aktien-ETF im selben Konto zu führen und nur den Geldmarktteil dem Budget zuzurechnen, wurde in keiner Quelle beschrieben. Portfolio Performance ordnet über Depot und Verrechnungskonto zu, hat aber kein Budget [9].

## Sources

1. [YNAB: Tracking Investment Accounts](https://support.ynab.com/en_us/tracking-investment-accounts-a-guide-r1Bzjxd05.md) — Herstellerdoku, Tracking-Konto, Abgleich, Net Worth. Aktualisiert 2. Nov. 2026.
2. [YNAB: Balance Adjustments](https://support.ynab.com/en_us/balance-adjustments-a-guide-rko4OwILs.md) — Korrektur auf Budgetkonto geht in Ready to Assign. Aktualisiert 10. Juli 2026.
3. [Mustachian Post: Track Interactive Brokers in YNAB](https://www.mustachianpost.com/blog/track-interactive-brokers-ynab/) — Nutzerbericht, zwei Tracking-Konten, monatlicher Abgleich. 12. Feb. 2026.
4. [YNAB Blog: The how and why of tracking accounts](https://www.ynab.com/blog/the-how-and-why-of-tracking-accounts) — Zuflüsse in Tracking-Konten fließen nicht ins Budget (über Suchauszug).
5. [Actual Budget Docs: Accounts](https://actualbudget.org/docs/accounts/) — Herstellerdoku, Off-budget-Konten. Ohne Datum.
6. [beancount.io: Beancount vs Actual Budget](https://beancount.io/compare/beancount-vs-actual-budget) — Vergleich eines Konkurrenten, Actual ohne Holdings (über Suchauszug).
7. [Firefly III: What Firefly III isn't](https://firefly-iii-docs.pages.dev/explanation/more-information/what-its-not/) — Herstellerdoku (Spiegel), keine Depotverwaltung.
8. [Portfolio Performance: Terminology](https://help.portfolio-performance.info/en/concepts/portfolio-performance-terminology/) — Herstellerdoku, Verrechnungskonto, Kauf, Einlieferung, Kursquellen.
9. [Portfolio Performance: Security account](https://help.portfolio-performance.info/en/reference/view/accounts/security-account) — Herstellerdoku, Depotansicht, Marktwert berechnet.
10. [Portfolio Performance: Recording a delivery](https://help.portfolio-performance.info/en/getting-started/manage-portfolio/delivery/) — Herstellerdoku, Einlieferung ohne Geldseite (über Suchauszug).
11. [Lunch Money: Net Worth](https://support.lunchmoney.app/home/net-worth.md) — Herstellerdoku, Monats-Schnappschüsse.
12. [Lunch Money Blog: Track your crypto portfolio](https://lunchmoney.app/blog/track-your-crypto-portfolio-in-lunch-money) — Hersteller-Blog, Krypto-Konten (über Suchauszug).
13. [Monarch: Manual investment holdings](https://www.monarch.com/blog/manual-investment-holdings) — Hersteller-Blog, Ticker und Stückzahl, automatische Kurse. 13. Okt. 2022.
14. [Monarch Help: Investments in Monarch](https://help.monarch.com/hc/en-us/articles/41855507661076-Investments-in-Monarch) — Herstellerdoku (Seite gesperrt, nur Suchauszug).
15. [Monarch Help: Adding Gains & Losses to Investments](https://help.monarch.com/hc/en-us/articles/45946555058964-Adding-Gains-Losses-to-Investments) — Einstand und Lots, Monarch Plus (nur Suchauszug).
16. [ftd.de: Finanzguru Depot hinzufügen](https://www.ftd.de/vermoegen/finanzguru-depot-hinzufuegen/) — Drittquelle, Depotanbindung. 14. Feb. 2025.
17. [justETF: Tagesgeld-ETF](https://www.justetf.com/de/academy/tagesgeld-etf.html) — Funktionsweise, Kosten, Thesaurierung (über Suchauszug).
18. [ftd.de: Tagesgeld oder Geldmarkt-ETF](https://www.ftd.de/finanzen/konto-und-zinsen/tagesgeld/tagesgeld-oder-geldmarkt-etf/) — Einlagensicherung, Schwankung (über Suchauszug).
19. [test.de: Geldmarkt-ETF](https://www.test.de/geldmarkt-etf-6070550-0/) — keine gesetzliche Einlagensicherung (über Suchauszug).
20. [PP-Forum: Unterschied Kauf und Einlieferung](https://forum.portfolio-performance.info/t/was-ist-der-unterschied-zwischen-kauf-und-einlieferung-und-kann-man-dies-nachtraglich-andern/90) — Community, Umwandlung Kauf/Einlieferung.
21. [GnuCash Guide: Setting Share Price](https://code.gnucash.org/docs/C/gnucash-guide/invest-stockprice1.html) — Herstellerdoku, Preisdatenbank (über Suchauszug).
22. [GnuCash Wiki: Online Quotes](https://wiki.gnucash.org/wiki/Quote) — Finance::Quote (über Suchauszug).
23. [Beancount: Trading with Beancount](https://beancount.github.io/docs/trading_with_beancount/) — Herstellerdoku, Lots, Preise, unrealisiert berechnet, realisiert gebucht.
24. [Beancount-Mailingliste: Unrealized gains](https://groups.google.com/g/beancount/c/FFluKSyDCm0) — Plugin entfernt, 2024 (über Suchauszug).
25. [hledger Handbuch](https://hledger.org/dev/hledger.html) — Bewertung zur Berichtszeit, `--gain`, Preisdateien.
26. [YNAB Blog: Using high yield savings accounts with YNAB](https://www.ynab.com/blog/using-high-yield-savings-accounts-with-ynab) — Zinsen als Inflow Ready to Assign (über Suchauszug).
27. [r/ynab: Opinions about keeping emergency fund on/off budget](https://redlib.shreven.org/r/ynab/comments/1cnjp1z/opinions_about_keeping_emergency_fund_onoff_budget) — Nutzerdiskussion, Mai 2024 (über Suchauszüge, Seite gesperrt).
28. [r/ynab: Am I tracking emergency fund as a budget line](https://lr.eu.psf.lt/r/ynab/comments/1e7q8ph/am_i_tracking_emergency_fund_as_a_budget_line) — Nutzerdiskussion, Juli 2024 (über Suchauszug).
29. [MetaFilter: How to track individual savings goals in investment accounts?](https://ask.metafilter.com/383600/How-to-track-individual-savings-goals-in-investment-accounts) — Nutzerantwort on-budget (Seite gesperrt, nur Suchauszug, Datum unbekannt).
30. [joingerald.com: How to handle savings in YNAB](https://joingerald.com/learn/saving--investing/how-to-handle-savings-in-ynab) — Drittseite, Behauptung über Reddit-Mehrheit, nicht gegengeprüft.
31. [Fidelity: Cash Management Account](https://www.fidelity.com/cash-management/fidelity-cash-management-account/overview) — Herstellerseite, Geldmarktfonds als Kernposition (US).
32. [Finanztip-Forum: Geldmarkt-ETF in Relation zu Tagesgeld](https://www.finanztip.de/community/forum/thema/35071-geldmarkt-etf-in-relation-zu-tagesgeld/) — Forumsbericht, Gutschrift bis zu drei Tage.
33. [heidelberg24: Geldmarkt-ETF als Tagesgeld-Ersatz](https://www.heidelberg24.de/politik-und-wirtschaft/prozent-ohne-lockangebot-so-funktioniert-der-geldmarkt-etf-als-tagesgeld-ersatz-zr-94595700.html) — Vorabpauschale, Stand 18. Nov. 2026 (über Suchauszug).
34. [vergleich.de: Geldmarkt-ETFs](https://www.vergleich.de/geldmarkt-etfs.html) — Parkplatz statt Verrechnungskonto (über Suchauszug).
35. [echo24: Geldmarkt-ETF als Tagesgeld-Ersatz](https://www.echo24.de/welt/prozent-ohne-lockangebot-so-funktioniert-der-geldmarkt-etf-als-tagesgeld-ersatz-zr-94595700.html) — „Gute Ergänzung, aber kein Ersatz für den Notgroschen“ (über Suchauszug).

## Open questions

- **Finanzguru:** Keine offizielle Hilfeseite gefunden; ob Einstand, Gewinn/Verlust und Kursverlauf gezeigt werden, ist offen.
- **Lunch Money:** Ob Wertpapierpositionen (nicht nur Krypto) mit Stückzahl geführt werden, ist in der gelesenen Doku nicht beschrieben.
- **Monarch:** Hilfe-Center-Seiten waren gesperrt (HTTP 403); Aussagen zu Kursaktualisierung, Einstand und Dividenden stammen aus Suchauszügen.
- **Reddit:** Die Threads waren nur über Suchauszüge lesbar. Ein belastbarer Überblick, welches Muster unter YNAB-Nutzern überwiegt, fehlt.
- **Geldmarkt-ETF on-budget:** Kein Erfahrungsbericht gefunden, der einen thesaurierenden Geldmarkt-ETF ausdrücklich on-budget führt und beschreibt, wie mit Kursrückgängen umgegangen wird (Korrektur negativ in Ready to Assign). Die Ableitung im Bericht stützt sich auf die YNAB-Mechanik, nicht auf Praxisberichte.
- **Actual Budget:** Wie eine Wertänderung im Off-budget-Konto offiziell eingetragen werden soll, steht nicht in der gelesenen Doku.
- **Steuer:** Wirkung von Vorabpauschale und Verkauf auf den ausgezahlten Betrag ist nur aus Medien- und Forenquellen belegt.
