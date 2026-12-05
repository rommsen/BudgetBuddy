---
id: budgeting-wyhhr
title: "Kategorien an der Server-Grenze: Bob sieht deaktivierte, Ids ungeprüft, Übernahme rechnet den Monat in UTC"
status: backlog
type: chore
context: budgeting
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
Bestandsreview budgeting vom 2026-12-05, Gruppe G2. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md`:

### G2 Kategorien an der Server-Grenze: Bob sieht deaktivierte, Ids ungeprüft, Übernahme rechnet den Monat in UTC (mittel, 4 Befunde, budgeting, ledger)
Die Kategorienverwaltung (ADR 0088) kam nach Bob und nach den ersten Budget-Endpoints. Mehrere Stellen kennen ihre Regeln nicht.

- src/Server/Ledger/Bot/Domain.fs:96 | ADR 0088 Punkt 2 und Nachtrag 2026-11-20 („Wirksam deaktiviert … gilt überall“) | mittel | `selectableBotCategories` filtert nur interne und versteckte Kategorien; `/bot/categories` (BotApi.fs:499) und `resolveBotCategory` bieten Bob in BB deaktivierte Kategorien und Kategorien deaktivierter Gruppen an. `effectiveDeactivated` aus dem Layout ebenfalls herausfiltern.
- src/Server/Api.fs:1996 | standards/backend/overview.md „Konventionen“ (Validierung an der API-Grenze) | mittel | `retryTargetToYnab` prüft die Kategorie-Id nicht; bei `Guid.Empty` oder unbekannter Kategorie meldet `retryTargetWriteWith` `Ok ()`, also „in YNAB“. Leere und unbekannte Ids an der Grenze ablehnen.
- src/Server/Api.fs:2092 | standards/backend/overview.md „Konventionen“, .claude/rules/semantic-messaging.md | mittel | `setCategoryActive` ruft `Categories.setCategoryActiveWith` ohne Prüfung, während `setCategoryGroupActive` (Api.fs:2104) `validateCategoryGroupActiveSave` nutzt. Ein `validateCategoryActiveSave` ergänzen, damit keine Layout-Zeile für `Guid.Empty` entsteht.
- src/Server/Budgeting/CommandHandlers.fs:265 | README budgeting, Budget-Seite („Der laufende Monat ist der Monat des Berliner Kalendertags“), .claude/rules/domain-purity.md | mittel | `takeOverIfAwaited` bestimmt „vergangen“ über `monthKeyOf now` in UTC statt über den Berliner Monat. Den laufenden Berliner Monat als Parameter hineingeben wie bei `setTargetPause` und `changeTarget`.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-05, raw, unrefined. Braucht einen Refine-Lauf in `modeling`, bevor sie nach todo geht. Die Bob-Grenzen nach ADR 0068 dürfen dabei nur strenger werden.
