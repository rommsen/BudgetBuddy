---
id: categorization-fh9yx
title: "Kann-Sammlung categorization"
status: backlog
type: chore
context: categorization
created: 2027-01-02
completed:
depends_on: []
blocks: []
tags: [regeln, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.

## Kann
1. Liefert die Bank keinen Payee, prüft der Abruf einen leeren Payee, das Kassenbuch speichert „Unknown“. Regeln auf „Payee“ oder „Payee & Memo“ können im Formular dann anders urteilen als beim Abruf (categorization-sr0zs, Worker).
2. Ein Banktext ohne Zeilennummer, der mit „01“ vor einem Satzzeichen beginnt („01.12. Miete“), verliert die „01“. Bisher trägt jeder bekannte Text eine Nummer (categorization-sr0zs, Verifier).
