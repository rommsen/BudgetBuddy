/// Der einmalige Umstieg von der Priorität auf den Vorrang je Paar (ADR 0128 Punkt 7).
module Server.Rules.PrecedenceMigration

open System
open Microsoft.Data.Sqlite
open Shared.Domain
open Server.RulesEngine
open Server.Rules.QueryHandlers

/// Die Marke des Umstiegs in `settings_migrations`.
let migrationName = "rule-precedence-from-priority"

/// Der Vorrang, der die bisherige Reihenfolge erhält: für jedes Paar, das nach ADR 0128 Punkt 6 kollidiert, gewinnt die
/// Regel, die weiter vorn stand. `byPriority` steht in der bisherigen Prüfreihenfolge. Rein.
let precedencesFromOrder (byPriority: CompiledRule list) (entries: RuleProbe list) : RulePrecedence list =
    byPriority
    |> List.indexed
    |> List.collect (fun (index, rule) ->
        undecidedCollisions Set.empty (List.skip (index + 1) byPriority) entries rule
        |> List.map (fun collision -> { Winner = rule.Rule.Id; Loser = collision.RuleId }))

/// Schreibt den Vorrang aus der bisherigen Reihenfolge, einmal hinter der Marke `migrationName`. Die Antwort ist die Zahl
/// der Paare, `None` mit gesetzter Marke.
let seedPrecedenceOn (conn: SqliteConnection) (appliedAt: DateTime) : int option =
    Persistence.Settings.runOnceOn migrationName conn appliedAt (fun tx ->
        let rules =
            Persistence.Rules.loadRulesByFormerPriorityOn conn tx |> List.choose (compileRule >> Result.toOption)
        let entries = Ledger.Persistence.loadRuleCheckEntriesOn conn tx |> List.map probeOfCheckEntry
        let precedences = precedencesFromOrder rules entries
        for precedence in precedences do
            Persistence.Rules.writePrecedenceOn conn tx precedence
        precedences.Length)

/// `seedPrecedenceOn` auf der Datenbank der Anwendung, beim Serverstart.
let seedStoredPrecedence () : unit =
    use conn = Persistence.getConnection ()
    seedPrecedenceOn conn DateTime.UtcNow
    |> Option.iter (fun pairs -> printfn "Vorrang der Regeln aus der bisherigen Reihenfolge übernommen: %d Paare" pairs)
