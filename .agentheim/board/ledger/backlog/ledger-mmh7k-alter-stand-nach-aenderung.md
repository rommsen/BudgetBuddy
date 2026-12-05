---
id: ledger-mmh7k
title: "Kassenbuch zeigt nach einer Änderung den alten Stand: Prüfstand im Detail, Summenzeile, Filter"
status: backlog
type: bug
context: ledger
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [captured, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview ledger vom 2026-12-05, Gruppe G1. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md`:

### G1 Kassenbuch zeigt nach einer Änderung den alten Stand: Prüfstand im Detail, Summenzeile, Filter (hoch, 7 Befunde, ledger)
Die Einzel- und Sammelwege tragen ihr Ergebnis verschieden in den Zustand ein. Kategorie und Flag schreiben `DetailFor`
fort und wenden `applyFilterEffect` an, Prüfvermerk, Betrag, Memo und Payee nicht oder nur teilweise. Dazu fehlen
Lade-Nummern an drei Antworten.

- src/Client/Components/Ledger/State.fs:390 | README ledger, Buchungs-Detail (Prüfstand „zu prüfen“/„geprüft“), standards/frontend/overview.md „Gelerntes“ | hoch | `applyReviewMarkResult` sucht die Buchung nur in `Entries` und gibt bei fehlender Zeile das Modell unverändert zurück. Bei einem Detail über `#/ledger/entry/<id>` (Sprung aus dem Budget) für eine Buchung außerhalb der geladenen Seiten setzt „Geprüft“ den Vermerk auf dem Server, Kopf und Knopf zeigen weiter „zu prüfen“; ebenso bei `ReviewMarkRetried` und Rückgängig. Über `findEntry` und `replaceEntry` gehen wie bei Kategorie, Memo, Betrag und Payee.
- src/Client/Components/Ledger/State.fs:1280 | ADR 0096 (Panel am PC zeigt die Auswahl), README ledger (Auswahl) | hoch | `applyReviewMarkBatch` nimmt bei aktivem Chip „Zu prüfen“ die geprüften Zeilen aus `Entries`, schreibt aber `DetailFor` nie fort. Bei genau einer gewählten Buchung am PC bleibt das Panel offen und zeigt „zu prüfen“ samt Knopf „Geprüft“ für eine schon geprüfte Buchung. `DetailFor` fortschreiben wie in `applyCategoryBatch` und `applyFlagBatch`.
- src/Client/Components/Ledger/State.fs:874 | README ledger, Summenzeile („die sichtbare Liste summiert sich zum Kontostand“), ADR 0055 Nachtrag 2026-10-24 (Treffer und Summe gehen sofort mit) | hoch | `applyAmountResult` ersetzt nur die Zeile. `TotalAmount` bleibt auf dem alten Betrag, `applyFilterEffect` läuft nicht: Nach „Betrag bearbeiten“ zeigt die Summenzeile (und unter `AllExcept` die Summe der Auswahl) bis zum nächsten Nachladen den alten Wert, und eine Zeile, die aus dem Betrags- oder Richtungsfilter fällt, bleibt Treffer. Differenz in `TotalAmount` buchen, danach `applyFilterEffect`, auch für Gegenbuchung und Rückgängig.
- src/Client/Components/Ledger/State.fs:830 | ADR 0055 Nachtrag 2026-10-24, README ledger (Auswahl, `applyFilterEffect`) | mittel | `applyMemoResult` und `applyPayeeResult` (Zeile 906) rufen `applyFilterEffect` nicht auf, obwohl die Suche über Payee und Memo prüft. Eine Zeile, die nicht mehr zur Suche passt, bleibt gewählt und zählt im Treffer. Nach `replaceEntry` `applyFilterEffect` anwenden.
- src/Client/Components/Ledger/State.fs:4646 | standards/frontend/overview.md „Gelerntes“ (späte Antworten) | mittel | `TotalsRefreshed` prüft nur `EntriesGeneration`. Zwei schnelle Kategorie-Änderungen bei Sortierung nach Kategorie starten zwei `RunRefreshTotals` in derselben Generation, die ältere Antwort kann Trefferzahl, Summe und Zähler überschreiben. Eigene Zählnummer je Summenabfrage.
- src/Client/Components/Ledger/State.fs:2035 | standards/frontend/overview.md „Gelerntes“ (späte Antworten) | mittel | `AccountsLoaded` und `AccountsRefreshed` tragen keine Lade-Nummer. Ein spät scheiterndes `LoadAccounts` setzt `Accounts = Failure` über eine erfolgreiche Antwort von `RefreshAccounts`. `AccountsGeneration` wie `BalancesGeneration`.
- src/Client/Components/Overview/State.fs:22 | README ledger (Lade-Nummer `BalancesGeneration`, „in der Leiste wie in Seitenleiste und Übersicht“) | mittel | `AccountsLoaded` und `BalancesLoaded` der Übersicht (Zeilen 137-140) tragen keine Anfragenummer; eine späte Antwort überschreibt Stände, die `syncNavAccounts` nach einem Spiegel-Lauf frischer gesetzt hat. Anfragenummer wie bei `RecentRequest`, ebenso für `LenaFlagLoaded`.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-05, raw, unrefined. Braucht einen Refine-Lauf in `modeling`, bevor sie nach todo geht.
