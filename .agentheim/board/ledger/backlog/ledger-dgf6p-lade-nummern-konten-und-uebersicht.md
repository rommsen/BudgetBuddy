---
id: ledger-dgf6p
title: "Späte Antworten: Konten, Stände und Lena-Farbe im Kassenbuch und in der Übersicht ohne Lade-Nummer"
status: backlog
type: bug
context: ledger
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [bestandsreview, spaete-antworten, uebersicht]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview ledger vom 2026-12-05, Gruppe G1. Abgespalten aus ledger-mmh7k beim Verfeinern. Eine späte Antwort eines älteren Ladens überschreibt frischere Konten oder Stände, oder setzt die Konten auf Fehler.

## What
Zwei Befunde in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md` (Gruppe G1):

- src/Client/Components/Ledger/State.fs:2035 | standards/frontend/overview.md „Gelerntes“ (späte Antworten) | mittel | `AccountsLoaded` und `AccountsRefreshed` tragen keine Lade-Nummer. Ein spät scheiterndes `LoadAccounts` setzt `Accounts = Failure` über eine erfolgreiche Antwort von `RefreshAccounts`. `AccountsGeneration` wie `BalancesGeneration`.
- src/Client/Components/Overview/State.fs:22 | README ledger (Lade-Nummer `BalancesGeneration`, „in der Leiste wie in Seitenleiste und Übersicht“) | mittel | `AccountsLoaded` und `BalancesLoaded` der Übersicht (Zeilen 137-140) tragen keine Anfragenummer; eine späte Antwort überschreibt Stände, die `syncNavAccounts` nach einem Spiegel-Lauf frischer gesetzt hat. Anfragenummer wie bei `RecentRequest`, ebenso für `LenaFlagLoaded`.

## Acceptance criteria

- [ ] `LoadAccounts` und `RefreshAccounts` im Kassenbuch tragen eine gemeinsame Lade-Nummer (`AccountsGeneration`, Muster `BalancesGeneration`). Nur die Antwort des zuletzt gestarteten Ladens zählt, Erfolg wie Fehler. Eine späte Antwort setzt `Accounts` nicht auf `Failure` und baut die Liste nicht neu auf (heute ruft ein spätes `AccountsLoaded (Ok …)` `rebuildEntries` auf, obwohl `RefreshAccounts` schon geantwortet hat).
- [ ] `syncNavAccounts` (`src/Client/State.fs`) reicht Konten nur aus der aktuellen Antwort an Übersicht und Seitenleiste weiter, wie heute bei den Ständen.
- [ ] Die Übersicht bindet Konten, Stände und die Lena-Farbe an eine Anfragenummer (Muster `RecentRequest`). Schreibt `syncNavAccounts` frischere Konten oder Stände, ist jede vorher gestartete Antwort der Übersicht überholt.
- [ ] Die Lena-Farbe im Kassenbuch (`LenaFlagSettingsLoaded`) übernimmt nur die Antwort des zuletzt gestarteten Ladens.
- [ ] Regressionstests im Client-`update` unter .NET, vor dem Fix rot: spätes Scheitern von `LoadAccounts` nach Erfolg von `RefreshAccounts` (heute `Accounts = Failure`); späte Übersichtsantwort nach `syncNavAccounts` (heute überschreibt sie die frischeren Stände). Intakt: ein einzelnes Laden wirkt wie heute, ein spätes Scheitern ohne geladenen Stand zeigt den Fehler.
- [ ] Aufzählung aller Reihenfolgen (Doktrin Punkt 20) von `LoadAccounts`, `RefreshAccounts`, Übersichts-Laden und den Antworten (Ok, Error) durch das echte `update` der Wurzel. Das Orakel prüft unabhängig vom Code, dass Konten und Stände von der zuletzt gestarteten Abfrage stammen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: abgespalten aus ledger-mmh7k (Kassenbuch zeigt nach einer Änderung den alten Stand), weil die Lade-Nummern einen anderen Mechanismus und andere Dateien betreffen (Wurzel `src/Client/State.fs`, `Overview/State.fs`). Beide Befunde am Code auf `main` (8651c6d5) nachgelesen, sie gelten.

- Die README ledger sagt heute schon „Antworten auf überholte Anfragen verwirft die Übersicht (Anfrage-Nummer je Strang)“; für Konten, Stände und Lena-Farbe stimmt das im Code nicht. Nach der Task trifft der Satz zu. README_DELTA: die Lade-Nummer der Konten bei **Lade-Nummer** (`BalancesGeneration`) ergänzen.
- Testdateien: `LedgerBackgroundRefreshTests.fs` (`syncNavAccounts`), `OverviewTests.fs`, `LedgerPageTests.fs`.
- `src/Shared` bleibt unverändert, die Fixtures in `scripts/*.test.mjs` sind nicht betroffen.
- Kein ADR nötig, die Lade-Nummer steht in der README.
- Läuft parallel zu ledger-mmh7k: gleiche Dateien `Ledger/State.fs` und `Ledger/Types.fs`, andere Stellen.
