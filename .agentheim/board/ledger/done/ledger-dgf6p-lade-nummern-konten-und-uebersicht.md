---
id: ledger-dgf6p
title: "Späte Antworten: Konten, Stände und Lena-Farbe im Kassenbuch und in der Übersicht ohne Lade-Nummer"
status: done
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

## Outcome

Lade-Nummern für Konten, Stände und Lena-Farbe in Kassenbuch und Übersicht (Bestandsreview ledger, Gruppe G1).

- Kassenbuch (`src/Client/Components/Ledger/State.fs`, `Types.fs`): neue Felder `AccountsGeneration` (gemeinsam für `LoadAccounts` und `RefreshAccounts`) und `LenaFlagGeneration`. `AccountsLoaded`, `AccountsRefreshed` und `LenaFlagSettingsLoaded` tragen die Nummer ihres Starts. Eine Antwort auf einen älteren Start fällt weg, bei Erfolg wie bei Fehler. Reine Start-Funktionen `startAccountsLoad`, `startAccountsRefresh` und `startLenaFlagLoad` geben Modell und Antwort-Konstruktor zurück (Muster `startTotalsRefresh`). Die Aufrufe liegen hinter einem Lambda, damit `update` unter .NET läuft.
- Übersicht (`src/Client/Components/Overview/State.fs`, `Types.fs`): neue Felder `AccountsRequest` und `BalancesRequest`. `AccountsLoaded`, `BalancesLoaded` und `LenaFlagLoaded` tragen eine Anfrage-Nummer, die Lena-Farbe die Nummer von `NotInYnabRequest` (gleicher Ladezug wie Sync-Historie und Sperre). `beginEnter` und `beginAccounts` zählen hoch. `startAccounts` und `accountsAnswers` binden die Antworten. `applyAnswer` verwirft überholte Antworten.
- Wurzel (`src/Client/State.fs`, `syncNavAccounts`): Konten nur aus der Antwort auf den zuletzt gestarteten Start des Kassenbuchs. Übernimmt sie Konten oder Stände (Ok), zählt sie die passende Nummer der Übersicht hoch.
- Tests: `src/Tests/AccountsLoadOrderTests.fs`, 13 neue Tests. Regressionen: spätes Scheitern von `LoadAccounts` nach Erfolg von `RefreshAccounts`; später Erfolg ohne Neuaufbau; späte Übersichtsantwort nach `syncNavAccounts` (Konten und Stände); Lena-Farbe im Kassenbuch und in der Übersicht. Intakt-Fälle: einzelnes Laden, spätes Scheitern ohne geladenen Stand zeigt den Fehler. Dazu zwei Aufzählungen nach Doktrin Punkt 20 durch das echte Wurzel-`update`: 90 Reihenfolgen von zwei Kassenbuch-Starts (Konten: `LoadAccounts` und `RefreshAccounts`, Stände: zweimal `LoadBalances`) und einem Übersichts-Laden mit allen 8 Kombinationen aus Ok und Error, je ohne und mit geladenem Anfangsstand. Ein eigenes Orakel prüft Kassenbuch- und Übersichtswert. Bestehende Tests sind auf die neue Nachrichtenform umgestellt. Die Welt-Simulation in `LedgerBackgroundRefreshTests.fs` holt die Antwort jetzt über `startAccountsRefresh`.
- Rot vor dem Fix, gezeigt per Mutation (jede Wache einzeln entfernt, dann gebaut und die neuen Tests laufen lassen, danach zurückgesetzt). Rot wurden die Wache der Konten im Kassenbuch (3 Tests), das Hochzählen in `syncNavAccounts` für Konten (2) und für Stände (2), die Kassenbuch-Nummer in `syncNavAccounts` (1), die Wache der Übersicht für Konten (3), für Stände (2) und für Lena (1) sowie die Wache der Lena-Farbe im Kassenbuch (1). Rot wurde auch eine Antwort, die an die Nummer vor dem Hochzählen gebunden ist (2). Kein Überlebender in dieser Liste von 9 Mutanten.
- Gate: `VERIFY: PASS (dotnet 6468 grün, node 464 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`.
- README-Delta mit `npm run check:readme-delta -- --bc ledger` geprüft, Exit 0, „Ganz nachlesen: keine Einträge“.

Vom Worker entschieden:
- Vorher hatte die Übersicht keine Nummer für Konten und Stände. Nachher hat sie zwei getrennte Nummern (`AccountsRequest`, `BalancesRequest`) statt einer gemeinsamen. Grund: Übernimmt `syncNavAccounts` nur Konten, bleibt die laufende Stände-Antwort der Übersicht gültig. Sonst stünden die Stände ohne eigenes Laden des Kassenbuchs dauerhaft auf „lädt“.
- Ein Fehler aus dem Kassenbuch macht die laufende Anfrage der Übersicht nicht überholt. Nur ein Erfolg tut das, damit eine spätere Antwort der Übersicht mit Konten den Fehler ersetzen kann. Neu reicht `syncNavAccounts` auch `AccountsRefreshed (Error)` wie `AccountsLoaded (Error)` weiter (`lateFailure`, wirkt nur ohne geladenen Stand).
- Die Lena-Farbe der Übersicht hängt an `NotInYnabRequest` und bekommt keine eigene Nummer, weil sie im selben Ladezug wie Sync-Historie und Sperre geladen wird.
- Reihenfolge zwischen Kassenbuch und Übersicht: Laut Kriterium 3 macht ein übernommener Erfolg des Kassenbuchs jede vorher gestartete Antwort der Übersicht überholt. Das gilt auch, wenn das Laden des Kassenbuchs vor dem der Übersicht gestartet wurde. Gezeigt wird dann die zuletzt eingetroffene gültige Antwort. Sie kam nach jedem verworfenen Start, ist also nicht älter. So steht es im Orakel der Aufzählung.

Für die Kann-Sammlung:
- `LoadBalances` im Kassenbuch hat noch keine reine Start-Funktion. Der vorhandene Test liest die Nummer nach dem Start aus dem Modell, nicht aus dem Antwort-Konstruktor (Muster `startAccountsLoad` wäre einheitlicher).
