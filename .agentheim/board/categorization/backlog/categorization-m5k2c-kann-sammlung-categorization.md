---
id: categorization-m5k2c
title: "Kann-Sammlung categorization"
status: backlog
type: chore
context: categorization
created: 2026-11-08
completed:
depends_on: []
blocks: []
tags: [review, ui, regeln]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Kann-Sammlung des BC nach der Regel Backlog-Disziplin in CLAUDE.md. Funde ohne Geld-, Daten-, Sicherheits- oder Alltagsfehler kommen als Zeile hierher. Sie wird nie automatisch gebaut.

## What
Geschnitten und priorisiert wird im Refinement.

## Aus dem Review-Lauf nach infrastructure-jc1y1 (2026-11-08)
- Regel-Dialog: Öffnet man das Kategorie-Popover, während der Dialog noch per `animate-scale-in` einfährt, rechnet `scrollIntoView` mit der skalierten Lage und das Popover steht halb unter dem Rand. Der Sweep-Zustand `regeln-dialog-picker` wartet deshalb per `settle` (`scripts/layout-states.mjs`). Abhilfe im Client: Popover erst nach dem Ende der Einfahrt positionieren oder neu messen.
- Review-Lauf 2026-11-11 (design-system-k6kfw): Die übrigen Quelltext-Prüfungen in `src/Tests/RulesListTests.fs` (Liste „Quelltext“) sind View-Verdrahtung per Teilstring (Doktrin Punkt 7); beim Umbau der Regeln (`categorization-n3sxw`) entfernen oder auf Verhalten umstellen.

## Aus categorization-hz6vj (Bestandsreview 2026-10-29), aufgegangen in banking-import-d0fey (2026-11-11)
Der Abbruch durch eine unlesbare Kategorie-Id (`src/Server/OrderIdMatcher.fs:61`) ist Kriterium in `banking-import-d0fey`. Die Funde zu `categorizeTransaction`, `bulkCategorize`, `splitTransaction`, `clearSplit` (fehlende API-Adapter-Tests, `TransactionNotFound` statt `SessionNotFound`, `SuggestedByOrderId` beim Aufteilen) entfallen mit den Endpunkten.
- `src/Shared/Domain.fs:524` (`YnabTransaction.CategoryId`) und `OrderIdSuggestion.CategoryId` (`src/Server/OrderIdMatcher.fs:7`): Kategorie-Ids aus der YNAB-Historie sind nackte Strings statt `YnabCategoryId` (`.claude/rules/semantic-messaging.md`, Fachbegriffe als Typen). Nach dem Bugfix in d0fey nur noch Lesbarkeit.
- Order-ID-Weitergabe: Mit dem Sync-Ablauf entfällt, dass Romans Kategorie an einer Importzeile auf Buchungen derselben Bestellnummer übergeht (`OrderIdMatcher.propagateInSession`, früher Key command PropagateOrderId). Der Vorschlag aus der YNAB-Historie beim Import bleibt. Im Kassenbuch gibt es die Weitergabe nicht.
- Kontrast unter 4,5:1 (Invariante 10, ledger-dn4vy, 2026-11-12): Hilfetexte im Regel-Dialog in `text-muted/70` (3,23:1), Ausnahme `regeln-dialog-picker` @ 1440, inv 10, `[data-testid="rule-dialog"] p`.
- Review-Lauf 2026-11-13 (categorization-n3sxw): Der Test zu `restoreRule` (`src/Tests/RuleCommandHandlerTests.fs` ~494) scheitert schon beim INSERT (doppelte Id); dass Einfügen und neue Prioritäten in einer Transaktion laufen, belegt kein Test. Ein Fehler nach dem Einfügen lässt sich ohne Port in `Persistence.Rules.restoreRuleAt` kaum erzeugen.
- Review-Lauf 2026-11-14 (categorization-m47g8): Eine neue Regel steht am Ende. Bei einer Liste länger als der Bildschirm liegt sie nach „Regel angelegt“ außer Sicht (am Handy schließt das Sheet, am PC kann die gewählte Zeile unter dem sichtbaren Bereich liegen). Abhilfe: die neue Zeile per `scrollIntoView` mit `block: "nearest"` holen, bei `prefers-reduced-motion` ohne `smooth`.
- Work-Lauf 2026-11-20 (categorization-t6j00): der Knopf „Neu laden“ am Hinweis „Regeln nicht neu geladen“ zeigt keinen Lauf (`Busy = false`), weil die Liste beim Neuladen `Success` bleibt.
- Work-Lauf 2026-11-20 (categorization-t6j00): bei 320 px bleibt vom langen Namen in der roten Zeile „nicht wiederhergestellt“ nur „„Ein…“ stehen.
- Work-Lauf 2026-11-20 (Verifier categorization-t6j00): der Rand unter dem Tabellenkopf der Regeln ist von `Borders.default'` auf `Borders.subtle` gewechselt, ohne Erwähnung im Outcome; beim nächsten Blick auf die Tabelle prüfen.
- Refinement 2026-12-05 (design-system-bh4kx): Im Regel-Formular sind Name und Muster beim Speichern `Disabled` statt `ReadOnly` (`Rules/View.fs:401`, `:430`). Kein Enter zum Speichern, der Fokus liegt am Knopf, nach design-system-bh4kx schadet es nicht mehr.
- Review-Lauf 2026-12-06 (ledger-nt03p, review-backend): `RulesError.DatabaseError` gibt in `get_rule`, `delete_rule` und `reorder_rules` (`Api.fs` um 717, 729, 737) `ex.Message` an den Client. Fester deutscher Satz und Ausnahme ins Log wie bei den Einstellungen.
- Review-Lauf 2026-12-12 (ynab-sync-t62zr, review-design): Der Kategorie-Picker im Tab „Regeln“ zeigt bei einem Ladefehler den rohen Grund aus `ynabErrorText` (`Rules/View.fs` `categoryLoadState`), das Kassenbuch den allgemeinen Satz „Kategorien konnten nicht geladen werden“ (`PickerFailed None`); Gründe mit YNAB-Bezug kann `getCategories` nicht mehr liefern. Beide auf `PickerFailed None` bringen, danach kann der Grund aus `PickerFailed` entfallen (Styleguide §8), Bestand.
- Review-Lauf 2026-12-14 (categorization-enp54, review-backend): `testRule` und `testRuleOnEntry` prüfen das Muster nicht über `Validation.validatePattern` (Pflicht, 1 bis 500 Zeichen). Ein leeres Muster mit „Enthält“ trifft alles, ein langes Regex kompiliert ohne Timeout. Der Client blendet ohne Muster aus, Schutz über Tailscale. Abhilfe: `validatePattern` vor dem Test, Fehler als `InvalidPattern`, optional Regex-Timeout in `compileRule`.
- Review-Lauf 2026-12-14 (categorization-enp54, review-frontend): `RuleFromEntryRequested` (`Ledger/State.fs` ~4830) holt das Memo über ein verschachteltes Lambda neben `ruleSeedFor`; `ruleSeedFor` könnte das Memo als drittes Element liefern, dann wird der Zweig ein flaches `match`.
- Review-Lauf 2026-12-14 (categorization-enp54, review-frontend): Der Payee wird für das Formular aus der Buchung an drei Stellen getrimmt (`rulePayeeOf`, `entryPanel`, `RuleDraft.fromEntry`), dazu eine `isNull`-Prüfung in `entryPanel` ohne Kommentar.
