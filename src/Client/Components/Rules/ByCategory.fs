/// Die Regeln nach Kategorie (categorization-k57rh, Skizze `design/skizzen/categorization-k57rh/`): was die Liste zeigt, einmal
/// vor dem Rendern gerechnet. Rein, ohne Ansicht.
module Components.Rules.ByCategory

open System
open Shared.Domain
open Types
open Client.DesignSystem
open Components.Rules.Types

/// Wie eine Regel gegen eine andere mit anderer Kategorie steht. `ByAmount`: der Betrag entscheidet (ADR 0128 Punkt 3),
/// sonst der gespeicherte Vorrang.
type Relation = {
    Other: Rule
    Outcome: PrecedenceOutcome
    ByAmount: bool
}

/// Anzahl und jüngstes Datum der Treffer.
type Figures = { Count: int; Last: DateTime option }

type RuleLine = {
    Rule: Rule
    /// Die Abweichungen hinter dem Muster, etwa „nur 8,99 €“ oder „nach „Baumarkt““.
    Notes: string list
    /// `None`: die Treffer sind nicht gelesen.
    Figures: Figures option
    /// Ohne Treffer oder inaktiv.
    IsMuted: bool
}

type Row =
    | RuleRow of RuleLine
    | RemovedRow of RemovedRule

type CategoryBlock = {
    Id: YnabCategoryId
    Name: string
    /// Die Muster der Regeln, mit Komma getrennt.
    Patterns: string
    Figures: Figures option
    IsOpen: bool
    Rows: Row list
    /// „Letzte Buchungen über diese Regeln“, in der Suche keine.
    Recent: RuleHit list
}

type GroupBlock = { Name: string; Categories: CategoryBlock list }

/// `RuleCount` und `CategoryCount` zählen, was die Liste gerade zeigt (in der Suche die Treffer), ohne die Zeile „gelöscht“.
type Overview = {
    Groups: GroupBlock list
    RuleCount: int
    CategoryCount: int
}

/// Die Gruppe der Kategorien, die in der Kategorienliste fehlen.
let noGroupName = "Ohne Gruppe"

let amountText (amount: Money) : string = Money.formatAmountText false true amount.Amount amount.Currency

/// Die Suche, wie sie vergleicht: ohne Rand und ohne Groß- und Kleinschreibung. Leer heißt keine Suche.
let private searchText (model: Model) : string = model.Search.Trim().ToLowerInvariant()

let isSearching (model: Model) : bool = searchText model <> ""

/// Steht die Kategorienliste fest (gelesen oder gescheitert)? Vorher kennt die Liste ihre Gruppen nicht.
let categoriesSettled (model: Model) : bool =
    match model.Categories with
    | RemoteData.Success _
    | RemoteData.Failure _ -> true
    | RemoteData.NotAsked
    | RemoteData.Loading -> false

/// Der heutige Name einer Kategorie aus der Kategorienliste, sonst `fallback` (der Name aus der Regel).
let categoryNameOf (categories: RemoteData<YnabCategory list>) (id: YnabCategoryId) (fallback: string) : string =
    match categories with
    | RemoteData.Success known -> known |> List.tryFind (fun c -> c.Id = id) |> Option.map (fun c -> c.Name) |> Option.defaultValue fallback
    | _ -> fallback

let private byName (rule: Rule) = germanSortKey rule.Name, rule.Name, rule.Id

/// Wie `rule` gegen `other` steht, oder `None`, wenn nichts zwischen ihnen entschieden ist. Derselbe Maßstab wie beim Abruf
/// (`RulesEngine.beats`): erst der Betrag, dann der gespeicherte Vorrang; bei gleicher Kategorie ist es gleich, wer gewinnt,
/// und eine inaktive Gegenregel greift nirgends.
let private relationTo (precedences: RulePrecedence list) (rule: Rule) (other: Rule) : Relation option =
    let found outcome byAmount = Some { Other = other; Outcome = outcome; ByAmount = byAmount }
    if other.Id = rule.Id || other.CategoryId = rule.CategoryId || not other.Enabled then None
    elif ruleWinsByAmount rule other then found PrecedenceOutcome.Wins true
    elif ruleWinsByAmount other rule then found PrecedenceOutcome.Loses true
    else
        precedences
        |> List.tryPick (fun p ->
            if p.Winner = rule.Id && p.Loser = other.Id then Some PrecedenceOutcome.Wins
            elif p.Winner = other.Id && p.Loser = rule.Id then Some PrecedenceOutcome.Loses
            else None)
        |> Option.bind (fun outcome -> found outcome false)

/// Alle Gegenregeln von `rule` unter `rules`, deutsch nach Name. `precedences`: nur die, an denen `rule` beteiligt ist, zählen.
let relations (rules: Rule list) (precedences: RulePrecedence list) (rule: Rule) : Relation list =
    let own = precedences |> List.filter (fun p -> p.Winner = rule.Id || p.Loser = rule.Id)
    rules |> List.choose (relationTo own rule) |> List.sortBy (fun relation -> byName relation.Other)

/// Die Abweichungen einer Regel. Ein Gewinn allein durch den Betrag steht nicht da, „nur 8,99 €“ sagt es schon (Skizze).
let private notesOf (rules: Rule list) (precedences: RulePrecedence list) (rule: Rule) : string list =
    let against = relations rules precedences rule
    [ match rule.Amount with
      | Some amount -> $"nur {amountText amount}"
      | None -> ()
      match rule.TargetField with
      | Payee -> "nur Payee"
      | Memo -> "nur Memo"
      | Combined -> ()
      match rule.PatternType with
      | Exact -> "Exakt"
      | PatternType.Regex -> "Regex"
      | Contains -> ()
      for relation in against do
          if relation.Outcome = PrecedenceOutcome.Wins && not relation.ByAmount then $"vor „{relation.Other.Name}“"
      for relation in against do
          if relation.Outcome = PrecedenceOutcome.Loses then $"nach „{relation.Other.Name}“"
      if not rule.Enabled then "inaktiv" ]

let private patternOf (rule: Rule) : string =
    match rule.Amount with
    | Some amount -> $"{rule.Pattern} {amountText amount}"
    | None -> rule.Pattern

/// Wie viele Buchungen „Letzte Buchungen über diese Regeln“ zeigt.
let private recentCount = 3

/// Die letzten Buchungen über die Regeln einer Kategorie, die sie heute noch tragen. Eine Buchung über zwei Regeln steht
/// einmal da.
let private recentOf (id: YnabCategoryId) (summaries: RuleHitSummary list) : RuleHit list =
    summaries
    |> List.collect (fun summary -> summary.LatestPerCategory)
    |> List.filter (fun hit ->
        match hit.Category with
        | RuleHitCategory.Category (today, _) -> today = id
        | RuleHitCategory.Split
        | RuleHitCategory.NoCategory -> false)
    |> List.distinctBy (fun hit -> hit.EntryId)
    |> List.sortByDescending (fun hit -> hit.Date)
    |> List.truncate recentCount

/// Eine Kategorie mit ihren Regeln und der Zeile „gelöscht“, falls die gelöschte Regel zu ihr gehörte.
let private blockOf
    (model: Model)
    (allRules: Rule list)
    (summaries: Map<RuleId, RuleHitSummary> option)
    (id: YnabCategoryId)
    (name: string)
    (rules: Rule list)
    (removed: RemovedRule option)
    : CategoryBlock =
    let summaryOf (rule: Rule) = summaries |> Option.bind (Map.tryFind rule.Id)
    let figuresOf (rule: Rule) : Figures option =
        summaries
        |> Option.map (fun known ->
            match known.TryFind rule.Id with
            | Some summary -> { Count = summary.Count; Last = Some summary.LastDate }
            | None -> { Count = 0; Last = None })
    // Jüngster Treffer zuerst, ohne Treffer danach, bei gleichem Tag nach Name (`sortByDescending` ist stabil).
    let inOrder (rowsWithRule: (Rule * 'a) list) =
        rowsWithRule
        |> List.sortBy (fst >> byName)
        |> List.sortByDescending (fun (rule, _) -> summaryOf rule |> Option.map (fun summary -> summary.LastDate))
    let sorted = rules |> List.map (fun rule -> rule, rule) |> inOrder |> List.map snd
    let lineOf (rule: Rule) : RuleLine =
        let figures = figuresOf rule
        { Rule = rule
          Notes = notesOf allRules model.Precedences rule
          Figures = figures
          IsMuted = not rule.Enabled || (figures |> Option.exists (fun f -> f.Count = 0)) }
    let isOpen =
        if isSearching model then not (model.ClosedInSearch.Contains id) else model.OpenCategories.Contains id
    { Id = id
      Name = name
      Patterns = sorted |> List.map patternOf |> String.concat ", "
      Figures =
        summaries
        |> Option.map (fun _ ->
            let own = sorted |> List.choose figuresOf
            { Count = own |> List.sumBy (fun f -> f.Count)
              Last = own |> List.choose (fun f -> f.Last) |> List.sortDescending |> List.tryHead })
      IsOpen = isOpen
      Rows =
        (sorted |> List.map (fun rule -> rule, RuleRow (lineOf rule)))
        @ (removed |> Option.map (fun row -> row.Rule, RemovedRow row) |> Option.toList)
        |> inOrder
        |> List.map snd
      Recent = if isSearching model then [] else recentOf id (sorted |> List.choose summaryOf) }

/// Die ganze Liste: Gruppen und Kategorien in der Reihenfolge der Kategorienliste (der des Budgets), dahinter unter „Ohne
/// Gruppe“, was ihr fehlt. In der Suche nur, was passt: Name oder Muster der Regel, oder der Name der Kategorie mit allen
/// ihren Regeln. Die Zeile „gelöscht“ steht immer da, auch wenn die Suche sie nicht trifft: sonst wäre „Rückgängig“ weg.
let overview (model: Model) (rules: Rule list) : Overview =
    let search = searchText model
    let summaries =
        match model.Hits with
        | RemoteData.Success hits -> Some (hits.Rules |> List.map (fun summary -> summary.RuleId, summary) |> Map.ofList)
        | _ -> None
    let byCategory = rules |> List.groupBy (fun rule -> rule.CategoryId) |> Map.ofList
    let listed = match model.Categories with RemoteData.Success known -> known | _ -> []
    let holds (text: string) = text.ToLowerInvariant().Contains search
    let build (id: YnabCategoryId) (name: string) : CategoryBlock option =
        let own = byCategory |> Map.tryFind id |> Option.defaultValue []
        let removed = model.Removed |> Option.filter (fun row -> row.Rule.CategoryId = id)
        let matches (rule: Rule) = search = "" || holds name || holds rule.Name || holds rule.Pattern
        match own |> List.filter matches, removed with
        | [], None -> None
        | found, row -> Some (blockOf model rules summaries id name found row)
    let inGroups =
        listed
        |> List.groupBy (fun category -> category.GroupName)
        |> List.map (fun (group, own) ->
            { GroupBlock.Name = group; Categories = own |> List.choose (fun category -> build category.Id category.Name) })
    let known = listed |> List.map (fun category -> category.Id) |> Set.ofList
    let withoutGroup =
        rules @ (model.Removed |> Option.map (fun row -> row.Rule) |> Option.toList)
        |> List.filter (fun rule -> not (known.Contains rule.CategoryId))
        |> List.distinctBy (fun rule -> rule.CategoryId)
        |> List.sortBy (fun rule -> germanSortKey rule.CategoryName, rule.CategoryId)
        |> List.choose (fun rule -> build rule.CategoryId rule.CategoryName)
    let groups =
        inGroups @ [ { Name = noGroupName; Categories = withoutGroup } ]
        |> List.filter (fun group -> not group.Categories.IsEmpty)
    let categories = groups |> List.collect (fun group -> group.Categories)
    let ruleCounts = categories |> List.map (fun category -> category.Rows |> List.sumBy (function RuleRow _ -> 1 | RemovedRow _ -> 0))
    { Groups = groups
      RuleCount = List.sum ruleCounts
      CategoryCount = ruleCounts |> List.filter (fun count -> count > 0) |> List.length }

/// Die Regeln, die gerade zu sehen sind, in der Reihenfolge der Liste: ↑ und ↓ gehen durch sie.
let visibleRules (model: Model) : Rule list =
    match model.Rules with
    | RemoteData.Success rules ->
        (overview model rules).Groups
        |> List.collect (fun group -> group.Categories)
        |> List.filter (fun category -> category.IsOpen)
        |> List.collect (fun category -> category.Rows)
        |> List.choose (function RuleRow line -> Some line.Rule | RemovedRow _ -> None)
    | _ -> []
