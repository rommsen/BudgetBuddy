---
id: ledger-k2p9w
title: "„Gelöscht“ nach Ursache benennen statt überall „in YNAB gelöscht“"
status: backlog
type: refactor
context: ledger
created: 2026-12-10
completed:
depends_on: []
blocks: [ynab-sync-hvgyk]
tags: [server, client, kassenbuch, bestandsreview, ohne-ynab]
related_adrs: [0092, 0112]
related_research: []
prior_art: []
---

## Why
G2 aus dem Bestandsreview ledger vom 2026-12-10 (`.agentheim/knowledge/reviews/2026-12-10-ledger.md`), höchste
Schwere mittel. Ein Feld mit YNAB-Namen trägt jede Art von „zählt nicht mehr“, und die Liste zeigt dafür einen roten
Fehlertext. Für in BB gelöschte, verworfene und zusammengelegte Buchungen ist er falsch, ohne YNAB (ab dem
2. Februar 2027, Etappe 4) für jede Löschung. Als Ticket beim Backlog-Grooming 2026-12-10 (Roman).
Verwandt: Kann-Sammlung ledger-k4n2s Nr. 62 und 99.

## What
- `src/Server/Ledger/Domain.fs:264`: `Entry.DeletedInYnab` wird auch von BB-Löschung, Verwerfen, Duplikat und
  Zusammenlegung gesetzt (796, 819, 827, 962, 1089). Nach der Bedeutung benennen (etwa `IsRemoved` oder ein DU mit
  Grund).
- `src/Client/Components/Ledger/View.fs:239`: „in YNAB gelöscht“ als `Badge.Error` ist für verworfene und ohne
  YNAB-Ziel gelöschte Buchungen falsch. Neutral „gelöscht“ oder „verworfen“ je Ursache, auch das rote
  Papierkorb-Symbol am PC (293).
- `src/Client/DesignSystem/Money.fs:366`: `transactionDeleted` setzt 14/16 px halbfett statt der Listengröße;
  `ListRoles.primarySize` und `font-medium`.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Beim Verfeinern klären: Texte je Ursache (Styleguide §2 und §8), ob der Spiegel-Fall „in YNAB gelöscht“ bis zum
Abschalten eigenen Wortlaut behält, und ob die Kann-Zeilen 62 und 99 hier mit aufgehen. Neues Feld in `src/Shared/`
zieht die Fixtures in `scripts/*.test.mjs` im selben Schritt mit.
