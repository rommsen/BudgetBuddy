---
id: ledger-g4d0b
title: "Übertrag mit einer vorhandenen Buchung im Zielkonto verbinden, statt eine neue Gegenbuchung anzulegen (nach dem Schalter „ohne YNAB“)"
status: backlog
type: feature
context: ledger
created: 2026-12-11
completed:
depends_on: [ynab-sync-f21nv]
blocks: []
tags: [uebertrag, gegenbuchung, import, ohne-ynab]
related_adrs: ["0113", "0110"]
related_research: []
prior_art: [ledger-g6x1m, ledger-n2c7d]
---

## Why
Am 11.12. bei d11 (Übertrag 5 € ING nach Comdirect) kamen beide Seiten eines echten Übertrags per Import, je eine
von ING und Comdirect. Roman setzte im Durchgehen auf beiden „Übertrag“. BB legt dabei wie YNAB immer eine neue
Gegenbuchung an und sieht nicht nach, ob die andere Seite schon im Zielkonto steht: Ergebnis zwei Paare, doppelte
Salden. Heute gibt es keinen Weg, zwei vorhandene Buchungen zu einem Paar zu verbinden. Solange YNAB das Ziel ist, geht
es auch nicht: die YNAB-API legt beim Setzen eines Übertrags stets eine neue Gegenbuchung an.

Mit beiden Girokonten im Abruf (Comdirect, ING) wird das bei jeder Überweisung zwischen den eigenen Konten passieren.

## What
Grob, beim Verfeinern klären:
- Beim Setzen eines Übertrags sucht BB im Zielkonto eine Buchung mit Gegenbetrag am Tag ±1, die kein Übertrag ist und
  nicht wartet, und bietet „Mit dieser Buchung verbinden“ an, neben „Neue Gegenbuchung anlegen“.
- Verbinden macht beide zu einem Paar (ADR 0113), ohne neue Buchung; Payee, Memo und Kategorie der vorhandenen Buchung
  werden wie bei einer Gegenbuchung gesetzt oder bleiben, zu klären.
- Offen: im Durchgehen schon beim zweiten Import einen Hinweis „Gegenseite eines Übertrags?“ zeigen.
- Nur ohne YNAB-Ziel (nach `ynab-sync-f21nv`).

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
- Fall vom 11.12.: ING-Import und Comdirect-Import wurden je mit „Ist neu“ bestätigt (das von Hand erfasste Paar war
  vorher gelöscht), danach je „Übertrag“. Richtig wäre mit dem Paar „Ist doppelt, verwerfen“ gewesen; ohne Paar gibt es
  heute keinen richtigen Weg.
- Gleich nach „Ist neu“ hat YNAB beim Comdirect-Import den Payee „Roman Sachse“ durch „Hetzner“ ersetzt und die Kategorie
  „Server“ gesetzt; im selben Spiegel-Lauf bekam die offene Gegenbuchung auf dem Girokonto dieselbe Kategorie und
  „bestätigt“ (Actor `YnabMirror`, Ereignisse 17768 bis 17771). Das ist YNABs Payee-Zuordnung (`ynab-sync-c7aag`,
  geschlossen, erledigt sich mit dem Termin), kein Fehler von BB.
- Ein Skizzen-Bedarf entscheidet das Verfeinern (neue Wahl im Übertrags-Picker).
