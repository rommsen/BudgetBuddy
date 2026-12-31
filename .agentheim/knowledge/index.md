# Index

Top-level catalog of this project's bounded contexts, global decisions, and research.
For BC-scoped artifacts, see each BC's `INDEX.md`.

> Updated by: `model` (BC creation), `work` (global ADRs), `research` (reports tagged global / cross-BC), backfill script.
> Hand-edits are fine but the skills will append at the section markers below.

---

## Bounded contexts

<!-- bc-list:start -->
- **factsheets** — Steckbriefe: Verträge und Finanzdinge an der Kategorie, liest budgeting und ledger, besitzt nur den Steckbrief (neu 2026-12-14, ADR 0116) — `contexts/factsheets/INDEX.md`
- **budgeting** — Das Budget: zuweisen, verschieben, Targets anwenden, BB führt und YNAB wird nachgezogen (neu 2026-10-25, ADR 0063) — `contexts/budgeting/INDEX.md`
- **ledger** — BBs dauerhaftes Kassenbuch über alle Konten mit Herkunft und auditierbarer Historie (neu 2026-09-06, ADR 0012) — `contexts/ledger/INDEX.md`
- **banking-import** — Holt Bank-Transaktionen (Comdirect) und beurteilt Duplikate vor dem Push — `contexts/banking-import/INDEX.md`
- **categorization** — Regelbasierte Auto-Kategorisierung + Order-ID-Propagierung — `contexts/categorization/INDEX.md`
- **ynab-sync** — Push nach YNAB mit Import-ID-Dedup, Splits, Payees; seit ADR 0012 auch Spiegel YNAB → Kassenbuch — `contexts/ynab-sync/INDEX.md`
- **infrastructure** — Globally-true Technik: Stack, Persistence, Transport, Deployment — `contexts/infrastructure/INDEX.md`
- **design-system** — Frontend-Infrastruktur: visuelle Sprache, Tokens, Komponenten, Styleguide-Gate — `contexts/design-system/INDEX.md`
<!-- bc-list:end -->

## Global ADRs (scope: global)

<!-- adr-global:start -->
- **0126** — Consors als zweite FinTS-Bank: Bank per Schlüssel, Sidecar bleibt zustandslos ohne gespeicherte Kundensystem-ID, die TAN geht mit einem neuen Login mit, „TAN nötig“ als gespeicherter Zustand — 2026-12-31 — `decisions/0126-consors-als-zweite-fints-bank-tan-mit-neuem-login.md`
- **0124** — Nachricht bei neuen Fragen über Web-Push aus BB selbst, je Gerät eingeschaltet, ein Tipp öffnet „Fragen an dich“. VAPID-Schlüssel verschlüsselt in SQLite, Abos je Gerät, nur Name und Zahl im Text. Löst 0123 (ntfy) ab. Nachtrag: meldet auch Roman den Verlust der Bankverbindung, eigener Schalter, nachts erst um 8 Uhr. — 2026-12-23 — `knowledge/decisions/0124-nachricht-ueber-web-push-an-die-geraete-des-gefragten.md`
- **0123** — Nachricht über ntfy.sh an den Gefragten, gebündelt (5 Minuten nach der letzten, höchstens 30 nach der ersten Frage), nur Name und Zahl; das Thema ist ein Secret und geht nur an den eigenen Nutzer, ohne `BB_PUBLIC_URL` sendet BB nichts (ersetzt 0071 Punkt 9) — 2026-12-23 — `knowledge/decisions/0123-nachricht-ueber-ntfy-an-den-gefragten.md`
- **0121** — Nutzer ohne Anmeldung als Zustand (`users`, Roman und Lena mit festen Ids, kein Löschen); der Urheber jeder Entscheidung steht als Id in `actor_ref`, ohne Id gilt Roman, Schreiben ohne gültigen Nutzer wird abgelehnt (ab infrastructure-hndrc) — 2026-12-22 — `knowledge/decisions/0121-nutzer-ohne-anmeldung-urheber-im-ereignis.md`
- **0120** — Die Version des Servers ist der Bauzeitpunkt im Image (`BB_VERSION`), der Client erkennt daran einen Deploy (`ServerInfoApi.getServerVersion`, gemerkt in `localStorage`) — 2026-12-22 — `knowledge/decisions/0120-version-des-servers-aus-dem-bauzeitpunkt.md`
- **0119** — YNAB wird aus dem Code entfernt: Wege ohne YNAB-Ziel bleiben allein, YNAB-Ereignisse und -Tabellen bleiben als Historie lesbar, fünf Rückbau-Tasks vor ledger-pjqs6 — 2026-12-19 — `knowledge/decisions/0119-ynab-wird-aus-dem-code-entfernt.md`
- **0117** — Depots als Wertpapierkonten im Kassenbuch (Budget-Achse am Konto, Geldmarkt-ETF im Budget, Direkt-Depot außerhalb, Zuordnung je ISIN), Bestand aus dem ING-Abruf (HKWPD), Bewertung einmal im Monat als Buchung, Käufe als Übertrag; `wealth` entfällt — 2026-12-18 — `knowledge/decisions/0117-depots-als-wertpapierkonten-bestand-aus-dem-bankabruf.md`
- **0116** — Steckbriefe als eigener Kontext `factsheets` (Anker ist die Kategorie, Kosten und Rhythmus aus dem Target, Zustand und kein Ereignis) und fünfter Ort der Navigation; ein sechster Ort braucht wieder eine ADR — 2026-12-14 — `knowledge/decisions/0116-steckbriefe-eigener-kontext-und-fuenfter-ort.md`
- **0115** — Reports ist der vierte Ort der Navigation (`#/reports`) nach Übersicht, Kassenbuch und Budget; bis zu einem zweiten Report öffnet er direkt „Einnahmen und Ausgaben“, ein fünfter Ort braucht wieder eine ADR — 2026-12-10 — `knowledge/decisions/0115-reports-als-vierter-ort.md`
- **0112** — Schreibwege ohne YNAB: eine Entscheidung „YNAB-Ziel“ für alle Schreibwege des Kassenbuchs, ohne Ziel schreibt nur BB ohne Vormerkung, keine Buchung ist dann offen; die Gegenbuchung eines Übertrags legt BB ab sofort selbst an, der Spiegel verknüpft YNABs — 2026-12-06 — `knowledge/decisions/0112-schreibwege-ohne-ynab-ein-ynab-ziel-fuers-kassenbuch.md`
- **0111** — BB führt die Stammdaten: eine Kategorienliste in BB, alle Leser lesen nur sie, YNAB bleibt bis zum Schalter Schreibziel; Payees abgeleitet, Kontenwahl aus dem Kassenbuch — 2026-12-06 — `knowledge/decisions/0111-bb-fuehrt-die-stammdaten.md`
- **0106** — YNAB endet am 2. Februar 2027: Etappe 4 „Ohne YNAB“ mit Termin, Umfang und Regel für die Reihenfolge — 2026-12-04 — `knowledge/decisions/0106-ynab-endet-etappe-4-ohne-ynab.md`
- **0087** — Bedeutungsschicht: Palette 2 ohne Seitenausnahmen, Lena als Flag, drei Orte, Panel statt Dialog, Tastenregeln — 2026-11-07 — `knowledge/decisions/0087-bedeutungsschicht-palette-2-und-muster.md`
- **0086** — Fahrplan zu 95 % BB aus einer Hand: drei Orte (Übersicht, Kassenbuch, Budget), Etappen Bedeutungen, Lücken, ein Produkt; Kategorie-Verwaltung wird Ziel — 2026-11-07 — `knowledge/decisions/0086-fahrplan-ein-produkt-aus-einer-hand.md`
- **0083** — Gemeinsame Ereignistabelle `events` für ledger und budgeting (Umschlag, globale Reihenfolge, Befehls-Id, Read-Model-Kriterium); Geld-Fakten und Entscheidungen über Geld sind Ereignisse, alles andere Zustand — 2026-11-05 — `knowledge/decisions/0083-gemeinsame-ereignistabelle-fuer-kernkontexte.md`
- **ADR 0077** — Nachtrag zu 0075: Token calm-yellow, Button.secondary ändert nur den Hover, bestehende Seiten ziehen sofort mit. — `decisions/0077-nachtrag-calm-yellow-und-button-secondary.md`
- **ADR 0075** — Farbrollen: Gelb für offen, neutrale Knöpfe, Teal für Ausgewähltes und Navigation — `decisions/0075-farbrollen-gelb-und-neutrale-knoepfe.md`
- **0071** — Comdirect-Bankverbindung lebt per Refresh-Token im Server, mit schmalem Bank-Port, vorbereitendem Zeitplan und Web-Push bei Verlust; gilt unter Vorbehalt des Live-Beweises — 2026-10-30 — `decisions/0071-comdirect-bankverbindung-per-refresh-token-bank-port-und-web-push.md`
- **0063** — Das Budget ist die nächste große Fähigkeit vor der ETF-Bewertung, YNAB abschalten wird Richtung, eigener Context budgeting — 2026-10-25 — `knowledge/decisions/0063-budget-ist-die-naechste-faehigkeit-vor-der-etf-bewertung.md`
- **0012** — BudgetBuddy wird führendes System, YNAB Projektion und Fallback (löst ADR 0001 ab) — 2026-09-06 — `knowledge/decisions/0012-budgetbuddy-leads-ynab-projects.md`
- **0003** — Quick Add aktiviert Phase 0 der Ersatz-Idee (Amendment zu ADR 0001) — 2026-06-12 — `knowledge/decisions/0003-quick-add-activates-phase-0.md`
- **0002** — Drei Bounded Contexts entlang der Sync-Pipeline — 2026-06-01 — `knowledge/decisions/0002-three-bounded-contexts.md`
- **0001** — *(abgelöst durch 0012)* BudgetBuddy ist ein YNAB-Companion, kein YNAB-Ersatz — 2026-06-01 — `knowledge/decisions/0001-companion-not-replacement.md`
<!-- adr-global:end -->

## Cross-BC research

Research reports relevant to more than one BC (or to the project as a whole). BC-specific
reports are listed in each BC's `INDEX.md`.

<!-- research-global:start -->
- **ynab-funktionen-katalog-2026-12-11** — Katalog der YNAB-Funktionen Stand Ende 2026 (Cost to Be Me und Expected Income, Auto-Assign, Snooze, Focused Views, Assign-Modus, Undo, Reports, Mobil, MCP) mit Abgleich gegen BB — `knowledge/research/ynab-funktionen-katalog-2026-12-11.md`
- **farbschema-neon-dark-2026-11-07** — Farbschema für das dunkle Neon-Theme: Rollen, Kontraste nach WCAG, Prüfung der heutigen Tokens, Vorschlags-Palette, Lena-Farbe vs. Flags (Etappe 1, ADR 0086) — `knowledge/research/farbschema-neon-dark-2026-11-07.md`
- **seitenlayout-liste-detail-2026-11-07** — Layout-Regeln für Liste plus Detail am Handy und PC, Alternativen zu horizontalen Leisten, Navigation mit 3 bis 5 Zielen (Etappe 1, ADR 0086) — `knowledge/research/seitenlayout-liste-detail-2026-11-07.md`
<!-- research-global:end -->

## Pointers

- Vision: `vision.md`
- Context map: `context-map.md`
- Protocol (chronological log): `../board/protocol.md` — newest entries on top
- All ADRs: `knowledge/decisions/`
- All research: `knowledge/research/`
