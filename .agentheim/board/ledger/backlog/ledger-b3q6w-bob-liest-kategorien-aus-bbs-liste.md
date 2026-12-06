---
id: ledger-b3q6w
title: "Bob liest Kategorien aus BBs Kategorienliste: Liste, Vorschau und Commit ohne YNAB-Aufruf und ohne Cache"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [budgeting-c4t7k]
blocks: []
tags: [etappe-4, ohne-ynab, stammdaten, bob, kategorien, sicherheitsgrenze, server]
related_adrs: ["0111", "0097", "0068", "0066", "0106"]
related_research: []
prior_art: [ledger-xeza9, ledger-nt03p]
---

## Why
Etappe 4 Punkt 2 (ADR 0111 Punkt 6, Roman 2026-12-06: Bobs Lesen jetzt, sein Schreiben zu YNAB bleibt Punkt 4). Bob
liest seine Kategorien heute über `getCategoriesPlaced` aus YNAB, mit einem Cache von fünf Minuten. Ohne YNAB scheitern
Liste, Vorschau und Commit. Der Cache lässt außerdem eine Lücke: Wird eine Kategorie in YNAB in eine deaktivierte
Gruppe verschoben, kann Bob sie bis zu fünf Minuten lang noch buchen (ADR 0097 Nachtrag 2026-12-06 Punkt 4).

## What
- `GET /bot/categories`, Vorschau und Commit (`BotApi.fs`, `botCategoriesVia`) lesen Gruppen und Kategorien aus BBs
  Liste (Lesezugriff aus budgeting-c4t7k). Der 5-Minuten-Cache entfällt.
- Der Commit nimmt die Gruppe einer Kategorie aus der Liste, gelesen unter `bookingGate` zusammen mit dem zweiten
  Lesen des Kategorie-Zustands. Der Rückfall auf die Gruppe aus der Vorschau entfällt.
- Fail-closed bleibt: Ist die Liste oder der Kategorie-Zustand nicht lesbar, antworten Liste, Vorschau und Commit mit
  503 `category_state_unavailable`, es wird nichts gebucht.
- Interne Kategorien, in BB deaktivierte (auch über die Gruppe), in YNAB ausgeblendete und gelöschte stehen nicht in
  Bobs Liste; Vorschau 422 `category_not_found`, Commit 422 `category_deactivated` wie heute.
- Der Push der Buchung zu YNAB bleibt unverändert (Punkt 4).
- Die Bob-Grenzen aus ADR 0068 bleiben unverändert und nicht konfigurierbar.
- `docs/bot-api.md`: der Satz zum Cache entfällt, die Codes bleiben.
- Nachtrag in ADR 0097: Punkt 4 des Nachtrags vom 2026-12-06 (Gruppe aus dem Cache, Lücke von fünf Minuten) ist
  ersetzt.

## Acceptance criteria
- [ ] GIVEN eine gefüllte Liste und ein YNAB-Port, der bei jedem Aufruf scheitert, WHEN `GET /bot/categories`, eine
      Vorschau und ein Commit laufen, THEN antworten sie wie mit erreichbarem YNAB bis zum Push, und kein
      Kategorie-Aufruf ging zu YNAB (Test über die Giraffe-Pipeline mit Zähler am Port).
- [ ] GIVEN eine Kategorie, die nach der Vorschau in BBs Liste in eine deaktivierte Gruppe wechselt, WHEN sofort
      danach der Commit kommt, THEN 422 `category_deactivated` und keine Buchung. Der Test ist vor der Änderung rot,
      weil der Cache die alte Gruppe liefert.
- [ ] GIVEN die Liste ist nicht lesbar (Port wirft), WHEN Liste, Vorschau oder Commit gerufen werden, THEN 503
      `category_state_unavailable` und keine Buchung.
- [ ] GIVEN eine interne, eine deaktivierte, eine in YNAB ausgeblendete und eine normale Kategorie, WHEN
      `GET /bot/categories`, THEN steht nur die normale in der Antwort.
- [ ] Die bestehenden Tests zu den Bob-Grenzen (500 € je Buchung, 500 € und 10 Commits je Berliner Tag, 31 Tage,
      10 Anfragen je Minute, kein Flag) laufen unverändert grün; der Diff ändert keine dieser Grenzen.
- [ ] Im Code gibt es keinen Kategorien-Cache für Bob mehr (`grep` im Outcome).
- [ ] `docs/bot-api.md` und README ledger nennen BBs Liste als Quelle; ADR 0097 hat den Nachtrag.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Sicherheitsgrenze: Der Verifier prüft die Bob-Grenzen eigens, wie bei ledger-xeza9.
- Fundstellen: `src/Server/BotApi.fs:200-265, 709, 731`.
- Bob selbst merkt keinen Unterschied in Form und Codes der Antworten.
- Gemeinsame Dateien mit budgeting-h5n8x (`Api.fs`, Verdrahtung der Ports): nicht in derselben Welle.
