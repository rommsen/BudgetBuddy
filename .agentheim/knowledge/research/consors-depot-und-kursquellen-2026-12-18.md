---
topic: Consorsbank-Depot per FinTS und Kursquellen für ETFs und Aktien per ISIN
date: 2026-12-18
requested_by: user
related_tasks: [ledger-d3p7v]
---

# Research: Consorsbank-Depot per FinTS und Kursquellen per ISIN

## Question

Für ledger-d3p7v (Depots in BB modellieren) zwei Fragen:

3. Consorsbank-Depot: Gibt es FinTS/HBCI mit PIN/TAN (Adresse, BLZ, TAN-Verfahren, Produktregistrierung)? Welche Geschäftsvorfälle fürs Depot (HKWPD Bestand, HKWDU Depotumsätze) in welchen Versionen? Wie oft braucht der Abruf eine TAN? Erfahrungen aus Hibiscus, MoneyMoney, Finanzblick, python-fints, Portfolio Performance, Foren. Gibt es CSV- oder PDF-Export der Depotumsätze und Abrechnungen oder eine offizielle API? Deckt PSD2 Depots ab?
4. Kursquellen per ISIN für eine private, selbst gehostete App, falls BB zwischen den Bankabrufen Kurse braucht: kostenlos oder günstig, mit klaren Nutzungsbedingungen, ohne Scraping. Je Quelle Abdeckung europäischer ETFs, ISIN-Suche, Free-Tier, Lizenz, Verzögerung.

Vorwissen aus eigener Messung (nicht Teil dieser Recherche): Die ING liefert per HKWPD (MT535) ohne TAN ISIN, WKN, Stückzahl, Kurs, Kurszeitpunkt und Einstandskurs, bietet HKWDU aber nicht an. Zur ING allgemein siehe `ing-fints-anbindung-2026-11-06.md`.

## Summary

- **Consorsbank bietet FinTS weiter an, aber mit TAN schon beim Log-in.** Die Bank schreibt selbst, für FinTS/HBCI brauche man „für den Login eine zusätzliche TAN (OTP)“, Zahlungen laufen per QR-TAN [1]. Ein Banking4-Leitfaden beschreibt, dass die TAN dafür in der Consorsbank-App unter „Profil“ von Hand erzeugt und eingetippt wird [3]. Ein unbeaufsichtigter Abruf im Hintergrund wie bei der ING ist damit nach den gefundenen Quellen nicht möglich. Eine 90- oder 180-Tage-Ausnahme für FinTS nennt keine Quelle.
- **Welche Depot-Geschäftsvorfälle die Consorsbank anbietet, ist mit öffentlichen Quellen nicht zu klären.** Keine Quelle nennt HIWPDS oder HIWDUS der Consorsbank. Das zeigen erst die BPD aus einem eigenen Dialog-Init (python-fints `get_information()`), wie bei der ING.
- **Export:** CSV- oder Excel-Export geht laut einem Blog nur im Desktop-Online-Banking und nicht für alle Daten [8] (Einzelquelle, 2024). Die Abrechnungen liegen als PDF in der Postbox; Portfolio Performance hat einen eigenen Consorsbank-PDF-Importer, der aber immer wieder bricht (Dividenden, USD-Konto, Splits, zuletzt Mai 2026) [9]. Eine offizielle Depot-API für Privatkunden gibt es nach den Funden nicht; die XS2A-Schnittstelle der Consorsbank ist für lizenzierte Drittdienstleister und nennt keine Depots [1], PSD2 erfasst nur Zahlungskonten [10], [11].
- **Kursquellen:** Kostenlos und mit klaren Bedingungen deckt keiner der Anbieter europäische ETFs per ISIN brauchbar ab. Twelve Data (Xetra erst ab Plan Grow, ab 29 USD/Monat) [14], [15], Finnhub (Free Tier nur US) [17], FMP (Free Tier laut Anbieter nur US) [18] und Marketstack (100 Anfragen pro Monat) [19] scheiden im Free Tier aus. EODHD hat eine ISIN-Suche und Xetra, kostenlos aber nur 20 Abrufe am Tag; der Plan „EOD Historical All-World“ kostet 19,99 €/Monat und ist ausdrücklich als persönliche Lizenz ausgewiesen [20], [21], [22].
- **Yahoo** ist inoffiziell, ohne zugesagte Limits, mit wiederkehrenden 429-Sperren; yfinance selbst schreibt „intended for personal use only“ [24], [25]. Portfolio Performance hält neben der eigenen Quelle (Portfolio Report) nur Yahoo noch für tragfähig und schreibt, Alpha Vantage und Finnhub hätten ihr Angebot geändert [26]. OpenFIGI liefert nur die Zuordnung ISIN zu Ticker und Börse, keine Kurse [12]. Die EZB liefert nur Wechselkurse [28].

## Findings

### 3a. Consorsbank: FinTS-Zugang, BLZ, Zugangsdaten

- **FinTS bleibt offen.** Auf ihrer XS2A-Seite schreibt die Consorsbank, man werde „Zugänge über aktuelle Kanäle wie Screen Scraping und FinTS/HBCI nicht blockieren“ [1]. Undatierte Seite mit Einträgen bis 05.12.2020.
- **BLZ:** 76030080 (BNP Paribas, ehem. Cortal Consors) [2]. Im hbci4java-Verzeichnis steht zusätzlich 70120400 als „BNP Paribas S.A. Niederlassung Deutschland-Consorsbank“ (ehemals DAB) [4]; welche BLZ für ein bestimmtes Depot gilt, hängt davon ab, ob es ein Consors- oder ein früheres DAB-Depot ist (Schluss aus [4] und [6], nicht von der Bank bestätigt).
- **Server-Adresse:** Eine offizielle Angabe habe ich nicht gefunden. Ein Suchtreffer auf eine AqBanking-Seite nennt `https://brokerage-hbci.consorsbank.de/hbci` [5]; die Seite selbst war hinter einem Log-in. Einzelquelle, ungeprüft. Die Zeile aus hbci4java mit der URL ließ sich nicht vollständig lesen [4].
- **Benutzerkennung:** Kontonummer plus dreistellige Berechtigtennummer (meist 001), PIN mindestens 8 Zeichen. Bestätigt von Outbank [6], fino (Stand September 2025) [7] und dem Banking4-Leitfaden [3]. Ehemalige DAB-Kunden haben eine 10-stellige Kontonummer [7].
- **Produktregistrierung:** Für die Consorsbank gilt dieselbe DK-Registrierung wie bei jeder deutschen Bank (siehe ING-Bericht, Abschnitt 5). Eine Consorsbank-spezifische Aussage zu unregistrierten Produkt-IDs habe ich nicht gefunden.

### 3b. Consorsbank: TAN-Verfahren und Häufigkeit

- **TAN beim Log-in:** „Für FinTS/HBCI bedeutet das, dass man für den Login eine zusätzliche TAN (OTP) benötigt“; Einführung mit einem Release „am 7. September“ ohne Jahresangabe [1]. Das ist die einzige Primärquelle zur TAN-Häufigkeit. Sie sagt „für den Login“, also je FinTS-Dialog, nicht nur alle 90 Tage. Ob die Bank eine Ausnahme für reine Abrufe (HKSAL, HKKAZ, HKWPD) macht, steht nirgends.
- **Wie die TAN entsteht:** Laut Banking4-Leitfaden zeigt die Software einen TAN-Dialog, man startet die Consorsbank-App „manuell und lässt über Profil eine TAN generieren“; Fehler 9941 „TAN ungültig“ kommt vom FinTS-System der Bank [3]. Outbank beschreibt denselben Weg (Login > Profil > TAN) [6]. Das spricht für ein Eingabe-Verfahren (TAN abtippen) und gegen ein decoupled-Verfahren mit Freigabe per Push. Zwei unabhängige Drittquellen, keine Bankaussage.
- **TAN-App:** Die SecurePlus-App ist abgelöst durch die Consorsbank-App. Die Daten widersprechen sich: fino nennt August 2025 [7], Finanztip (01.04.2026) und Outbank nennen Ende April 2026 [13], [6], der Banking4-Leitfaden laut Suchauszug den 30.06.2026 [3]. Für BB zählt nur: heute gilt die Consorsbank-App.
- **Outbank** hat einen Hilfeartikel „Consorsbank: Kann ich die Häufigkeit der TAN-Abfrage reduzieren?“; der Inhalt war nicht abrufbar (Weiterleitung auf 404). Allein der Titel deutet darauf hin, dass häufige TAN-Abfragen bei der Consorsbank ein bekanntes Thema sind.
- **Weitere Einschränkungen:** Vorgemerkte Umsätze kommen per FinTS nicht [6]. Per FinTS gehen nur SEPA-Überweisungen, keine Daueraufträge oder Echtzeitüberweisungen [6].

### 3c. Consorsbank: Depot-Geschäftsvorfälle (HKWPD, HKWDU)

Dazu gibt es in den gefundenen Quellen keine Aussage. Keine Quelle nennt die BPD der Consorsbank, weder HIWPDS (Depotaufstellung) noch HIWDUS (Depotumsätze) noch Versionen. Weder Hibiscus- noch MoneyMoney-Doku noch Foren lieferten einen Bericht, ob Depotumsätze der Consorsbank per FinTS kommen.

python-fints: `get_holdings()` nutzt HKWPD und liefert ISIN, Name, Kurs, Stückzahl, Gesamtwert und Bewertungsdatum [27]; für HKWDU gibt es in python-fints keine dokumentierte Methode (eigene Prüfung der Doku-Seite „Reading operations“ [27], dort nur `get_holdings`). In der python-fints-Tested-Banks-Liste und in den durchsuchten Issues taucht die Consorsbank nicht auf; ein Suchtreffer erwähnt ein Issue von 2019 „Consorsbank: Error during dialog initialization, could not fetch BPD“, das ich nicht öffnen konnte (Einzelquelle, alt). libfintx soll die Consorsbank als getestete Bank führen (nur Suchauszug).

Folge für die Prüfung: Die Antwort gibt ein eigener Dialog-Init mit python-fints. Weil dabei schon der Log-in eine TAN verlangt [1], braucht dieser Test die Consorsbank-App zur Hand.

### 3d. Consorsbank: Export und API

- **CSV/Excel:** Nur in der Desktop-Version des Online-Bankings, nicht in der App, und „bei Weitem nicht alle Daten“ exportierbar [8]. Blog vom 14.02.2024 mit Werbung für ein eigenes Tool; Einzelquelle. Welche Ansicht (Depotbestand, Umsätze, Orderbuch) welchen Export hat, nennt die Quelle nicht. Ein Forenbeitrag bei Portfolio Performance nennt den CSV-Export der Portfolioübersicht als Weg (nur Suchauszug).
- **PDF:** Kauf-, Verkaufs- und Dividendenabrechnungen kommen als PDF in die Postbox. Portfolio Performance importiert sie mit einem eigenen Consorsbank-Importer. Der Forenthread meldet für Juni 2025 falsche Dividendenbeträge, für Juli und Dezember 2025 Fehlbuchungen auf dem USD-Konto, für September 2025 nicht importierte Splits und für Mai 2026 (PP 0.83.2) gar keine Dividendenimporte mehr nach einer vermuteten Umstellung bei Consors [9]. Daraus folgt: Das PDF-Layout der Consorsbank ändert sich, ein eigener Parser müsste nachgezogen werden.
- **API:** Die Consorsbank betreibt seit 14.06.2019 eine produktive XS2A-Schnittstelle für Drittdienstleister [1]. Sie verlangt eine PSD2-Lizenz (eIDAS-Zertifikat) und ist für einen Privatnutzer nicht zugänglich. Die Seite nennt keine Depots [1].
- **PSD2 und Depots:** Kontoinformationsdienste beziehen sich auf „Zahlungskonten“ (Bundesbank-Glossar [10], Sparkasse [11]). Ein Wertpapierdepot ist kein Zahlungskonto; eine ausdrückliche Aussage „Depot ist ausgenommen“ habe ich nicht gefunden, der Schluss folgt aus der Definition (siehe auch EuGH C-191/17 im ING-Bericht).

### 4. Kursquellen per ISIN

Vorbemerkung: Börsen lizenzieren Kursdaten; die Deutsche Börse hat eine eigene Preisliste mit Gebühren für Privatpersonen je Zugang [23]. Kostenlose Angebote sind deshalb meist auf US-Daten oder Tagesschlusskurse beschränkt.

| Quelle | Europäische ETFs (Xetra u. a.) | Suche per ISIN | Kostenlos | Günstigster passender Plan | Lizenz privat | Verzögerung | Quellen |
|---|---|---|---|---|---|---|---|
| OpenFIGI | Zuordnung zu allen Börsen, keine Kurse | ja (ID_ISIN) | ja; Mapping 25/min ohne Key, 250/min mit Key | nicht nötig | „free and open to the public“ | entfällt | [12] |
| Alpha Vantage | lückenhaft: Xetra-Ticker mit `.DE`/`.DEX`, einzelne ETFs mit Ziffern im Symbol scheitern (Foren 2019 bis 2025) | nein (Bericht: ISIN liefert „Invalid API call“) | 25 Anfragen pro Tag | Premium, Preis nicht geprüft | ToS nicht gelesen | nicht geprüft | [16], [29] |
| Twelve Data | Xetra (XETR) erst ab Grow, Tagesschluss; Echtzeit EU ab Pro | ISIN nur als Add-on „ab 24 000 USD/Jahr“ | Basic: 8/min, 800/Tag, nur US-Märkte | Grow ab 29 USD/Monat | Basic „not licensed for commercial use“ | Grow: EOD | [14], [15] |
| Financial Modeling Prep | Free laut Anbieter-Blog nur US | nicht geprüft | 250/Tag, EOD | Starter 29 USD (ob EU enthalten, unklar) | eigene „Personal Use“-Preisliste | EOD | [18] |
| EODHD | Börsencode `XETRA` vorhanden; Forum meldet fehlende Echtzeitdaten für einzelne Xetra-ETFs | ja, Search-API nimmt ISIN | 20 Abrufe/Tag, 1 Jahr Historie | „EOD Historical All-World“ 19,99 €/Monat (16,66 € jährlich) | persönlicher Plan: eigene Nutzung, keine Weitergabe | EOD; „live“ 15 min | [20], [21], [22] |
| Finnhub | Free Tier nur US-Titel | nicht geprüft | 60/min | Premium, Preis nur aus Drittquellen | Free-Key „personal, non-professional use“ | nicht geprüft | [17] |
| Marketstack | Xetra nicht bestätigt | nicht erwähnt | 100 Anfragen pro Monat, EOD | nicht geprüft | Free „Non-Commercial Use“ | EOD | [19] |
| Deutsche Börse (Xetra, Börse Frankfurt) | vollständig | entfällt | Website und App kostenlos zum Ansehen, keine offene API | lizenzpflichtige Datenprodukte, Preisliste für Privatpersonen | Lizenzvertrag | je Produkt | [23], [30] |
| justETF | ETF-Seiten mit Kursen | Website ja | keine öffentliche API gefunden | entfällt | AGB nicht lesbar (PDF ohne Text) | entfällt | eigene Suche |
| Yahoo (inoffiziell, yfinance) | gut, Ticker wie `EUNL.DE` | über Suche, inoffiziell | ohne Key, Limits unbekannt, 429-Sperren bis über 24 h | kein offizielles Angebot | yfinance: „intended for personal use only“, Yahoo-ToS selbst nicht gelesen | nicht zugesagt | [24], [25], [26] |
| Portfolio Report (PP) | Tagesschlusskurse für PP-Nutzer | ja (Website-Suche) | ja | entfällt | Open-Source-Projekt; Nutzungsbedingungen für fremde Apps nicht gefunden, Website nicht erreichbar | EOD | [26], Forum |
| EZB | nur Wechselkurse (Referenzkurse, ca. 16:00 MEZ an Arbeitstagen) | entfällt | ja, SDMX-REST ohne Key | entfällt | Bedingungen nicht gelesen | täglich | [28] |

Einzelheiten:

- **OpenFIGI** [12]: Herstellerdoku. Liefert figi, ticker, exchCode, securityType, keine Preisfelder. Nützlich, um aus einer ISIN den Ticker an Xetra zu finden, wenn eine Kursquelle Ticker statt ISIN will. Den Xetra-exchCode (vermutlich `GY`) zeigt nur die Live-Liste der Werte; nicht geprüft.
- **Alpha Vantage** [16], [29]: Herstellerseite nennt 25 Anfragen pro Tag. Die Angaben zu Xetra stammen aus Stack-Overflow-Archiv (2017 bis 2019) und einem n8n-Forenbeitrag; alt bzw. Einzelquelle. Portfolio Performance stuft Alpha Vantage als „changed their offerings“ ein [26].
- **Twelve Data** [14], [15]: Pricing-Seite der Herstellerin. Dass Xetra unter „Level A (Grow plan)“ mit „End of day“ steht, stammt aus dem Suchauszug der Support-Seite; der direkte Abruf gab 404. Die Basic-Lizenz heißt laut Pricing-Seite „internal, non-display use“.
- **FMP** [18]: Pricing-Seite lieferte 403. 250 Anfragen pro Tag und „US-only“ stammen aus einem Blogbeitrag von FMP selbst (Suchauszug) und einer Drittliste; die Preise widersprechen sich zwischen FMP (Starter 29 USD) und NexusFi (22 USD).
- **EODHD** [20], [21], [22]: Herstellerseiten. Der Plan „Historian“ steht unter „Personal“. Die Hilfe zur persönlichen Nutzung: eigene Nutzung, eigenes Geld, keine Weitergabe, auch nicht als Screenshot oder Bericht; ein privates Projekt, das öffentlich wird, braucht vorher eine andere Lizenz [22]. Für BB als Single-User-App hinter Tailscale passt das nach dem Wortlaut; das ist ein Schluss, keine Aussage von EODHD. Abdeckung einzelner IE- und LU-ETFs an Xetra ist nicht geprüft, ein Forenthread meldet fehlende Echtzeitdaten für einige Xetra-ETFs.
- **Finnhub** [17]: Free Tier nur US-Titel laut Finance::Quote::Finnhub 1.72 (25.10.2026) und einer weiteren Drittquelle; die Pricing-Seite war per Abruf nicht lesbar.
- **Marketstack** [19]: Herstellerseite, 100 Anfragen pro Monat reichen für tägliche Kurse eines kleinen Depots nicht (bei etwa 10 Titeln wären das 300 im Monat).
- **Deutsche Börse** [23], [30]: Die Live-Website und die App zeigen Kurse kostenlos. Für programmatische Nutzung gibt es lizenzpflichtige Produkte; die gefundene Preisliste (Version 10_15, Datum unbekannt) nennt eigene Gebühren für Privatpersonen, Tradegate „bis auf Weiteres“ ohne Gebühr. Das AWS-Open-Data-Set (Xetra-Minutendaten) wird laut Registry nicht mehr gepflegt [30].
- **Yahoo** [24], [25], [26]: Keine offizielle API. Die GitHub-Diskussionen zu yfinance melden 2025 und 2026 `YFRateLimitError`, teils über 24 Stunden. Portfolio Performance schreibt, Yahoo habe den CSV-Download „since late 2024“ hinter eine Bezahlschranke gelegt. Die Einordnung als Grauzone ergibt sich aus dem fehlenden offiziellen Angebot; die Yahoo-ToS selbst habe ich nicht gelesen.
- **Bankabruf als Kursquelle:** Das ING-HKWPD liefert Kurs und Kurszeitpunkt je Position ohne TAN (eigene Messung, siehe Question). Für ING-Positionen ist damit eine externe Quelle nur nötig, wenn BB öfter als der Bankabruf aktualisieren soll oder Kurshistorie braucht.

## Sources

1. [Consorsbank: XS2A, Einleitung und erste Schritte](https://www.consorsbank.de/web/Service/XS2A): Primärquelle. FinTS wird nicht blockiert, TAN (OTP) beim Log-in, QR-TAN für Zahlungen, XS2A seit 14.06.2019. Undatiert, Einträge bis 05.12.2020.
2. [bank-code.net: BLZ 76030080](https://bank-code.net/blz-sort-codes/76030080-bnp-paribas-niederlassung-deutschland-049354): BLZ der Consorsbank.
3. [Subsembly/Banking4: Leitfaden Consorsbank](https://medium.com/@subsembly/51cfdc1b311b): Benutzerkennung, TAN aus der App über „Profil“, Fehler 9941, SecurePlus-Ende 30.06.2026. HTTP 403, nur Suchauszüge. Undatiert.
4. [hbci4java blz.properties](https://raw.githubusercontent.com/hbci4j/hbci4java/master/src/main/resources/blz.properties): Eintrag 70120400 „Consorsbank“ (ehem. DAB); URL-Teil nicht lesbar.
5. AqBanking-Redmine (aquamaniac.de, Login nötig): Suchauszug mit `https://brokerage-hbci.consorsbank.de/hbci`. Einzelquelle, ungeprüft.
6. [Outbank: Consorsbank-Abfrage](https://help.outbankapp.com/en/kb/articles/consorsbank-abfrage-in-outbank): Zugangsdaten, Consorsbank-App nötig, keine Vormerkungen, SecurePlus Ende April 2026. Undatiert, Stand nach April 2026.
7. [fino: Consorsbank, Hinweise zur Anbindung](https://kws.help.fino.digital/en/support/solutions/articles/80000616990-consorsbank-formerly-dab-bnp-paribas-): Stand September 2025. Kennung, Push-TAN in der App, SecurePlus abgelöst August 2025.
8. [depotstudent.de: Consorsbank Export CSV/Excel](https://depotstudent.de/consorsbank-export-csv-excel/): 14.02.2024. Export nur am Desktop, nicht alle Daten. Blog mit Eigenwerbung.
9. [Portfolio Performance Forum: PDF-Import von Consorsbank, Seite 16](https://forum.portfolio-performance.info/t/pdf-import-von-consorsbank/2697?page=16): Beiträge Juni 2025 bis Mai 2026, Fehler im Importer.
10. [Bundesbank: Glossar PSD2](https://www.bundesbank.de/de/aufgaben/unbarer-zahlungsverkehr/psd2/glossar-psd2-775462): Kontoinformationsdienst bezieht sich auf Zahlungskonten. Suchauszug.
11. [Sparkasse: PSD2](https://www.sparkasse.de/pk/ratgeber/finanzplanung/banking-tipps/psd-2.html): Zugang für online erreichbare Zahlungskonten. Suchauszug.
12. [OpenFIGI API-Dokumentation](https://www.openfigi.com/api/documentation): Herstellerdoku. Limits, keine Kurse, ISIN-Mapping.
13. [Finanztip: Dieses Consorsbank-Update solltest du nicht ignorieren](https://www.finanztip.de/daily/dieses-consorsbank-update-solltest-du-nicht-ignorieren/): 01.04.2026, SecurePlus wird Ende April 2026 abgelöst.
14. [Twelve Data: Pricing](https://twelvedata.com/pricing) und [llms.txt](https://twelvedata.com/llms.txt): Herstellerangaben. Basic 8/min, 800/Tag, US; Grow ab 29 USD; ISIN-Add-on.
15. [Twelve Data Support: Deutsche Börse Xetra (XETR)](https://support.twelvedata.com/en/articles/5735196-deutsche-borse-xetra-xetr): Xetra ab Grow, EOD. Nur Suchauszug (Abruf 404).
16. [Alpha Vantage: Support](https://www.alphavantage.co/support/): Herstellerseite, 25 Anfragen pro Tag.
17. [Finance::Quote::Finnhub 1.72](https://metacpan.org/pod/Finance::Quote::Finnhub): 25.10.2026. Free Tier 60/min, nur US-Titel. Drittquelle.
18. [FMP: Plan wählen (Blog)](https://site.financialmodelingprep.com/insights/platform/how-to-choose-the-right-financial-modeling-prep-plan-for-your-workflow) und [FMP Personal Use Pricing](https://site.financialmodelingprep.com/api/pricing-md): 250/Tag, US-only, Starter 29 USD. Nur Suchauszüge (403).
19. [Marketstack: Pricing](https://marketstack.com/pricing): Herstellerseite. 100 Anfragen pro Monat, EOD, Non-Commercial.
20. [EODHD: Pricing](https://eodhd.com/pricing): Herstellerseite. Free 20/Tag, All-World 19,99 €/Monat.
21. [EODHD: Search API](https://eodhd.com/financial-apis/search-api-for-stocks-etfs-mutual-funds) und [Exchanges](https://eodhd.com/financial-apis/list-supported-exchanges): ISIN-Suche, Börsencode XETRA.
22. [EODHD Hilfe: Personal use](https://eodhd.com/help/personal-use): Bedingungen der persönlichen Lizenz. Suchauszug.
23. [Deutsche Börse MDS: MDDA Price List 10_15](https://www.mds.deutsche-boerse.com/resource/blob/2596494/46831687414b475a00ef4bc9bb30faec/data/MDDA_Price_List_10_15.pdf): Gebühren für Privatpersonen, Tradegate ohne Gebühr. Suchauszug, Datum unbekannt.
24. [yfinance README](https://github.com/ranaroussi/yfinance): „intended for personal use only“, nicht von Yahoo unterstützt.
25. [yfinance Diskussion #2431: rate limited](https://github.com/ranaroussi/yfinance/discussions/2431): 429-Sperren, teils über 24 h. Suchauszug, 2025.
26. [Portfolio Performance Hilfe: Historical prices](https://help.portfolio-performance.info/en/concepts/historical-prices/): Alpha Vantage und Finnhub „changed their offerings“, Yahoo CSV seit Ende 2024 kostenpflichtig, Empfehlung eigene Quelle und Yahoo.
27. [python-fints: Reading operations](https://python-fints.readthedocs.io/en/latest/reading.html): `get_holdings` über HKWPD, Felder der Holdings.
28. [EZB: Euro foreign exchange reference rates](https://www.ecb.europa.eu/stats/policy_and_exchange_rates/euro_reference_exchange_rates/html/index.en.html) und [ECB Data Portal API](https://data.ecb.europa.eu/help/api/data): Referenzkurse gegen 16:00 MEZ, SDMX-REST. Suchauszüge (Portal 503).
29. [Stack Overflow (Archiv): DAX/Xetra bei Alpha Vantage](https://kiwix.lema.org/stackoverflow.com_en_all_2023-11/questions/47357105/dax-xetra-on-alphavantage) und [n8n Forum: Euronext-Ticker](https://community.n8n.io/t/euronext-stock-ticker-not-accepted/234623): Symbolformat, ISIN scheitert. Alt bzw. Einzelquelle.
30. [AWS Open Data: Deutsche Börse Public Dataset](https://registry.opendata.aws/deutsche-boerse-pds/): wird nicht mehr gepflegt.

## Open questions

- **BPD der Consorsbank:** Ob HKWPD und HKWDU angeboten werden, in welcher Version, und ob HIPINS für HKWPD eine TAN verlangt, zeigt nur ein eigener Dialog-Init. Weil schon der Log-in eine TAN braucht [1], muss Roman dabei die App bedienen.
- **TAN-Häufigkeit bei der Consorsbank:** Die Bank sagt „für den Login“. Ob sie nach der Verordnung 2022/2360 für reine Abrufe eine 180-Tage-Ausnahme gewährt, ist nicht belegt. Der Outbank-Artikel zur TAN-Häufigkeit war nicht abrufbar.
- **Server-Adresse:** Nur eine Einzelquelle hinter Log-in [5]. Beim ersten Dialog oder in der Hibiscus-/hbci4java-Bankliste gegenprüfen.
- **Welche BLZ für das eigene Depot:** 76030080 oder 70120400 (ehemals DAB) hängt von der Herkunft des Depots ab.
- **Inhalt der Consorsbank-Exporte:** Welche Ansicht welchen CSV-Export hat (Bestand, Umsätze, Orderbuch), ließ sich ohne Kundenzugang nicht klären.
- **EODHD-Abdeckung der eigenen Titel:** Ob jede ISIN aus Romans Depots (IE/LU-ETFs, Geldmarkt-ETF) einen Xetra-Ticker bei EODHD hat, braucht einen Test mit dem Free Tier (20 Abrufe am Tag reichen dafür).
- **Lizenztexte:** Yahoo-ToS, justETF-AGB (PDF ohne lesbaren Text), Alpha-Vantage-ToS, EZB-Wiederverwendungsbedingungen und Portfolio-Report-Bedingungen habe ich nicht im Wortlaut gelesen.
