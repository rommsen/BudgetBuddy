#!/usr/bin/env dotnet fsi

// ============================================
// Legacy Rules Import Script
// ============================================
//
// Imports rules from rules.yml (legacy format) into the BudgetBuddy database.
// Matches category names against BB's category list in the same database
// (`budget_category_list_categories`). Until ynab-sync-h9s8f the script fetched
// the categories from YNAB (ADR 0119).
//
// Usage:
//   dotnet fsi scripts/import-rules.fsx                    # Import
//   dotnet fsi scripts/import-rules.fsx --list             # Lists BB's categories
//   dotnet fsi scripts/import-rules.fsx --clear            # Deletes all rules and their precedence before import
//
// Any other argument ends the script with exit code 1 and the usage.
//
// The order in rules.yml has no meaning (ADR 0128). If two imported rules with different
// categories match the same booking, BB leaves it without a category until Roman decides
// which rule wins.
//
// Requirements:
//   - rules.yml in project root
//   - the database under DATA_DIR with BB's category list

#r "nuget: Microsoft.Data.Sqlite, 8.0.0"
#r "nuget: Dapper, 2.1.35"

#load "EnvLoader.fsx"
#load "../src/Shared/Domain.fs"

open System
open System.IO
open System.Text.RegularExpressions
open Microsoft.Data.Sqlite
open Dapper
open EnvLoader
open Shared.Domain

// ============================================
// YAML Parsing (Simple regex-based)
// ============================================

type YamlRule = { Match: string; Category: string }

let parseYamlRules (yamlContent: string) : YamlRule list =
    let pattern = @"-\s*match:\s*""([^""]+)""\s*\n\s*category:\s*""([^""]+)"""
    let matches = Regex.Matches(yamlContent, pattern, RegexOptions.Multiline)

    matches
    |> Seq.cast<Match>
    |> Seq.map (fun m ->
        { Match = m.Groups.[1].Value
          Category = m.Groups.[2].Value })
    |> Seq.toList

// ============================================
// Category Matching
// ============================================

/// A category of BB's category list with its group name.
type ListedCategory = { Id: YnabCategoryId; Name: string; GroupName: string }

let matchCategory (categoryName: string) (categories: ListedCategory list) : ListedCategory option =
    // Strategy 1: Exact match on Name
    let exactMatch = categories |> List.tryFind (fun c -> c.Name = categoryName)
    match exactMatch with
    | Some cat -> Some cat
    | None ->
        // Strategy 2: Match on "GroupName/Name" format
        let slashMatch =
            categories
            |> List.tryFind (fun c -> $"{c.GroupName}/{c.Name}" = categoryName)
        match slashMatch with
        | Some cat -> Some cat
        | None ->
            // Strategy 3: Case-insensitive exact match
            let caseInsensitiveMatch =
                categories
                |> List.tryFind (fun c ->
                    String.Equals(c.Name, categoryName, StringComparison.OrdinalIgnoreCase))
            match caseInsensitiveMatch with
            | Some cat -> Some cat
            | None ->
                // Strategy 4: Case-insensitive "GroupName/Name" match
                categories
                |> List.tryFind (fun c ->
                    String.Equals($"{c.GroupName}/{c.Name}", categoryName, StringComparison.OrdinalIgnoreCase))

// ============================================
// Database Operations
// ============================================

let getDbPath () =
    let dataDir =
        match Environment.GetEnvironmentVariable("DATA_DIR") with
        | null | "" -> Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "my_apps", "budgetbuddy")
        | path -> path
    Path.Combine(dataDir, "budgetbuddy.db")

let getConnection () =
    let dbPath = getDbPath()
    let connStr = $"Data Source={dbPath}"
    let conn = new SqliteConnection(connStr)
    conn.Open()
    conn

[<CLIMutable>]
type CategoryRow = { category_id: string; name: string; group_name: string }

/// The categories a rule may target, the same set as `Server.Budgeting.CategoryList.selectableCategories`:
/// kind `Normal` or `ReadyToAssign`, neither the category nor its group deleted.
let loadCategories (conn: SqliteConnection) (tx: SqliteTransaction) : ListedCategory list =
    conn.Query<CategoryRow>(
        """SELECT c.category_id, c.name, COALESCE(g.name, '') AS group_name
           FROM budget_category_list_categories c
           LEFT JOIN budget_category_list_groups g ON g.group_id = c.group_id
           WHERE c.deleted_in_ynab = 0
             AND COALESCE(g.deleted_in_ynab, 0) = 0
             AND c.kind IN ('Normal', 'ReadyToAssign')
           ORDER BY g.position, c.position""",
        transaction = tx)
    |> Seq.map (fun r -> { Id = YnabCategoryId (Guid.Parse r.category_id); Name = r.name; GroupName = r.group_name })
    |> List.ofSeq

let ruleExists (conn: SqliteConnection) (tx: SqliteTransaction) (pattern: string) : bool =
    let count = conn.ExecuteScalar<int>("SELECT COUNT(*) FROM rules WHERE pattern = @Pattern", {| Pattern = pattern |}, tx)
    count > 0

/// Deletes all rules and the precedence between them: imported rules get new ids, so the old rows would never apply again.
let deleteAllRules (conn: SqliteConnection) (tx: SqliteTransaction) : int * int =
    let precedences = conn.Execute("DELETE FROM rule_precedence", transaction = tx)
    conn.Execute("DELETE FROM rules", transaction = tx), precedences

let insertRule (conn: SqliteConnection) (tx: SqliteTransaction) (rule: Rule) : unit =
    let (RuleId ruleId) = rule.Id
    let (YnabCategoryId categoryId) = rule.CategoryId
    conn.Execute(
        """INSERT INTO rules
           (id, name, pattern, pattern_type, target_field, category_id, category_name,
            payee_override, enabled, created_at, updated_at)
           VALUES (@id, @name, @pattern, @pattern_type, @target_field, @category_id,
                   @category_name, @payee_override, @enabled, @created_at, @updated_at)""",
        {|
            id = ruleId.ToString()
            name = rule.Name
            pattern = rule.Pattern
            pattern_type = "Contains"
            target_field = "Combined"
            category_id = categoryId.ToString()
            category_name = rule.CategoryName
            payee_override = (rule.PayeeOverride |> Option.defaultValue null)
            enabled = if rule.Enabled then 1 else 0
            created_at = rule.CreatedAt.ToString("O")
            updated_at = rule.UpdatedAt.ToString("O")
        |},
        tx
    ) |> ignore

// ============================================
// Main Script
// ============================================

// Parse command line arguments
let args = fsi.CommandLineArgs |> Array.skip 1 // Skip script name
let listOnly = args |> Array.contains "--list"
let clearFirst = args |> Array.contains "--clear"

let knownArgs = set [ "--list"; "--clear" ]
match args |> Array.tryFind (fun a -> not (knownArgs.Contains a)) with
| Some unknown ->
    printfn "ERROR: Unknown argument: %s" unknown
    printfn ""
    printfn "Usage:"
    printfn "  dotnet fsi scripts/import-rules.fsx            # Import"
    printfn "  dotnet fsi scripts/import-rules.fsx --list     # Lists BB's categories"
    printfn "  dotnet fsi scripts/import-rules.fsx --clear    # Deletes all rules before import"
    exit 1
| None -> ()

printfn ""
printfn "==================================================="
printfn "Legacy Rules Import"
printfn "==================================================="
printfn ""

// 1. Load project root
let projectRoot = EnvLoader.getProjectRoot()

// 2. Load and parse rules.yml
let rulesPath = Path.Combine(projectRoot, "rules.yml")
if not (File.Exists rulesPath) then
    printfn "ERROR: rules.yml not found at %s" rulesPath
    exit 1

printfn "Loading rules.yml..."
let yamlContent = File.ReadAllText(rulesPath)
let yamlRules = parseYamlRules yamlContent
printfn "   Found %d rules in YAML" yamlRules.Length
printfn ""

// 3. Connect to database and load BB's category list
let dbPath = getDbPath()
printfn "Database: %s" dbPath
if not (File.Exists dbPath) then
    printfn "ERROR: Database not found. Please run the app first to initialize the database."
    exit 1

// Clearing and importing run in one transaction: if the import fails, the old rules stay.
use conn = getConnection()
use tx = conn.BeginTransaction()
let categories = loadCategories conn tx
if categories.IsEmpty then
    printfn "ERROR: BB's category list is empty"
    exit 1

// List mode: just show the categories and exit
if listOnly then
    printfn "Categories in BB:"
    for c in categories do
        printfn "   - %s/%s" c.GroupName c.Name
    exit 0

printfn "   Found %d categories" categories.Length
printfn ""

// 4. Clear existing rules if requested
if clearFirst then
    let deleted, precedences = deleteAllRules conn tx
    printfn "Cleared %d existing rules and %d precedence decisions from database" deleted precedences
    printfn ""

// 5. Import rules
printfn "Importing rules..."
printfn "---------------------------------------------------"

let mutable imported = 0
let mutable skippedExists = 0
let mutable skippedNoMatch = 0

for yamlRule in yamlRules do
    // Check if rule already exists
    if ruleExists conn tx yamlRule.Match then
        printfn "   [skip] %s (already exists)" yamlRule.Match
        skippedExists <- skippedExists + 1
    else
        // Try to match category
        match matchCategory yamlRule.Category categories with
        | None ->
            printfn "   [WARN] %s -> %s (category not found)" yamlRule.Match yamlRule.Category
            skippedNoMatch <- skippedNoMatch + 1
        | Some cat ->
            let rule : Rule = {
                Id = RuleId (Guid.NewGuid())
                Name = yamlRule.Match  // Use match pattern as name
                Pattern = yamlRule.Match
                PatternType = Contains
                TargetField = Combined
                CategoryId = cat.Id
                CategoryName = cat.Name
                PayeeOverride = None
                Amount = None
                Enabled = true
                CreatedAt = DateTime.UtcNow
                UpdatedAt = DateTime.UtcNow
            }

            insertRule conn tx rule
            printfn "   [OK]   %s -> %s (%s/%s)" yamlRule.Match yamlRule.Category cat.GroupName cat.Name
            imported <- imported + 1

tx.Commit()

printfn ""
printfn "==================================================="
printfn "Import Summary"
printfn "==================================================="
printfn ""
printfn "   Imported:              %d" imported
printfn "   Skipped (exists):      %d" skippedExists
printfn "   Skipped (no category): %d" skippedNoMatch
printfn ""

if skippedNoMatch > 0 then
    printfn "Categories not found in BB:"
    let notFound =
        yamlRules
        |> List.filter (fun r -> matchCategory r.Category categories |> Option.isNone)
        |> List.map (fun r -> r.Category)
        |> List.distinct
    for cat in notFound do
        printfn "   - %s" cat
    printfn ""

printfn "Done!"
