# budgeting: Index (knowledge)

Catalog of ADRs, research, and concept synthesis pages scoped to this bounded context.

> Updated by: `work` (BC-scoped ADRs, concept page links), `research` (BC-scoped reports).
> Hand-edits are fine but the skills will append at the section markers below.

---

## ADRs scoped to this BC

<!-- adr-local:start -->
- **0127**: Erwartete Einnahmen sind Zustand und ändern nur das Urteil über ein Minus (gelb statt rot), angelegt aus einer Buchung, erkannt am Payee, überall nur als Summe gezeigt · 2027-01-01 · `../../decisions/0127-erwartete-einnahmen-zustand-und-nur-das-urteil.md`
- **ADR 0107**: BB rechnet Vortrag und Zu verteilen parallel zu YNAB, ab einem Anker aus YNABs Vormonat (Ereignis `BudgetAnchoredFromYnab`). Rücktest an nachgelesenen Monaten, Kontrollsumme über die Budget-Konten, laufender Vergleich beim Nachziehen. `decisions/0107-vortrag-und-zu-verteilen-parallel-zu-ynab-ab-einem-anker.md`
- **ADR 0104**: Ausgleichen als ein Sammelbefehl assignMany. Mehrere Zuweisungen nach Zu verteilen mit einer Befehls-Id und einem Lesen, AssignmentChangedInBb Version 2 mit Lines, Rückgängig für den ganzen Lauf.
- **0090**: Targets nach YNAB schreiben: geplant gegen YNABs heutiges Goal, gesendet nur, was abweicht (goal_frequency nur bei anderer Art oder anderem Rhythmus); Erfolg und Fehlschlag als Ereignisse im Target-Stream, die letzte Entscheidung gewinnt · 2026-11-08 · `../../decisions/0090-targets-nach-ynab-schreiben-gegen-ynabs-goal.md`
- **ADR 0085**: Targets anwenden mit Auswahl. Der Client schickt nur die gewählten Zeilen der Vorschau, der Server gleicht sie als Teilmenge der frischen ab und schreibt nur sie; Leiste und Vorschau rechnen die Summe aus derselben Funktion. `decisions/0085-targets-anwenden-mit-auswahl.md`
- **ADR 0084** — BB führt das Budget, YNAB wird Spiegel: Zuweisen, Verschieben, Pausen und Targets als Ereignisse in Streams je Monat und je Target, Goals in YNAB eingefroren mit Rückweg-Aktion, Fehlbetrag als BB-Rechnung mit Parallelrechnung vor dem Umschalten — `decisions/0084-bb-fuehrt-das-budget-ynab-wird-spiegel.md`
- **ADR 0082** — Targets prüfen ist eine eigene Seite ohne Gedächtnis, Einordnung nach Monatswert, Ø der gezählten Monate und Periode des Rhythmus; löst ADR 0075 Punkt 1 für Passt das Target noch? ab — `decisions/0082-targets-pruefen-als-eigene-seite-mit-pruefregel.md`
- **ADR 0079** — Die Pause eines Targets ist eine Ereignisfolge in BB, die Kategorie trägt ihre Quelle, zusammengeführt beim Bau des Monats — `decisions/0079-pause-als-ereignisfolge-in-bb.md`
- **ADR 0080** — Target-Änderungen nur im laufenden Monat, in eigenen Tabellen festgehalten, gegen den gezeigten Stand geplant, unter einer Sperre je Kategorie geschrieben; Nachtrag zu 0074 Punkt 5 — `decisions/0080-target-aenderungen-nur-im-laufenden-monat.md`
- **ADR 0078** — Nachtrag zu 0069: Das Feld Zugewiesen setzt den fertigen Wert absolut (`assignMoney`), Verschiebungen und der Fehlbetrag-Knopf bleiben relativ. — `decisions/0078-nachtrag-zuweisen-feld-setzt-zugewiesen-absolut.md`
- **ADR 0076** — Nachtrag zu 0074: Monatsrahmen je Seitenaufruf im Client, eigenes Endpoint getBudgetFrame, Zusammenführen im Client, kein Server-Cache. — `decisions/0076-nachtrag-monatsrahmen-je-seitenaufruf.md`
- **ADR 0074** — Freie Monate: Monatswert, Fenster aus GET /months, Fähigkeiten je Monatsart — `decisions/0074-freie-monate-aus-dem-ynab-fenster.md`
- **ADR 0073** — Pause nur in BB, je Kategorie und Monat, nicht nach YNAB — `decisions/0073-pause-nur-in-bb.md`
- **ADR 0072** — Targets über BB: YNAB führt, BB bearbeitet und zieht nach, nur geänderte Felder — `decisions/0072-targets-ueber-bb-ynab-fuehrt.md`
- **0070**: Gewinnt YNAB beim erneuten Senden an der Quelle, schließt das ungesendete Ziel als "in YNAB geändert"; die Verschiebung ist damit erledigt, Roman muss das Geld gegebenenfalls von Hand verschieben.
- **0069**: Verschieben und Zuweisen als Budget-Bewegungen (Herkünfte "Verschieben" und "Zuweisen", Gruppen-Id), relativ zum frisch gelesenen Zugewiesen angewendet, erst festhalten dann senden, gleiche Sperre je Monat · 2026-10-29 · `../../decisions/0069-verschieben-und-zuweisen-als-budget-bewegungen.md`
- **0065**: Budget-Beträge in Stufe 1 live aus YNAB, nicht in BB gespeichert; Targets anwenden hält je Kategorie eine unveränderliche Budget-Bewegung fest, Ergebnisse werden angehängt, dann ein PATCH je Kategorie mit Abbruch bei 429 · 2026-10-26 · `../../decisions/0065-budget-zustand-live-aus-ynab-budget-bewegungen-in-bb.md`
<!-- adr-local:end -->

## Research touching this BC

<!-- research-local:start -->
- **reports-muster-handy-nutzerstimmen-2026-12-10**: Muster für die Tabelle Kategorie × Monat (laufender Monat, Ausreißer, Drilldown, Nullen), Tabellen am Handy, Nutzerstimmen zu Reports · 2026-12-10 · `../../research/reports-muster-handy-nutzerstimmen-2026-12-10.md`
- **reports-apps-im-vergleich-2026-12-10**: Reports in Finanz-Apps im Vergleich (YNAB, PocketSmith, Actual, Lunch Money, Monarch, Simplifi u. a.), Bedienung und Bausteine eines Reports-Bereichs · 2026-12-10 · `../../research/reports-apps-im-vergleich-2026-12-10.md`
- **ynab-zu-verteilen-ueber-monatsgrenzen** — Probe im Test-Budget: YNAB meldet je Monat min(Kette, max(0, Ende der Kette)); die Kette ist der Stand am Monatsende, Kontrollsumme und Rückrechnung ab dem letzten Monat treffen sie — 2026-12-05 — `../../research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`
- **ynab-reihenfolge-monate-target-schreiben-2026-11-02** — Reihenfolge kommt aus GET /categories, Monate aus GET /months, nur geänderte Target-Felder senden — `research/ynab-reihenfolge-monate-target-schreiben-2026-11-02.md`
- **ynab-api-targets-zuweisung** — YNAB-API: Targets lesen, Fehlbetrag goal_under_funded, Zuweisen per PATCH, Verfügbar pro Monat — 2026-10-25 — `../../research/ynab-api-targets-zuweisung-2026-10-25.md`
- **ynab-unkategorisiert-am-monatsende** — Probe im Test-Budget: Uncategorized als Kategorie ohne Zuweisung, Minus senkt Zu verteilen des Folgemonats, Plus wird vorgetragen, Neuberechnung nach dem Kategorisieren — 2026-12-04 — `../../research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`
<!-- research-local:end -->

## Concepts (opt-in synthesis pages)

<!-- concepts:start -->
<!-- concepts:end -->

## Pointers

- BC README (ubiquitous language, invariants): `README.md`
- Global ADR that created this BC: `../../decisions/0063-budget-ist-die-naechste-faehigkeit-vor-der-etf-bewertung.md`
- Task board (tasks by status) for this BC: `../../../board/budgeting/INDEX.md`
