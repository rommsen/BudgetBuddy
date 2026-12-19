---
id: infrastructure-wjwqv
title: "`IsSome` plus `.Value` und ausgelagerte Guards im Client durch Pattern Matching ersetzen"
status: backlog
type: chore
context: infrastructure
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Die Bestandsaufnahme (`/agentheim:inquire`, 2026-12-19) hat im Client Zugriffe per `.Value` auf eine Option und
`List.find` gefunden, die heute sicher sind, deren Guard aber in einer Bedingung davor oder in einer anderen Funktion
steht. Der Compiler sieht die Verbindung nicht. `match` bzw. `Option.map`/`Option.defaultValue` machen den Guard zum
Teil des Typs, ohne dass sich etwas am Verhalten ändert.

## What
Reine Umformung, kein sichtbarer Unterschied:

1. `src/Client/Components/Ledger/View.fs:2427–2444`: `| _ when rule.IsSome -> rule.Value.Footer`,
   `yield! rule.Value.Body`, `payeeEdit.Value` und `memoEdit.Value` hinter `when … IsSome`. Als Pattern auf die Option
   umschreiben (etwa ein Tupel-Match mit `Some r`).
2. `src/Client/DesignSystem/Button.fs:199–201`: dreimal `if props.X.IsSome then prop.… props.X.Value`. Umformen mit
   `match` oder `yield!` über `Option.map`/`Option.toList`.
3. `src/Client/Components/Ledger/View.fs:387` (`payeeLabel`): `entry.Payee.Value`, Guard steckt in `payeeMissing`.
   Mit `match entry.Payee with Some p when not (String.IsNullOrWhiteSpace p) -> p | _ -> "ohne Payee"`.
4. `src/Client/Components/Ledger/State.fs:5542–5543`: `fresh.Value`, sicher nur weil `reviewSkipsEntry`
   (`src/Client/Components/Ledger/Types.fs:1801`) bei `None` `true` liefert. Auf `match fresh with Some f …` umstellen.
5. `src/Client/Components/Ledger/Types.fs:3938`: `List.find` auf `shifted`, sicher weil `shiftAvailable` nur per
   `List.map` arbeitet. `List.tryFind` mit Rückfall auf `before.Available`.

## Acceptance criteria
- [ ] An den fünf Stellen steht kein `.Value` auf einer Option und kein `List.find` mehr.
- [ ] Keine sichtbare Änderung: Ausgabe von Button (Titel, aria-label, aria-expanded), Payee-Text, Detail-Sheet mit
      Regel, Payee- und Memo-Editor sowie Review-Aktualisierung wie vorher; die vorhandenen Tests dazu laufen grün.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Captured on 2026-12-19 aus der inquire-Bestandsaufnahme, noch nicht verfeinert. Zeilennummern vor dem Promote prüfen.

Keine Skizze nötig (keine sichtbare Änderung), keine Sweeps im Verifier nötig.
