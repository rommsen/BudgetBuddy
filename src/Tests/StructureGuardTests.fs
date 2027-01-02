module StructureGuardTests

// Struktur-Wächter (infrastructure-ky2kh, Harness-Audit M6, Souls W3, W4, W7). Drei
// Prüfungen, die bisher nur als Prosa-Regel in `.claude/rules/` standen und dort auf
// Pfade zielten, die es so nicht gibt:
//
//   1. CLIMutable-Wächter (Reflection über die Server-Assembly): jeder F#-Record, dessen
//      Name auf `Row` endet, trägt `[<CLIMutable>]`. Dazu zwei Quelltext-Prüfungen, die
//      verhindern, dass die Namensregel umgangen wird: jedes Typargument eines Dapper-
//      Lesezugriffs (`Query<T>`, `QueryAsync<T>`, `QueryFirstOrDefault<T>`, ...) ist
//      entweder ein einfacher Typ (string, int64, ...) oder ein solcher Row-Record; und
//      jedes Option-Feld eines Row-Records hat einen inneren Typ, für den
//      `src/Server/Persistence.fs` einen `OptionHandler` registriert.
//   2. Domain-Wächter (Quelltext): `src/Server/**/Domain.fs` liest weder Uhr noch Zufall
//      und macht kein I/O (Datei, Netz, Datenbank, Konsole, Umgebung).
//   3. SQL-Wächter (Quelltext): in `src/Server/**/Persistence.fs` und
//      `src/Server/**/QueryHandlers.fs` kommt kein Wert per `$"..."`, `sprintf`,
//      `String.Format`, `+`/`^` oder `StringBuilder.Append` in einen SQL-Text. Werte gehen
//      als `@name`-Parameter hinein. Ein eingesetzter SQL-Baustein aus Konstanten braucht
//      einen kommentierten Eintrag in `sqlAllowList`.
//
// Kommentare zählen in allen Prüfungen nicht. String-Literale zählen im Domain-Wächter
// nicht; im SQL-Wächter entscheidet ihr Inhalt, ob ein Text SQL ist (Großbuchstaben-
// Schlüsselwörter wie SELECT, WHERE, AND, ORDER BY).
//
// Bekannte Grenzen: der SQL-Wächter sieht Verkettungen über `+`/`^` nur zwischen
// Literalen, Bezeichnern und Aufrufen mit Klammern (`f(x)`), nicht über Funktions-
// anwendung mit Leerzeichen (`f x + "..."` meldet `x`). Ein SQL-Text ohne Großbuchstaben-
// Schlüsselwort (etwa `$"date {dir}, id {dir}"`) gilt nicht als SQL.

open System
open System.IO
open System.Reflection
open System.Text
open System.Text.RegularExpressions
open Expecto
open Microsoft.FSharp.Reflection

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private serverDir = Path.Combine(repoRoot, "src", "Server")

/// Server-Quelldateien mit dem Dateinamen `fileName`, rekursiv, ohne `bin/` und `obj/`.
/// Ergebnis: Pfad relativ zu `src/Server` (mit `/`) und Inhalt.
let private serverSources (fileName: string) : (string * string) list =
    Directory.EnumerateFiles(serverDir, fileName, SearchOption.AllDirectories)
    |> Seq.map (fun p -> Path.GetRelativePath(serverDir, p).Replace('\\', '/'), p)
    |> Seq.filter (fun (rel, _) -> not (rel.StartsWith "bin/" || rel.StartsWith "obj/"))
    |> Seq.sortBy fst
    |> Seq.map (fun (rel, p) -> rel, File.ReadAllText p)
    |> Seq.toList

// ============================================================================
// Gemeinsamer Lexer: Kommentare entfernen, String-Literale herauslösen
// ============================================================================

/// Ein String-Literal aus dem Quelltext. `Dollars` ist die Zahl der `$` vor dem Literal
/// (0 = nicht interpoliert), `Text` der Inhalt ohne Anführungszeichen.
type SourceLiteral = { Index: int; Line: int; Dollars: int; Text: string }

/// Quelltext ohne Kommentare, jedes String-Literal ersetzt durch den Platzhalter
/// `\u0001<Index>\u0002`. Zeilenumbrüche aus mehrzeiligen Literalen und Blockkommentaren
/// bleiben erhalten, die Zeilennummern stimmen also. Zeichenliterale (`'"'`) werden zu
/// `' '`, damit ein Anführungszeichen darin kein Literal eröffnet.
let lex (source: string) : string * SourceLiteral list =
    let s = source.Replace("\r\n", "\n")
    let n = s.Length
    let at k = if k < n then s[k] else '\000'
    let isIdent (c: char) = Char.IsLetterOrDigit c || c = '_' || c = '\''
    let startsAt (k: int) (p: string) = k + p.Length <= n && String.CompareOrdinal(s, k, p, 0, p.Length) = 0
    let code = StringBuilder()
    let literals = ResizeArray<SourceLiteral>()
    let mutable line = 1
    let mutable i = 0
    while i < n do
        let c = s[i]
        // Präfix eines String-Literals: `$`, `$$`, `@`, `$@`, `@$`.
        let mutable j = i
        let mutable dollars = 0
        let mutable verbatim = false
        while j < n && (s[j] = '$' || s[j] = '@') do
            if s[j] = '$' then dollars <- dollars + 1 else verbatim <- true
            j <- j + 1
        let prefixOk = (j = i) || (at j = '"' && (i = 0 || not (isIdent s[i - 1])))
        if c = '/' && at (i + 1) = '/' then
            while i < n && s[i] <> '\n' do
                i <- i + 1
        elif c = '(' && at (i + 1) = '*' && at (i + 2) <> ')' then
            let mutable depth = 1
            i <- i + 2
            while i < n && depth > 0 do
                if s[i] = '(' && at (i + 1) = '*' && at (i + 2) <> ')' then
                    depth <- depth + 1
                    i <- i + 2
                elif s[i] = '*' && at (i + 1) = ')' then
                    depth <- depth - 1
                    i <- i + 2
                else
                    if s[i] = '\n' then
                        code.Append('\n') |> ignore
                        line <- line + 1
                    i <- i + 1
        elif at j = '"' && prefixOk then
            let startLine = line
            let content = StringBuilder()
            if startsAt j "\"\"\"" then
                let mutable k = j + 3
                while k < n && not (startsAt k "\"\"\"") do
                    content.Append(s[k]) |> ignore
                    k <- k + 1
                i <- k + 3
            elif verbatim then
                let mutable k = j + 1
                let mutable fin = false
                while k < n && not fin do
                    if s[k] = '"' && at (k + 1) = '"' then
                        content.Append('"') |> ignore
                        k <- k + 2
                    elif s[k] = '"' then
                        fin <- true
                        k <- k + 1
                    else
                        content.Append(s[k]) |> ignore
                        k <- k + 1
                i <- k
            else
                let mutable k = j + 1
                let mutable fin = false
                while k < n && not fin do
                    if s[k] = '\\' then
                        content.Append(s[k]).Append(at (k + 1)) |> ignore
                        k <- k + 2
                    elif s[k] = '"' then
                        fin <- true
                        k <- k + 1
                    else
                        content.Append(s[k]) |> ignore
                        k <- k + 1
                i <- k
            let text = content.ToString()
            let index = literals.Count
            literals.Add { Index = index; Line = startLine; Dollars = dollars; Text = text }
            code.Append('\u0001').Append(index).Append('\u0002') |> ignore
            for ch in text do
                if ch = '\n' then
                    code.Append('\n') |> ignore
                    line <- line + 1
        elif c = '\'' && (i = 0 || not (isIdent s[i - 1])) && (at (i + 1) = '\\' || at (i + 2) = '\'') then
            // Zeichenliteral: `'x'` oder `'\n'`, `'\''`, `'\u0001'`.
            if at (i + 1) = '\\' then
                let mutable k = i + 3
                while k < n && s[k] <> '\'' && s[k] <> '\n' do
                    k <- k + 1
                i <- k + 1
            else
                i <- i + 3
            code.Append("' '") |> ignore
        else
            if c = '\n' then line <- line + 1
            code.Append(c) |> ignore
            i <- i + 1
    code.ToString(), List.ofSeq literals

let private placeholder = Regex("\u0001(\\d+)\u0002")

/// Zeilennummer (ab 1) einer Position im gelexten Code.
let private lineAt (code: string) (pos: int) =
    let mutable count = 1
    for k in 0 .. pos - 1 do
        if code[k] = '\n' then count <- count + 1
    count

// ============================================================================
// 1. CLIMutable-Wächter
// ============================================================================

/// Die Row-Typen einer Typmenge: F#-Records (auch private oder interne), deren Name auf `Row` endet.
let rowRecords (types: Type seq) : Type list =
    types
    |> Seq.filter (fun t -> t.Name.EndsWith("Row", StringComparison.Ordinal))
    |> Seq.filter (fun t -> FSharpType.IsRecord(t, BindingFlags.Public ||| BindingFlags.NonPublic))
    |> Seq.sortBy (fun t -> t.FullName)
    |> Seq.toList

/// Prüft eine Typmenge. `Error` nennt jeden Row-Typ ohne `[<CLIMutable>]` mit vollem Namen,
/// oder meldet, dass gar kein Row-Typ gefunden wurde (sonst prüfte der Wächter nach einer
/// Umbenennung still ins Leere).
let checkRows (types: Type seq) : Result<int, string> =
    let rows = rowRecords types
    if List.isEmpty rows then
        Error "Keine Row-Typen gefunden (F#-Records mit Namen auf „Row“). Der Wächter prüft ins Leere."
    else
        match rows |> List.filter (fun t -> not (t.IsDefined(typeof<CLIMutableAttribute>, false))) with
        | [] -> Ok rows.Length
        | missing ->
            let names = missing |> List.map (fun t -> t.FullName) |> String.concat ", "
            Error(sprintf "Row-Typen ohne [<CLIMutable>] (Dapper scheitert zur Laufzeit): %s" names)

/// Typargumente, die Dapper ohne Row-Record direkt liest.
let private simpleDapperTypes =
    set [ "string"; "int"; "int32"; "int64"; "decimal"; "bool"; "float"; "double"; "DateTime"; "Guid"; "byte[]" ]

let private dapperRead =
    Regex(@"\b(?:Query|QueryFirst|QueryFirstOrDefault|QuerySingle|QuerySingleOrDefault)(?:Async)?\s*<\s*([^<>]+?)\s*>")

/// Typargumente von Dapper-Lesezugriffen, die weder einfacher Typ noch bekannter Row-Record
/// sind. Eingabe: (Datei, Quelltext) und die Namen der Row-Records. Ergebnis: "Datei:Zeile Typ".
let findUnknownDapperTypes (rowNames: Set<string>) (sources: (string * string) list) : string list =
    [ for file, source in sources do
        let code, _ = lex source
        for m in dapperRead.Matches code do
            let arg = m.Groups[1].Value
            if not (simpleDapperTypes.Contains arg || rowNames.Contains arg) then
                yield $"{file}:{lineAt code m.Index} {arg}" ]

/// F#-Typnamen aus `OptionHandler<...>` auf .NET-Typen.
let private typeByAlias =
    Map.ofList [
        "string", typeof<string>; "int", typeof<int>; "int32", typeof<int>; "int64", typeof<int64>
        "decimal", typeof<decimal>; "bool", typeof<bool>; "float", typeof<float>; "double", typeof<float>
        "DateTime", typeof<DateTime>; "DateTimeOffset", typeof<DateTimeOffset>; "Guid", typeof<Guid> ]

/// Die inneren Typen, für die der Quelltext einen `OptionHandler` registriert
/// (`SqlMapper.AddTypeHandler(OptionHandler<T>())`). Unbekannte Namen gelten als nicht registriert.
let registeredOptionTypes (source: string) : Type list =
    let code, _ = lex source
    Regex.Matches(code, @"AddTypeHandler\s*\(\s*OptionHandler\s*<\s*([^<>]+?)\s*>")
    |> Seq.choose (fun m -> typeByAlias |> Map.tryFind (m.Groups[1].Value))
    |> Seq.distinct
    |> Seq.toList

/// Option-Felder von Row-Records, deren innerer Typ keinen registrierten Handler hat.
/// Ergebnis: "Typ.Feld: innerer Typ".
let findUnhandledOptionFields (registered: Type list) (rows: Type list) : string list =
    [ for t in rows do
        for f in FSharpType.GetRecordFields(t, BindingFlags.Public ||| BindingFlags.NonPublic) do
            let pt = f.PropertyType
            if pt.IsGenericType && pt.GetGenericTypeDefinition() = typedefof<option<_>> then
                let inner = pt.GetGenericArguments()[0]
                if not (List.contains inner registered) then
                    yield $"{t.FullName}.{f.Name}: {inner.Name} option" ]

let private serverAssembly : Assembly = typeof<Persistence.Rules.RuleRow>.Assembly

// Testgegenstände für die Prüfung selbst.
[<CLIMutable>]
type private GuardedProbeRow = { Id: int; Name: string option }

type private UnguardedProbeRow = { Id: int }

[<CLIMutable>]
type private IntOptionProbeRow = { Id: int; Count: int option }

[<Tests>]
let cliMutableGuardTests =
    testList "Struktur-Wächter: Dapper-Row-Typen tragen [<CLIMutable>] (infrastructure-ky2kh)" [
        testCase "jeder Row-Record der Server-Assembly trägt [<CLIMutable>]" <| fun () ->
            match checkRows (serverAssembly.GetTypes()) with
            | Ok _ -> ()
            | Error message -> failtest message

        testCase "jeder Dapper-Lesezugriff im Server liest einen einfachen Typ oder einen Row-Record" <| fun () ->
            let rowNames = rowRecords (serverAssembly.GetTypes()) |> List.map (fun t -> t.Name) |> Set.ofList
            let found = findUnknownDapperTypes rowNames (serverSources "*.fs")
            Expect.isEmpty found "Typargumente ohne Row-Record-Namen (Namen auf „Row“ enden lassen und [<CLIMutable>] setzen)"

        testCase "jedes Option-Feld eines Row-Records hat einen registrierten OptionHandler" <| fun () ->
            let registered = registeredOptionTypes (File.ReadAllText(Path.Combine(serverDir, "Persistence.fs")))
            Expect.isNonEmpty registered "in Persistence.fs ist kein OptionHandler registriert, der Wächter prüft ins Leere"
            let found = findUnhandledOptionFields registered (rowRecords (serverAssembly.GetTypes()))
            Expect.isEmpty found "Option-Felder ohne registrierten OptionHandler (Dapper scheitert beim Lesen)"

        testCase "Gegenbeweis: ohne einen einzigen Row-Typ ist der Wächter rot" <| fun () ->
            Expect.isError (checkRows Seq.empty) "eine leere Typmenge darf nicht als grün durchgehen"

        testCase "Gegenbeweis: ein Row-Record ohne [<CLIMutable>] wird mit Namen gemeldet" <| fun () ->
            match checkRows [ typeof<GuardedProbeRow>; typeof<UnguardedProbeRow> ] with
            | Ok _ -> failtest "der Row-Record ohne [<CLIMutable>] muss gemeldet werden"
            | Error message ->
                Expect.stringContains message "UnguardedProbeRow" "die Meldung nennt den Typ"
                Expect.isFalse (message.Contains "GuardedProbeRow,") "der geschützte Typ wird nicht gemeldet"

        testCase "Gegenbeweis: ein Dapper-Lesezugriff auf einen Typ ohne Row-Namen wird gemeldet" <| fun () ->
            let source =
                "let a = conn.QueryAsync<EntryRow>(\"SELECT * FROM t\")\n"
                + "let b = conn.QueryFirstOrDefault<Entry>(\"SELECT * FROM t\")\n"
                + "let c = conn.ExecuteScalarAsync<int64>(\"SELECT COUNT(*) FROM t\")\n"
                + "// conn.Query<Kommentar>(...) zählt nicht\n"
            let found = findUnknownDapperTypes (set [ "EntryRow" ]) [ "Probe.fs", source ]
            Expect.equal found [ "Probe.fs:2 Entry" ] "nur der Typ ohne Row-Record wird gemeldet"

        testCase "Gegenbeweis: ein Option-Feld ohne registrierten Handler wird gemeldet" <| fun () ->
            let registered = registeredOptionTypes "do\n    SqlMapper.AddTypeHandler(OptionHandler<string>())\n"
            Expect.equal registered [ typeof<string> ] "string ist registriert"
            let found = findUnhandledOptionFields registered [ typeof<GuardedProbeRow>; typeof<IntOptionProbeRow> ]
            Expect.hasLength found 1 "genau das int-Option-Feld wird gemeldet"
            Expect.stringContains found.Head "IntOptionProbeRow.Count" "die Meldung nennt Typ und Feld"
    ]

// ============================================================================
// Kalendertag-Wächter (infrastructure-p747v)
// ============================================================================

// `UtcNow.Date` ist der UTC-Tag: am späten Abend in Berlin schon der falsche, nur anders geschrieben.
let private serverZoneDay =
    Regex(@"\bDateTime\s*\.\s*(?:Today|Now)\b|\bDateTime(?:Offset)?\s*\.\s*UtcNow\s*\.\s*Date\b")

/// Stellen, die den Kalendertag aus der Zeitzone des Prozesses nehmen. Kommentare und
/// String-Literale zählen nicht.
let findServerZoneDays (source: string) : string list =
    let code, _ = lex source
    code.Split('\n')
    |> Array.toList
    |> List.indexed
    |> List.filter (fun (_, l) -> serverZoneDay.IsMatch l)
    |> List.map (fun (k, l) -> $"{k + 1}: {l.Trim()}")

/// Der Testlauf steht selbst auf Europe/Berlin (`test.runsettings`) und der Produktions-Container
/// auf UTC. Eine zurückgekehrte Serverzeit zeigt kein Verhaltenstest, deshalb dieser Wächter.
[<Tests>]
let serverZoneDayGuardTests =
    testList "Struktur-Wächter: Server-Code nimmt den Kalendertag nie aus der Prozess-Zeitzone (infrastructure-p747v)" [
        testCase "kein Server-Code liest DateTime.Today oder DateTime.Now" <| fun () ->
            let sources = serverSources "*.fs"
            Expect.isGreaterThan sources.Length 20 "der Server-Code wird gefunden"
            let found =
                [ for file, source in sources do
                    for v in findServerZoneDays source -> $"{file}:{v}" ]
            Expect.isEmpty found "Der Kalendertag kommt als Parameter (`Ledger.Bot.Domain.berlinDayOf`)"

        testCase "Gegenbeweis: DateTime.Today und DateTime.Now werden gemeldet" <| fun () ->
            let source =
                "module Probe\n"
                + "let a = DateTime.Today\n"
                + "let b = DateTime.Now\n"
                + "let c = DateTime.UtcNow.Date\n"
                + "let d = DateTimeOffset.UtcNow.Date\n"
            let found = findServerZoneDays source
            Expect.equal (found |> List.map (fun v -> v.Split(':')[0])) [ "2"; "3"; "4"; "5" ] "jede Zeile wird gemeldet"

        testCase "Gegenbeweis: Kommentare, String-Literale und UtcNow zählen nicht" <| fun () ->
            let source =
                "module Probe\n"
                + "// DateTime.Today steht nur im Kommentar\n"
                + "let text = \"DateTime.Now im Text\"\n"
                + "let stamp () = DateTime.UtcNow\n"
            Expect.isEmpty (findServerZoneDays source) "nur echter Code zählt"
    ]

// ============================================================================
// 2. Domain-Wächter
// ============================================================================

/// Verbotene Muster in Domain-Dateien: Uhr, Zufall, I/O. Je Muster eine Begründung.
let private impurePatterns : (Regex * string) list =
    [ @"\bDateTime(?:Offset)?\s*\.\s*(?:Now|UtcNow|Today)\b", "Systemuhr (Zeit als Parameter hineingeben)"
      @"\bGuid\s*\.\s*NewGuid\b", "Id-Erzeugung (Id als Parameter hineingeben)"
      @"\bRandom\b|\bRandomNumberGenerator\b", "Zufall"
      @"\bStopwatch\b|\bThread\s*\.\s*Sleep\b|\bTask\s*\.\s*(?:Delay|Run)\b|\bAsync\s*\.\s*Sleep\b", "Zeitmessung oder Warten"
      @"\b(?:File|Directory)\s*\.|\b(?:FileStream|FileInfo|DirectoryInfo|StreamReader|StreamWriter)\b", "Dateisystem"
      @"\bHttpClient\b|\bWebRequest\b|\bRequest\s*\.\s*send|\bFsHttp\b", "Netz"
      @"\bSqlite\w*|\bDapper\b|\bIDbConnection\b|\bPersistence\s*\.", "Datenbank"
      @"\bConsole\s*\.|(?<![\w.])e?printfn?\b", "Konsole"
      @"\bEnvironment\s*\.", "Umgebung"
      @"\bProcess\s*\.\s*Start\b", "Prozess"
      @"\b(?:ComdirectClient|ComdirectAuthSession)\s*\.", "externer Client"
      @"^\s*open\s+(?:System\.IO|System\.Net|Dapper|Microsoft\.Data\.Sqlite)\b", "I/O-Namespace geöffnet" ]
    |> List.map (fun (p, why) -> Regex(p), why)

/// Verstöße einer Domain-Datei: "Zeile: Begründung: Code". Kommentare und
/// String-Literale zählen nicht.
let findImpurities (source: string) : string list =
    let code, _ = lex source
    let lines = code.Split('\n')
    [ for k in 0 .. lines.Length - 1 do
        let l = placeholder.Replace(lines[k], "\"\"")
        for rx, why in impurePatterns do
            if rx.IsMatch l then yield $"{k + 1}: {why}: {l.Trim()}" ]

[<Tests>]
let domainPurityGuardTests =
    testList "Struktur-Wächter: Domain-Dateien ohne Uhr, Zufall und I/O (infrastructure-ky2kh)" [
        testCase "jede src/Server/**/Domain.fs ist frei von Uhr, Zufall und I/O" <| fun () ->
            let sources = serverSources "Domain.fs"
            Expect.isGreaterThanOrEqual sources.Length 2 "Ledger/Domain.fs und Budgeting/Domain.fs werden gefunden"
            let found =
                [ for file, source in sources do
                    for v in findImpurities source -> $"{file}:{v}" ]
            Expect.isEmpty found "Domain-Dateien müssen rein bleiben"

        testCase "Gegenbeweis: Uhr, Id-Erzeugung, Datei und Konsole werden gemeldet" <| fun () ->
            let source =
                "module Probe\n"
                + "let stamp () = DateTime.UtcNow\n"
                + "let newId () = Guid.NewGuid()\n"
                + "let read p = File.ReadAllText p\n"
                + "let log x = printfn \"%A\" x\n"
                + "let token () = Environment.GetEnvironmentVariable \"X\"\n"
            let found = findImpurities source
            Expect.equal (found |> List.map (fun v -> v.Split(':')[0])) [ "2"; "3"; "4"; "5"; "6" ] "jede verbotene Zeile wird gemeldet"

        testCase "Gegenbeweis: Kommentare, String-Literale und reine Formatierung zählen nicht" <| fun () ->
            let source =
                "module Probe\n"
                + "// DateTime.UtcNow steht nur im Kommentar\n"
                + "(* Guid.NewGuid() im Blockkommentar\n   File.ReadAllText *)\n"
                + "let text = \"Console.WriteLine im Text\"\n"
                + "let quote = '\"'\n"
                + "let label x = sprintf \"%d\" x\n"
                + "let at (now: DateTime) = now.AddDays 1.0\n"
            Expect.isEmpty (findImpurities source) "nur echter Code zählt"
    ]

// ============================================================================
// 3. SQL-Wächter
// ============================================================================

/// Eingesetzte SQL-Bausteine, die nachweislich nur aus Konstanten bestehen. Jeder Eintrag
/// nennt Datei (relativ zu src/Server), Ausdruck und Begründung. Ein Eintrag, der nicht mehr
/// gebraucht wird, macht den Wächter rot, damit die Liste nicht still veraltet.
let sqlAllowList : (string * string * string) list =
    [ // Ledger/Persistence.fs: `buildFilterClause` setzt die WHERE-Klausel nur aus Literalen
      // zusammen, jeder Filterwert geht als @-Parameter in `ps`.
      "Ledger/Persistence.fs", "whereSql", "WHERE-Klausel aus buildFilterClause, Werte als @-Parameter"
      // Konstante Klauseln auf Modulebene (`let private ... = "..."`).
      "Ledger/Persistence.fs", "needsReviewSqlClause", "konstante Klausel für \"zu prüfen\""
      "Ledger/Persistence.fs", "openQuestionSqlClause", "konstante Klausel für eine sichtbare offene Rückfrage"
      "Ledger/Persistence.fs", "onBudgetSqlClause", "konstante Klausel für ein Konto im Budget"
      // In `buildFilterClause` lokal aus Literalen gebaute Teilklauseln.
      "Ledger/Persistence.fs", "categoryClause", "Literal mit @categoryIds/@splitCategoryIds"
      "Ledger/Persistence.fs", "withoutCategoryClause", "Verkettung reiner Literale"
      // `orderBySql`/`directionSql`: Sortiertext aus der geschlossenen Union LedgerSort.
      "Ledger/Persistence.fs", "orderBySql sort", "ORDER BY aus der geschlossenen Union LedgerSort"
      "Ledger/Persistence.fs", "dir", "ASC/DESC aus directionSql über die geschlossene Union"
      // `loadPayeeCategorySuggestions`: entweder "" oder ein Literal mit @exclude.
      "Ledger/Persistence.fs", "excludeSql", "\"\" oder Literal mit @exclude-Parameter" ]

let private sqlKeyword =
    Regex(@"\b(?:SELECT|INSERT|UPDATE|DELETE|WHERE|FROM|JOIN|VALUES|ORDER\s+BY|GROUP\s+BY|LIMIT|OFFSET|AND|OR|NOT|ASC|DESC|LIKE|IN|IS|NULL|SET|CASE|WHEN|CREATE|ALTER|DROP|PRAGMA)\b")

/// Die eingesetzten Ausdrücke eines interpolierten Literals und sein Text ohne sie.
let private holesOf (lit: SourceLiteral) : string list * string =
    if lit.Dollars = 0 then
        [], lit.Text
    else
        let t = lit.Text
        let opener = String('{', lit.Dollars)
        let closer = String('}', lit.Dollars)
        let holes = ResizeArray<string>()
        let rest = StringBuilder()
        let mutable k = 0
        while k < t.Length do
            if lit.Dollars = 1 && (t.Substring(k).StartsWith "{{" || t.Substring(k).StartsWith "}}") then
                rest.Append(t[k]) |> ignore
                k <- k + 2
            elif t.Substring(k).StartsWith opener && not (t.Substring(k + opener.Length).StartsWith "{") then
                let start = k + opener.Length
                let mutable e = start
                let mutable depth = 0
                while e < t.Length && not (depth = 0 && t.Substring(e).StartsWith closer) do
                    if t[e] = '{' then depth <- depth + 1
                    elif t[e] = '}' then depth <- depth - 1
                    e <- e + 1
                holes.Add(t.Substring(start, e - start).Trim())
                rest.Append(' ') |> ignore
                k <- e + closer.Length
            else
                rest.Append(t[k]) |> ignore
                k <- k + 1
        List.ofSeq holes, rest.ToString()

let private isSqlLiteral (lit: SourceLiteral) = sqlKeyword.IsMatch(snd (holesOf lit))

let private operand = "(?:\u0001\\d+\u0002|[A-Za-z_][\\w.']*(?:\\([^()\\n]*\\))?)"
let private concatChain = Regex($@"{operand}(?:\s*[+^]\s*{operand})+")
let private formatCall = Regex("\\b(?:sprintf|ksprintf|kprintf|failwithf|String\\.Format)\\s*\\(?\\s*\u0001(\\d+)\u0002")
let private appendStart = Regex(@"\b(\w+)\s*\.\s*Append\s*\(")
let private appendArg = Regex(@"\.\s*Append\s*\(\s*([^()\n]*?)\s*\)")

/// Eingesetzte Werte in SQL-Texten einer Datei: (Zeile, Ausdruck, Art). Ein Ausdruck in
/// `allowed` zählt nicht. Formatfunktionen mit SQL-Text sind immer ein Fund.
let findSqlInjections (allowed: Set<string>) (source: string) : (int * string * string) list =
    let code, literalList = lex source
    let literals = Array.ofList literalList
    let lit (m: Match) = literals[int (m.Groups[1].Value)]
    let isLiteralToken (s: string) = placeholder.IsMatch s && placeholder.Match(s).Length = s.Length
    let interpolated =
        [ for l in literalList do
            if l.Dollars > 0 && isSqlLiteral l then
                for h in fst (holesOf l) do
                    if not (allowed.Contains h) then yield l.Line, h, "Interpolation" ]
    let formatted =
        [ for m in formatCall.Matches code do
            if isSqlLiteral (lit m) then yield (lit m).Line, (lit m).Text.Trim(), "Formatfunktion" ]
    let concatenated =
        [ for m in concatChain.Matches code do
            let parts = Regex.Split(m.Value, @"\s*[+^]\s*")
            let hasSql = parts |> Array.exists (fun p -> isLiteralToken p && isSqlLiteral (literals[int (placeholder.Match(p).Groups[1].Value)]))
            if hasSql then
                for p in parts do
                    if not (isLiteralToken p) && not (allowed.Contains p) then
                        yield lineAt code m.Index, p, "Verkettung" ]
    let sqlBuilders =
        [ for m in Regex.Matches(code, "\\b(\\w+)\\s*\\.\\s*Append\\s*\\(\\s*\u0001(\\d+)\u0002") do
            if isSqlLiteral (literals[int (m.Groups[2].Value)]) then yield m.Groups[1].Value ]
        |> Set.ofList
    let appended =
        let lines = code.Split('\n')
        [ for k in 0 .. lines.Length - 1 do
            let start = appendStart.Match(lines[k])
            if start.Success && sqlBuilders.Contains(start.Groups[1].Value) then
                for a in appendArg.Matches(lines[k]) do
                    let arg = a.Groups[1].Value
                    if not (isLiteralToken arg) && not (allowed.Contains arg) then
                        yield k + 1, arg, "StringBuilder.Append" ]
    interpolated @ formatted @ concatenated @ appended |> List.distinct |> List.sortBy (fun (l, _, _) -> l)

/// Dazu `Budgeting/CategoryList.fs`, das seine Tabellen selbst liest und schreibt (budgeting-c4t7k).
let private sqlSources () =
    serverSources "Persistence.fs" @ serverSources "QueryHandlers.fs" @ serverSources "CategoryList.fs"

[<Tests>]
let sqlInterpolationGuardTests =
    testList "Struktur-Wächter: SQL ohne eingesetzte Werte (infrastructure-ky2kh)" [
        testCase "Persistence.fs, QueryHandlers.fs und Budgeting/CategoryList.fs setzen keine Werte in SQL-Texte ein" <| fun () ->
            let sources = sqlSources ()
            Expect.isGreaterThanOrEqual sources.Length 4 "Persistence.fs, Ledger/, Budgeting/ und Ledger/QueryHandlers.fs werden gefunden"
            let found =
                [ for file, source in sources do
                    let allowed = sqlAllowList |> List.filter (fun (f, _, _) -> f = file) |> List.map (fun (_, e, _) -> e) |> Set.ofList
                    for line, expr, kind in findSqlInjections allowed source -> $"{file}:{line} {kind}: {expr}" ]
            Expect.isEmpty found "Werte gehören als @-Parameter in die Abfrage; konstante Bausteine in sqlAllowList mit Begründung"

        testCase "jeder Eintrag der Erlaubnisliste wird noch gebraucht" <| fun () ->
            let sources = sqlSources () |> Map.ofList
            let stale =
                [ for file, expr, _ in sqlAllowList do
                    match sources |> Map.tryFind file with
                    | None -> yield $"{file}: Datei fehlt"
                    | Some source ->
                        if List.isEmpty (findSqlInjections Set.empty source |> List.filter (fun (_, e, _) -> e = expr)) then
                            yield $"{file}: {expr}" ]
            Expect.isEmpty stale "veraltete Einträge aus sqlAllowList entfernen"

        testCase "Gegenbeweis: interpolierter Wert, sprintf, Verkettung und Append werden gemeldet" <| fun () ->
            let source =
                "let a id = conn.Query<R>($\"SELECT * FROM t WHERE id = '{id}'\")\n"
                + "let b name = sprintf \"SELECT * FROM t WHERE name = '%s'\" name\n"
                + "let c v = \"DELETE FROM t WHERE x = \" + v\n"
                + "let d () =\n"
                + "    let sb = StringBuilder(\"SELECT * FROM t\")\n"
                + "    sb.Append(\" WHERE x = \").Append(userInput) |> ignore\n"
                + "let e v = $\"\"\"UPDATE t SET y = {v}\n    WHERE id = @id\"\"\"\n"
            let found = findSqlInjections Set.empty source
            Expect.equal
                found
                [ 1, "id", "Interpolation"
                  2, "SELECT * FROM t WHERE name = '%s'", "Formatfunktion"
                  3, "v", "Verkettung"
                  6, "userInput", "StringBuilder.Append"
                  7, "v", "Interpolation" ]
                "jede Einsetzart wird mit Zeile und Ausdruck gemeldet"

        testCase "Gegenbeweis: Parameter, Text ohne SQL und erlaubte Bausteine bleiben grün" <| fun () ->
            let source =
                "let a () = conn.Query<R>(\"SELECT * FROM t WHERE id = @id\", ps)\n"
                + "let b e = failwith $\"Unbekannter Status: {e}\"\n"
                + "let c (basis: string) = basis + \", Lena gefragt\"\n"
                + "let d () = conn.Query<R>($\"SELECT * FROM t WHERE {whereSql}\", ps)\n"
                + "// let e v = $\"SELECT * FROM t WHERE x = {v}\" im Kommentar\n"
            Expect.isEmpty (findSqlInjections (set [ "whereSql" ]) source) "nur eingesetzte Werte zählen"
            let withoutAllow = findSqlInjections Set.empty source
            Expect.equal withoutAllow [ 4, "whereSql", "Interpolation" ] "ohne Erlaubnis wird auch der Baustein gemeldet"
    ]

// ============================================================================
// Hintergrunddienste: nur Program.fs registriert sie (ADR 0071 Punkt 8)
// ============================================================================

/// Ein Dienst, der in `Api.webApp` oder darunter registriert wird, liefe auch im TestServer und
/// könnte dort die Bank erreichen. Ergebnis: Pfade außerhalb von `Program.fs`, die einen
/// Hintergrunddienst registrieren. Kommentare und String-Literale zählen nicht.
let findHostedServiceRegistrations (sources: (string * string) list) : string list =
    sources
    |> List.filter (fun (path, source) -> path <> "Program.fs" && (fst (lex source)).Contains "AddHostedService")
    |> List.map fst

/// Der Dienst der Bankverbindung bekommt Wiederaufnahme und Takt der laufenden Verbindung. Beide haben
/// denselben Typ, der Compiler sähe eine Vertauschung oder einen leeren Ersatz nicht.
let isBankWorkerWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"AddHostedService[\s\S]*?BankConnectionWorker\(\s*Server\.ComdirectAuthSession\.resumeConnection\s*,\s*Server\.ComdirectAuthSession\.runTick\s*,\s*Server\.BankConnection\.tickPeriod\b")

/// Der Dienst des automatischen Abrufs (banking-import-t4raw) bekommt den Takt mit den Live-Ports und den
/// Minutentakt. Ein leerer Takt oder ein anderer Abstand kompilierten.
let isAutoFetchWorkerWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"AddHostedService[\s\S]*?AutoFetchWorker\(\s*Server\.Api\.runAutoFetch\s*,\s*Server\.AutoFetchWorker\.tickPeriod\s*\)")

/// Der Dienst für die Nachrichten (ledger-fkbqw) bekommt den Takt mit den Live-Ports und den Minutentakt.
let isNotificationWorkerWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"AddHostedService[\s\S]*?NotificationWorker\(\s*Server\.NotificationWorker\.runTick\s+berlinZone\s*,\s*Server\.NotificationWorker\.tickPeriod\s*\)")

/// Die Live-Ports des Versands: die Uhr, der echte Lesezugriff, das Eintragen und der echte Client. Ein Test darf sie nicht
/// aufrufen (`NetworkCallGuardTests.fs`), ein leerer Ersatz kompilierte. `runTick` gibt ihnen die Adresse aus der Umgebung
/// und das Gedächtnis, das auch die Einstellungen lesen.
let isNotificationTickWired (worker: string) : bool =
    let code = fst (lex worker)
    [ @"\blivePorts\s*:\s*ReportPorts\s*=\s*\{\s*UtcNow\s*=\s*fun\s*\(\)\s*->\s*DateTime\.UtcNow\s+LoadPending\s*=\s*Notifications\.loadPendingWith\s+Persistence\.getConnection\s+StillCurrent\s*=\s*Notifications\.isCurrentWith\s+Persistence\.getConnection\s+MarkNotified\s*=\s*Notifications\.markNotifiedWith\s+Persistence\.getConnection\s+LoadPendingLoss\s*=\s*Notifications\.loadPendingLossWith\s+Persistence\.getConnection\s+LossStillCurrent\s*=\s*Notifications\.isLossCurrentWith\s+Persistence\.getConnection\s+MarkLossNotified\s*=\s*Notifications\.markLossNotifiedWith\s+Persistence\.getConnection\s+RemoveDevice\s*=\s*Notifications\.removeDeviceWith\s+Persistence\.getConnection\s+Send\s*=\s*Notifications\.liveSend\s+Log\s*=\s*eprintfn\s+\x01\d+\x02\s*\}"
      @"\brunTick\s*\(zone:\s*TimeZoneInfo\)\s*\(\)\s*:\s*Async<unit>\s*=\s*reportAllWith\s+\(Notifications\.livePublicUrl\s*\(\)\)\s+zone\s+Notifications\.liveMemory\s+livePorts\b" ]
    |> List.forall (fun pattern -> Regex.IsMatch(code, pattern))

/// Der echte Versand in `Notifications.fs` (ADR 0124): Der Client folgt keiner Umleitung, sonst ginge die Anfrage an eine
/// Adresse, die `validateDeviceSubscription` nie geprüft hat. Die Schlüssel kommen aus der Datenbank der Anwendung. Kein Test
/// darf den echten Client benutzen, deshalb hier.
let isLiveSendWired (notifications: string) : bool =
    let code = fst (lex notifications)
    [ @"\bliveHttp\s*=\s*lazy\s*\(httpClientOn\s*\(new SocketsHttpHandler\s*\(AllowAutoRedirect\s*=\s*false\)\)\)"
      @"\bliveSend\s*\(notice:\s*PushNotice\)\s*:\s*Async<SendResult>\s*=\s*async\s*\{\s*match!\s*loadKeysWith\s+Persistence\.getConnection\s+\(eprintfn\s+\x01\d+\x02\)\s+with\s*\|\s*Ok\s+keys\s*->\s*return!\s*sendWith\s+liveHttp\.Value\s+keys\s+notice\b" ]
    |> List.forall (fun pattern -> Regex.IsMatch(code, pattern))

/// Der Server liefert die App mit `StaticFiles.optionsFor` aus, das Service Worker und Zusatzdatei nie veralten lässt.
let isStaticFilesWired (program: string) : bool =
    Regex.IsMatch(fst (lex program), @"\bUseStaticFiles\s*\(\s*Server\.StaticFiles\.optionsFor\s+fileProvider\s*\)")

/// Die Einstellungen lesen dasselbe Gedächtnis wie der Takt: Mit einem eigenen zeigten sie nie eine Ablehnung, und eine
/// Testnachricht höbe sie nicht auf.
let isNotificationsApiWired (api: string) : bool =
    Regex.IsMatch(
        fst (lex api),
        @"\bnotificationsApi\s*\(user:\s*RequestUser\)\s*:\s*NotificationsApi\s*=\s*notificationsApiWith\s+Persistence\.getConnection\s+\(eprintfn\s+\x01\d+\x02\)\s+Notifications\.liveMemory\s+Notifications\.liveSend\s+\(Notifications\.livePublicUrl\s*\(\)\)\s+\(fun\s*\(\)\s*->\s*DateTime\.UtcNow\)\s+user\b")

/// `Program.fs` legt die Tabellen der Nachrichten nach der Datenbank und vor `app.Run` an. Die Tests legen sie selbst an.
let isNotificationsSchemaWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"Persistence\.initializeDatabase\s*\(\s*\)[\s\S]*?Server\.Notifications\.initializeNotificationsSchema\s*\(\s*\)[\s\S]*?app\.Run\s*\(")

/// `livePorts` trägt die Netzports, Tests dürfen ihn nicht anfassen (`NetworkCallGuardTests.fs`). Das
/// Verhalten von Speicher und Schlüsseln prüfen die Tests direkt, hier bleibt nur der Anschluss.
let isLivePortsStorageWired (session: string) : bool =
    Regex.IsMatch(
        fst (lex session),
        @"let livePorts\b[\s\S]*?\bRefresh = refreshTokensLive\b[\s\S]*?\bFetchTransactions = getTransactions\b[\s\S]*?\bFetchFirstTransactionsPage = getFirstTransactionsPage\b[\s\S]*?\bFetchBalances = getAccountBalances\b[\s\S]*?\bReportLoss = BankConnectionLoss\.live\.Lost\b[\s\S]*?\bResolveLoss = BankConnectionLoss\.live\.Resolved\b[\s\S]*?\bStore = liveConnectionStore\b[\s\S]*?\bLoadKeys = loadLiveApiKeys\b")

/// Die Live-Abrufe warten vor einer Wiederholung nach 429 wirklich (banking-import-xmn6m). Kein Test darf sie ausführen,
/// sie bauen einen echten Client. Das Wiederholen selbst ist über die `*With`-Funktionen mit eingespeistem Warten
/// getestet (`ComdirectHttpTests`), hier bleibt der Anschluss. Ein Warten ohne Warten kompilierte.
let isComdirectRateLimitWaitLive (client: string) : bool =
    let code = fst (lex client)
    [ "getTransactions", @"getTransactionsWith\s+Async\.Sleep\s+client\s+requestInfo\s+tokens\s+accountId\s+days\s+today"
      "getAccountBalances", @"getAccountBalancesWith\s+Async\.Sleep\s+client\s+requestInfo\s+tokens" ]
    |> List.forall (fun (name, call) ->
        Regex.IsMatch(
            code,
            $@"^let {name}\b[^=\n]*=\s*async\s*\{{\s*use client = createHttpClient\(\)\s*return!\s*{call}\s*\}}",
            RegexOptions.Multiline))

/// `name` ist auf Modulebene gebunden und besteht aus genau dem Ausdruck `body`, ohne Zusatz davor oder dahinter.
let private isBoundExactlyTo (name: string) (body: string) (source: string) : bool =
    Regex.IsMatch(
        fst (lex source),
        $@"^let {name}\b[^=\n]*=\s*{body}[ \t]*(?:\n(?=[ \t]*\n|\S)|\n?\z)",
        RegexOptions.Multiline)

/// Der Live-Decoder der Umsatzseiten schreibt seine Logzeilen ins Server-Log (banking-import-w70sb). Getestet ist
/// `transactionsDecoderWith` mit eingespeistem Log (`ComdirectHttpTests`); der Live-Abruf baut einen echten Client und
/// läuft in keinem Test. Ein `ignore` statt des Logs kompilierte, hier bleibt der Anschluss.
let isComdirectDecoderLogLive (client: string) : bool =
    isBoundExactlyTo "private transactionsDecoder" @"transactionsDecoderWith\s+\(eprintfn\s+\u0001\d+\u0002\)" client

/// Der Gate-Lauf hat keinen `BUDGETBUDDY_ENCRYPTION_KEY`, und Tests dürfen die Prozessumgebung nicht
/// umstellen. Ein Verhaltenstest sieht deshalb nur eine Richtung, ein Speicher ohne echte Umgebung
/// bliebe grün. `connectionStoreFor` ist mit eingespeister Umgebung in beiden Richtungen getestet, hier
/// bleibt nur der Anschluss an die echte Umgebung.
let isLiveStoreOnRealEnvironment (store: string) : bool =
    isBoundExactlyTo
        "liveConnectionStore"
        @"connectionStoreFor\s+System\.Environment\.GetEnvironmentVariable\s+connectionSettingKey"
        store

/// Die Wiederaufnahme des laufenden Servers kann kein Test ausführen, sie läuft über `livePorts`.
let isResumeOnLivePorts (session: string) : bool =
    isBoundExactlyTo "resumeConnection" @"resumeConnectionWith\s+livePorts\s+now" session

/// Takt, Trennen, TAN-Bestätigung und Verwerfen laufen im Server über `livePorts`, kein Test darf sie
/// ausführen (`NetworkCallGuardTests.fs`). Getestet sind die `*With`-Funktionen, hier bleibt der Anschluss.
let isSessionBoundToLivePorts (session: string) : bool =
    [ "runTick", @"tick\s+livePorts\s+now"
      "disconnect", @"disconnectWith\s+livePorts"
      "connectionStatus", @"connectionStatusWith\s+livePorts"
      "confirmTan", @"confirmChallengeWith\s+livePorts"
      "discardPendingChallenge", @"discardPendingChallengeWith\s+livePorts" ]
    |> List.forall (fun (name, body) -> isBoundExactlyTo name body session)

/// Die Lese-Quellen des Reports „Einnahmen und Ausgaben“ (budgeting-t5ke3) in `liveIncomeExpensePort`. Das Rechnen und
/// das Lesen mit echtem Kassenbuch sind über `incomeExpenseReportWith` mit eigenem Port getestet
/// (`IncomeExpenseReportTests`), hier bleibt der Anschluss: Kategorienliste und Reihenfolge aus der Datenbank der
/// Anwendung, Aktivität, Einnahmen je Payee, Unkategorisiertes und die erste Buchung (budgeting-jjy6p) aus den Abfragen des
/// Kassenbuchs. Ein leerer Port oder
/// vertauschte Quellen kompilierten.
let isIncomeExpensePortWired (queryHandlers: string) : bool =
    isBoundExactlyTo
        "liveIncomeExpensePort"
        (@"\{\s*LoadCategoryList\s*=\s*fun\s*\(\)\s*->\s*CategoryList\.loadWith\s+global\.Persistence\.getConnection"
         + @"\s+LoadCategoryLayout\s*=\s*Budgeting\.Persistence\.loadCategoryLayout"
         + @"\s+MonthlyActivity\s*=\s*Ledger\.QueryHandlers\.getMonthlyActivityByCategory"
         + @"\s+PayeeShares\s*=\s*Ledger\.QueryHandlers\.getPayeeSharesByMonth"
         + @"\s+UncategorizedByMonth\s*=\s*Ledger\.QueryHandlers\.getUncategorizedByMonth"
         + @"\s+FirstEntryDate\s*=\s*Ledger\.Persistence\.loadFirstEntryDate\s*\}")
        queryHandlers

/// Die Lese-Quellen des Reports „Ausgabenentwicklung“ (budgeting-cjv3s) in `liveSpendingTrendPort`. Rechnen und Lesen sind
/// über `spendingTrendReportWith` mit eigenem Port getestet (`SpendingTrendReportTests`), hier bleibt der Anschluss.
let isSpendingTrendPortWired (queryHandlers: string) : bool =
    isBoundExactlyTo
        "liveSpendingTrendPort"
        (@"\{\s*LoadCategoryList\s*=\s*fun\s*\(\)\s*->\s*CategoryList\.loadWith\s+global\.Persistence\.getConnection"
         + @"\s+EntryShares\s*=\s*Ledger\.QueryHandlers\.getEntrySharesByCategory"
         + @"\s+UncategorizedByMonth\s*=\s*Ledger\.QueryHandlers\.getUncategorizedByMonth"
         + @"\s+FirstEntryDate\s*=\s*Ledger\.Persistence\.loadFirstEntryDate\s*\}")
        queryHandlers

/// Die Endpoints sind Record-Felder in `Api.fs` und reichen Funktionswerte gleichen Typs durch. Ein
/// leerer Ersatz kompilierte, und der laufende Server ließe etwa bei geänderten Zugangsdaten den
/// gespeicherten Wert liegen. Jeder Eintrag ist die ganze Verdrahtung eines Felds.
let private apiWirings =
    [ // Treffer der Regeln (categorization-a008q): der Berliner Tag ist an `ruleHitsOf` geprüft, hier bleibt die Zone des Servers.
      @"\bgetRuleHits\s*=\s*fun\s*\(\)\s*->\s*RuleQueries\.getRuleHits\s+liveBerlinZone\.Value\b"
      @"\bgetSettings\s*=\s*fun\s*\(\)\s*->\s*readSettingsForClient\s+Persistence\.Settings\.getSetting\b"
      @"\bsaveComdirectCredentials\s*=\s*saveComdirectCredentialsWith\s+Persistence\.Settings\.getSetting\s+Persistence\.Settings\.setSetting\s+ComdirectAuthSession\.disconnect\b"
      // Speicherfehler der Einstellungen (ledger-nt03p): die `*With`-Wege sind mit werfendem Port getestet
      // (`SettingsSaveFailureTests`), hier bleibt der Anschluss an die echten Einstellungen.
      @"\bsetDefaultAccount\s*=\s*setDefaultAccountWith\s+Persistence\.Settings\.setSetting\s*(?:\n\s*\n|\z)"
      @"\bsetQuickAddAccount\s*=\s*setQuickAddAccountWith\s+Persistence\.Settings\.setSetting\s*\n\s*\}"
      @"\btestComdirectConnection\s*=\s*fun\s*\(\)\s*->\s*testComdirectConnectionWith\s+Persistence\.Settings\.getSetting\s+ComdirectAuthSession\.livePorts\b"
      // „Ich habe bestätigt“ (banking-import-fw53m): die Zuordnung der Fehler ist mit Fake-Port getestet
      // (`confirmComdirectTanTests`), hier bleibt der Anschluss an die echte Anmeldung.
      @"\bconfirmComdirectTan\s*=\s*fun\s*\(\)\s*->\s*confirmComdirectTanWith\s+ComdirectAuthSession\.confirmTan\s*(?:\n\s*\n|\n\s*\w+\s*=|\z)"
      @"\bBank\s*=\s*BankPort\.comdirectBankPort\s+ComdirectAuthSession\.livePorts\b"
      @"\bstartSync\s*=\s*fun\s*\(\)\s*->\s*BankImport\.startSyncWith\s+liveImportPorts\b"
      @"\bconfirmTan\s*=\s*BankImport\.confirmTanWith\s+liveImportPorts\b"
      @"\bcancelSync\s*=\s*cancelSyncWith\s+SyncSessionManager\.validateSession\s+ComdirectAuthSession\.discardPendingChallenge\s+\(fun\s*\(\)\s*->\s*BankImport\.cancelRunWith\s+liveImportPorts\)"
      // Abbruch beendet den Eintrag in der Historie (Review-Fund zu banking-import-t7adz): `cancelRunWith` ist mit
      // Fake-Ports getestet (`FetchRunTests`), hier bleibt, dass er die Sitzung des Servers aus dem Speicher nimmt.
      @"\bClear\s*=\s*SyncSessionManager\.clearSession\b"
      @"\bgetBankConnectionStatus\s*=\s*fun\s*\(\)\s*->\s*async\.Return\s+\(ComdirectAuthSession\.connectionStatus\s+\(\)\)"
      @"\bdisconnectBank\s*=\s*fun\s*\(\)\s*->\s*BankImport\.disconnectBankWith\s+liveImportPorts\s+ComdirectAuthSession\.disconnect\b"
      // Der Berliner Kalendertag (infrastructure-p747v): ein Prozess-Tag oder ein fester Tag kompilierte
      // an jeder dieser Stellen, und der Testlauf steht selbst auf Europe/Berlin.
      @"\bliveBerlinDay\s*\(\)\s*:\s*DateTime\s*=\s*Ledger\.Bot\.Domain\.berlinDayOf\s+liveBerlinZone\.Value\s+DateTime\.UtcNow\s*(?:\n\s*\n|\z)"
      @"\bToday\s*=\s*liveBerlinDay\b"
      // Abruf mit Buchen (banking-import-d0fey, ADR 0093): `fetchAndBook`, `startSyncWith` und `confirmTanWith` sind
      // mit einem Fake-Port für die Bank und dem In-Memory-Kassenbuch getestet, die Ports des Servers erreichen
      // Comdirect nur im laufenden Dienst.
      // Comdirect bindet das YNAB-Konto unter `Ledger.QueryHandlers.importAccountSettingKey`. Dass `Resolve` das Konto
      // unter dem Schlüssel des Ziels liest, prüft das Verhalten (`adapterTests` in LedgerCashBookingTests). Seit
      // banking-import-rw1j5 (ADR 0110 Punkt 3) liest der Abruf die Kandidaten der Duplikatprüfung aus dem Kassenbuch;
      // dass dieser Port das Kassenbuch liest, prüft `DuplicateCandidateTests` am Verhalten.
      @"\bDuplicateCandidates\s*=\s*Ledger\.Persistence\.loadDuplicateCandidates\b"
      @"\bComplete\s*=\s*SyncSessionManager\.completeSession\b"
      @"\bTarget\s*=\s*liveImportTargetWith\s+Persistence\.Settings\.getSetting\s+Ledger\.QueryHandlers\.importAccountSettingKey\b"
      @"\bBookImports\s*=\s*Ledger\.CommandHandlers\.pushBankImports\b"
      // Bankstand (banking-import-xg30v, ADR 0114): `fetchAndBook` ist mit Fake-Port und In-Memory-Kassenbuch getestet,
      // hier bleibt, dass der Abruf des Servers den Saldo per BankstandBeobachten ablegt.
      @"\bBankBalance\s*=\s*\{\s*Record\s*=\s*Ledger\.CommandHandlers\.recordBankBalance\s*;"
      // Budget-Seite (budgeting-c5w2n, budgeting-tehy1): Die `*With`-Wege sind auf eigener Datenbank getestet, hier
      // bleibt der Anschluss der laufenden App: Befehle über `destinationFor`, die echte Uhr, der Berliner Kalender.
      @"\bbudgetApi\s*\(user:\s*RequestUser\)\s*\(berlinZone:[^)]*\)\s*:\s*BudgetApi\s*=\s*budgetApiWith\s+user\s+destinationFor\s+\(fun\s*\(\)\s*->\s*DateTime\.UtcNow\)\s+berlinZone\s*(?:\n\s*\n|\z)"
      @"\bRemoting\.fromContext\s+\(fun\s+ctx\s*->\s*budgetApi\s+\(requestUser\s+ctx\)\s+berlinZone\)"
      @"\bliveLedgerInputPort\s*:\s*Server\.Budgeting\.QueryHandlers\.LedgerInputPort\s*=\s*\{\s*KnownCategories\s*=\s*fun\s*\(\)\s*->\s*async\s*\{\s*let!\s+names\s*=\s*Ledger\.Persistence\.loadCategoryNames\s*\(\)\s+in\s+return\s+names\s*\|>\s*Map\.keys\s*\|>\s*List\.ofSeq\s*\}\s+MonthlyActivity\s*=\s*Ledger\.QueryHandlers\.getMonthlyActivityByCategory\s+UncategorizedByMonth\s*=\s*Ledger\.QueryHandlers\.getUncategorizedByMonth\s+UncategorizedCountByMonth\s*=\s*Ledger\.QueryHandlers\.getUncategorizedCountByMonth\s+InflowFromOutsideByMonth\s*=\s*Ledger\.QueryHandlers\.getInflowFromOutsideByMonth\s+FirstEntryDate\s*=\s*Ledger\.Persistence\.loadFirstEntryDate\s*\}"
      // BBs Kette der Seite und der Befehle aus derselben Quelle (budgeting-q2h9k, budgeting-mz7gg): `runningChainPortWith`,
      // `bbChainSourceWith` und `destinationWith` sind per Verhalten getestet (BudgetWithoutYnabTests), hier bleibt der
      // Anschluss an die Kette der Anwendung und an die Datenbank der Anwendung.
      @"\bliveRunningChainPort\s*:\s*Server\.Budgeting\.QueryHandlers\.RunningChainPort\s*=\s*Server\.Budgeting\.QueryHandlers\.runningChainPortWith\s+Persistence\.getConnection\s+liveLedgerInputPort\s*(?:\n\s*\n|\z)"
      @"\bdestinationWith\s+liveRunningChainPort\s+Persistence\.getConnection\s+today\s*(?:\n\s*\n|\z)"
      // Ladezeit im Server-Log (budgeting-j0n8b): Lesen und Targets prüfen bauen die Kette dieser Anfrage gemessen aus
      // `timedBbChainSource` mit eigenem Timer. Dass jedes Feld genau eine Zeile schreibt, prüft
      // `BudgetReadTimingTests` am Verhalten; hier bleibt der Anschluss an Datenbank und Kassenbuch der Anwendung.
      @"\blet\s+day\s*=\s*today\s*\(\)\s+let\s+timer\s*=\s*newTimer\s*\(\)"
      @"\bbudgetMonthFor\s+monthKeyText\s+\(timedBbChainSource\s+timer\s+day\)"
      @"\btimedBbChainSource\s*\(timer:\s*Server\.Budgeting\.ReadTiming\.ReadTimer\)\s*\(today:\s*DateOnly\)\s*:\s*Server\.Budgeting\.QueryHandlers\.RunningChainSource\s*=\s*bbChainSourceWith\s+\(Server\.Budgeting\.QueryHandlers\.runningChainPortTimedWith\s+timer\s+Persistence\.getConnection\s+\(Server\.Budgeting\.QueryHandlers\.timedLedgerInput\s+timer\s+liveLedgerInputPort\)\)\s+today\s*(?:\n\s*\n|\z)"
      @"\bbbTargetCheckPort\s+\(timedBbChainSource\s+timer\s+day\)\)\s+day\)"
      // Buchung erfassen (ledger-at63w): `addLedgerBookingWith` und die Abfragen sind mit Fake-Ports getestet, hier bleibt
      // der Anschluss an die echten Einstellungen und die echte Id.
      @"\baddLedgerBooking\s*=\s*fun\s+request\s*->\s*decideNow\s+user\s+\(fun\s+by\s*->\s*addLedgerBookingWith\s+liveLedgerBookingPorts\s+\(liveBerlinDay\s*\(\)\)\s+by\s+request\)"
      @"\bliveLedgerBookingPorts\s*:\s*LedgerBookingPorts\s*=\s*\{\s*Setting\s*=\s*Persistence\.Settings\.getSetting\s+NewEntryId\s*=\s*Ledger\.Events\.newEntryId\s*\}"
      @"\bgetLedgerBookingDefaultsWith\s+Persistence\.Settings\.getSetting\s+liveBerlinZone\.Value\s+DateTime\.UtcNow\b"
      @"\bgetBookingCategoryForPayeeWith\s+Ledger\.Persistence\.loadLastPayeeCategory\s+RuleQueries\.loadRuleSet\s+payee\b"
      // Kategorien verwalten (budgeting-pscgb, budgeting-w6s2a, budgeting-tehy1): `categoryApiWith` und die Befehle sind
      // auf eigener Datenbank getestet (CategoryAdminTests). Hier bleibt die Seite der laufenden App auf der Datenbank der
      // Anwendung, mit dem Kassenbuch für BBs Verfügbar beim Deaktivieren, Guids von BB, der echten Uhr und dem Berliner
      // Kalender.
      @"\bcategoryApi\s*\(user:\s*RequestUser\)\s*\(berlinZone:[^)]*\)\s*:\s*CategoryApi\s*=\s*categoryApiWith\s+user\s+Persistence\.getConnection\s+Server\.Budgeting\.CommandHandlers\.liveLedgerActivityPort\s+Guid\.NewGuid\s+\(fun\s*\(\)\s*->\s*DateTime\.UtcNow\)\s+berlinZone\s*(?:\n\s*\n|\z)"
      @"\bRemoting\.fromContext\s+\(fun\s+ctx\s*->\s*categoryApi\s+\(requestUser\s+ctx\)\s+berlinZone\)"
      // Kategorie-Picker aus BBs Kategorienliste (budgeting-h5n8x): `categoryPickerWith` ist auf eigener Datenbank mit
      // Fake-Kassenbuch getestet (CategoryPickerListTests), hier bleibt der Anschluss an die Datenbank der Anwendung, das
      // Kassenbuch (für die Kette und die Aktivität, budgeting-mz7gg), die Uhr und den Berliner Kalender.
      @"\bgetCategories\s*=\s*fun\s*\(\)\s*->\s*categoryPickerWith\s+Persistence\.getConnection\s+liveLedgerInputPort\s+Server\.Budgeting\.CommandHandlers\.liveLedgerActivityPort\s+DateTime\.UtcNow\s+liveBerlinZone\.Value\s*(?:\n\s*\n|\z)"
      // Automatisch abrufen (banking-import-t4raw): `runAutoFetchWith` ist mit Fake-Ports für Bank und YNAB und dem
      // In-Memory-Kassenbuch getestet, `latestFinishedStartedAt` auf der In-Memory-SQLite, `saveSyncSettingsWith` mit
      // einem Fake-Speicher. Die Ports des Servers erreichen Comdirect und YNAB nur im laufenden Dienst.
      @"\bsaveSyncSettings\s*=\s*saveSyncSettingsWith\s+Persistence\.Settings\.setSetting\b"
      @"\bliveAutoFetchPorts\s*:\s*BankImport\.AutoFetchPorts\s*=\s*\{\s*Import\s*=\s*liveImportPorts\s+LoadSchedule\s*=\s*fun\s*\(\)\s*->\s*async\s*\{\s*let!\s+settings\s*=\s*loadAppSettings\s*\(\)\s*return\s*\{\s*Enabled\s*=\s*settings\.Sync\.AutoFetchEnabled\s*;\s*IntervalMinutes\s*=\s*settings\.Sync\.AutoFetchIntervalMinutes\s*\}\s*\}\s*LatestFetch\s*=\s*Persistence\.SyncSessions\.latestFinishedStartedAt\s+Log\s*=\s*eprintfn\s+\x01\d+\x02\s*\}"
      @"\brunAutoFetch\s*\(\)\s*:\s*Async<unit>\s*=\s*BankImport\.runAutoFetchWith\s+liveAutoFetchPorts\s*\|>\s*Async\.Ignore\s*(?:\n\s*\n|\z)" ]

/// Die Muster aus `apiWirings`, die im Quelltext fehlen.
let findMissingApiWirings (api: string) : string list =
    let code = fst (lex api)
    apiWirings |> List.filter (fun pattern -> not (Regex.IsMatch(code, pattern)))

[<Tests>]
let hostedServiceGuardTests =
    testList "Struktur-Wächter: Hintergrunddienste nur in Program.fs (banking-import-tshq9)" [
        testCase "kein Server-Modul außer Program.fs registriert einen Hintergrunddienst" <| fun () ->
            Expect.isEmpty (findHostedServiceRegistrations (serverSources "*.fs")) "Registrierung nur in Program.fs"

        testCase "Program.fs registriert den Dienst mit Wiederaufnahme und Takt" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isBankWorkerWired program) "sonst nimmt niemand die Verbindung wieder auf und erneuert die Tokens"

        testCase "Program.fs registriert keinen Dienst des Budgets mehr (Übernahme und YNAB-Referenz, budgeting-tehy1)" <| fun () ->
            let program = File.ReadAllText(Path.Combine(serverDir, "Program.fs"))
            let code = fst (lex program)
            Expect.isFalse (code.Contains "TakeoverWorker") "keine Übernahme im Hintergrund"
            Expect.isFalse (code.Contains "ReferenceWorker") "keine YNAB-Referenz"
            Expect.isFalse (File.Exists(Path.Combine(serverDir, "Budgeting", "TakeoverWorker.fs"))) "TakeoverWorker.fs gelöscht"
            Expect.isFalse (File.Exists(Path.Combine(serverDir, "Budgeting", "ReferenceWorker.fs"))) "ReferenceWorker.fs gelöscht"

        testCase "Program.fs registriert den automatischen Abruf mit dem Takt des Servers und dem Minutentakt" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isAutoFetchWorkerWired program) "sonst ruft niemand automatisch ab"

        testCase "Gegenbeweis: ein falsch verdrahteter automatischer Abruf wird erkannt" <| fun () ->
            let registered (tick: string) (period: string) =
                $"builder.Services.AddHostedService(fun _ ->\n    new Server.AutoFetchWorker.AutoFetchWorker({tick}, {period}))"
            let tick = "Server.Api.runAutoFetch"
            let period = "Server.AutoFetchWorker.tickPeriod"
            Expect.isTrue (isAutoFetchWorkerWired (registered tick period)) "richtig verdrahtet"
            Expect.isFalse (isAutoFetchWorkerWired (registered "(fun () -> async.Return ())" period)) "leerer Takt"
            Expect.isFalse (isAutoFetchWorkerWired (registered tick "System.TimeSpan.FromDays 365.0")) "anderer Abstand"
            Expect.isFalse (isAutoFetchWorkerWired $"// {registered tick period}") "nur im Kommentar"

        testCase "Program.fs registriert die Nachrichten mit dem Takt des Servers und dem Minutentakt" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isNotificationWorkerWired program) "sonst meldet niemand eine Frage"

        testCase "Gegenbeweis: falsch verdrahtete Nachrichten werden erkannt" <| fun () ->
            let registered (tick: string) (period: string) =
                $"builder.Services.AddHostedService(fun _ ->\n    new Server.NotificationWorker.NotificationWorker({tick}, {period}))"
            let tick = "Server.NotificationWorker.runTick berlinZone"
            let period = "Server.NotificationWorker.tickPeriod"
            Expect.isTrue (isNotificationWorkerWired (registered tick period)) "richtig verdrahtet"
            Expect.isFalse (isNotificationWorkerWired (registered "(fun () -> async.Return ())" period)) "leerer Takt"
            Expect.isFalse (isNotificationWorkerWired (registered tick "System.TimeSpan.FromDays 365.0")) "anderer Abstand"
            Expect.isFalse (isNotificationWorkerWired $"// {registered tick period}") "nur im Kommentar"

        testCase "der Takt der Nachrichten liest, trägt ein und sendet mit den echten Ports" <| fun () ->
            let worker = serverSources "NotificationWorker.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isNotificationTickWired worker) "sonst geht keine Nachricht raus oder jede mehrmals"
            for real, fake in
                [ "Notifications.liveSend", "(fun _ -> async.Return Notifications.Delivered)"
                  "Notifications.isCurrentWith Persistence.getConnection", "(fun _ -> async.Return true)"
                  "Notifications.markNotifiedWith Persistence.getConnection", "(fun _ _ -> async.Return ())"
                  "Notifications.loadPendingLossWith Persistence.getConnection", "(fun () -> async.Return None)"
                  "Notifications.isLossCurrentWith Persistence.getConnection", "(fun _ _ -> async.Return true)"
                  "Notifications.markLossNotifiedWith Persistence.getConnection", "(fun _ _ -> async.Return ())"
                  "Notifications.removeDeviceWith Persistence.getConnection", "(fun _ -> async.Return ())"
                  "Notifications.liveMemory", "(Notifications.DeliveryMemory())"
                  "Notifications.livePublicUrl ()", "Some fest" ] do
                let changed = worker.Replace(real, fake)
                Expect.notEqual changed worker $"{real} steht im Quelltext"
                Expect.isFalse (isNotificationTickWired changed) $"Gegenbeweis: {fake} statt {real}"

        testCase "der echte Versand folgt keiner Umleitung und nimmt die gespeicherten Schlüssel" <| fun () ->
            let notifications = serverSources "Notifications.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isLiveSendWired notifications) "sonst geht eine Anfrage an einen ungeprüften Host"
            for real, broken in
                [ "AllowAutoRedirect = false", "AllowAutoRedirect = true"
                  "loadKeysWith Persistence.getConnection (eprintfn", "loadKeysWith otherDatabase (eprintfn"
                  "sendWith liveHttp.Value keys notice", "sendWith otherClient keys notice" ] do
                let changed = notifications.Replace(real, broken)
                Expect.notEqual changed notifications $"{real} steht im Quelltext"
                Expect.isFalse (isLiveSendWired changed) $"Gegenbeweis: {broken}"

        testCase "Program.fs liefert die App mit den Regeln für den Service Worker aus" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isStaticFilesWired program) "sonst läuft nach einem Deploy eine alte Zusatzdatei"
            let changed = program.Replace("Server.StaticFiles.optionsFor fileProvider", "StaticFileOptions(FileProvider = fileProvider)")
            Expect.notEqual changed program "der Aufruf steht im Quelltext"
            Expect.isFalse (isStaticFilesWired changed) "Gegenbeweis"

        testCase "die Einstellungen der Nachrichten teilen Gedächtnis und Versand mit dem Takt" <| fun () ->
            let api = serverSources "Api.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isNotificationsApiWired api) "sonst zeigen die Einstellungen keine Ablehnung"
            for real, fake in
                [ "Notifications.liveMemory", "(Notifications.DeliveryMemory())"
                  "Notifications.liveSend", "(fun _ -> async.Return Notifications.Delivered)" ] do
                let changed = api.Replace(real, fake)
                Expect.notEqual changed api $"{real} steht im Quelltext"
                Expect.isFalse (isNotificationsApiWired changed) $"Gegenbeweis: {fake} statt {real}"

        testCase "Program.fs legt die Tabellen der Nachrichten an" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isNotificationsSchemaWired program) "sonst fehlen sie in der Produktion"
            let call = "Server.Notifications.initializeNotificationsSchema()"
            for changed in [ program.Replace(call, ""); program.Replace(call, "// " + call) ] do
                Expect.notEqual changed program "der Aufruf steht im Quelltext"
                Expect.isFalse (isNotificationsSchemaWired changed) "Gegenbeweis: fehlt oder steht im Kommentar"

        testCase "die Ports des Servers nutzen den echten Speicher und die echten Schlüssel" <| fun () ->
            let session = serverSources "ComdirectAuthSession.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isLivePortsStorageWired session) "sonst wird nichts gespeichert oder jeder Wert beim Start gelöscht"
            // banking-import-r9tfx: ohne sie erfährt Roman nie von einem Verlust oder auch nach der neuen Verbindung noch davon.
            for real, fake in [ "BankConnectionLoss.live.Lost", "ignore"; "BankConnectionLoss.live.Resolved", "ignore" ] do
                let changed = session.Replace(real, fake)
                Expect.notEqual changed session $"{real} steht im Quelltext"
                Expect.isFalse (isLivePortsStorageWired changed) $"Gegenbeweis: {fake} statt {real}"

        testCase "die Live-Abrufe von Umsätzen und Saldo warten vor einer Wiederholung nach 429 wirklich" <| fun () ->
            let client = serverSources "ComdirectClient.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isComdirectRateLimitWaitLive client) "sonst wiederholt der Abruf ohne Pause und trifft das Ratenlimit erneut"

        testCase "Gegenbeweis: ein Live-Abruf ohne echtes Warten wird gemeldet" <| fun () ->
            // Der Name steht ohne Klammer im Literal, sonst hielte der Netz-Wächter die Probe für einen Netzaufruf.
            let create = "createHttpClient"
            let live (transactionsWait: string) (balancesWait: string) =
                $"let getTransactions (requestInfo: RequestInfo) (tokens: Tokens) (accountId: string) (days: int) (today: DateTime) : Async<ComdirectResult<BankTransaction list>> =\n    async {{\n        use client = {create}()\n        return! getTransactionsWith {transactionsWait} client requestInfo tokens accountId days today\n    }}\n\nlet getAccountBalances (requestInfo: RequestInfo) (tokens: Tokens) : Async<ComdirectResult<ComdirectAccountBalance list>> =\n    async {{\n        use client = {create}()\n        return! getAccountBalancesWith {balancesWait} client requestInfo tokens\n    }}\n"
            let noWait = "(fun _ -> async.Return ())"
            Expect.isTrue (isComdirectRateLimitWaitLive (live "Async.Sleep" "Async.Sleep")) "richtig"
            Expect.isFalse (isComdirectRateLimitWaitLive (live noWait "Async.Sleep")) "Umsätze ohne Warten"
            Expect.isFalse (isComdirectRateLimitWaitLive (live "Async.Sleep" noWait)) "Saldo ohne Warten"
            let real = live "Async.Sleep" "Async.Sleep"
            Expect.isFalse (isComdirectRateLimitWaitLive $"// {real}") "nur im Kommentar"

        testCase "der Live-Decoder der Umsatzseiten schreibt ins Server-Log" <| fun () ->
            let client = serverSources "ComdirectClient.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isComdirectDecoderLogLive client) "sonst gehen die Warnungen des Decoders verloren"

        testCase "Gegenbeweis: ein Live-Decoder ohne Server-Log wird gemeldet" <| fun () ->
            let live (log: string) =
                $"let private transactionsDecoder: Decoder<BankTransaction list> =\n    transactionsDecoderWith {log}\n\nlet next = 1\n"
            let real = live "(eprintfn \"Comdirect: %s\")"
            Expect.isTrue (isComdirectDecoderLogLive real) "richtig"
            Expect.isFalse (isComdirectDecoderLogLive (live "ignore")) "ignore statt Log"
            Expect.isFalse (isComdirectDecoderLogLive (live "(fun _ -> ())")) "leeres Log"
            Expect.isFalse (isComdirectDecoderLogLive (live "(printfn \"Comdirect: %s\")")) "Standardausgabe statt Server-Log"
            Expect.isFalse (isComdirectDecoderLogLive $"// {real}") "nur im Kommentar"

        testCase "der Speicher des Servers hängt an der echten Umgebung" <| fun () ->
            let store = serverSources "BankConnectionStore.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isLiveStoreOnRealEnvironment store) "sonst speichert der Server nie oder auch ohne Schlüssel"

        testCase "die Wiederaufnahme des Servers läuft über die Ports des Servers" <| fun () ->
            let session = serverSources "ComdirectAuthSession.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isResumeOnLivePorts session) "sonst bleibt der Dienst angeschlossen, nimmt aber nichts wieder auf"

        testCase "Takt, Trennen, TAN und Verwerfen des Servers laufen über die Ports des Servers" <| fun () ->
            let session = serverSources "ComdirectAuthSession.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isSessionBoundToLivePorts session) "sonst bleibt der Name angeschlossen und tut nichts"

        testCase "die Endpoints hängen an der echten Verbindung und an den echten Einstellungen" <| fun () ->
            let api = serverSources "Api.fs" |> List.exactlyOne |> snd
            Expect.isEmpty (findMissingApiWirings api) "sonst bleibt etwa der gespeicherte Wert bei geänderten Zugangsdaten liegen"

        testCase "der Report Einnahmen und Ausgaben liest Kategorien, Aktivität, Einnahmen und Unkategorisiertes aus BBs Datenbank" <| fun () ->
            let queryHandlers = serverSources "QueryHandlers.fs" |> List.find (fun (path, _) -> path = "Budgeting/QueryHandlers.fs") |> snd
            Expect.isTrue (isIncomeExpensePortWired queryHandlers) "sonst rechnet der Report mit leeren oder falschen Quellen"

        testCase "Gegenbeweis: ein falsch angeschlossener Report Einnahmen und Ausgaben wird erkannt" <| fun () ->
            let real =
                "let x = 1\n\n"
                + "let liveIncomeExpensePort : IncomeExpensePort =\n"
                + "    { LoadCategoryList = fun () -> CategoryList.loadWith global.Persistence.getConnection\n"
                + "      LoadCategoryLayout = Budgeting.Persistence.loadCategoryLayout\n"
                + "      MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory\n"
                + "      PayeeShares = Ledger.QueryHandlers.getPayeeSharesByMonth\n"
                + "      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth\n"
                + "      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }\n"
            Expect.isTrue (isIncomeExpensePortWired real) "richtig"
            for original, replacement, label in
                [ "CategoryList.loadWith global.Persistence.getConnection", "CategoryList.loadWith fakeConnection", "Liste aus fremder Datenbank"
                  "fun () -> CategoryList.loadWith global.Persistence.getConnection", "fun () -> async.Return (Ok emptyList)", "leere Liste"
                  "Budgeting.Persistence.loadCategoryLayout", "(fun () -> async.Return (Ok emptyCategoryLayout))", "leere Reihenfolge"
                  "MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory", "MonthlyActivity = (fun _ _ -> async.Return Map.empty)", "keine Aktivität"
                  "PayeeShares = Ledger.QueryHandlers.getPayeeSharesByMonth", "PayeeShares = (fun _ _ -> async.Return [])", "keine Einnahmen"
                  "UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth", "UncategorizedByMonth = (fun _ -> async.Return [])", "kein Unkategorisiertes"
                  "PayeeShares = Ledger.QueryHandlers.getPayeeSharesByMonth", "PayeeShares = Ledger.QueryHandlers.getCategoryMonthlyActivity", "Einnahmen aus anderer Abfrage"
                  "FirstEntryDate = Ledger.Persistence.loadFirstEntryDate", "FirstEntryDate = (fun () -> async.Return None)", "keine erste Buchung"
                  "loadFirstEntryDate }\n", "loadFirstEntryDate }\n    |> withoutIncome\n", "Zusatz in der Folgezeile" ] do
                Expect.isFalse (isIncomeExpensePortWired (real.Replace(original, replacement))) label
            Expect.isFalse
                (isIncomeExpensePortWired (real.Replace("MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory", "MonthlyActivity = Ledger.QueryHandlers.getUncategorizedByMonth")
                                               .Replace("UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth", "UncategorizedByMonth = Ledger.QueryHandlers.getMonthlyActivityByCategory")))
                "Aktivität und Unkategorisiertes vertauscht"
            Expect.isFalse (isIncomeExpensePortWired (real.Replace("let liveIncomeExpensePort", "// let liveIncomeExpensePort"))) "nur im Kommentar"

        testCase "der Report Ausgabenentwicklung liest Kategorien, Anteile, Unkategorisiertes und erste Buchung aus BBs Datenbank" <| fun () ->
            let queryHandlers = serverSources "QueryHandlers.fs" |> List.find (fun (path, _) -> path = "Budgeting/QueryHandlers.fs") |> snd
            Expect.isTrue (isSpendingTrendPortWired queryHandlers) "sonst rechnet der Report mit leeren oder falschen Quellen"

        testCase "Gegenbeweis: ein falsch angeschlossener Report Ausgabenentwicklung wird erkannt" <| fun () ->
            let real =
                "let x = 1\n\n"
                + "let liveSpendingTrendPort : SpendingTrendPort =\n"
                + "    { LoadCategoryList = fun () -> CategoryList.loadWith global.Persistence.getConnection\n"
                + "      EntryShares = Ledger.QueryHandlers.getEntrySharesByCategory\n"
                + "      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth\n"
                + "      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }\n"
            Expect.isTrue (isSpendingTrendPortWired real) "richtig"
            for original, replacement, label in
                [ "global.Persistence.getConnection", "fakeConnection", "Liste aus fremder Datenbank"
                  "Ledger.QueryHandlers.getEntrySharesByCategory", "(fun _ _ _ -> async.Return Map.empty)", "keine Anteile"
                  "Ledger.QueryHandlers.getUncategorizedByMonth", "(fun _ -> async.Return [])", "kein Unkategorisiertes"
                  "Ledger.Persistence.loadFirstEntryDate", "(fun () -> async.Return None)", "keine erste Buchung" ] do
                Expect.isFalse (isSpendingTrendPortWired (real.Replace(original, replacement))) label

        testCase "Gegenbeweis: Takt, Trennen, TAN und Verwerfen ohne die Ports des Servers werden gemeldet" <| fun () ->
            let source (runTick: string) (disconnect: string) (confirm: string) (discard: string) =
                $"let confirmTan () : Async<ComdirectResult<unit>> =\n    {confirm}\n\n"
                + $"let discardPendingChallenge () : Async<unit> =\n    {discard}\n\n"
                + $"let disconnect () : Async<unit> =\n    {disconnect}\n\n"
                + "let connectionStatus () : BankConnectionStatus =\n    connectionStatusWith livePorts\n\n"
                + $"let runTick (now: DateTimeOffset) : Async<unit> =\n    {runTick}\n"
            let tick = "tick livePorts now"
            let disconnect = "disconnectWith livePorts"
            let confirm = "confirmChallengeWith livePorts"
            let discard = "discardPendingChallengeWith livePorts"
            let empty = "async.Return ()"
            Expect.isTrue (isSessionBoundToLivePorts (source tick disconnect confirm discard)) "richtig"
            Expect.isFalse (isSessionBoundToLivePorts (source empty disconnect confirm discard)) "leerer Takt"
            Expect.isFalse (isSessionBoundToLivePorts (source "tick emptyPorts now" disconnect confirm discard)) "Takt mit anderen Ports"
            Expect.isFalse (isSessionBoundToLivePorts (source tick empty confirm discard)) "leeres Trennen"
            Expect.isFalse (isSessionBoundToLivePorts (source tick "disconnectWith emptyPorts" confirm discard)) "Trennen mit anderen Ports"
            Expect.isFalse (isSessionBoundToLivePorts ((source tick disconnect confirm discard).Replace("connectionStatusWith livePorts", "connectionStatusWith emptyPorts"))) "Stand mit anderen Ports"
            Expect.isFalse (isSessionBoundToLivePorts (source tick disconnect "async.Return (Ok ())" discard)) "leere TAN"
            Expect.isFalse (isSessionBoundToLivePorts (source tick disconnect confirm empty)) "leeres Verwerfen"
            Expect.isFalse (isSessionBoundToLivePorts (source $"{tick}\n    |> Async.Ignore" disconnect confirm discard)) "Zusatz in der Folgezeile"
            Expect.isFalse (isSessionBoundToLivePorts $"// {source tick disconnect confirm discard}") "nur im Kommentar"

        testCase "Gegenbeweis: ein Ersatz in den Endpoints wird gemeldet" <| fun () ->
            let real =
                [ "getSettings = fun () -> readSettingsForClient Persistence.Settings.getSetting\n"
                  "saveSyncSettings = saveSyncSettingsWith Persistence.Settings.setSetting\n"
                  "let internal liveAutoFetchPorts : BankImport.AutoFetchPorts = {\n    Import = liveImportPorts\n    LoadSchedule = fun () -> async {\n        let! settings = loadAppSettings ()\n        return { Enabled = settings.Sync.AutoFetchEnabled; IntervalMinutes = settings.Sync.AutoFetchIntervalMinutes }\n    }\n    LatestFetch = Persistence.SyncSessions.latestFinishedStartedAt\n    Log = eprintfn \"%s\"\n}\n"
                  "let runAutoFetch () : Async<unit> = BankImport.runAutoFetchWith liveAutoFetchPorts |> Async.Ignore\n\n"
                  "saveComdirectCredentials =\n    saveComdirectCredentialsWith\n        Persistence.Settings.getSetting\n        Persistence.Settings.setSetting\n        ComdirectAuthSession.disconnect\n"
                  "testComdirectConnection = fun () ->\n    testComdirectConnectionWith\n        Persistence.Settings.getSetting\n        ComdirectAuthSession.livePorts\n"
                  "confirmComdirectTan = fun () -> confirmComdirectTanWith ComdirectAuthSession.confirmTan\n\n"
                  "Bank = BankPort.comdirectBankPort ComdirectAuthSession.livePorts clock\n"
                  "startSync = fun () -> BankImport.startSyncWith liveImportPorts\n"
                  "confirmTan = BankImport.confirmTanWith liveImportPorts\n"
                  "cancelSync =\n    cancelSyncWith\n        SyncSessionManager.validateSession\n        ComdirectAuthSession.discardPendingChallenge\n        (fun () -> BankImport.cancelRunWith liveImportPorts)\n"
                  "Clear = SyncSessionManager.clearSession\n"
                  "getBankConnectionStatus = fun () -> async.Return (ComdirectAuthSession.connectionStatus ())\n"
                  "disconnectBank = fun () -> BankImport.disconnectBankWith liveImportPorts ComdirectAuthSession.disconnect\n"
                  "let private liveBerlinDay () : DateTime =\n    Ledger.Bot.Domain.berlinDayOf liveBerlinZone.Value DateTime.UtcNow\n\n"
                  "Today = liveBerlinDay\n"
                  "setDefaultAccount = setDefaultAccountWith Persistence.Settings.setSetting\n"
                  "    setQuickAddAccount = setQuickAddAccountWith Persistence.Settings.setSetting\n}\n"
                  "DuplicateCandidates = Ledger.Persistence.loadDuplicateCandidates\n"
                  "Complete = SyncSessionManager.completeSession\n"
                  "Target = liveImportTargetWith Persistence.Settings.getSetting Ledger.QueryHandlers.importAccountSettingKey\n    BookImports = Ledger.CommandHandlers.pushBankImports\n"
                  "BankBalance = { Record = Ledger.CommandHandlers.recordBankBalance; Log = eprintfn \"%s\" }\n"
                  "|> Remoting.fromContext (fun ctx -> budgetApi (requestUser ctx) berlinZone)\n"
                  "addLedgerBooking = fun request ->\n        decideNow user (fun by -> addLedgerBookingWith liveLedgerBookingPorts (liveBerlinDay ()) by request)\n"
                  "let liveLedgerBookingPorts : LedgerBookingPorts = {\n    Setting = Persistence.Settings.getSetting\n    NewEntryId = Ledger.Events.newEntryId\n}\n"
                  "Ledger.QueryHandlers.getLedgerBookingDefaultsWith Persistence.Settings.getSetting liveBerlinZone.Value DateTime.UtcNow\n"
                  "Ledger.QueryHandlers.getBookingCategoryForPayeeWith\n            Ledger.Persistence.loadLastPayeeCategory\n            RuleQueries.loadRuleSet\n            payee\n"
                  "|> Remoting.fromContext (fun ctx -> categoryApi (requestUser ctx) berlinZone)\n"
                  "    getCategories = fun () ->\n        categoryPickerWith\n            Persistence.getConnection\n            liveLedgerInputPort\n            Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n            DateTime.UtcNow\n            liveBerlinZone.Value\n\n"
                  "let liveRunningChainPort : Server.Budgeting.QueryHandlers.RunningChainPort =\n    Server.Budgeting.QueryHandlers.runningChainPortWith Persistence.getConnection liveLedgerInputPort\n\n"
                  "let budgetApi (user: RequestUser) (berlinZone: TimeZoneInfo) : BudgetApi =\n    budgetApiWith user destinationFor (fun () -> DateTime.UtcNow) berlinZone\n\n"
                  "let categoryApi (user: RequestUser) (berlinZone: TimeZoneInfo) : CategoryApi =\n    categoryApiWith\n        user\n        Persistence.getConnection\n        Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n        Guid.NewGuid\n        (fun () -> DateTime.UtcNow)\n        berlinZone\n\n"
                  "let liveLedgerInputPort : Server.Budgeting.QueryHandlers.LedgerInputPort =\n    { KnownCategories = fun () -> async { let! names = Ledger.Persistence.loadCategoryNames () in return names |> Map.keys |> List.ofSeq }\n      MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory\n      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth\n      UncategorizedCountByMonth = Ledger.QueryHandlers.getUncategorizedCountByMonth\n      InflowFromOutsideByMonth = Ledger.QueryHandlers.getInflowFromOutsideByMonth\n      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }\n"
                  "    destinationWith liveRunningChainPort Persistence.getConnection today\n\n"
                  "        let day = today ()\n        let timer = newTimer ()\n        let month = Server.Budgeting.ReadTiming.monthOfValidated (Validation.validateMonthKey monthKeyText)\n        timedRead timer \"getBudgetMonth\" (Server.Budgeting.ReadTiming.ChainRead month) (fun () ->\n            budgetMonthFor monthKeyText (timedBbChainSource timer day))\n"
                  "            Server.Budgeting.QueryHandlers.targetCheck (Server.Budgeting.QueryHandlers.bbTargetCheckPort (timedBbChainSource timer day)) day)\n"
                  "let timedBbChainSource (timer: Server.Budgeting.ReadTiming.ReadTimer) (today: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource =\n    bbChainSourceWith\n        (Server.Budgeting.QueryHandlers.runningChainPortTimedWith\n            timer\n            Persistence.getConnection\n            (Server.Budgeting.QueryHandlers.timedLedgerInput timer liveLedgerInputPort))\n        today\n\n"
                  "    getRuleHits = fun () -> RuleQueries.getRuleHits liveBerlinZone.Value\n\n" ]
                |> String.concat "\n"
            let replaced (original: string) (replacement: string) = real.Replace(original, replacement)
            Expect.isEmpty (findMissingApiWirings real) "richtig"
            for original, replacement, label in
                [ "readSettingsForClient Persistence.Settings.getSetting", "readSettingsForClient (fun _ -> async.Return None)", "Einstellungen aus leerem Speicher"
                  "setDefaultAccountWith Persistence.Settings.setSetting", "setDefaultAccountWith (fun _ _ _ -> async.Return ())", "Import-Konto wird nicht gespeichert"
                  "setQuickAddAccountWith Persistence.Settings.setSetting", "setQuickAddAccountWith (fun _ _ _ -> async.Return ())", "Quick-Add-Konto wird nicht gespeichert"
                  "saveSyncSettingsWith Persistence.Settings.setSetting", "saveSyncSettingsWith (fun _ _ _ -> async.Return ())", "Sync-Einstellungen schreiben nichts"
                  "Import = liveImportPorts", "Import = fakeImportPorts", "automatischer Abruf mit anderen Ports"
                  "let! settings = loadAppSettings ()", "let! settings = async.Return fakeSettings", "Zeitplan ohne Einstellungen"
                  "Enabled = settings.Sync.AutoFetchEnabled", "Enabled = true", "Schalter fest an"
                  "IntervalMinutes = settings.Sync.AutoFetchIntervalMinutes", "IntervalMinutes = 1", "Intervall fest"
                  "Ledger.Persistence.loadCategoryNames ()", "fakeCategoryNames ()", "Kette ohne bekannte Kategorien"
                  "MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory", "MonthlyActivity = (fun _ _ -> async.Return Map.empty)", "Kette ohne Aktivität"
                  "UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth", "UncategorizedByMonth = (fun _ -> async.Return [])", "Kette ohne Unkategorisiertes"
                  "InflowFromOutsideByMonth = Ledger.QueryHandlers.getInflowFromOutsideByMonth", "InflowFromOutsideByMonth = (fun _ -> async.Return [])", "Zu verteilen ohne Überträge von außerhalb"
                  "FirstEntryDate = Ledger.Persistence.loadFirstEntryDate", "FirstEntryDate = (fun () -> async.Return None)", "Bezugssummen des Ankers ohne Beginn des Kassenbuchs"
                  "budgetApiWith user destinationFor", "budgetApiWith user fakeDestination", "Befehle der Budget-Seite mit fremdem Monat"
                  "        user\n        Persistence.getConnection", "        user\n        fakeConnection", "Kategorien auf fremder Datenbank"
                  "budgetMonthFor monthKeyText (timedBbChainSource timer day)", "budgetMonthFor monthKeyText (bbChainSourceWith liveRunningChainPort day)", "Lesen ohne Messung der Kette"
                  "        let day = today ()\n        let timer = newTimer ()", "        let day = DateOnly.FromDateTime DateTime.Today\n        let timer = newTimer ()", "Lesen am Prozess-Tag"
                  "runningChainPortWith Persistence.getConnection liveLedgerInputPort", "runningChainPortWith fakeConnection liveLedgerInputPort", "Kette auf fremder Datenbank"
                  "runningChainPortWith Persistence.getConnection liveLedgerInputPort", "runningChainPortWith Persistence.getConnection fakeLedgerInputPort", "Kette mit fremdem Kassenbuch"
                  "destinationWith liveRunningChainPort Persistence.getConnection", "destinationWith fakeRunningChainPort Persistence.getConnection", "Befehle ohne Ziel mit fremder Kette"
                  "destinationWith liveRunningChainPort Persistence.getConnection", "destinationWith liveRunningChainPort fakeConnect", "Befehle ohne Ziel auf fremder Datenbank"
                  "runningChainPortTimedWith\n            timer", "runningChainPortTimedWith\n            Server.Budgeting.ReadTiming.ReadTimer.Off", "gemessene Kette ohne Timer"
                  "timer\n            Persistence.getConnection", "timer\n            fakeConnection", "gemessene Kette auf fremder Datenbank"
                  "timedLedgerInput timer liveLedgerInputPort", "timedLedgerInput timer fakeLedgerInputPort", "gemessene Kette mit fremdem Kassenbuch"
                  "timedLedgerInput timer liveLedgerInputPort", "timedLedgerInput Server.Budgeting.ReadTiming.ReadTimer.Off liveLedgerInputPort", "Kassenbuch der Kette ohne Messung"
                  "bbTargetCheckPort (timedBbChainSource timer day)", "bbTargetCheckPort (bbChainSourceWith liveRunningChainPort day)", "Targets prüfen ohne Messung der Kette"
                  "LatestFetch = Persistence.SyncSessions.latestFinishedStartedAt", "LatestFetch = (fun () -> async.Return None)", "Fälligkeit ohne Historie"
                  "Log = eprintfn \"%s\"", "Log = ignore", "Meldungen des Abrufs verworfen"
                  "runAutoFetchWith liveAutoFetchPorts", "runAutoFetchWith fakeAutoFetchPorts", "Takt mit anderen Ports"
                  "BankImport.runAutoFetchWith liveAutoFetchPorts |> Async.Ignore", "async.Return ()", "leerer Takt"
                  "ComdirectAuthSession.disconnect", "(fun () -> async.Return ())", "leeres Trennen"
                  "saveComdirectCredentialsWith\n        Persistence.Settings.getSetting", "saveComdirectCredentialsWith\n        (fun _ -> async.Return None)", "keine alten Zugangsdaten"
                  "Persistence.Settings.setSetting", "(fun _ _ _ -> async.Return ())", "nichts geschrieben"
                  "testComdirectConnectionWith\n        Persistence.Settings.getSetting\n        ComdirectAuthSession.livePorts", "testComdirectConnectionWith\n        Persistence.Settings.getSetting\n        emptyPorts", "Test mit anderen Ports"
                  "comdirectBankPort ComdirectAuthSession.livePorts", "comdirectBankPort emptyPorts", "Bank-Port mit anderen Ports"
                  "confirmComdirectTanWith ComdirectAuthSession.confirmTan", "confirmComdirectTanWith (fun () -> async.Return (Ok ()))", "leere TAN-Bestätigung"
                  "confirmComdirectTanWith ComdirectAuthSession.confirmTan\n", "confirmComdirectTanWith ComdirectAuthSession.confirmTan |> ignoreErrors\n", "Zusatz hinter der TAN-Bestätigung"
                  "BankImport.startSyncWith liveImportPorts", "async.Return (Error fehler)", "leerer Start"
                  "BankImport.confirmTanWith liveImportPorts", "(fun _ -> async.Return (Ok ()))", "leere Bestätigung"
                  "ComdirectAuthSession.discardPendingChallenge", "(fun () -> async.Return ())", "Abbruch verwirft nichts"
                  "async.Return (ComdirectAuthSession.connectionStatus ())", "async.Return BankConnected", "erfundener Stand"
                  "disconnectBankWith liveImportPorts ComdirectAuthSession.disconnect", "disconnectBankWith liveImportPorts (fun () -> async.Return ())", "Trennen löscht nichts"
                  "berlinDayOf liveBerlinZone.Value DateTime.UtcNow", "berlinDayOf TimeZoneInfo.Utc DateTime.UtcNow", "Tag in UTC"
                  "Ledger.Bot.Domain.berlinDayOf liveBerlinZone.Value DateTime.UtcNow", "DateTime.UtcNow.Date", "Tag ohne Zone"
                  "Today = liveBerlinDay", "Today = fun () -> DateTime.Today", "Bank-Import auf dem Prozess-Tag"
                  "DuplicateCandidates = Ledger.Persistence.loadDuplicateCandidates", "DuplicateCandidates = (fun _ _ -> async.Return [])", "Abruf ohne Duplikatprüfung"
                  "getSetting Ledger.QueryHandlers.importAccountSettingKey", "getSetting \"ynab_ing_account_id\"", "Comdirect-Abruf bucht ins Konto einer anderen Quelle"
                  "Complete = SyncSessionManager.completeSession", "Complete = ignore", "Abruf ohne Ende der Sitzung"
                  "Clear = SyncSessionManager.clearSession", "Clear = ignore", "Abbruch lässt die Sitzung stehen"
                  "BankImport.cancelRunWith liveImportPorts", "BankImport.cancelRunWith fakeImportPorts", "Abbruch mit anderen Ports"
                  "liveImportTargetWith Persistence.Settings.getSetting", "liveImportTargetWith (fun _ -> async.Return None)", "Abruf ohne Settings"
                  "BookImports = Ledger.CommandHandlers.pushBankImports", "BookImports = fakeBook", "Abruf ohne Kassenbuch"
                  "Record = Ledger.CommandHandlers.recordBankBalance", "Record = (fun _ _ -> async.Return ())", "Abruf ohne Bankstand"
                  "Remoting.fromContext (fun ctx -> categoryApi (requestUser ctx) berlinZone)", "Remoting.fromValue fakeCategoryApi", "anderer Kategorien-Server"
                  "        Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n        Guid.NewGuid", "        emptyLedger\n        Guid.NewGuid", "Deaktivieren ohne Kassenbuch"
                  "        Guid.NewGuid\n", "        (fun () -> Guid.Empty)\n", "Kategorien mit fester Id"
                  "        Guid.NewGuid\n        (fun () -> DateTime.UtcNow)", "        Guid.NewGuid\n        (fun () -> DateTime.MinValue)", "Kategorien mit fester Uhr"
                  "        (fun () -> DateTime.UtcNow)\n        berlinZone\n", "        (fun () -> DateTime.UtcNow)\n        TimeZoneInfo.Utc\n", "Kategorien in UTC"
                  "            Persistence.getConnection\n            liveLedgerInputPort", "            fakeConnect\n            liveLedgerInputPort", "Picker auf anderer Datenbank"
                  "            liveLedgerInputPort\n            Server.Budgeting.CommandHandlers.liveLedgerActivityPort", "            fakeLedgerInputPort\n            Server.Budgeting.CommandHandlers.liveLedgerActivityPort", "Picker-Kette mit fremdem Kassenbuch"
                  "Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n            DateTime.UtcNow", "emptyLedger\n            DateTime.UtcNow", "Picker ohne Kassenbuch"
                  "            DateTime.UtcNow\n            liveBerlinZone.Value", "            DateTime.MinValue\n            liveBerlinZone.Value", "Picker mit fester Uhr"
                  "            liveBerlinZone.Value\n\n", "            TimeZoneInfo.Utc\n\n", "Picker in UTC"
                  "getCategories = fun () ->\n        categoryPickerWith", "getCategories = fun () ->\n        fakePicker", "Picker ohne Liste"
                  "(fun () -> DateTime.UtcNow) berlinZone", "(fun () -> DateTime.MinValue) berlinZone", "feste Uhr"
                  "(fun () -> DateTime.UtcNow) berlinZone", "(fun () -> DateTime.UtcNow) TimeZoneInfo.Utc", "Budget-Seite in UTC"
                  "Remoting.fromContext (fun ctx -> budgetApi (requestUser ctx) berlinZone)", "Remoting.fromValue fakeBudgetApi", "anderer Server"
                  "    Setting = Persistence.Settings.getSetting\n    NewEntryId", "    Setting = (fun _ -> async.Return None)\n    NewEntryId", "Erfassen ohne Settings"
                  "NewEntryId = Ledger.Events.newEntryId", "NewEntryId = (fun () -> festeId)", "Erfassen mit fester Id"
                  "addLedgerBookingWith liveLedgerBookingPorts", "addLedgerBookingWith fakeBookingPorts", "Erfassen mit anderen Ports"
                  "(liveBerlinDay ()) by request", "DateTime.UtcNow by request", "Erfassen mit UTC-Tag"
                  "getLedgerBookingDefaultsWith Persistence.Settings.getSetting liveBerlinZone.Value", "getLedgerBookingDefaultsWith Persistence.Settings.getSetting TimeZoneInfo.Utc", "Vorbelegung in UTC"
                  "RuleQueries.loadRuleSet\n            payee", "(fun () -> async.Return emptyRules)\n            payee", "Kategorie zum Payee ohne Regeln"
                  "getRuleHits liveBerlinZone.Value", "getRuleHits TimeZoneInfo.Utc", "Treffer der Regeln in UTC" ] do
                Expect.isNonEmpty (findMissingApiWirings (replaced original replacement)) label
            Expect.isNonEmpty (findMissingApiWirings $"// {real}") "nur im Kommentar"

        testCase "Gegenbeweis: ein Speicher ohne echte Umgebung wird gemeldet" <| fun () ->
            let bound (body: string) = $"let liveConnectionStore: ConnectionStore =\n    {body}\n\nlet weiter = 1\n"
            let real = "connectionStoreFor System.Environment.GetEnvironmentVariable connectionSettingKey"
            Expect.isTrue (isLiveStoreOnRealEnvironment (bound real)) "richtig"
            Expect.isFalse (isLiveStoreOnRealEnvironment (bound "connectionStoreFor (fun _ -> null) connectionSettingKey")) "leere Umgebung"
            Expect.isFalse (isLiveStoreOnRealEnvironment (bound "connectionStoreFor (fun _ -> \"x\") connectionSettingKey")) "erfundene Umgebung"
            Expect.isFalse (isLiveStoreOnRealEnvironment (bound "settingsConnectionStore (fun () -> false) connectionSettingKey")) "speichert nie"
            Expect.isFalse (isLiveStoreOnRealEnvironment (bound "connectionStoreFor System.Environment.GetEnvironmentVariable \"anderer\"")) "anderer Schlüssel"
            Expect.isFalse (isLiveStoreOnRealEnvironment (bound $"{real} |> nurLesend")) "Zusatz in der Zeile"
            Expect.isFalse (isLiveStoreOnRealEnvironment (bound $"{real}\n    |> nurLesend")) "Zusatz in der Folgezeile"
            Expect.isFalse (isLiveStoreOnRealEnvironment $"// {bound real}") "nur im Kommentar"

        testCase "Gegenbeweis: eine Wiederaufnahme ohne die Ports des Servers wird gemeldet" <| fun () ->
            let bound (body: string) = $"let resumeConnection (now: DateTimeOffset) : Async<unit> =\n    {body}\n\nlet weiter = 1\n"
            let real = "resumeConnectionWith livePorts now"
            Expect.isTrue (isResumeOnLivePorts (bound real)) "richtig"
            Expect.isFalse (isResumeOnLivePorts (bound "async.Return ()")) "tut nichts"
            Expect.isFalse (isResumeOnLivePorts (bound "resumeConnectionWith emptyPorts now")) "andere Ports"
            Expect.isFalse (isResumeOnLivePorts (bound "tick livePorts now")) "anderer Ablauf"
            Expect.isFalse (isResumeOnLivePorts (bound $"{real}\n    |> Async.Ignore")) "Zusatz in der Folgezeile"
            Expect.isFalse (isResumeOnLivePorts $"// {bound real}") "nur im Kommentar"

        testCase "Gegenbeweis: ein Ersatz für Speicher oder Schlüssel wird gemeldet" <| fun () ->
            let portsWithBalances (balances: string) (refresh: string) (fetch: string) (firstPage: string) (store: string) (keys: string) =
                $"let livePorts: ConnectionPorts = {{\n    Refresh = {refresh}\n    FetchTransactions = {fetch}\n    FetchFirstTransactionsPage = {firstPage}\n    FetchBalances = {balances}\n    ReportLoss = BankConnectionLoss.live.Lost\n    ResolveLoss = BankConnectionLoss.live.Resolved\n    Store = {store}\n    LoadKeys = {keys}\n}}"
            let portsFull = portsWithBalances "getAccountBalances"
            let portsWith (refresh: string) = portsFull refresh "getTransactions" "getFirstTransactionsPage"
            let ports = portsWith "refreshTokensLive"
            Expect.isTrue (isLivePortsStorageWired (ports "liveConnectionStore" "loadLiveApiKeys")) "richtig"
            Expect.isFalse (isLivePortsStorageWired (portsWith "(fun _ _ tokens -> async.Return (Ok tokens))" "liveConnectionStore" "loadLiveApiKeys")) "kein Refresh"
            Expect.isFalse (isLivePortsStorageWired (ports "emptyStore" "loadLiveApiKeys")) "anderer Speicher"
            Expect.isFalse (isLivePortsStorageWired (ports "liveConnectionStore" "(fun () -> async.Return None)")) "keine Schlüssel"
            let emptyFetch = "(fun _ _ _ _ _ -> async.Return (Ok []))"
            let emptyPage = "(fun _ _ _ -> async.Return (Ok []))"
            Expect.isFalse (isLivePortsStorageWired (portsFull "refreshTokensLive" emptyFetch "getFirstTransactionsPage" "liveConnectionStore" "loadLiveApiKeys")) "Abruf ohne Bank"
            Expect.isFalse (isLivePortsStorageWired (portsFull "refreshTokensLive" "getTransactions" emptyPage "liveConnectionStore" "loadLiveApiKeys")) "Verbindungstest ohne Bank"
            Expect.isFalse (isLivePortsStorageWired (portsFull "refreshTokensLive" "getTransactionsWith client" "getFirstTransactionsPage" "liveConnectionStore" "loadLiveApiKeys")) "anderer Abruf"
            Expect.isFalse (isLivePortsStorageWired (portsWithBalances "(fun _ _ -> async.Return (Ok []))" "refreshTokensLive" "getTransactions" "getFirstTransactionsPage" "liveConnectionStore" "loadLiveApiKeys")) "Saldo ohne Bank"

        testCase "Gegenbeweis: leerer Ersatz, Vertauschung und Kommentar zählen nicht als Verdrahtung" <| fun () ->
            let registered (resume: string) (tick: string) =
                $"builder.Services.AddHostedService(fun _ ->\n    new Server.BankConnectionWorker.BankConnectionWorker(\n        {resume},\n        {tick},\n        Server.BankConnection.tickPeriod))"
            let resume = "Server.ComdirectAuthSession.resumeConnection"
            let runTick = "Server.ComdirectAuthSession.runTick"
            Expect.isTrue (isBankWorkerWired (registered resume runTick)) "richtig verdrahtet"
            Expect.isFalse (isBankWorkerWired (registered "(fun _ -> async.Return ())" runTick)) "leere Wiederaufnahme"
            Expect.isFalse (isBankWorkerWired (registered resume "(fun _ -> async.Return ())")) "leerer Takt"
            Expect.isFalse (isBankWorkerWired (registered runTick resume)) "vertauscht"
            Expect.isFalse (isBankWorkerWired $"// {registered resume runTick}") "nur im Kommentar"

        testCase "Gegenbeweis: eine Registrierung außerhalb von Program.fs wird gemeldet, ein Kommentar nicht" <| fun () ->
            let sources =
                [ "Program.fs", "builder.Services.AddHostedService(worker)"
                  "Api.fs", "services.AddHostedService(worker)"
                  "Doku.fs", "// AddHostedService bleibt in Program.fs" ]
            Expect.equal (findHostedServiceRegistrations sources) [ "Api.fs" ] "nur der echte Aufruf"
    ]

// ============================================================================
// Produktnummer nie im Server (ADR 0102 Punkt 5, banking-import-jjwms)
// ============================================================================

/// Zeilen, in denen der Name der Produktnummer außerhalb eines Kommentars steht, als Bezeichner oder in einem
/// String-Literal (etwa `GetEnvironmentVariable "..."`). Die Nummer geht nur per Compose in den FinTS-Dienst; liest
/// der Server sie, kann sie in Einstellungen, Logs oder Fehlermeldungen landen.
let findProductIdReads (source: string) : int list =
    let name = "FINTS_" + "PRODUCT_ID"
    let code, literals = lex source
    let inCode =
        code.Split('\n')
        |> Array.indexed
        |> Array.filter (fun (_, line) -> line.Contains name)
        |> Array.map (fun (i, _) -> i + 1)
        |> List.ofArray
    let inLiterals = literals |> List.filter (fun l -> l.Text.Contains name) |> List.map (fun l -> l.Line)
    inCode @ inLiterals |> List.distinct |> List.sort

let private serverAndSharedSources () =
    [ for dir in [ serverDir; Path.Combine(repoRoot, "src", "Shared") ] do
        for path in Directory.EnumerateFiles(dir, "*.fs", SearchOption.AllDirectories) do
            let rel = Path.GetRelativePath(repoRoot, path).Replace('\\', '/')
            if not (rel.Contains "/bin/" || rel.Contains "/obj/") then
                yield rel, File.ReadAllText path ]

[<Tests>]
let productIdGuardTests =
    testList "Strukturwächter: die FinTS-Produktnummer liest nur der FinTS-Dienst" [
        testCase "kein Quelltext in src/Server und src/Shared nennt die Produktnummer" <| fun () ->
            let found =
                serverAndSharedSources ()
                |> List.collect (fun (rel, source) -> findProductIdReads source |> List.map (fun line -> $"{rel}:{line}"))
            Expect.isEmpty found "Fundstellen"

        testCase "Gegenbeweis: ein Lesen aus der Umgebung und ein Bezeichner werden gemeldet, ein Kommentar nicht" <| fun () ->
            let name = "FINTS_" + "PRODUCT_ID"
            let source =
                String.concat "\n" [
                    "module Beispiel"
                    $"// {name} steht nur im Kommentar"
                    $"let productId = System.Environment.GetEnvironmentVariable \"{name}\""
                    $"let {name.ToLowerInvariant()} = 1"
                    $"let other = {name}" ]
            Expect.equal (findProductIdReads source) [ 3; 5 ] "Literal und Bezeichner, nicht der Kommentar"
    ]

// ============================================================================
// ING-Einstellungen: Endpoints und Ports des Servers (banking-import-jjwms)
// ============================================================================

// Die `*With`-Wege in `src/Server/Ing/IngSettings.fs` sind mit Wörterbuch-Settings und gefälschtem Dienst getestet
// (`IngSettingsTests`). Die Ports des Servers erreichen Datenbank, Umgebung und FinTS-Dienst nur im laufenden Dienst;
// ein leerer Ersatz kompilierte, und der Server speicherte etwa die PIN unverschlüsselt oder nie.

/// Die Ports des Servers, als ganzer Record. String-Literale stehen nach `lex` als Platzhalter da.
let private ingLivePortsPattern =
    @"\blivePorts\s*\(\)\s*:\s*IngSettingsPorts\s*=\s*\{\s*GetSetting\s*=\s*Persistence\.Settings\.getSetting\s+SetSetting\s*=\s*Persistence\.Settings\.setSetting\s+SetPlainSettings\s*=\s*Persistence\.Settings\.setPlainSettings\s+DeleteSetting\s*=\s*Persistence\.Settings\.deleteSetting\s+Sidecar\s*=\s*liveEndpoint\s*\(\)\s+HasEncryptionKey\s*=\s*Persistence\.Encryption\.hasConfiguredKey\s+Environment\.GetEnvironmentVariable\s+MirroredYnabAccounts\s*=\s*liveMirroredYnabAccounts\s+LoadDepots\s*=\s*Ledger\.Persistence\.loadDepots\s+LoadLedgerAccounts\s*=\s*Ledger\.Persistence\.loadAccounts\s+SetUpDepot\s*=\s*Ledger\.CommandHandlers\.setUpDepot\s+Log\s*=\s*eprintfn\s+\u0001\d+\u0002\s+Now\s*=\s*fun\s*\(\)\s*->\s*DateTime\.UtcNow\s+LoginGate\s*=\s*liveLoginGate\s*\}"

/// Der Live-Port des Kassenbuchs hinter `MirroredYnabAccounts` (getestet ist `mirroredYnabAccountsWith`).
let private ingLiveMirroredPattern =
    @"\blet\s+private\s+liveMirroredYnabAccounts\s*=\s*mirroredYnabAccountsWith\s+Ledger\.Persistence\.findAccountByYnabAccountId\b"

/// Die drei Endpoints in `Api.fs`.
let private ingApiWirings =
    [ @"\bsaveIngCredentials\s*=\s*fun\s+credentials\s*->\s*Server\.Ing\.IngSettings\.saveIngCredentialsWith\s+\(Server\.Ing\.IngSettings\.livePorts\s*\(\)\)\s+credentials\b"
      @"\btestIngConnection\s*=\s*fun\s*\(\)\s*->\s*Server\.Ing\.IngSettings\.testIngConnectionWith\s+\(Server\.Ing\.IngSettings\.livePorts\s*\(\)\)"
      @"\bcomdirectImportAccountWith\s+Persistence\.Settings\.getSetting\s+return!\s+Server\.Ing\.IngSettings\.saveIngImportAccountsWith\s+\(Server\.Ing\.IngSettings\.livePorts\s*\(\)\)\s+comdirectImportAccount\s+choices\b" ]

/// Fehlende Anschlüsse: der Record in `ingSettings`, die Endpoints in `api`.
let findMissingIngWirings (ingSettings: string) (api: string) : string list =
    [ if not (Regex.IsMatch(fst (lex ingSettings), ingLivePortsPattern)) then "livePorts"
      if not (Regex.IsMatch(fst (lex ingSettings), ingLiveMirroredPattern)) then "liveMirroredYnabAccounts"
      for pattern in ingApiWirings do
          if not (Regex.IsMatch(fst (lex api), pattern)) then pattern ]

[<Tests>]
let ingWiringGuardTests =
    testList "Struktur-Wächter: ING-Einstellungen hängen an den Ports des Servers" [
        testCase "die Ports und die drei Endpoints sind angeschlossen" <| fun () ->
            let ingSettings = serverSources "IngSettings.fs" |> List.exactlyOne |> snd
            let api = serverSources "Api.fs" |> List.exactlyOne |> snd
            Expect.isEmpty (findMissingIngWirings ingSettings api) "Anschlüsse"

        testCase "Gegenbeweis: ein Ersatz in Ports oder Endpoints wird gemeldet" <| fun () ->
            let ports =
                String.concat "\n" [
                    "let private liveMirroredYnabAccounts = mirroredYnabAccountsWith Ledger.Persistence.findAccountByYnabAccountId"
                    "let livePorts () : IngSettingsPorts = {"
                    "    GetSetting = Persistence.Settings.getSetting"
                    "    SetSetting = Persistence.Settings.setSetting"
                    "    SetPlainSettings = Persistence.Settings.setPlainSettings"
                    "    DeleteSetting = Persistence.Settings.deleteSetting"
                    "    Sidecar = liveEndpoint ()"
                    "    HasEncryptionKey = Persistence.Encryption.hasConfiguredKey Environment.GetEnvironmentVariable"
                    "    MirroredYnabAccounts = liveMirroredYnabAccounts"
                    "    LoadDepots = Ledger.Persistence.loadDepots"
                    "    LoadLedgerAccounts = Ledger.Persistence.loadAccounts"
                    "    SetUpDepot = Ledger.CommandHandlers.setUpDepot"
                    "    Log = eprintfn \"%s\""
                    "    Now = fun () -> DateTime.UtcNow"
                    "    LoginGate = liveLoginGate"
                    "}" ]
            let api =
                String.concat "\n" [
                    "    saveIngCredentials = fun credentials ->"
                    "        Server.Ing.IngSettings.saveIngCredentialsWith (Server.Ing.IngSettings.livePorts ()) credentials"
                    "    testIngConnection = fun () -> Server.Ing.IngSettings.testIngConnectionWith (Server.Ing.IngSettings.livePorts ())"
                    "    saveIngImportAccounts = fun choices -> async {"
                    "        let! comdirectImportAccount = Server.Ing.IngSettings.comdirectImportAccountWith Persistence.Settings.getSetting"
                    "        return!"
                    "            Server.Ing.IngSettings.saveIngImportAccountsWith"
                    "                (Server.Ing.IngSettings.livePorts ())"
                    "                comdirectImportAccount"
                    "                choices"
                    "    }" ]
            Expect.isEmpty (findMissingIngWirings ports api) "richtig"
            for original, replacement, label in
                [ "SetSetting = Persistence.Settings.setSetting", "SetSetting = (fun _ _ _ -> async.Return ())", "schreibt nichts"
                  "SetPlainSettings = Persistence.Settings.setPlainSettings", "SetPlainSettings = (fun _ -> async.Return ())", "Importkonten und Depots nie geschrieben"
                  "DeleteSetting = Persistence.Settings.deleteSetting", "DeleteSetting = (fun _ -> async.Return ())", "Sperre bleibt immer"
                  "Sidecar = liveEndpoint ()", "Sidecar = None", "ING immer abgeschaltet"
                  "Persistence.Encryption.hasConfiguredKey Environment.GetEnvironmentVariable", "true", "speichert ohne Schlüssel"
                  "Log = eprintfn \"%s\"", "Log = ignore", "Ablehnung nicht im Log"
                  "Now = fun () -> DateTime.UtcNow", "Now = fun () -> DateTime.MinValue", "feste Uhr"
                  "LoginGate = liveLoginGate", "LoginGate = BankLoginGate()", "ein Gate je Aufruf sperrt nichts"
                  // banking-import-h6qw5: Depots aus dem Kassenbuch und „Depot einrichten“.
                  "LoadDepots = Ledger.Persistence.loadDepots", "LoadDepots = (fun () -> async.Return [])", "kein Depot gilt als eingerichtet"
                  "LoadLedgerAccounts = Ledger.Persistence.loadAccounts", "LoadLedgerAccounts = (fun () -> async.Return [])", "kein Name gilt als vergeben"
                  "SetUpDepot = Ledger.CommandHandlers.setUpDepot", "SetUpDepot = (fun _ -> async.Return (Error []))", "richtet nie ein Depot ein"
                  "mirroredYnabAccountsWith Ledger.Persistence.findAccountByYnabAccountId", "mirroredYnabAccountsWith (fun _ -> async.Return None)", "kein Konto gilt als gespiegelt" ] do
                Expect.isNonEmpty (findMissingIngWirings (ports.Replace(original, replacement)) api) label
            for original, replacement, label in
                [ "saveIngCredentialsWith (Server.Ing.IngSettings.livePorts ())", "saveIngCredentialsWith fakePorts", "Zugangsdaten mit anderen Ports"
                  "testIngConnectionWith (Server.Ing.IngSettings.livePorts ())", "testIngConnectionWith fakePorts", "Test mit anderen Ports"
                  "comdirectImportAccountWith Persistence.Settings.getSetting", "comdirectImportAccountWith (fun _ -> async.Return None)", "Comdirect-Ziel nie bekannt"
                  "                (Server.Ing.IngSettings.livePorts ())", "                fakePorts", "Importkonten mit anderen Ports" ] do
                Expect.isNonEmpty (findMissingIngWirings ports (api.Replace(original, replacement))) label
            Expect.isNonEmpty (findMissingIngWirings $"// {ports}" api) "nur im Kommentar"
    ]

// ============================================================================
// Abruflauf über beide Banken: die ING hängt an „Abrufen“ und am automatischen Abruf (banking-import-t7adz)
// ============================================================================

// `startSyncWith`, `confirmTanWith` und `runAutoFetchWith` sind mit `ingFetchPortWith` über `runIngFetchWith`, einem
// gefälschten FinTS-Dienst, einem Fake-Comdirect-Port und dem In-Memory-Kassenbuch getestet (`FetchRunTests`). Die
// Ports des Servers erreichen FinTS-Dienst, Datenbank und YNAB nur im laufenden Dienst. Ein leerer Ersatz kompilierte,
// und „Abrufen“ und der automatische Abruf fielen still auf „ING nicht eingerichtet“ zurück, also auf Tests allein.
// `startSync`, `confirmTan` und `liveAutoFetchPorts` (`Import = liveImportPorts`) belegt `apiWirings`.

/// Die Anschlüsse der ING an den Abruflauf in `Api.fs`. String-Literale stehen nach `lex` als Platzhalter da.
let private ingFetchRunWirings =
    [ @"\bliveImportPorts\s*:\s*BankImport\.ImportPorts\s*=\s*\{\s*liveImportPortsWithoutFints\s+with\s+Ing\s*=\s*Server\.Ing\.IngImport\.ingFetchPortWith\s+liveIngImportPorts\s+Consors\s*=\s*Server\.Consors\.ConsorsDepot\.consorsFetchPortWith\s+liveConsorsPorts\s*\}"
      @"\bliveIngImportPorts\s*\(\)\s*:\s*Server\.Ing\.IngImport\.IngImportPorts\s*=\s*\{\s*Import\s*=\s*liveImportPortsWithoutFints\s+Settings\s*=\s*Server\.Ing\.IngSettings\.livePorts\s*\(\)\s+TargetOf\s*=\s*liveIngImportTargetWith\s+BookedOf\s*=\s*fun\s+account\s+days\s*->\s*Ledger\.Persistence\.loadIngBookedEntries\s+account\s+days\.From\s+days\.To\s+RecordDepotHoldings\s*=\s*Ledger\.CommandHandlers\.recordDepotHoldings\s+liveBerlinZone\.Value\s*\}"
      // Das Ziel aus dem Importkonto (`Resolve`) prüft das Verhalten (`adapterTests` in LedgerCashBookingTests), hier
      // bleibt, dass es das Konto des Importkontos auflöst. Der Name des Ziels (banking-import-sw1zc) steht davor, sein
      // Wert ist per Verhalten geprüft (`DuplicateCandidateTests`). Seit banking-import-rw1j5 liest das Ziel YNAB nicht.
      @"\{\s*Name\s*=\s*[^\n]+\s+Resolve\s*=\s*fun\s*\(\)\s*->\s*liveResolveTargetOfAccountWith\s+accountIdOpt\s*\}"
      @"\bAddBank\s*=\s*SyncSessionManager\.addBank\b" ]

/// Die Muster aus `ingFetchRunWirings`, die im Quelltext fehlen.
let findMissingIngFetchRunWirings (api: string) : string list =
    let code = fst (lex api)
    ingFetchRunWirings |> List.filter (fun pattern -> not (Regex.IsMatch(code, pattern)))

[<Tests>]
let ingFetchRunWiringGuardTests =
    testList "Struktur-Wächter: die ING hängt am Abruflauf des Servers" [
        testCase "„Abrufen“ und der automatische Abruf fragen die ING über runIngFetchWith mit den Ports des Servers" <| fun () ->
            let api = serverSources "Api.fs" |> List.exactlyOne |> snd
            Expect.isEmpty (findMissingIngFetchRunWirings api) "sonst ruft nur ein Test die ING ab"

        testCase "Gegenbeweis: ein Ersatz an der ING des Abruflaufs wird gemeldet" <| fun () ->
            let real =
                String.concat "\n" [
                    "let liveIngImportTargetWith (account: IngImportAccount) : BankImport.ImportTarget ="
                    "    let (YnabAccountId accountGuid) = account.YnabAccountId"
                    "    let accountIdOpt = Some (accountGuid.ToString())"
                    "    { Name = \"ING \" + Server.Ing.IngImport.kindName account.Kind"
                    "      Resolve = fun () -> liveResolveTargetOfAccountWith accountIdOpt }"
                    ""
                    "    AddBank = SyncSessionManager.addBank"
                    ""
                    "let internal liveIngImportPorts () : Server.Ing.IngImport.IngImportPorts = {"
                    "    Import = liveImportPortsWithoutFints"
                    "    Settings = Server.Ing.IngSettings.livePorts ()"
                    "    TargetOf = liveIngImportTargetWith"
                    "    BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To"
                    "    RecordDepotHoldings = Ledger.CommandHandlers.recordDepotHoldings liveBerlinZone.Value"
                    "}"
                    ""
                    "let internal liveImportPorts : BankImport.ImportPorts ="
                    "    { liveImportPortsWithoutFints with"
                    "        Ing = Server.Ing.IngImport.ingFetchPortWith liveIngImportPorts"
                    "        Consors = Server.Consors.ConsorsDepot.consorsFetchPortWith liveConsorsPorts }" ]
            Expect.isEmpty (findMissingIngFetchRunWirings real) "richtig"
            for original, replacement, label in
                [ "Ing = Server.Ing.IngImport.ingFetchPortWith liveIngImportPorts", "Ing = BankImport.fintsNotSetUp", "Abrufen ohne ING"
                  "ingFetchPortWith liveIngImportPorts", "ingFetchPortWith fakeIngPorts", "ING mit anderen Ports"
                  "consorsFetchPortWith liveConsorsPorts", "consorsFetchPortWith fakeConsorsPorts", "Consors mit anderen Ports"
                  "Consors = Server.Consors.ConsorsDepot.consorsFetchPortWith liveConsorsPorts", "Consors = BankImport.fintsNotSetUp", "Abrufen ohne Consors"
                  "Settings = Server.Ing.IngSettings.livePorts ()", "Settings = fakeIngSettings", "ING ohne die Einstellungen des Servers"
                  "Import = liveImportPortsWithoutFints", "Import = fakeImportPorts", "ING bucht über andere Ports"
                  "TargetOf = liveIngImportTargetWith", "TargetOf = fun _ -> fakeTarget", "ING ohne Ziel je Konto"
                  "liveResolveTargetOfAccountWith accountIdOpt", "liveResolveTargetOfAccountWith (Some comdirectAccount)", "ING bucht in ein anderes Konto"
                  "AddBank = SyncSessionManager.addBank", "AddBank = ignore", "Sitzung ohne Ergebnis je Bank"
                  "BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To", "BookedOf = fun _ _ -> async.Return []", "ING ohne Netz „Bei der ING geändert?“"
                  "loadIngBookedEntries account days.From days.To", "loadIngBookedEntries account days.To days.To", "Netz nur am heutigen Tag"
                  // banking-import-rrvwj: der Depotbestand geht ins Kassenbuch, mit der Zone Europe/Berlin.
                  "RecordDepotHoldings = Ledger.CommandHandlers.recordDepotHoldings liveBerlinZone.Value", "RecordDepotHoldings = fun _ -> async.Return (Error \"kein Kassenbuch\")", "Depotbestand ohne Kassenbuch"
                  "recordDepotHoldings liveBerlinZone.Value", "recordDepotHoldings TimeZoneInfo.Utc", "Depotbestand mit UTC-Tagen" ] do
                Expect.isNonEmpty (findMissingIngFetchRunWirings (real.Replace(original, replacement))) label
            let commented = real.Split('\n') |> Array.map (fun line -> "// " + line) |> String.concat "\n"
            Expect.equal (findMissingIngFetchRunWirings commented).Length 4 "nur im Kommentar"
    ]

// ============================================================================
// Consors an den Ports des Servers (banking-import-khyrs, ADR 0126)
// ============================================================================

// Die `*With`-Wege in `src/Server/Consors/ConsorsDepot.fs` laufen in `ConsorsDepotTests` über Wörterbuch-Settings und
// einen gefälschten Dienst. Den Abruflauf prüft der Wächter darüber.

let private consorsLivePortsPattern =
    @"\blivePorts\s*\(recordDepotHoldings:\s*RecordDepotHoldings\)\s*:\s*ConsorsPorts\s*=\s*\{\s*GetSetting\s*=\s*Persistence\.Settings\.getSetting\s+SetSetting\s*=\s*Persistence\.Settings\.setSetting\s+DeleteSetting\s*=\s*Persistence\.Settings\.deleteSetting\s+Sidecar\s*=\s*liveEndpoint\s*\(\)\s+HasEncryptionKey\s*=\s*Persistence\.Encryption\.hasConfiguredKey\s+Environment\.GetEnvironmentVariable\s+LoadDepots\s*=\s*Ledger\.Persistence\.loadDepots\s+LoadLedgerAccounts\s*=\s*Ledger\.Persistence\.loadAccounts\s+SetUpDepot\s*=\s*Ledger\.CommandHandlers\.setUpDepot\s+RecordDepotHoldings\s*=\s*recordDepotHoldings\s+Log\s*=\s*eprintfn\s+\u0001\d+\u0002\s+Now\s*=\s*fun\s*\(\)\s*->\s*DateTime\.UtcNow\s+LoginGate\s*=\s*liveConsorsLoginGate\s*\}"

let private consorsApiWirings =
    [ @"\bliveConsorsPorts\s*\(\)\s*:\s*Server\.Consors\.ConsorsDepot\.ConsorsPorts\s*=\s*Server\.Consors\.ConsorsDepot\.livePorts\s+\(Ledger\.CommandHandlers\.recordDepotHoldings\s+liveBerlinZone\.Value\)"
      @"\bsaveConsorsCredentials\s*=\s*fun\s+credentials\s*->\s*Server\.Consors\.ConsorsDepot\.saveConsorsCredentialsWith\s+\(liveConsorsPorts\s*\(\)\)\s+credentials\b"
      @"\btestConsorsConnection\s*=\s*fun\s*\(\)\s*->\s*Server\.Consors\.ConsorsDepot\.testConsorsConnectionWith\s+\(liveConsorsPorts\s*\(\)\)"
      @"\bconnectConsorsWithTan\s*=\s*fun\s+tan\s*->\s*Server\.Consors\.ConsorsDepot\.connectConsorsWithTanWith\s+\(liveConsorsPorts\s*\(\)\)\s+tan\b"
      @"\bsaveConsorsDepot\s*=\s*fun\s+choice\s*->\s*Server\.Consors\.ConsorsDepot\.saveConsorsDepotWith\s+\(liveConsorsPorts\s*\(\)\)\s+choice\b" ]

/// Fehlende Anschlüsse: der Record in `consorsDepot`, die Endpoints und die Ports in `api`.
let findMissingConsorsWirings (consorsDepot: string) (api: string) : string list =
    [ if not (Regex.IsMatch(fst (lex consorsDepot), consorsLivePortsPattern)) then "livePorts"
      yield! consorsApiWirings |> List.filter (fun pattern -> not (Regex.IsMatch(fst (lex api), pattern))) ]

[<Tests>]
let consorsWiringGuardTests =
    testList "Struktur-Wächter: Consors hängt an den Ports des Servers" [
        testCase "Zugangsdaten, Verbinden, TAN und Depotwahl laufen über Datenbank, Kassenbuch und FinTS-Dienst des Servers" <| fun () ->
            let consorsDepot = serverSources "ConsorsDepot.fs" |> List.exactlyOne |> snd
            let api = serverSources "Api.fs" |> List.exactlyOne |> snd
            Expect.isEmpty (findMissingConsorsWirings consorsDepot api) "Anschlüsse"

        testCase "Gegenbeweis: ein Ersatz an einem Anschluss von Consors wird gemeldet" <| fun () ->
            let consorsDepot = serverSources "ConsorsDepot.fs" |> List.exactlyOne |> snd
            let api = serverSources "Api.fs" |> List.exactlyOne |> snd
            let replaced (text: string) (original: string, replacement: string) =
                Expect.stringContains text original "der Ersatz trifft den Quelltext"
                text.Replace(original, replacement)
            for original, replacement in
                [ "LoginGate = liveConsorsLoginGate", "LoginGate = BankLoginGate()"
                  "LoginGate = liveConsorsLoginGate", "LoginGate = liveLoginGate"
                  "    SetUpDepot = Ledger.CommandHandlers.setUpDepot", "    SetUpDepot = fun _ -> async.Return (Error [])"
                  "    RecordDepotHoldings = recordDepotHoldings", "    RecordDepotHoldings = fun _ -> async.Return (Error \"\")"
                  "    Sidecar = liveEndpoint ()", "    Sidecar = None"
                  "    Log = eprintfn \"%s\"", "    Log = ignore" ] do
                Expect.equal
                    (findMissingConsorsWirings (replaced consorsDepot (original, replacement)) api)
                    [ "livePorts" ]
                    replacement
            for original, replacement in
                [ "ConsorsDepot.livePorts (Ledger.CommandHandlers.recordDepotHoldings liveBerlinZone.Value)", "ConsorsDepot.livePorts (Ledger.CommandHandlers.recordDepotHoldings TimeZoneInfo.Utc)"
                  "saveConsorsCredentialsWith (liveConsorsPorts ())", "saveConsorsCredentialsWith fakePorts"
                  "testConsorsConnectionWith (liveConsorsPorts ())", "testConsorsConnectionWith fakePorts"
                  "connectConsorsWithTanWith (liveConsorsPorts ()) tan", "connectConsorsWithTanWith (liveConsorsPorts ()) \"0000\""
                  "saveConsorsDepotWith (liveConsorsPorts ()) choice", "saveConsorsDepotWith (liveConsorsPorts ()) None" ] do
                Expect.equal
                    (findMissingConsorsWirings consorsDepot (replaced api (original, replacement))).Length
                    1
                    replacement
    ]

// ============================================================================
// Einstellungen im Client: jeder Port ruft seinen Endpoint (banking-import-nqgt0)
// ============================================================================

// Die Karten der Einstellungen laufen in den Tests über Ports als Funktionswerte. Ein leerer Ersatz in `livePorts` kompilierte,
// und die Karte meldete „Zugangsdaten gespeichert“, ohne dass etwas beim Server ankam.

/// Die Felder von `livePorts` in `Components/Settings/State.fs` ohne Aufruf des gleichnamigen Endpoints. Ausgenommen sind die
/// Ports anderer Module und der Fokus.
let findUnwiredSettingsPorts (settingsState: string) : string list =
    let code = fst (lex settingsState)
    let record = Regex.Match(code, @"(?s)\blet\s+livePorts\s*:\s*SettingsPorts\s*=\s*\{(?<body>.*?)\n\}").Groups["body"].Value
    let fields = Regex.Matches(record, @"(?m)^\s*(?<name>[A-Z]\w+)\s*=\s*(?<call>[^\n]+)$") |> List.ofSeq
    if fields.IsEmpty then [ "livePorts" ]
    else
        fields
        |> List.filter (fun field -> not (List.contains field.Groups["name"].Value [ "Persons"; "ExpectedIncomes"; "Users"; "Notifications"; "FocusConsorsTan" ]))
        |> List.filter (fun field ->
            let name = field.Groups["name"].Value
            let endpoint = string (System.Char.ToLowerInvariant name[0]) + name.Substring 1
            not (Regex.IsMatch(field.Groups["call"].Value, $@"\bApi\.\w+\.{endpoint}\b")))
        |> List.map (fun field -> field.Groups["name"].Value)

[<Tests>]
let settingsPortsGuardTests =
    let source () =
        System.IO.File.ReadAllText(System.IO.Path.Combine(repoRoot, "src", "Client", "Components", "Settings", "State.fs"))
    testList "Struktur-Wächter: die Einstellungen im Client rufen die Endpoints des Servers" [
        testCase "Jeder Port ruft den gleichnamigen Endpoint" <| fun () ->
            Expect.isEmpty (findUnwiredSettingsPorts (source ())) "Anschlüsse"

        testCase "Gegenbeweis: ein Ersatz, ein vertauschter Endpoint und ein fehlender Record werden gemeldet" <| fun () ->
            let replaced (original: string) (replacement: string) =
                Expect.stringContains (source ()) original "der Ersatz trifft den Quelltext"
                (source ()).Replace(original, replacement)
            Expect.equal
                (findUnwiredSettingsPorts (replaced "async { return! Api.settings.saveConsorsCredentials credentials }" "async { return Ok () }"))
                [ "SaveConsorsCredentials" ]
                "leerer Ersatz"
            Expect.equal
                (findUnwiredSettingsPorts (replaced "Api.settings.testConsorsConnection ()" "Api.settings.testIngConnection ()"))
                [ "TestConsorsConnection" ]
                "falscher Endpoint"
            Expect.equal (findUnwiredSettingsPorts "let livePorts = ()") [ "livePorts" ] "kein Record"
    ]

// ============================================================================
// Kartennummern im öffentlichen Repo (banking-import-t76d4)
// ============================================================================

// Bis banking-import-t76d4 standen in ComdirectDecoderTests.fs Memos aus echten Kartenzahlungen mit einem maskierten
// Kartennummer-Fragment. Der Wächter durchsucht die versionierten Textdateien nach einer maskierten Kartennummer
// (vier Ziffern, zwei Ziffern, `XX`, `XXXX`, vier Ziffern) und nach einer Luhn-gültigen 16-stelligen Nummer in
// Vierergruppen. Lauter Nullen gelten als erfunden. Gemeldet werden Datei und Zeile, nie die Ziffern: die Ausgabe
// landet im JUnit-Bericht.

let private maskedCardNumber =
    Regex(@"(?<![0-9])([0-9]{4}) ?([0-9]{2})[Xx]{2} ?[Xx]{4} ?([0-9]{4})(?![0-9])")

// Buchstaben und Bindestrich davor oder dahinter schließen Teile einer Guid aus.
let private groupedCardNumber =
    Regex(@"(?<![0-9A-Za-z-])([0-9]{4})([ -])([0-9]{4})\2([0-9]{4})\2([0-9]{4})(?![0-9A-Za-z-])")

let private allZero (digits: string) = digits |> Seq.forall (fun c -> c = '0')

let private passesLuhn (digits: string) =
    let sum =
        digits
        |> Seq.rev
        |> Seq.mapi (fun i c ->
            let d = int c - int '0'
            if i % 2 = 1 then (let doubled = d * 2 in if doubled > 9 then doubled - 9 else doubled) else d)
        |> Seq.sum
    sum % 10 = 0

/// Zeilennummern (ab 1) in `text`, die eine maskierte oder eine Luhn-gültige Kartennummer tragen.
let findCardNumberLines (text: string) : int list =
    text.Replace("\r\n", "\n").Split('\n')
    |> Array.indexed
    |> Array.filter (fun (_, line) ->
        let masked =
            maskedCardNumber.Matches line
            |> Seq.exists (fun m -> not (allZero (m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value)))
        let grouped =
            groupedCardNumber.Matches line
            |> Seq.exists (fun m ->
                let digits = m.Groups[1].Value + m.Groups[3].Value + m.Groups[4].Value + m.Groups[5].Value
                not (allZero digits) && passesLuhn digits)
        masked || grouped)
    |> Array.map (fun (index, _) -> index + 1)
    |> Array.toList

/// Meldung je Treffer: Pfad und Zeile, ohne den Inhalt der Zeile.
let formatCardNumberHits (path: string) (lines: int list) : string list =
    lines |> List.map (fun line -> $"{path}:{line}")

// Die Task-Datei von banking-import-t76d4 nennt im Kriterium die Beispielform, gegen die der Wächter rot werden muss.
let private cardNumberAllowList : Regex list =
    [ Regex(@"^\.agentheim/board/banking-import/[a-z]+/banking-import-t76d4-[^/]*\.md$") ]

/// Versionierte Dateien unter `src/`, `scripts/`, `standards/` und `.agentheim/` (über `git ls-files`), ohne
/// Binärdateien (NUL-Byte). Pfad relativ zur Wurzel und Inhalt.
let private versionedTextFiles () : (string * string) list =
    let psi =
        Diagnostics.ProcessStartInfo(
            "git", "ls-files -z -- src scripts standards .agentheim",
            WorkingDirectory = repoRoot,
            RedirectStandardOutput = true,
            UseShellExecute = false)
    use proc = Diagnostics.Process.Start psi
    let output = proc.StandardOutput.ReadToEnd()
    proc.WaitForExit()
    if proc.ExitCode <> 0 then failwith $"git ls-files endete mit {proc.ExitCode}"
    output.Split('\000', StringSplitOptions.RemoveEmptyEntries)
    |> Array.toList
    |> List.filter (fun rel -> File.Exists(Path.Combine(repoRoot, rel)))
    |> List.choose (fun rel ->
        let bytes = File.ReadAllBytes(Path.Combine(repoRoot, rel))
        if Array.contains 0uy bytes then None else Some (rel, Encoding.UTF8.GetString bytes))

[<Tests>]
let cardNumberGuardTests =
    // Teile einer Nummer werden zur Laufzeit zusammengesetzt, damit diese Datei selbst keinen Treffer trägt.
    let join (parts: string list) (separator: string) = String.concat separator parts
    testList "Struktur-Wächter: keine Kartennummern im öffentlichen Repo (banking-import-t76d4)" [
        testCase "Keine versionierte Textdatei trägt eine maskierte oder Luhn-gültige Kartennummer" <| fun () ->
            let files = versionedTextFiles ()
            Expect.isGreaterThan files.Length 100 "Suchlauf findet die versionierten Dateien (Wächter gegen den Wächter)"
            let hits =
                files
                |> List.filter (fun (rel, _) -> not (cardNumberAllowList |> List.exists (fun r -> r.IsMatch rel)))
                |> List.collect (fun (rel, text) -> formatCardNumberHits rel (findCardNumberLines text))
            Expect.isEmpty hits "Kartennummer gefunden, durch erfundene Werte ersetzen (Nullen sind erlaubt)"

        testCase "Gegenbeweis: eine maskierte Kartennummer wird gefunden, auch ohne Leerzeichen und mit kleinem x" <| fun () ->
            let spaced = join [ "1234"; "56XX"; "XXXX"; "7890" ] " "
            Expect.equal (findCardNumberLines $"Karte Nr. {spaced} Kartenzahlung") [ 1 ] "mit Leerzeichen"
            Expect.equal (findCardNumberLines (join [ "1234"; "56XX"; "XXXX"; "7890" ] "")) [ 1 ] "ohne Leerzeichen"
            Expect.equal (findCardNumberLines (join [ "1234"; "56xx"; "xxxx"; "7890" ] " ")) [ 1 ] "kleines x"
            Expect.equal (findCardNumberLines $"erste\nzweite\n{spaced}") [ 3 ] "nennt die Zeile"

        testCase "Gegenbeweis: eine Luhn-gültige Nummer in Vierergruppen wird gefunden" <| fun () ->
            let groups = [ "4111"; "1111"; "1111"; "1111" ]
            Expect.equal (findCardNumberLines (join groups " ")) [ 1 ] "mit Leerzeichen"
            let dashed = join groups "-"
            Expect.equal (findCardNumberLines $"x\n{dashed}") [ 2 ] "mit Bindestrich"

        testCase "Gegenbeweis: Nullen, eine Luhn-ungültige Nummer und eine Guid sind kein Treffer" <| fun () ->
            Expect.isEmpty (findCardNumberLines (join [ "0000"; "00XX"; "XXXX"; "0000" ] " ")) "maskierte Nullen"
            Expect.isEmpty (findCardNumberLines (join [ "0000"; "0000"; "0000"; "0000" ] " ")) "Nullen in Gruppen"
            Expect.isEmpty (findCardNumberLines (join [ "4111"; "1111"; "1111"; "1112" ] " ")) "Luhn-ungültig"
            Expect.isEmpty (findCardNumberLines "3f2504e0-4f89-11d3-9a0c-0305e82c3301") "Guid"
            Expect.isEmpty (findCardNumberLines (join [ "abcd4111"; "1111"; "1111"; "1111abcdef01" ] "-")) "Guid mit Ziffernblöcken"

        testCase "Die Meldung nennt Datei und Zeile, nicht die Ziffern" <| fun () ->
            let masked = join [ "1234"; "56XX"; "XXXX"; "7890" ] " "
            let text = $"a\n{masked}"
            let messages = formatCardNumberHits "datei.txt" (findCardNumberLines text)
            Expect.equal messages [ "datei.txt:2" ] "Datei und Zeile"
            Expect.isFalse (messages |> List.exists (fun m -> m.Contains "7890")) "keine Ziffern der Nummer"
    ]

// ============================================================================
// Comdirect-Kennung beim Start verschlüsseln (banking-import-t76d4)
// ============================================================================

/// `Program.fs` verschlüsselt nach `Persistence.initializeDatabase` und vor `app.Run` den Bestand von Client-ID und
/// Benutzername der Comdirect. Das Verhalten prüft `SettingsSecretsTests.fs` über die Ports, hier nur der Anschluss.
let isComdirectIdentityEncryptionWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"Persistence\.initializeDatabase\s*\(\s*\)[\s\S]*?Persistence\.Settings\.encryptStoredComdirectIdentity\s*\(\s*\)[\s\S]*?app\.Run\s*\(")

[<Tests>]
let comdirectIdentityEncryptionWiringTests =
    testList "Struktur-Wächter: der Serverstart verschlüsselt die Comdirect-Kennung (banking-import-t76d4)" [
        testCase "Program.fs verschlüsselt den Bestand nach dem Anlegen der Datenbank" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isComdirectIdentityEncryptionWired program) "sonst bleibt der Bestand im Klartext"

        testCase "Gegenbeweis: fehlender, zu früher oder auskommentierter Aufruf wird erkannt" <| fun () ->
            let init = "Persistence.initializeDatabase()"
            let call = "Persistence.Settings.encryptStoredComdirectIdentity ()"
            let run = "app.Run()"
            Expect.isTrue (isComdirectIdentityEncryptionWired $"{init}\n{call}\n{run}") "richtig"
            Expect.isFalse (isComdirectIdentityEncryptionWired $"{init}\n{run}") "fehlt"
            Expect.isFalse (isComdirectIdentityEncryptionWired $"{call}\n{init}\n{run}") "vor dem Anlegen der Datenbank"
            Expect.isFalse (isComdirectIdentityEncryptionWired $"{init}\n{run}\n{call}") "nach app.Run"
            Expect.isFalse (isComdirectIdentityEncryptionWired $"{init}\n// {call}\n{run}") "nur im Kommentar"
    ]

// ============================================================================
// YNAB-Token und Standard-Budget beim Start löschen (ynab-sync-km6rx)
// ============================================================================

/// `Program.fs` löscht nach `Persistence.initializeDatabase` und vor `app.Run` einmal YNAB-Token und Standard-Budget
/// aus `settings`. Das Verhalten (Marke, zweiter Start) prüft `SettingsSecretsTests.fs`, hier nur der Anschluss.
let isYnabSecretsRemovalWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"Persistence\.initializeDatabase\s*\(\s*\)[\s\S]*?Persistence\.Settings\.removeStoredYnabSecrets\s*\(\s*\)[\s\S]*?app\.Run\s*\(")

[<Tests>]
let ynabSecretsRemovalWiringTests =
    testList "Struktur-Wächter: der Serverstart löscht YNAB-Token und Standard-Budget (ynab-sync-km6rx)" [
        testCase "Program.fs löscht die YNAB-Einstellungen nach dem Anlegen der Datenbank" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isYnabSecretsRemovalWired program) "sonst bleibt das YNAB-Token in der Datenbank liegen"

        testCase "Gegenbeweis: fehlender, zu früher, zu später oder auskommentierter Aufruf wird erkannt" <| fun () ->
            let init = "Persistence.initializeDatabase()"
            let call = "Persistence.Settings.removeStoredYnabSecrets ()"
            let run = "app.Run()"
            Expect.isTrue (isYnabSecretsRemovalWired $"{init}\n{call}\n{run}") "richtig"
            Expect.isFalse (isYnabSecretsRemovalWired $"{init}\n{run}") "fehlt"
            Expect.isFalse (isYnabSecretsRemovalWired $"{call}\n{init}\n{run}") "vor dem Anlegen der Datenbank"
            Expect.isFalse (isYnabSecretsRemovalWired $"{init}\n{run}\n{call}") "nach app.Run"
            Expect.isFalse (isYnabSecretsRemovalWired $"{init}\n// {call}\n{run}") "nur im Kommentar"
    ]

/// `Program.fs` löscht nach `Persistence.initializeDatabase` und vor `app.Run` einmal einen Schlüssel aus `settings`, den
/// keine Stelle mehr liest. Das Verhalten prüft `SettingsSecretsTests.fs`, hier nur der Anschluss.
let isSettingRemovalWired (removal: string) (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"Persistence\.initializeDatabase\s*\(\s*\)[\s\S]*?Persistence\.Settings\." + removal + @"\s*\(\s*\)[\s\S]*?app\.Run\s*\(")

[<Tests>]
let settingRemovalWiringTests =
    testList "Struktur-Wächter: der Serverstart löscht abgelöste Einstellungen" [
        // „ohne YNAB seit“ (ynab-sync-h9s8f), Flag-Farbe für „Lena fragen“ (ledger-p2hd0).
        for removal in [ "removeStoredWithoutYnabSince"; "removeStoredLenaFlagColor" ] do
            testCase $"Program.fs ruft {removal} nach dem Anlegen der Datenbank" <| fun () ->
                let program = serverSources "Program.fs" |> List.exactlyOne |> snd
                Expect.isTrue (isSettingRemovalWired removal program) "sonst bleibt der Wert in der Datenbank liegen"

            testCase $"Gegenbeweis {removal}: fehlender, zu früher, zu später oder auskommentierter Aufruf wird erkannt" <| fun () ->
                let init = "Persistence.initializeDatabase()"
                let call = $"Persistence.Settings.{removal} ()"
                let run = "app.Run()"
                let isWired = isSettingRemovalWired removal
                Expect.isTrue (isWired $"{init}\n{call}\n{run}") "richtig"
                Expect.isFalse (isWired $"{init}\n{run}") "fehlt"
                Expect.isFalse (isWired $"{call}\n{init}\n{run}") "vor dem Anlegen der Datenbank"
                Expect.isFalse (isWired $"{init}\n{run}\n{call}") "nach app.Run"
                Expect.isFalse (isWired $"{init}\n// {call}\n{run}") "nur im Kommentar"
    ]

// ============================================================================
// Umstieg der Regeln auf den Vorrang beim Start (categorization-a008q, ADR 0128)
// ============================================================================

/// `Program.fs` schreibt den Vorrang aus der bisherigen Reihenfolge nach dem Anlegen des Kassenbuchs (er liest Buchungen)
/// und vor `app.Run`. Das Verhalten (Marke, zweiter Start) prüft `RulePrecedenceMigrationTests.fs`, hier nur der Anschluss.
let isRulePrecedenceSeedWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"Ledger\.Persistence\.initializeLedgerSchema\s*\(\s*\)[\s\S]*?Server\.Rules\.PrecedenceMigration\.seedStoredPrecedence\s*\(\s*\)[\s\S]*?app\.Run\s*\(")

[<Tests>]
let rulePrecedenceSeedWiringTests =
    testList "Struktur-Wächter: der Serverstart übernimmt den Vorrang der Regeln" [
        testCase "Program.fs übernimmt den Vorrang nach dem Anlegen des Kassenbuchs" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isRulePrecedenceSeedWired program) "sonst wird jedes bisher entschiedene Paar zum Konflikt"

        testCase "Gegenbeweis: fehlender, zu früher, zu später oder auskommentierter Aufruf wird erkannt" <| fun () ->
            let init = "Ledger.Persistence.initializeLedgerSchema()"
            let call = "Server.Rules.PrecedenceMigration.seedStoredPrecedence ()"
            let run = "app.Run()"
            Expect.isTrue (isRulePrecedenceSeedWired $"{init}\n{call}\n{run}") "richtig"
            Expect.isFalse (isRulePrecedenceSeedWired $"{init}\n{run}") "fehlt"
            Expect.isFalse (isRulePrecedenceSeedWired $"{call}\n{init}\n{run}") "vor dem Anlegen des Kassenbuchs"
            Expect.isFalse (isRulePrecedenceSeedWired $"{init}\n{run}\n{call}") "nach app.Run"
            Expect.isFalse (isRulePrecedenceSeedWired $"{init}\n// {call}\n{run}") "nur im Kommentar"
    ]

// ============================================================================
// Befehle des Kassenbuchs trennen Ablehnung und Abbruch (ledger-y73w7, ledger-v8ejy)
// ============================================================================

/// Die Befehle, deren Aufruf über `Retry.sending` oder `Retry.sendingEach` läuft: an einer Buchung, für die Auswahl, „Neue
/// Buchung“ und die Entscheidungen im Durchgehen. Fragen und „Frage zurücknehmen“ gehen dort als Wert `call` hinein.
let private ledgerCommands =
    [ "setReviewMark"; "restoreReviewMark"; "setEntryCategory"; "setEntryTransfer"; "setEntryMemo"; "setEntryAmount"
      "setEntryPayee"; "setEntrySplits"; "setEntrySplitsWithAmount"; "discardCapturedBooking"; "deleteEntry"
      "restoreDeletedEntry"; "undoQuestion"; "setReviewMarkBatch"; "restoreReviewMarkBatch"; "setEntryCategoryBatch"
      "undoQuestionBatch"; "addLedgerBooking"; "confirmEntryIsNew"; "discardDuplicateEntry"; "restoreDiscardedDuplicate"
      "revokeCounterpartTakeover" ]

/// Aufrufe eines Befehls ohne `Retry.sending`, als „Zweig: Befehl“, und jede Stelle, die den Text einer Ausnahme als
/// Ablehnung weitergibt.
let mergedBrokenCalls (source: string) : string list =
    let code, _ = lex source
    let mutable branch = ""
    [ for line in code.Split '\n' do
          let start = Regex.Match(line, @"^\s*\|\s*(Run\w+)")
          if start.Success then branch <- start.Groups[1].Value
          for m in Regex.Matches(line, @"Api\.ledger\.(\w+)") do
              if List.contains m.Groups[1].Value ledgerCommands
                 && not (Regex.IsMatch(line, @"Retry\.sending(Each)?\s+\(?(fun [^>]*->\s*)?Api\.ledger\.")) then
                  $"{branch}: {m.Groups[1].Value}"
      for m in Regex.Matches(code, @"CallRefused\s*(\(|<\||\$)?\s*\(?Retry\.failureText|Retry\.failureText[^\n]*\|>\s*CallRefused") do
          $"Ausnahme als Ablehnung: {m.Value}" ]

[<Tests>]
let brokenCallTests =
    testList "Struktur-Wächter: Befehle des Kassenbuchs trennen Ablehnung und Abbruch (ledger-y73w7)" [
        testCase "jeder Befehl läuft über Retry.sending, keine Ausnahme wird zur Ablehnung" <| fun () ->
            let source = File.ReadAllText(Path.Combine(repoRoot, "src", "Client", "Components", "Ledger", "State.fs"))
            for command in ledgerCommands do
                Expect.stringContains source $"Api.ledger.{command}" "der Wächter sieht den Befehl"
            Expect.isEmpty (mergedBrokenCalls source) "Aufruf über Retry.sending"
            Expect.isEmpty (mergedBrokenCalls (File.ReadAllText(Path.Combine(repoRoot, "src", "Client", "Retry.fs")))) "Retry.sending selbst"

        testCase "Gegenbeweis: ein Aufruf über Cmd.OfAsync.either und eine Ausnahme als Ablehnung werden gemeldet" <| fun () ->
            let either =
                "    | RunSetMemo (entryId, text) ->\n        Cmd.OfAsync.either\n            (Api.ledger.setEntryMemo entryId)\n            text\n"
                + "            (Result.mapError CallRefused >> answer)\n            (fun ex -> answer (Error (CallRefused (Retry.failureText ex))))"
            Expect.equal
                (mergedBrokenCalls either)
                [ "RunSetMemo: setEntryMemo"; "Ausnahme als Ablehnung: CallRefused (Retry.failureText" ]
                "beides"
            Expect.equal
                (mergedBrokenCalls "    | RunCategoryBatch (selection, target) ->\n        Cmd.OfAsync.either\n            (Api.ledger.setEntryCategoryBatch selection)")
                [ "RunCategoryBatch: setEntryCategoryBatch" ]
                "auch für die Auswahl"
            for good in
                [ "    | RunSetMemo (entryId, text) ->\n        model, Retry.sending (Api.ledger.setEntryMemo entryId) text answer, NoOp"
                  "    | RunDeleteEntry entryId ->\n        model, Retry.sending Api.ledger.deleteEntry entryId answer, NoOp"
                  "            Retry.sendingEach (fun (previous, ids) -> Api.ledger.setEntryCategoryBatch (BatchPicked ids) previous)"
                  "    // Cmd.OfAsync.either (Api.ledger.setEntryMemo entryId)"
                  "            (fun ex -> answer (Error (CallBroken (failureText ex))))" ] do
                Expect.isEmpty (mergedBrokenCalls good) $"erlaubt: {good}"
    ]

// ============================================================================
// Roher Text einer Ausnahme im Client (infrastructure-wk8wp)
// ============================================================================

/// Records mit einem Feld `Message`, das ein Text für Roman ist (Props der DS-Bausteine, `Toast`).
let private messageRecords = set [ "props"; "item" ]

/// Stellen, die den Text einer Ausnahme verwenden statt `Retry.failureText`: `<name>.Message` an einem Wert, der kein
/// Record aus `messageRecords` ist, `_.Message`, und eine als Text gesetzte Ausnahme `ex` (`string ex`, `ex.ToString()`,
/// `$"{ex}"`). Auch in den Löchern interpolierter Texte.
let rawExceptionTexts (source: string) : string list =
    let code, literals = lex source
    let holes =
        literals
        |> List.filter (fun l -> l.Dollars > 0)
        |> List.collect (fun l -> [ for m in Regex.Matches(l.Text, @"\{[^{}]*\}") -> m.Value ])
    [ for text in code :: holes do
          for m in Regex.Matches(text, @"(?<![\w.])([a-z_][\w']*)\??\.Message\b") do
              if not (messageRecords.Contains m.Groups[1].Value) then m.Value
          for m in Regex.Matches(text, @"\bstring\s+\(?ex\b|\bex\.(ToString|StackTrace|InnerException|GetBaseException)\b|\bex\s*\|>\s*string\b|\{\s*ex\s*[:}]") do
              m.Value ]

[<Tests>]
let clientExceptionTextTests =
    testList "Client: kein roher Text einer Ausnahme" [
        test "Der Text einer Ausnahme geht nur über Retry.failureText in die Seite" {
            // Gegenbeweis: jede Schreibweise, die das englische „Http error (0) …“ zeigte, wird gemeldet.
            for bad in
                [ "(fun ex -> Loaded (Error ex.Message))"
                  "(fun error -> Lost error.Message)"
                  "with e -> Error (e.Message)"
                  "Result.mapError _.Message"
                  "Error $\"Nicht geladen: {ex.Message}\""
                  "Error $\"Nicht geladen: {ex}\""
                  "Error (string ex)"
                  "Error (ex.ToString ())" ] do
                Expect.equal (rawExceptionTexts bad).Length 1 $"erkannt: {bad}"
            for good in
                [ "(fun ex -> Loaded (Error (Retry.failureText ex)))"
                  "prop.text props.Message"
                  "Message = item.Message"
                  "(line: Feedback.Message)"
                  "// ex.Message"
                  "let text = \"ex.Message\"" ] do
                Expect.isEmpty (rawExceptionTexts good) $"erlaubt: {good}"

            let clientDir = Path.Combine(repoRoot, "src", "Client")
            let files =
                Directory.EnumerateFiles(clientDir, "*.fs", SearchOption.AllDirectories)
                |> Seq.map (fun p -> Path.GetRelativePath(clientDir, p).Replace('\\', '/'), File.ReadAllText p)
                |> Seq.filter (fun (rel, _) -> not ([ "bin/"; "obj/"; "fable_modules/" ] |> List.exists (fun (dir: string) -> rel.StartsWith dir)))
                |> Seq.toList
            Expect.isGreaterThan files.Length 50 "der Wächter sieht den Client"
            // `Retry.fs` schreibt den rohen Text in die Konsole, sonst nirgends hin.
            let retry, others = files |> List.partition (fun (rel, _) -> rel = "Retry.fs")
            Expect.equal (retry |> List.collect (snd >> rawExceptionTexts)) [ "ex.Message" ] "nur `logRaw`"
            let found = others |> List.collect (fun (rel, source) -> rawExceptionTexts source |> List.map (fun hit -> $"{rel}: {hit}"))
            Expect.isEmpty found "stattdessen Retry.failureText"
        }
    ]
