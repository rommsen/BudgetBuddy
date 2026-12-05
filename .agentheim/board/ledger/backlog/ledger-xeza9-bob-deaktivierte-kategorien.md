---
id: ledger-xeza9
title: "Bob bucht auf in BB deaktivierte Kategorien"
status: backlog
type: bug
context: ledger
created: 2026-12-05
completed:
depends_on: [ledger-nt03p]
blocks: []
tags: [bestandsreview, bob, security, categories]
related_adrs: [0066, 0068, 0088, 0097]
related_research: []
prior_art: []
---

## Why
Bestandsreview budgeting vom 2026-12-05, Gruppe G2. Abgespalten aus budgeting-wyhhr beim Verfeinern. Die Kategorienverwaltung (ADR 0088) kam nach Bob: Eine in BB deaktivierte Kategorie verschwindet überall aus der Auswahl, Bob bekommt sie weiter angeboten und kann darauf buchen.

## What
Ein Befund in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md` (Gruppe G2):

- src/Server/Ledger/Bot/Domain.fs:96 | ADR 0088 Punkt 2 und Nachtrag 2026-11-20 („Wirksam deaktiviert … gilt überall“) | mittel | `selectableBotCategories` filtert nur interne und versteckte Kategorien; `/bot/categories` (BotApi.fs:499) und `resolveBotCategory` bieten Bob in BB deaktivierte Kategorien und Kategorien deaktivierter Gruppen an. `effectiveDeactivated` aus dem Layout ebenfalls herausfiltern.

## Acceptance criteria

Auswahl und Vorschau (`src/Server/Ledger/Bot/Domain.fs`, `src/Server/BotApi.fs`):

- [ ] `GET /bot/categories` liefert keine Kategorie, die in BB wirksam deaktiviert ist (`effectiveDeactivated`: selbst deaktiviert oder in einer deaktivierten Gruppe nach YNABs heutiger Zuordnung). Interne und in YNAB versteckte Kategorien fehlen wie bisher.
- [ ] `POST /bot/transactions/preview` mit einer wirksam deaktivierten Kategorie (per Id oder per Name) antwortet wie bei einer unbekannten Kategorie: 422 `category_not_found` mit „Keine Kategorie passt zu '…'“ (entschieden von Roman am 2026-12-05). Es wird keine Vorschau gespeichert. Die `candidates` enthalten keine deaktivierte Kategorie, auch nicht bei `category_ambiguous`.
- [ ] Haben eine deaktivierte und eine aktive Kategorie denselben Namen, löst die Vorschau auf die aktive auf und meldet kein `category_ambiguous`.

Commit (entschieden von Roman am 2026-12-05: beim Commit prüfen):

- [ ] Commit einer Vorschau, deren Kategorie nach der Vorschau wirksam deaktiviert wurde (Kategorie oder Gruppe): 422 `category_deactivated` mit „Die Kategorie '<Name>' ist in BB deaktiviert, bitte eine neue Vorschau anlegen“. Es gibt keine Buchung im Kassenbuch und keinen Push. Ein zweiter Commit derselben Vorschau liefert wieder 422, wie `date_not_allowed` (ADR 0097 Punkt 3). Die Prüfung kommt nach `bookedFromLedger`: Eine schon gespeicherte Buchung wird weiter mit 200 gemeldet.

Nicht lesbarer Zustand und Cache:

- [ ] Ist BBs Kategorie-Zustand nicht lesbar, sperrt die Schnittstelle (fail-closed): Vorschau, Commit und `GET /bot/categories` antworten 503 `category_state_unavailable` mit „BBs Kategorie-Zustand ist nicht lesbar, Bob kann gerade nicht buchen“. Es gibt keine Vorschau, keine Buchung, keinen Push. Grund: ADR 0068 und 0097 erlauben nur strengere Grenzen; Vorbild ist `deactivatedForTargets` (ADR 0088 Nachtrag 2026-11-09, kein bestes Bemühen, weil es um Geld geht), nicht `layoutBestEffort`.
- [ ] Ein leeres Layout (nichts deaktiviert, Tabelle leer) ist lesbar: Alle Kategorien außer intern und versteckt bleiben wählbar.
- [ ] Kategorien und ihre Zuordnung zu Gruppen kommen weiter aus einem YNAB-Aufruf, 5 Minuten gecacht (ADR 0068 Punkt 4). BBs Layout wird bei jeder Anfrage frisch gelesen: Eine in BB deaktivierte Kategorie fehlt ab der nächsten Anfrage und nicht erst nach Ablauf des Caches.
- [ ] Die Grenzen sind fest im Code und nicht konfigurierbar. Die bestehenden Bob-Grenzen (500 € je Buchung, Tagessumme, 10 Commits, 31 Tage, 10 Anfragen pro Minute, Rumpf, Kategorie-Länge, kein Flag, Actor `Bob`) bleiben unverändert, ihre Tests bleiben grün.

Tests:

- [ ] Bot-Domäne rein (`src/Tests/BotDomainTests.fs`): Filter und Auflösung für Kategorie selbst deaktiviert, Gruppe deaktiviert (Kategorie selbst aktiv), leeres Layout; dazu gleicher Name aktiv und deaktiviert, und eine Kategorie, die eine deaktivierte Gruppe verlassen hat (wieder wählbar).
- [ ] Bot-API über die Pipeline (`src/Tests/BotApiTests.fs`, `BotEnv` mit neuem Port für das Layout): `GET /bot/categories` ohne deaktivierte; Vorschau mit deaktivierter Kategorie und mit Kategorie einer deaktivierten Gruppe (Status, Code, keine Vorschau gespeichert); Commit nach Deaktivieren (Status, Code, keine Buchung, kein Push, zweiter Commit wieder 422); Layout nicht lesbar bei Vorschau, Commit und Liste (503, keine Buchung); Cache-Fall (Kategorie im Layout deaktivieren, nächste Anfrage innerhalb der 5 Minuten, YNAB wird nicht neu gelesen, die Kategorie fehlt). Jeder vor dem Fix rot, der Kommentar nennt den Bug.
- [ ] Der Live-Anschluss des neuen Ports in `liveDepsOn` steht im Outcome und ist per Verhalten oder Strukturwächter belegt (Doktrin Punkt 3).
- [ ] `docs/bot-api.md` nennt `category_deactivated` und `category_state_unavailable`.
- [ ] ADR-Nachtrag zu 0097 (neuer Punkt: Kategorie in BB wirksam deaktiviert, Vorschau 422 `category_not_found`, Commit 422 `category_deactivated`, Layout unlesbar 503 fail-closed, fest im Code), dazu ein Halbsatz mit Verweis in ADR 0088 Nachtrag 2026-11-20 Punkt 2. Der Worker meldet beides im RESULT-Block.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: abgespalten aus budgeting-wyhhr (Budget-Grenze: Kategorie-Ids ungeprüft), weil der Befund eine Sicherheitsgrenze im BC ledger betrifft. Am Code auf `main` nachgelesen, er gilt. Roman hat zwei Fragen entschieden (Vorschau wie unbekannt, Commit prüft neu).

Was heute passiert:

- `selectableBotCategories` (`Ledger/Bot/Domain.fs:96`) filtert nur die interne Gruppe und `Hidden`, `resolveBotCategory` (`:110`) löst nur gegen diese Liste auf.
- Die Liste kommt live aus YNAB (`BotApi.liveDepsOn`, `YnabClient.getCategories`, ohne Gruppen-Id), davor `BotCategoryCache` (5 Minuten, nur Erfolge), den Vorschau und `GET /bot/categories` teilen.
- Auf BBs Layout gibt es dort keinen Zugriff: `BotDeps` hat keinen Port dafür.
- Vorschau: Eine in BB deaktivierte Kategorie wird per Id oder Name aufgelöst und bekommt 200. Commit: `bookWithinBotLimits` prüft die Kategorie nicht mehr, gebucht wird ins Kassenbuch (Actor `Bob`) und nach YNAB.

Für den Worker:

- Domäne: Die Funktionen bekommen das Set `deactivated: Set<Guid>` als Parameter, kein I/O in `Domain.fs` (Wächter). Das Set kommt aus `Shared.Budgeting.effectiveDeactivated layout placements`. Keine eigene Regel, ADR 0088 Nachtrag 2026-11-20 Punkt 2 verlangt eine Stelle.
- `BotDeps`: `LoadCategories` liefert künftig Kategorien und Zuordnung (`YnabClient.getCategoriesPlaced`, derselbe YNAB-Aufruf, Vorbild `Api.getCategories` mit `pickerOptionsWith`). `BotCategoryCache` hält beides. Neuer Port `LoadCategoryLayout: unit -> Async<Result<CategoryLayout, string>>`, live `Budgeting.Persistence.loadCategoryLayout`, ungecacht.
- Die Vorschau merkt sich die Gruppen-Id der Kategorie, damit der Commit ohne YNAB-Aufruf gegen das frisch gelesene Layout prüfen kann. Neuer Fall in `BotCommitOutcome`.
- Die Ausnahme der Budget-Liste („zeigt sie wieder bei Aktivität oder Verfügbarem“) gilt für Bob nicht, das ist Auswahl (ADR 0088 Punkt 2).
- README_DELTA ledger: **Bot-Schnittstelle** (ohne in BB wirksam deaktivierte Kategorien, fail-closed mit `category_state_unavailable`, Commit-Prüfung, Layout frisch je Anfrage, Kategorien und Zuordnung 5 Minuten gecacht). Bei Prüfung 7 auf `BotCategoryCache` und „Kategorien-Cache“ achten. Zweites Delta budgeting: **Deaktiviert** (die Liste der Stellen, an denen „wirksam deaktiviert“ gilt, um Bob ergänzen).
- Überschneidung mit ledger-nt03p (Server-Grenze: deutsche Fehlertexte) in `BotApi.fs` (Vorschau- und Kategorien-Handler bekommen dort `try` mit JSON-500): nicht in derselben Welle, ledger-nt03p zuerst (`depends_on`).
- Überschneidung mit ledger-h7de3 (Fehlertexte in Ereignissen) in `BotApi.fs` um 566: andere Stelle.
- Nicht in dieser Task: Die Schreibwege des Kassenbuchs („Kategorie ändern“, „Neue Buchung“) lehnen am Server eine deaktivierte Kategorie nicht ab (Zeile in der Kann-Sammlung ledger-k4n2s).
