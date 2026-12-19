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
tags: []
related_adrs: []
related_research: []
prior_art: []
---

## Why
Die Bestandsaufnahme (`/agentheim:inquire`, 2026-12-19) hat im Client Zugriffe per `.Value` auf eine Option und
`List.find` gefunden, die heute sicher sind, deren Guard aber in einer Bedingung davor oder in einer anderen Funktion
steht. Der Compiler sieht die Verbindung nicht. `match` bzw. `Option.map`/`Option.defaultValue` machen den Guard zum
Teil des Typs, ohne dass sich am Verhalten etwas ändert.

## What
Reine Umformung ohne sichtbaren Unterschied. Zeilennummern Stand 2026-12-19, maßgeblich ist die genannte Funktion.

1. `src/Client/Components/Ledger/View.fs`, Detail-Sheet (um Zeile 2427–2444): `| _ when rule.IsSome ->
   rule.Value.Footer`, `yield! rule.Value.Body`, `payeeEdit.Value` und `memoEdit.Value` hinter `when … IsSome`. Als
   Pattern auf die Option umschreiben (die Option mit ins Match-Tupel nehmen oder vorher per `match` binden). Reihenfolge
   der Zweige bleibt, denn sie legt fest, welcher Editor Vorrang hat.
2. `src/Client/DesignSystem/Button.fs` (um Zeile 199–201): dreimal `if props.X.IsSome then prop.… props.X.Value` für
   `Title`, `AriaLabel`, `AriaExpanded`. Umformen mit `match` oder `yield!` über `Option.map … |> Option.toList`.
3. `src/Client/Components/Ledger/View.fs`, `payeeLabel` (um Zeile 387): `entry.Payee.Value`, der Guard steckt in
   `payeeMissing`. Neu als `match entry.Payee with Some p when not (String.IsNullOrWhiteSpace p) -> p | _ -> "ohne
   Payee"`. `payeeMissing` bleibt für seine übrigen Aufrufer.
4. `src/Client/Components/Ledger/State.fs`, Zweig `ReviewEntryRefreshed` (um Zeile 5542–5543): `fresh.Value`, sicher
   nur weil `reviewSkipsEntry` (`src/Client/Components/Ledger/Types.fs`) bei `None` `true` liefert. Umstellen, sodass der
   Zweig mit `changeEntry`/`replaceEntry` das `Some f` aus einem `match` bekommt.
5. `src/Client/Components/Ledger/Types.fs`, Zeilen der Verfügbar-Vorschau (um Zeile 3938): `shifted |> List.find (fun c
   -> c.Id = before.Id)`, sicher weil `shiftAvailable` nur per `List.map` arbeitet. Neu mit `List.tryFind`; fehlt die
   Kategorie, gilt `before` (dann zeigt die Zeile den alten Wert als neuen).

## Acceptance criteria
- [ ] An den fünf Stellen steht kein `.Value` auf einer Option und kein `List.find` mehr.
- [ ] Die vorhandenen Expecto-Tests zu `payeeLabel`, `reviewSkipsEntry`/Review-Aktualisierung und der Verfügbar-Vorschau
      laufen ohne inhaltliche Änderung grün; fehlt für `payeeLabel` ein Test mit `None`, `Some ""` und `Some "Rewe"`,
      kommt er dazu.
- [ ] Button rendert `title`, `aria-label` und `aria-expanded` wie vorher: ein Test (Expecto über die gerenderten
      Props oder vorhandener Browser-Test) deckt gesetzt und nicht gesetzt ab; vorhandene Tests reichen, wenn sie das
      schon tun (im OUTCOME genannt).
- [ ] Keine Änderung an Klassen, Struktur oder `data-testid`; `npm run guard:classes` und `npm run guard:tokens` grün.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Keine Skizze nötig, keine sichtbare Änderung, kein Punkt für die Prüfliste. Sweeps im Verifier nicht nötig.

Nach infrastructure-gc8t7 gilt `.claude/rules/partielle-zugriffe.md` auch für `src/Client/**`; die Tasks hängen nicht
voneinander ab.
