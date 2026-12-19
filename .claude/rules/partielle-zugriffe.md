---
paths:
  - "src/Server/**"
  - "src/Client/**"
  - "src/Shared/**"
---

# Partielle Zugriffe

Prose-only, kein Wächter (ADR 0059): Ob der Guard am Zugriff steht, braucht Urteil. Ein grep-Wächter würde bei jedem
`List.head` nach `List.groupBy` anschlagen. review-backend und review-frontend prüfen nach dieser Rule.

Gemeint sind Zugriffe, die bei einem leeren oder fehlenden Wert werfen:

- `Option.get`, `.Value` auf einer Option
- `List.head`, `List.last`, `List.max`, `List.min`, `List.maxBy`, `List.minBy`, `List.reduce` und die Gegenstücke in
  `Seq` und `Array`
- `List.find`, `List.pick`, `List.exactlyOne`, `List.item`, `Map.find`

## Verboten

Ein solcher Zugriff, dessen Guard nicht unmittelbar am Zugriff steht:

- `if x.IsSome then x.Value` oder `| _ when x.IsSome -> x.Value`: Der Guard ist ein Bool, der Zugriff hängt nur an der
  Reihenfolge.
- Der Guard steht in einer anderen Funktion (`if payeeMissing entry then … else entry.Payee.Value`, ein Filter in einem
  Aufrufer).
- Eine Validierung prüft, und danach wird derselbe Wert noch einmal gesucht (`List.find`, `.Value`), statt ihn aus der
  Prüfung zu übernehmen.
- Eine Zusage („nie leer“, „immer da“), die nur ein `failwith` an anderer Stelle oder ein anderes Modul hält.

Stattdessen: `match` mit einem Zweig für den leeren Fall, `Option.map` und `Option.defaultValue`, `head :: _` im
Pattern, oder ein `Result`, das in einem Durchgang entsteht (je Element Fehler oder fertiger Wert, am Ende alle Fehler
oder alle Werte). Kann der Fall nach menschlichem Ermessen nicht eintreten, bekommt er trotzdem einen Zweig mit einem
fachlich vertretbaren Ergebnis.

## Erlaubt

Der Zugriff ist strukturell sicher, weil der Guard im selben Ausdruck steht oder die Herkunft den Wert garantiert:

- Direkt nach `List.groupBy` auf die Elemente einer Gruppe (jede Gruppe ist nicht leer), etwa `List.head` oder
  `List.maxBy` im `List.map` über die Gruppen (`monthlyActivity` in `src/Server/Ledger/QueryHandlers.fs`,
  `src/Server/OrderIdMatcher.fs`).
- Nach einem `| [] ->`-Zweig desselben `match`.
- Hinter einem Guard im selben Ausdruck: `if List.isEmpty xs then … else List.head xs` (`findNextSelectable` in
  `src/Client/DesignSystem/Input.fs`).
- `Nullable.Value` nach `HasValue` im selben Ausdruck.
- `.Value` auf `ref`, `Lazy`, Regex-`Group` und auf Record-Feldern, die `Value` heißen (`props.Value`).

## Unberührt

`failwith` und `invalidOp` bei unbekannten Strings aus der DB, unlesbaren Ereignissen und verletzten Invarianten bleiben
richtig (`.claude/rules/query-safety.md`, „Kein stiller Default in Konvertern“). Diese Rule betrifft nur die Zugriffe
oben.

## Beispiele

Server, `validateIngImportAccounts` in `src/Server/Validation.fs`: Die Prüfung stellt fest, dass jede IBAN bekannt ist
und Ziel und Stichtag da sind; der Ok-Zweig sucht dieselben Werte noch einmal.

```fsharp
// Vorher
match countErrors @ accountErrors with
| [] ->
    Ok [ for choice in choices do
           let account = known |> List.find (fun a -> normalizeIban a.Iban = iban)
           { …; YnabAccountId = YnabAccountId (ynabGuid choice).Value
                StartDate = choice.StartDate.Value.Date } ]
| errors -> Error errors

// Nachher: je Wahl ein Durchgang, der Fehler oder das fertige Konto liefert
let checkChoice position choice : Result<IngImportAccount, string list> =
    match known |> List.tryFind (fun a -> normalizeIban a.Iban = iban), ynabGuid choice, choice.StartDate with
    | Some account, Some guid, Some start when (* übrige Prüfungen ohne Fehler *) -> Ok { … }
    | account, guid, start -> Error [ (* Meldungen dieser Wahl *) ]
```

Client, `src/Client/DesignSystem/Button.fs`: Bool-Guard und `.Value` getrennt.

```fsharp
// Vorher
if props.Title.IsSome then prop.title props.Title.Value

// Nachher
match props.Title with
| Some title -> prop.title title
| None -> ()
// oder: yield! props.Title |> Option.map prop.title |> Option.toList
```

## grep-Hilfe

Listet die Kandidaten im Diff. Das ist eine Hilfe zum Sichten, kein Urteil: jeder Treffer wird nach den Abschnitten
oben eingeordnet, `.Value` trifft auch Record-Felder.

```bash
git diff <basis> -- src/Server src/Client src/Shared \
  | grep -nE '^\+.*(Option\.get|\.Value\b|(List|Seq|Array)\.(head|last|find|pick|item|reduce|max|min|maxBy|minBy|exactlyOne)\b|Map\.find\b)'
```

Ohne Diff (Bestandsprüfung einer Datei) dasselbe Muster ohne `^\+` direkt auf die Datei.
