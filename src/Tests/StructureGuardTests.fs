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
      @"\b(?:YnabClient|ComdirectClient|ComdirectAuthSession)\s*\.", "externer Client"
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
      "Ledger/Persistence.fs", "askLenaSqlClause", "konstante Klausel für \"Rückfrage Lena\""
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

/// Der Dienst der Übernahme im Hintergrund (budgeting-dkjc5) bekommt den Live-Port, die Berliner Zone, die echte Uhr
/// und die echte Wartefunktion. Ein leerer Port, eine feste Uhr oder eine Wartefunktion ohne Warten kompilierten.
let isTakeoverWorkerWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"AddHostedService[\s\S]*?TakeoverWorker\(\s*Server\.Api\.liveTakeoverPort\s*,\s*berlinZone\s*,\s*\(fun\s*\(\)\s*->\s*System\.DateTime\.UtcNow\)\s*,\s*Server\.Budgeting\.TakeoverWorker\.sleep\s*\)")

/// Der Dienst der YNAB-Referenz (budgeting-r6c4t) bekommt den Live-Port, die Berliner Zone, die echte Uhr und die
/// echte Wartefunktion. Ein leerer Port, eine feste Uhr oder eine Wartefunktion ohne Warten kompilierten.
let isReferenceWorkerWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"AddHostedService[\s\S]*?ReferenceWorker\(\s*Server\.Api\.liveReferencePort\s*,\s*berlinZone\s*,\s*\(fun\s*\(\)\s*->\s*System\.DateTime\.UtcNow\)\s*,\s*Server\.Budgeting\.TakeoverWorker\.sleep\s*\)")

/// Der Dienst des automatischen Abrufs (banking-import-t4raw) bekommt den Takt mit den Live-Ports und den
/// Minutentakt. Ein leerer Takt oder ein anderer Abstand kompilierten.
let isAutoFetchWorkerWired (program: string) : bool =
    Regex.IsMatch(
        fst (lex program),
        @"AddHostedService[\s\S]*?AutoFetchWorker\(\s*Server\.Api\.runAutoFetch\s*,\s*Server\.AutoFetchWorker\.tickPeriod\s*\)")

/// `livePorts` trägt die Netzports, Tests dürfen ihn nicht anfassen (`NetworkCallGuardTests.fs`). Das
/// Verhalten von Speicher und Schlüsseln prüfen die Tests direkt, hier bleibt nur der Anschluss.
let isLivePortsStorageWired (session: string) : bool =
    Regex.IsMatch(
        fst (lex session),
        @"let livePorts\b[\s\S]*?\bRefresh = refreshTokensLive\b[\s\S]*?\bFetchTransactions = getTransactions\b[\s\S]*?\bFetchFirstTransactionsPage = getFirstTransactionsPage\b[\s\S]*?\bFetchBalances = getAccountBalances\b[\s\S]*?\bStore = liveConnectionStore\b[\s\S]*?\bLoadKeys = loadLiveApiKeys\b")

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

/// Die Feld-Push-Fabriken in `Api.fs`: Name, Typ des Pushs im Kassenbuch und der Aufruf in `YnabClient`.
let ynabPushFactories =
    [ "reviewMarkPush", "ReviewMarkPush", "updateReviewMark"
      "reviewMarkBatchPush", "ReviewMarkBatchPush", "updateReviewMarkBatch"
      "categoryPush", "CategoryPush", "updateCategory"
      "categoryBatchPush", "CategoryBatchPush", "updateCategoryBatch"
      "flagPush", "FlagPush", "updateFlag"
      "flagBatchPush", "FlagBatchPush", "updateFlagBatch"
      "memoPush", "MemoPush", "updateMemo"
      "payeePush", "PayeePush", "updatePayee"
      "amountPush", "AmountPush", "updateAmount" ]

/// Die Endpoints des Kassenbuchs mit Feld-Push (Review ledger-p4n7c): Endpoint, Fabrik und Befehl. Ein `None` statt
/// `push` kompilierte, und der Befehl schriebe still nur in BB.
let ledgerPushEndpoints =
    [ "setReviewMark", "reviewMarkPush", "setReviewMark"
      "restoreReviewMark", "reviewMarkPush", "restoreReviewMark"
      "retryReviewMarkWriteBack", "reviewMarkPush", "retryReviewMarkWriteBack"
      "setReviewMarkBatch", "reviewMarkBatchPush", "setReviewMarkBatch"
      "restoreReviewMarkBatch", "reviewMarkBatchPush", "restoreReviewMarkBatch"
      "setEntryCategory", "categoryPush", "setEntryCategory"
      "retryCategorizationWriteBack", "categoryPush", "retryCategorizationOrSplitWriteBack"
      "setEntryCategoryBatch", "categoryBatchPush", "setEntryCategoryBatch"
      "setLenaFlag", "flagPush", "setLenaFlag"
      "restoreFlag", "flagPush", "restoreFlag"
      "retryFlagWriteBack", "flagPush", "retryFlagWriteBack"
      "setLenaFlagBatch", "flagBatchPush", "setLenaFlagBatch"
      "restoreFlagBatch", "flagBatchPush", "restoreFlagBatch"
      "setEntryMemo", "memoPush", "setEntryMemo"
      "retryMemoWriteBack", "memoPush", "retryMemoWriteBack"
      "setEntryPayee", "payeePush", "setEntryPayee"
      "retryPayeeWriteBack", "payeePush", "retryPayeeWriteBack"
      "setEntryAmount", "amountPush", "setEntryAmount"
      "retryAmountWriteBack", "amountPush", "retryAmountWriteBack" ]

/// Die Endpoints des Kassenbuchs mit Split- oder Übertrags-Werkzeugen (ledger-h5d2n): Endpoint, die Bindungen
/// (Name und Fabrik), der Befehl, die Argumente nach `DateTime.UtcNow` und die Gegenbeweise, je Bindung die Argumente
/// mit `None` an ihrer Stelle. Ein `None` statt der Werkzeuge kompilierte, und der Befehl schriebe mit YNAB-Ziel still nur
/// in BB. `setEntryTransfer` bekommt dazu den Spiegel-Anstoß (F4, ledger-g6x1m): mit `ignore` an seiner Stelle
/// kompilierte er, der Befehl ist mit zählendem Anstoß getestet, die Übergabe im Endpoint erreicht kein Test.
let ledgerToolEndpoints =
    let split = "tools", "splitWriteTools"
    let transfer = "transfer", "transferWriteTools"
    [ "setEntryCategory", [ transfer ], "setEntryCategory", "push transfer", [ "push None" ]
      "setEntryTransfer", [ transfer ], "setEntryTransfer", "transfer Ledger.CommandHandlers.triggerMirrorInBackground",
      [ "None Ledger.CommandHandlers.triggerMirrorInBackground"; "transfer ignore" ]
      "setEntrySplits", [ split ], "setEntrySplits", "tools", [ "None" ]
      "setEntrySplitsWithAmount", [ split ], "setEntrySplitsWithAmount", "tools", [ "None" ]
      "retryCategorizationWriteBack", [ split; transfer ], "retryCategorizationOrSplitWriteBack", "push tools transfer", [ "push None transfer"; "push tools None" ]
      "setEntryAmount", [ split ], "setEntryAmount", "push (tools |> Option.map (fun t -> t.IsTrackingAccount))", [ "push None" ]
      "retryAmountWriteBack", [ split ], "retryAmountWriteBack", "push tools", [ "push None" ] ]

/// Ein Quelltext-Stück, das das Muster zu `ledgerToolEndpoints` erfüllt, mit den Argumenten `args`.
let private ledgerToolEndpointSource (endpoint: string) (bindings: (string * string) list) (command: string) (args: string) =
    let lets = bindings |> List.map (fun (name, factory) -> $"        let! {name} = {factory} ()\n") |> String.concat ""
    $"    {endpoint} = fun entryId -> async {{\n{lets}        return! Ledger.CommandHandlers.{command} DateTime.UtcNow {args} (Ledger.Events.EntryId entryId)\n    }}\n"

/// Die Lese-Endpoints des Kassenbuchs mit „wartet auf YNAB“ (ledger-w3r9d, ADR 0112 Punkt 4): jeder liest je Anfrage
/// einmal `ynabTargetActive ()` und gibt den Wert als ersten Parameter an seine Abfrage gleichen Namens. Ein festes
/// `true` oder `false` kompilierte, und ohne YNAB-Ziel stünde jede Buchung wieder als „noch nicht in YNAB“ da (oder mit
/// Ziel keine). Die Abfragen sind mit und ohne Ziel getestet, die Übergabe im Endpoint erreicht kein Test.
let ledgerReadEndpoints =
    [ "getLedgerEntriesForAccount"; "getLedgerEntriesPage"; "getEntriesNotInYnab"; "getLedgerEntry"; "getReviewQueue" ]

/// Die Muster zu `ledgerReadEndpoints` samt der Hilfe `ynabTargetActive` über die echten Einstellungen. Zwischen
/// `active` und dem Aufruf darf eine weitere Bindung stehen (der Schalter „ohne YNAB“ seit ledger-k2p9w); deren
/// Übergabe belegt ein Verhaltenstest auf Adapter-Ebene (`LedgerEntryRemovalTests`, `apiTests`).
let private ledgerReadWirings =
    @"\bynabTargetActive\s*\(\)\s*:\s*Async<bool>\s*=\s*async\s*\{\s*let!\s+target\s*=\s*YnabTarget\.readWith\s+Persistence\.Settings\.getSetting\s+return\s+target\.IsSome\s*\}"
    :: [ for endpoint in ledgerReadEndpoints ->
           $@"\b{endpoint}\s*=\s*fun\s+(?:\w+|\(\))\s*->\s*async\s*\{{\s*let!\s+active\s*=\s*ynabTargetActive\s*\(\)\s+(?:let!\s+\w+\s*=\s*[^\n]+\s+)?return!\s+Ledger\.QueryHandlers\.{endpoint}\s+active\b" ]

/// Ein Quelltext, der `ledgerReadWirings` erfüllt, für die Gegenbeweise.
let private ledgerReadWiringSource =
    "let private ynabTargetActive () : Async<bool> =\n    async {\n        let! target = YnabTarget.readWith Persistence.Settings.getSetting\n        return target.IsSome\n    }\n\n"
    + ([ for endpoint in ledgerReadEndpoints ->
           $"    {endpoint} = fun query -> async {{\n        let! active = ynabTargetActive ()\n        return! Ledger.QueryHandlers.{endpoint} active query\n    }}\n" ]
       |> String.concat "\n")

/// Die Muster aus `ledgerReadWirings`, die im Quelltext fehlen.
let findMissingLedgerReadWirings (api: string) : string list =
    let code = fst (lex api)
    ledgerReadWirings |> List.filter (fun pattern -> not (Regex.IsMatch(code, pattern)))

/// Die Endpoints sind Record-Felder in `Api.fs` und reichen Funktionswerte gleichen Typs durch. Ein
/// leerer Ersatz kompilierte, und der laufende Server ließe etwa bei geänderten Zugangsdaten den
/// gespeicherten Wert liegen. Jeder Eintrag ist die ganze Verdrahtung eines Felds.
let private apiWirings =
    [ @"\bgetSettings\s*=\s*fun\s*\(\)\s*->\s*readSettingsForClient\s+Persistence\.Settings\.getSetting\b"
      @"\bsaveComdirectCredentials\s*=\s*saveComdirectCredentialsWith\s+Persistence\.Settings\.getSetting\s+Persistence\.Settings\.setSetting\s+ComdirectAuthSession\.disconnect\b"
      // Speicherfehler der Einstellungen (ledger-nt03p): die `*With`-Wege sind mit werfendem Port getestet
      // (`SettingsSaveFailureTests`), hier bleibt der Anschluss an die echten Einstellungen und YNAB.
      @"\bsaveLenaFlagColor\s*=\s*saveLenaFlagColorWith\s+Ledger\.CommandHandlers\.saveLenaFlagColor\s*(?:\n\s*\n|\z)"
      @"\bsaveYnabToken\s*=\s*saveYnabTokenWith\s+\(fun\s*\(\)\s*->\s*YnabTarget\.withoutYnabWith\s+Persistence\.Settings\.getSetting\)\s+YnabClient\.getBudgets\s+Persistence\.Settings\.setSetting\s*(?:\n\s*\n|\z)"
      @"\bsetDefaultBudget\s*=\s*setDefaultBudgetWith\s+Persistence\.Settings\.setSetting\s*(?:\n\s*\n|\z)"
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
      // mit Fake-Ports für Bank und YNAB und dem In-Memory-Kassenbuch getestet, die Ports des Servers erreichen
      // Comdirect und YNAB nur im laufenden Dienst.
      // Comdirect bindet das YNAB-Konto unter `Ledger.QueryHandlers.importAccountSettingKey`. Dass `Resolve` das Konto
      // unter dem Schlüssel des Ziels liest, prüft das Verhalten (`adapterTests` in LedgerCashBookingTests). Seit
      // banking-import-rw1j5 (ADR 0110 Punkt 3) liest der Abruf die Kandidaten der Duplikatprüfung aus dem Kassenbuch;
      // dass dieser Port das Kassenbuch liest, prüft `DuplicateCandidateTests` am Verhalten.
      @"\bDuplicateCandidates\s*=\s*Ledger\.Persistence\.loadDuplicateCandidates\b"
      @"\bComplete\s*=\s*SyncSessionManager\.completeSession\b"
      @"\bTarget\s*=\s*liveImportTargetWith\s+Persistence\.Settings\.getSetting\s+Ledger\.QueryHandlers\.importAccountSettingKey\s+TriggerMirror\s*=\s*Ledger\.CommandHandlers\.triggerMirrorInBackground\b"
      @"\bBookImports\s*=\s*Ledger\.CommandHandlers\.pushBankImports\b"
      // Bankstand (banking-import-xg30v, ADR 0114): `fetchAndBook` ist mit Fake-Port und In-Memory-Kassenbuch getestet,
      // hier bleibt, dass der Abruf des Servers den Saldo per BankstandBeobachten ablegt.
      @"\bBankBalance\s*=\s*\{\s*Record\s*=\s*Ledger\.CommandHandlers\.recordBankBalance\s*;"
      // Ohne YNAB-Ziel kein Push (banking-import-m7b3z): `liveResolveTargetOfAccountWith` ist am Verhalten getestet
      // (ohne Token `None`), hier bleibt, dass der Push mit Ziel der echte Sammel-Push ist.
      @"\bOption\.map\s*\(fun\s+t\s*->\s*sendPrepared\s+t\.Token\s+t\.Budget\)"
      // Budget-Seite (budgeting-c5w2n): Die `*With`-Wege sind mit Fake-Ports getestet, die Ports des
      // Servers erreichen nur die Integrationstests hinter dem Schalter.
      @"\bFetchMonth\s*=\s*fun\s+monthKey\s*->\s*YnabClient\.getMonth\s+token\s+budgetId\s+monthKey\b"
      @"\bSetAssigned\s*=\s*fun\s+monthKey\s+categoryId\s+milliunits\s*->\s*YnabClient\.setAssigned\s+token\s+budgetId\s+monthKey\s+categoryId\s+milliunits\b"
      // Goals für die Target-Übernahme (budgeting-eh8xe): mit Fake-Port getestet, live nur im laufenden Server.
      @"\bFetchCategoryGoals\s*=\s*fun\s*\(\)\s*->\s*YnabClient\.getCategoryGoals\s+token\s+budgetId\b"
      // Goal schreiben (budgeting-e2z7v): Planung und Abläufe mit Fake-Port getestet, live nur im laufenden Server.
      @"\bWriteGoal\s*=\s*fun\s+categoryId\s+patch\s*->\s*YnabClient\.patchCategoryGoal\s+token\s+budgetId\s+categoryId\s+patch\b"
      @"\bliveBudgetApi\s*\(setting:[^)]*\)\s*\(berlinZone:[^)]*\)\s*:\s*BudgetApi\s*=\s*budgetApiWith\s+setting\s+livePort\s+liveFramePort\s+\(fun\s*\(\)\s*->\s*DateTime\.UtcNow\)\s+berlinZone\s*(?:\n\s*\n|\z)"
      @"\bbudgetApi\s*\(berlinZone:[^)]*\)\s*:\s*BudgetApi\s*=\s*liveBudgetApi\s+Persistence\.Settings\.getSetting\s+berlinZone\s*(?:\n\s*\n|\z)"
      @"\bRemoting\.fromValue\s+\(budgetApi\s+berlinZone\)"
      // Übernahme im Hintergrund (budgeting-dkjc5): Schritt und Schleife sind mit Fake-Ports getestet, der Port des
      // Servers erreicht YNAB nur im laufenden Dienst.
      @"\bSettings\s*=\s*fun\s*\(\)\s*->\s*ynabAccessWith\s+Persistence\.Settings\.getSetting\b"
      @"\bFetchMonths\s*=\s*fun\s+token\s+budgetId\s*->\s*YnabClient\.getMonths\s+token\s+budgetId\s*\n\s*FetchMonth\s*=\s*fun\s+token\s+budgetId\s+monthKey\s*->\s*YnabClient\.getMonth\s+token\s+budgetId\s+monthKey\b"
      @"\bLoadTakenOver\s*=\s*Budgeting\.Persistence\.loadTakenOverMonths\b"
      @"\bEnsureTakenOver\s*=\s*Server\.Budgeting\.CommandHandlers\.ensureTakenOver\b"
      // YNAB-Referenz (budgeting-r6c4t, budgeting-f9m2x): Lauf und Rücktests sind mit `referencePortWith` auf einer
      // eigenen Datenbank und einem Fake-Kassenbuch getestet, hier bleibt der Anschluss an die Datenbank der Anwendung,
      // die Settings, `GET /months/{m}`, `GET /months` und die Lese-Quellen des Kassenbuchs.
      @"\bliveReferencePort\s*:\s*Server\.Budgeting\.ReferenceWorker\.ReferencePort\s*=\s*Server\.Budgeting\.ReferenceWorker\.referencePortWith\s+Persistence\.getConnection\s+\(fun\s*\(\)\s*->\s*ynabAccessWith\s+Persistence\.Settings\.getSetting\)\s+\(fun\s+token\s+budgetId\s+monthKey\s*->\s*YnabClient\.getMonth\s+token\s+budgetId\s+monthKey\)\s+\(fun\s+token\s+budgetId\s*->\s*YnabClient\.getMonths\s+token\s+budgetId\)\s+liveLedgerInputPort\s*(?:\n\s*\n|\z)"
      @"\bliveLedgerInputPort\s*:\s*Server\.Budgeting\.QueryHandlers\.LedgerInputPort\s*=\s*\{\s*KnownCategories\s*=\s*fun\s*\(\)\s*->\s*async\s*\{\s*let!\s+names\s*=\s*Ledger\.Persistence\.loadCategoryNames\s*\(\)\s+in\s+return\s+names\s*\|>\s*Map\.keys\s*\|>\s*List\.ofSeq\s*\}\s+MonthlyActivity\s*=\s*Ledger\.QueryHandlers\.getMonthlyActivityByCategory\s+EntriesNotInYnab\s*=\s*Ledger\.Persistence\.loadEntriesNotLinkedToYnab\s+UncategorizedByMonth\s*=\s*Ledger\.QueryHandlers\.getUncategorizedByMonth\s+UncategorizedCountByMonth\s*=\s*Ledger\.QueryHandlers\.getUncategorizedCountByMonth\s+InflowFromOutsideByMonth\s*=\s*Ledger\.QueryHandlers\.getInflowFromOutsideByMonth\s+BalancesAtMonthEnds\s*=\s*Ledger\.QueryHandlers\.getAccountBalancesAtMonthEnds\s+FirstEntryDate\s*=\s*Ledger\.Persistence\.loadFirstEntryDate\s*\}"
      // Laufender Vergleich und BBs Werte auf der Budget-Seite (budgeting-q2h9k): `runningChainPortWith`, Lesen und
      // Nachziehen mit Kette sind auf einer eigenen Datenbank mit Fake-Kassenbuch getestet
      // (`BudgetRunningComparisonTests`), ebenso die Weitergabe der Kette in `Api.budgetMonthFor` und
      // `Api.syncBudgetMonthFor`. Hier bleibt der Anschluss an die Datenbank der Anwendung, das Kassenbuch, den
      // Berliner laufenden Monat und die Übergabe an `getBudgetMonth` (gemessen, siehe unten) und `syncBudgetMonth`. Beide lesen die Uhr je Aufruf
      // einmal (`clock`), Kettenende und Monat der Target-Übernahme kommen aus demselben Zeitpunkt.
      @"\bliveRunningChainPort\s*:\s*Server\.Budgeting\.QueryHandlers\.RunningChainPort\s*=\s*Server\.Budgeting\.QueryHandlers\.runningChainPortWith\s+Persistence\.getConnection\s+liveLedgerInputPort\s*(?:\n\s*\n|\z)"
      @"\blet\s+clock\s*\(\)\s*=\s*let\s+now\s*=\s*utcNow\s*\(\)\s+Server\.Budgeting\.Domain\.berlinToday\s+berlinZone\s+now\s*,\s*now\b"
      // BBs Kette der Seite und der Befehle ohne YNAB-Ziel aus derselben Quelle (budgeting-mz7gg): `bbChainSourceWith`
      // und `destinationWith` sind per Verhalten getestet (BudgetWithoutYnabTests), hier bleibt der Anschluss an die
      // Kette der Anwendung und an die Datenbank der Anwendung.
      @"\brunningChain\s*\(day:\s*DateOnly\)\s*:\s*Server\.Budgeting\.QueryHandlers\.RunningChainSource\s*=\s*bbChainSource\s+day\s*(?:\n\s*\n|\z|\s*\{)"
      @"\bbbChainSource\s*\(today:\s*DateOnly\)\s*:\s*Server\.Budgeting\.QueryHandlers\.RunningChainSource\s*=\s*bbChainSourceWith\s+liveRunningChainPort\s+today\s*(?:\n\s*\n|\z)"
      @"\bdestinationWith\s+liveRunningChainPort\s+Persistence\.getConnection\s+target\s+portFor\s+today\s*(?:\n\s*\n|\z)"
      // Ladezeit im Server-Log (budgeting-j0n8b): Lesen und Targets prüfen bauen die Kette dieser Anfrage gemessen aus
      // `timedBbChainSource` mit eigenem Timer. Dass jedes Feld genau eine Zeile schreibt, prüft
      // `BudgetReadTimingTests` am Verhalten; hier bleibt der Anschluss an Datenbank und Kassenbuch der Anwendung.
      @"\blet\s+day\s*,\s*now\s*=\s*clock\s*\(\)\s+let\s+timer\s*=\s*newTimer\s*\(\)"
      @"\bbudgetMonthFor\s+target\s+monthKeyText\s+portFor\s+\(timedBbChainSource\s+timer\s+day\)\s+day\s+now\b"
      @"\btimedBbChainSource\s*\(timer:\s*Server\.Budgeting\.ReadTiming\.ReadTimer\)\s*\(today:\s*DateOnly\)\s*:\s*Server\.Budgeting\.QueryHandlers\.RunningChainSource\s*=\s*bbChainSourceWith\s+\(Server\.Budgeting\.QueryHandlers\.runningChainPortTimedWith\s+timer\s+Persistence\.getConnection\s+\(Server\.Budgeting\.QueryHandlers\.timedLedgerInput\s+timer\s+liveLedgerInputPort\)\)\s+today\s*(?:\n\s*\n|\z)"
      @"\bbbTargetCheckPort\s+\(timedBbChainSource\s+timer\s+day\)\)\s+day\)"
      @"\blet\s+day\s*,\s*now\s*=\s*clock\s*\(\)\s+return!\s+syncBudgetMonthFor\s+target\s+monthKeyText\s+portFor\s+framePortFor\s+\(runningChain\s+day\)\s+day\s+now\b"
      // Schalter „ohne YNAB“ (ynab-sync-t62zr): `retryPushToYnabWith`, `testYnabConnectionWith`, `saveYnabTokenWith` und `withYnabToken` sind
      // mit Fake-Einstellungen und werfenden YNAB-Ports getestet (WithoutYnabSwitchTests), hier bleibt der Anschluss an
      // die echten Einstellungen und den echten Client.
      @"\bretryPushToYnab\s*=\s*fun\s+entryId\s*->\s*retryPushToYnabWith\s+\(fun\s*\(\)\s*->\s*YnabTarget\.resolveWith\s+Persistence\.Settings\.getSetting\)\s+\(entryPushFor\s+\(YnabClient\.createTransactionOn\s+YnabClient\.sharedHttpClient\)\)\s+Ledger\.CommandHandlers\.mirrorYnabBudget\s+entryId\b"
      @"\btestYnabConnection\s*=\s*fun\s*\(\)\s*->\s*testYnabConnectionWith\s+Persistence\.Settings\.getSetting\s+YnabClient\.getBudgets\s+YnabClient\.getBudgetWithAccounts\b"
      @"\bgetBudgets\s*=\s*fun\s*\(\)\s*->\s*withYnabToken\s+Persistence\.Settings\.getSetting\s+YnabClient\.getBudgets\b"
      // Umschalten auf „ohne YNAB“ (ynab-sync-f21nv): `LeaveYnab.leaveYnabWith` ist mit eigener Datenbank, Fake-Spiegel und
      // Fake-Stand getestet (LeaveYnabTests), hier bleibt der Anschluss an die Datenbank der App, den Spiegel von „Jetzt
      // spiegeln“, das echte Kassenbuch, die echte Uhr und den Berliner Monat.
      @"\bleaveYnab\s*=\s*fun\s+withLastMirror\s*->\s*leaveYnabApiWith\s+Persistence\.getConnection\s+Ledger\.CommandHandlers\.mirrorYnabBudget\s+Server\.Budgeting\.CommandHandlers\.liveLedgerActivityPort\s+\(fun\s*\(\)\s*->\s*DateTime\.UtcNow\)\s+berlinZone\s+withLastMirror\s*(?:\n\s*\n|\z)"
      @"\bgetBudgetDetails\s*=\s*fun\s+budgetId\s*->\s*withYnabToken\s+Persistence\.Settings\.getSetting\s+\(fun\s+token\s*->\s*YnabClient\.getBudgetWithAccounts\s+token\s+budgetId\)"
      // Erneut senden und Import-Ziel (ledger-bk3q8): die `*With`-Wege sind mit Fake-Ports getestet, die Ports des
      // Servers erreichen YNAB nur im laufenden Dienst. Quick Add samt Ports ist mit ledger-ea70s entfallen.
      // „Ist neu“ (banking-import-m7b3z): `confirmEntryIsNewWith` ist mit Fake-POST und leerem Token getestet, hier
      // bleibt der Anschluss an die echten Einstellungen, den echten POST und den Spiegel.
      @"\bconfirmEntryIsNew\s*=\s*fun\s+entryId\s*->\s*confirmEntryIsNewWith\s+Persistence\.Settings\.getSetting\s+\(YnabClient\.createTransactionOn\s+YnabClient\.sharedHttpClient\)\s+Ledger\.CommandHandlers\.triggerMirrorInBackground\s+DateTime\.UtcNow\s+entryId\b"
      // Buchung erfassen und Rückgängig (ledger-at63w): `addLedgerBookingWith`, `discardCapturedBookingWith` und die
      // Abfragen sind mit Fake-Ports getestet, die Ports des Servers erreichen YNAB nur im laufenden Dienst.
      @"\baddLedgerBooking\s*=\s*fun\s+request\s*->\s*addLedgerBookingWith\s+liveLedgerBookingPorts\s+\(liveBerlinDay\s*\(\)\)\s+DateTime\.UtcNow\s+request\b"
      @"\bdiscardCapturedBooking\s*=\s*fun\s+entryId\s*->\s*discardCapturedBookingWith\s+liveLedgerBookingPorts\s+DateTime\.UtcNow\s+entryId\b"
      @"\bledgerBookingPortsOn\s*\(http:\s*System\.Net\.Http\.HttpClient\)\s*:\s*LedgerBookingPorts\s*=\s*\{\s*Setting\s*=\s*Persistence\.Settings\.getSetting\s+LoadYnabCategories\s*=\s*YnabClient\.getCategories\s+LoadYnabPayees\s*=\s*YnabClient\.getPayees\s+Push\s*=\s*YnabClient\.createTransactionOn\s+http\s+None\s+None\s+Delete\s*=\s*YnabClient\.deleteTransaction\s+NewEntryId\s*=\s*Ledger\.Events\.newEntryId\s+TriggerMirror\s*=\s*Ledger\.CommandHandlers\.triggerMirrorInBackground\s*\}"
      @"\bliveLedgerBookingPorts\s*:\s*LedgerBookingPorts\s*=\s*ledgerBookingPortsOn\s+YnabClient\.sharedHttpClient\s*(?:\n\s*\n|\z)"
      // Buchung löschen und Rückgängig (ledger-z6sya): `deleteEntryWith` und `restoreDeletedEntryWith` sind mit Fake-Ports
      // getestet, die Ports des Servers erreichen YNAB nur im laufenden Dienst.
      @"\bdeleteEntry\s*=\s*fun\s+entryId\s*->\s*deleteEntryWith\s+liveEntryDeletionPorts\s+DateTime\.UtcNow\s+entryId\b"
      @"\brestoreDeletedEntry\s*=\s*fun\s+entryId\s*->\s*restoreDeletedEntryWith\s+liveEntryDeletionPorts\s+DateTime\.UtcNow\s+entryId\b"
      // Split-Schreibweg (ledger-f8bjm, Review rv3): `TriggerMirror` stößt nach einem 409 auf den Ersatz-POST den Spiegel an;
      // die Befehle sind mit einem zählenden Fake-Port getestet, der Port des Servers startet einen echten Spiegel-Lauf.
      @"\bDelete\s*=\s*fun\s+ynabTransactionId\s*->\s*YnabClient\.deleteTransaction\s+token\s+budget\s+ynabTransactionId\s+Create\s*=\s*fun\s+replacement\s*->\s*createReplacementWithLedgerPayees\s+token\s+budget\s+replacement\s+TriggerMirror\s*=\s*Ledger\.CommandHandlers\.triggerMirrorInBackground\s*\}"
      @"\bliveEntryDeletionPorts\s*:\s*EntryDeletionPorts\s*=\s*\{\s*Setting\s*=\s*Persistence\.Settings\.getSetting\s+Delete\s*=\s*YnabClient\.deleteTransaction\s+Create\s*=\s*createReplacementWithLedgerPayees\s+TriggerMirror\s*=\s*Ledger\.CommandHandlers\.triggerMirrorInBackground\s*\}"
      // Übertrags-Payees beim Push eines Splits und einer Neuanlage (ledger-a7k4t): `transferPayeesWith` samt Rückfall ist
      // mit zählendem Payee-Port getestet, `loadKnownTransferPayees` gegen In-Memory-SQLite. Hier bleibt der Anschluss:
      // ohne ihn ginge jeder Push mit Übertrag wieder über YNABs Payee-Liste.
      @"\blet!\s+known\s*=\s*Ledger\.CommandHandlers\.loadKnownTransferPayees\s*\(\)\s+return!\s+YnabClient\.createReplacement\s+known\s+token\s+budget\s+replacement\b"
      @"\blet!\s+known\s*=\s*Ledger\.CommandHandlers\.loadKnownTransferPayees\s*\(\)\s+return!\s+YnabClient\.updateSplits\s+known\s+token\s+budget\s+ynabTransactionId\s+splits\b"
      // Rückfall für ein Übertrags-Ziel ohne gespeicherte Payee beim Setzen, Erneut senden und Erfassen (Review
      // ledger-a7k4t): `withTransferPayeeFallback` ist mit zählendem Payee-Port getestet, hier bleibt der Anschluss.
      // Seit ledger-t8k2h nur mit YNAB-Ziel (`ynab` in `addLedgerBookingWith`).
      @"\bFetchPayees\s*=\s*ynab\s*\(fun\s+token\s+budget\s*\(\)\s*->\s*ports\.LoadYnabPayees\s+token\s+budget\)"
      @"\bFetchPayees\s*=\s*fun\s*\(\)\s*->\s*YnabClient\.getPayees\s+token\s+budget\b"
      @"\bgetLedgerBookingDefaultsWith\s+Persistence\.Settings\.getSetting\s+liveBerlinZone\.Value\s+DateTime\.UtcNow\b"
      @"\bgetBookingCategoryForPayeeWith\s+Ledger\.Persistence\.loadLastPayeeCategory\s+Persistence\.Rules\.getAllRules\s+payee\b"
      // Kategorien verwalten (budgeting-pscgb, budgeting-w6s2a): `categoryApiWith` und die Befehle sind mit Fake-Port auf
      // eigener Datenbank getestet (CategoryAdminTests), der Port des Servers erreicht YNAB nur im laufenden Dienst. Er hat
      // nur noch die vier Schreibaufrufe; gelesen wird BBs Kategorienliste.
      @"\bCreateCategory\s*=\s*fun\s+groupId\s+name\s*->\s*YnabClient\.createCategory\s+token\s+budgetId\s+groupId\s+name\b"
      @"\bUpdateCategory\s*=\s*fun\s+categoryId\s+patch\s*->\s*YnabClient\.patchCategory\s+token\s+budgetId\s+categoryId\s+patch\b"
      @"\bCreateGroup\s*=\s*fun\s+name\s*->\s*YnabClient\.createCategoryGroup\s+token\s+budgetId\s+name\b"
      @"\bUpdateGroup\s*=\s*fun\s+groupId\s+name\s*->\s*YnabClient\.updateCategoryGroup\s+token\s+budgetId\s+groupId\s+name\b"
      // budgeting-w6s2a: die Seite der laufenden App auf der Datenbank der Anwendung, mit dem Kassenbuch für BBs Verfügbar
      // beim Deaktivieren, Guids von BB ohne YNAB-Ziel, der echten Uhr und dem Berliner Kalender.
      @"\bcategoryApi\s*\(berlinZone:[^)]*\)\s*:\s*CategoryApi\s*=\s*categoryApiWith\s+Persistence\.Settings\.getSetting\s+liveCategoryAdminPort\s+Persistence\.getConnection\s+Server\.Budgeting\.CommandHandlers\.liveLedgerActivityPort\s+Guid\.NewGuid\s+\(fun\s*\(\)\s*->\s*DateTime\.UtcNow\)\s+berlinZone\s*(?:\n\s*\n|\z)"
      @"\bRemoting\.fromValue\s+\(categoryApi\s+berlinZone\)"
      // Kategorie-Picker aus BBs Kategorienliste (budgeting-h5n8x): `categoryPickerWith` ist auf eigener Datenbank mit
      // Fake-Kassenbuch getestet (CategoryPickerListTests), hier bleibt der Anschluss an die Datenbank der Anwendung, das
      // Kassenbuch (für die Kette und die Aktivität, budgeting-mz7gg), die Uhr und den Berliner Kalender.
      @"\bgetCategories\s*=\s*fun\s+_\s*->\s*categoryPickerWith\s+Persistence\.getConnection\s+liveLedgerInputPort\s+Server\.Budgeting\.CommandHandlers\.liveLedgerActivityPort\s+DateTime\.UtcNow\s+liveBerlinZone\.Value\s*(?:\n\s*\n|\z)"
      // Rahmen der Budget-Seite (budgeting-yx51n): `QueryHandlers.frame` ist mit Fake-Ports getestet, YNAB fragt der
      // Port des Servers nur ohne YNAB-Stand. Die Felder, die die Datenbank lesen, belegt ein Verhaltenstest.
      @"\bFetchMonths\s*=\s*fun\s*\(\)\s*->\s*YnabClient\.getMonths\s+token\s+budgetId\b"
      @"\bFetchCategoryPlacements\s*=\s*fun\s*\(\)\s*->\s*YnabClient\.getCategoryPlacements\s+token\s+budgetId\b"
      // Automatisch abrufen (banking-import-t4raw): `runAutoFetchWith` ist mit Fake-Ports für Bank und YNAB und dem
      // In-Memory-Kassenbuch getestet, `latestFinishedStartedAt` auf der In-Memory-SQLite, `saveSyncSettingsWith` mit
      // einem Fake-Speicher. Die Ports des Servers erreichen Comdirect und YNAB nur im laufenden Dienst.
      @"\bsaveSyncSettings\s*=\s*saveSyncSettingsWith\s+Persistence\.Settings\.setSetting\b"
      @"\bliveAutoFetchPorts\s*:\s*BankImport\.AutoFetchPorts\s*=\s*\{\s*Import\s*=\s*liveImportPorts\s+LoadSchedule\s*=\s*fun\s*\(\)\s*->\s*async\s*\{\s*let!\s+settings\s*=\s*loadAppSettings\s*\(\)\s*return\s*\{\s*Enabled\s*=\s*settings\.Sync\.AutoFetchEnabled\s*;\s*IntervalMinutes\s*=\s*settings\.Sync\.AutoFetchIntervalMinutes\s*\}\s*\}\s*LatestFetch\s*=\s*Persistence\.SyncSessions\.latestFinishedStartedAt\s+Log\s*=\s*eprintfn\s+\x01\d+\x02\s*\}"
      @"\brunAutoFetch\s*\(\)\s*:\s*Async<unit>\s*=\s*BankImport\.runAutoFetchWith\s+liveAutoFetchPorts\s*\|>\s*Async\.Ignore\s*(?:\n\s*\n|\z)" ]
    // Die neun Feld-Push-Fabriken des Kassenbuchs (ledger-p4n7c, ADR 0112; vorher Memo und Payee, Review-Fund zu
    // ledger-fxt09): `ynabPushWith` ist mit Fake-Settings getestet, die Befehle mit Fake-Push und ohne YNAB-Ziel; der
    // Push des Servers erreicht YNAB nur im laufenden Dienst. Jede Fabrik liest die echten Einstellungen über
    // `ynabPushWith` und ruft genau ihren `YnabClient.update*`.
    @ [ for name, pushType, call in ynabPushFactories ->
          $@"\b{name}\s*\(\)\s*:\s*Async<Ledger\.CommandHandlers\.{pushType}\s+option>\s*=\s*ynabPushWith\s+Persistence\.Settings\.getSetting\s+\(fun\s+token\s+budgetId\s*->\s*YnabClient\.{call}\s+token\s+budgetId\)\s*(?:\n\s*\n|\z)" ]
    // Je Endpoint mit Feld-Push (Review ledger-p4n7c): der Push kommt aus seiner Fabrik und geht als `push` an den
    // Befehl. Die Befehle sind mit und ohne YNAB-Ziel getestet, die Übergabe im Endpoint erreicht kein Test.
    @ [ for endpoint, factory, command in ledgerPushEndpoints ->
          $@"\b{endpoint}\s*=\s*fun\b[^{{}}]*\{{[^{{}}]*?\blet!\s+push\s*=\s*{factory}\s*\(\)[^{{}}]*?\bLedger\.CommandHandlers\.{command}\s+DateTime\.UtcNow\s+push\b" ]
    // Split- und Übertrags-Werkzeuge (ledger-h5d2n): `ynabPushWith` ist mit Fake-Einstellungen und werfendem
    // `connected` getestet (LedgerPayeeTests), die Befehle mit und ohne YNAB-Ziel. Hier bleibt der Anschluss an die
    // echten Einstellungen, der Typ `option` und je Endpoint die Übergabe der Werkzeuge an den Befehl.
    @ [ for kind in [ "Split"; "Transfer" ] ->
          $@"\b{kind.ToLowerInvariant()}WriteTools\s*\(\)\s*:\s*Async<Ledger\.CommandHandlers\.{kind}WriteTools\s+option>\s*=\s*ynabPushWith\s+Persistence\.Settings\.getSetting\s+connected{kind}WriteTools\s*(?:\n\s*\n|\z)" ]
    @ [ for endpoint, bindings, command, args, _ in ledgerToolEndpoints ->
          let lets =
              bindings
              |> List.map (fun (name, factory) -> $@"[^{{}}]*?\blet!\s+{name}\s*=\s*{factory}\s*\(\)")
              |> String.concat ""
          let argsPattern = Regex.Escape(args).Replace(@"\ ", @"\s+")
          $@"\b{endpoint}\s*=\s*fun\b[^{{}}]*\{{{lets}[^{{}}]*?\bLedger\.CommandHandlers\.{command}\s+DateTime\.UtcNow\s+{argsPattern}(?=\s)" ]
    // Lese-Endpoints mit „wartet auf YNAB“ (ledger-w3r9d).
    @ ledgerReadWirings

/// Bobs Push in `BotApi.liveDepsOn` (ledger-bk3q8, ledger-ay81j, ledger-c9j4q): `botPushOn` mit dem Client der Fabrik,
/// das YNAB-Ziel aus den echten Einstellungen (`Setting = Persistence.Settings.getSetting`), `liveDeps` mit dem
/// gemeinsamen Client. Den Push selbst (Konto, Request, ohne import_id, Token und Budget aus dem Ziel) belegt ein
/// Fake-Handler am Rumpf (LedgerCashBookingTests), den Fall ohne Ziel BotApiTests; hier nur die Verdrahtung. Bobs
/// Kategorien kommen seit ledger-b3q6w aus BBs Kategorienliste ohne YNAB; diesen Anschluss belegt BotApiTests per
/// Verhalten gegen die Datenbank („die echte Umgebung liest BBs Kategorienliste aus der Datenbank“).
let isBotPushWired (bot: string) : bool =
    let code = fst (lex bot)
    // Nur innerhalb des Records von `liveDepsOn`: bis zur schließenden Klammer auf der Einrückung der öffnenden. Ein
    // Eintrag in einem späteren Record zählt nicht (Review ledger-c9j4q). Innere Klammern wie `Ok { … }` stehen nicht
    // am Zeilenanfang und beenden die Suche nicht.
    let liveDepsOn =
        @"\bliveDepsOn\s*\(berlinZone:\s*TimeZoneInfo\)\s*\(http:\s*System\.Net\.Http\.HttpClient\)\s*:\s*BotDeps\s*=\s*\n([ \t]*)\{(?:(?!\n\1\})[\s\S])*?"
    Regex.IsMatch(code, liveDepsOn + @"\bSetting\s*=\s*Persistence\.Settings\.getSetting[ \t]*\n")
    && Regex.IsMatch(code, liveDepsOn + @"\bPush\s*=\s*botPushOn\s+http[ \t]*\n")
    && Regex.IsMatch(code, @"\bliveDeps\s*\(berlinZone:\s*TimeZoneInfo\)\s*:\s*BotDeps\s*=\s*liveDepsOn\s+berlinZone\s+Server\.YnabClient\.sharedHttpClient\s*(?:\n|\z)")

/// Der Spiegel-Lauf des Servers (`mirrorYnabBudget`, alle drei Auslöser aus ADR 0014) fragt das YNAB-Ziel samt Schalter
/// „ohne YNAB“ aus den echten Einstellungen und läuft mit den echten Abrufen (ynab-sync-t62zr). `mirrorYnabBudgetWith`
/// ist mit Fake-Einstellungen und werfendem Lauf getestet (WithoutYnabSwitchTests).
let isMirrorOnLiveSettings (code: string) : bool =
    Regex.IsMatch(
        fst (lex code),
        @"\blet\s+mirrorYnabBudget\s*\(\)\s*:\s*Async<Result<MirrorRunSummary,\s*string>>\s*=\s*mirrorYnabBudgetWith\s+Core\.Settings\.getSetting\s+\(fun\s+target\s*->\s*runMirrorGuarded\s+DateTime\.UtcNow\s+\(liveMirrorFetchers\s+target\.Token\s+target\.Budget\)\s+target\.Budget\)"
    )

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

        testCase "Program.fs registriert die Übernahme im Hintergrund mit Live-Port, echter Uhr und echtem Warten" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isTakeoverWorkerWired program) "sonst übernimmt niemand die älteren Monate"

        testCase "Program.fs registriert die YNAB-Referenz mit Live-Port, echter Uhr und echtem Warten" <| fun () ->
            let program = serverSources "Program.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isReferenceWorkerWired program) "sonst liest niemand die Referenz und es gibt keinen Rücktest"

        testCase "Gegenbeweis: eine falsch verdrahtete YNAB-Referenz wird erkannt" <| fun () ->
            let registered (port: string) (clock: string) (delay: string) =
                $"builder.Services.AddHostedService(fun _ ->\n    new Server.Budgeting.ReferenceWorker.ReferenceWorker(\n        {port},\n        berlinZone,\n        {clock},\n        {delay}))"
            let port = "Server.Api.liveReferencePort"
            let clock = "(fun () -> System.DateTime.UtcNow)"
            let sleep = "Server.Budgeting.TakeoverWorker.sleep"
            Expect.isTrue (isReferenceWorkerWired (registered port clock sleep)) "richtig verdrahtet"
            Expect.isFalse (isReferenceWorkerWired (registered "fakePort" clock sleep)) "anderer Port"
            Expect.isFalse (isReferenceWorkerWired (registered port "(fun () -> System.DateTime.MinValue)" sleep)) "feste Uhr"
            Expect.isFalse (isReferenceWorkerWired (registered port clock "(fun _ -> async.Return ())")) "Warten ohne Warten"
            Expect.isFalse (isReferenceWorkerWired $"// {registered port clock sleep}") "nur im Kommentar"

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

        testCase "Gegenbeweis: eine falsch verdrahtete Übernahme im Hintergrund wird erkannt" <| fun () ->
            let registered (port: string) (clock: string) (delay: string) =
                $"builder.Services.AddHostedService(fun _ ->\n    new Server.Budgeting.TakeoverWorker.TakeoverWorker(\n        {port},\n        berlinZone,\n        {clock},\n        {delay}))"
            let port = "Server.Api.liveTakeoverPort"
            let clock = "(fun () -> System.DateTime.UtcNow)"
            let sleep = "Server.Budgeting.TakeoverWorker.sleep"
            Expect.isTrue (isTakeoverWorkerWired (registered port clock sleep)) "richtig verdrahtet"
            Expect.isFalse (isTakeoverWorkerWired (registered "fakePort" clock sleep)) "anderer Port"
            Expect.isFalse (isTakeoverWorkerWired (registered port "(fun () -> System.DateTime.MinValue)" sleep)) "feste Uhr"
            Expect.isFalse (isTakeoverWorkerWired (registered port clock "(fun _ -> async.Return ())")) "Warten ohne Warten"
            Expect.isFalse (isTakeoverWorkerWired $"// {registered port clock sleep}") "nur im Kommentar"

        testCase "die Ports des Servers nutzen den echten Speicher und die echten Schlüssel" <| fun () ->
            let session = serverSources "ComdirectAuthSession.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isLivePortsStorageWired session) "sonst wird nichts gespeichert oder jeder Wert beim Start gelöscht"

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

        testCase "der Spiegel-Lauf des Servers fragt das YNAB-Ziel aus den echten Einstellungen" <| fun () ->
            let handlers = serverSources "CommandHandlers.fs" |> List.find (fun (path, _) -> path = "Ledger/CommandHandlers.fs") |> snd
            Expect.isTrue (isMirrorOnLiveSettings handlers) "sonst spiegelt der Server auch ohne YNAB oder nie"

        testCase "Gegenbeweis: ein Spiegel-Lauf an fremden Einstellungen oder ohne den echten Lauf wird gemeldet" <| fun () ->
            let real =
                "let mirrorYnabBudget () : Async<Result<MirrorRunSummary, string>> =\n    mirrorYnabBudgetWith Core.Settings.getSetting (fun target ->\n        runMirrorGuarded DateTime.UtcNow (liveMirrorFetchers target.Token target.Budget) target.Budget)\n"
            Expect.isTrue (isMirrorOnLiveSettings real) "richtig"
            for original, replacement, label in
                [ "mirrorYnabBudgetWith Core.Settings.getSetting", "mirrorYnabBudgetWith (fun _ -> async.Return (Some \"t\"))", "fremde Einstellungen"
                  "runMirrorGuarded DateTime.UtcNow (liveMirrorFetchers", "runMirrorGuarded DateTime.UtcNow (fakeFetchers", "fremde Abrufe" ] do
                Expect.isFalse (isMirrorOnLiveSettings (real.Replace(original, replacement))) label
            Expect.isFalse (isMirrorOnLiveSettings $"// {real}") "nur im Kommentar"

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
                  "saveLenaFlagColor = saveLenaFlagColorWith Ledger.CommandHandlers.saveLenaFlagColor\n"
                  "saveYnabToken = saveYnabTokenWith (fun () -> YnabTarget.withoutYnabWith Persistence.Settings.getSetting) YnabClient.getBudgets Persistence.Settings.setSetting\n"
                  "setDefaultBudget = setDefaultBudgetWith Persistence.Settings.setSetting\n"
                  "setDefaultAccount = setDefaultAccountWith Persistence.Settings.setSetting\n"
                  "    setQuickAddAccount = setQuickAddAccountWith Persistence.Settings.setSetting\n}\n"
                  "DuplicateCandidates = Ledger.Persistence.loadDuplicateCandidates\n"
                  "Complete = SyncSessionManager.completeSession\n"
                  "Target = liveImportTargetWith Persistence.Settings.getSetting Ledger.QueryHandlers.importAccountSettingKey\n    TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground\n"
                  "BookImports = Ledger.CommandHandlers.pushBankImports\n"
                  "BankBalance = { Record = Ledger.CommandHandlers.recordBankBalance; Log = eprintfn \"%s\" }\n"
                  "Push = target |> Option.map (fun t -> sendPrepared t.Token t.Budget)\n"
                  "confirmEntryIsNew = fun entryId ->\n        confirmEntryIsNewWith\n            Persistence.Settings.getSetting\n            (YnabClient.createTransactionOn YnabClient.sharedHttpClient)\n            Ledger.CommandHandlers.triggerMirrorInBackground\n            DateTime.UtcNow\n            entryId\n"
                  "{ FetchMonth = fun monthKey -> YnabClient.getMonth token budgetId monthKey\n  SetAssigned = fun monthKey categoryId milliunits -> YnabClient.setAssigned token budgetId monthKey categoryId milliunits\n  WriteGoal = fun categoryId patch -> YnabClient.patchCategoryGoal token budgetId categoryId patch\n  FetchCategoryGoals = fun () -> YnabClient.getCategoryGoals token budgetId }\n"
                  "let liveBudgetApi (setting: string -> Async<string option>) (berlinZone: TimeZoneInfo) : BudgetApi =\n    budgetApiWith setting livePort liveFramePort (fun () -> DateTime.UtcNow) berlinZone\n\n"
                  "let budgetApi (berlinZone: TimeZoneInfo) : BudgetApi =\n    liveBudgetApi Persistence.Settings.getSetting berlinZone\n\n"
                  "|> Remoting.fromValue (budgetApi berlinZone)\n"
                  "addLedgerBooking = fun request -> addLedgerBookingWith liveLedgerBookingPorts (liveBerlinDay ()) DateTime.UtcNow request\n"
                  "discardCapturedBooking = fun entryId -> discardCapturedBookingWith liveLedgerBookingPorts DateTime.UtcNow entryId\n"
                  "let ledgerBookingPortsOn (http: System.Net.Http.HttpClient) : LedgerBookingPorts = {\n    Setting = Persistence.Settings.getSetting\n    LoadYnabCategories = YnabClient.getCategories\n    LoadYnabPayees = YnabClient.getPayees\n    Push = YnabClient.createTransactionOn http None None\n    Delete = YnabClient.deleteTransaction\n    NewEntryId = Ledger.Events.newEntryId\n    TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground\n}\n"
                  "let liveLedgerBookingPorts : LedgerBookingPorts = ledgerBookingPortsOn YnabClient.sharedHttpClient\n\n"
                  "deleteEntry = fun entryId -> deleteEntryWith liveEntryDeletionPorts DateTime.UtcNow entryId\n"
                  "restoreDeletedEntry = fun entryId -> restoreDeletedEntryWith liveEntryDeletionPorts DateTime.UtcNow entryId\n"
                  "Delete = fun ynabTransactionId -> YnabClient.deleteTransaction token budget ynabTransactionId\n                Create = fun replacement -> createReplacementWithLedgerPayees token budget replacement\n                TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground\n            }\n"
                  "let liveEntryDeletionPorts : EntryDeletionPorts = {\n    Setting = Persistence.Settings.getSetting\n    Delete = YnabClient.deleteTransaction\n    Create = createReplacementWithLedgerPayees\n    TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground\n}\n"
                  "        let! known = Ledger.CommandHandlers.loadKnownTransferPayees ()\n        return! YnabClient.createReplacement known token budget replacement\n"
                  "                            let! known = Ledger.CommandHandlers.loadKnownTransferPayees ()\n                            return! YnabClient.updateSplits known token budget ynabTransactionId splits\n"
                  "FetchPayees = ynab (fun token budget () -> ports.LoadYnabPayees token budget)\n"
                  "FetchPayees = fun () -> YnabClient.getPayees token budget\n"
                  "Ledger.QueryHandlers.getLedgerBookingDefaultsWith Persistence.Settings.getSetting liveBerlinZone.Value DateTime.UtcNow\n"
                  "Ledger.QueryHandlers.getBookingCategoryForPayeeWith\n            Ledger.Persistence.loadLastPayeeCategory\n            Persistence.Rules.getAllRules\n            payee\n"
                  "{ CreateCategory = fun groupId name -> YnabClient.createCategory token budgetId groupId name\n  UpdateCategory = fun categoryId patch -> YnabClient.patchCategory token budgetId categoryId patch\n  CreateGroup = fun name -> YnabClient.createCategoryGroup token budgetId name\n  UpdateGroup = fun groupId name -> YnabClient.updateCategoryGroup token budgetId groupId name }\n"
                  "let categoryApi (berlinZone: TimeZoneInfo) : CategoryApi =\n    categoryApiWith\n        Persistence.Settings.getSetting\n        liveCategoryAdminPort\n        Persistence.getConnection\n        Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n        Guid.NewGuid\n        (fun () -> DateTime.UtcNow)\n        berlinZone\n\n"
                  "|> Remoting.fromValue (categoryApi berlinZone)\n"
                  "    getCategories = fun _ ->\n        categoryPickerWith\n            Persistence.getConnection\n            liveLedgerInputPort\n            Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n            DateTime.UtcNow\n            liveBerlinZone.Value\n\n"
                  "{ FetchMonths = fun () -> YnabClient.getMonths token budgetId\n  FetchCategoryPlacements = fun () -> YnabClient.getCategoryPlacements token budgetId\n"
                  "{ Settings = fun () -> ynabAccessWith Persistence.Settings.getSetting\n  FetchMonths = fun token budgetId -> YnabClient.getMonths token budgetId\n  FetchMonth = fun token budgetId monthKey -> YnabClient.getMonth token budgetId monthKey\n  LoadTakenOver = Budgeting.Persistence.loadTakenOverMonths\n  EnsureTakenOver = Server.Budgeting.CommandHandlers.ensureTakenOver }\n"
                  "let liveLedgerInputPort : Server.Budgeting.QueryHandlers.LedgerInputPort =\n    { KnownCategories = fun () -> async { let! names = Ledger.Persistence.loadCategoryNames () in return names |> Map.keys |> List.ofSeq }\n      MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory\n      EntriesNotInYnab = Ledger.Persistence.loadEntriesNotLinkedToYnab\n      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth\n      UncategorizedCountByMonth = Ledger.QueryHandlers.getUncategorizedCountByMonth\n      InflowFromOutsideByMonth = Ledger.QueryHandlers.getInflowFromOutsideByMonth\n      BalancesAtMonthEnds = Ledger.QueryHandlers.getAccountBalancesAtMonthEnds\n      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }\n"
                  "let liveRunningChainPort : Server.Budgeting.QueryHandlers.RunningChainPort =\n    Server.Budgeting.QueryHandlers.runningChainPortWith Persistence.getConnection liveLedgerInputPort\n\n"
                  "    let clock () =\n        let now = utcNow ()\n        Server.Budgeting.Domain.berlinToday berlinZone now, now\n"
                  "    let runningChain (day: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource = bbChainSource day\n    {"
                  "let bbChainSource (today: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource =\n    bbChainSourceWith liveRunningChainPort today\n\n"
                  "    destinationWith liveRunningChainPort Persistence.getConnection target portFor today\n\n"
                  "        let day, now = clock ()\n        let timer = newTimer ()\n        let month = Server.Budgeting.ReadTiming.monthOfValidated (Validation.validateMonthKey monthKeyText)\n        return!\n            timedRead timer \"getBudgetMonth\" (Server.Budgeting.ReadTiming.ChainRead month) target (fun () ->\n                budgetMonthFor target monthKeyText portFor (timedBbChainSource timer day) day now)\n"
                  "let timedBbChainSource (timer: Server.Budgeting.ReadTiming.ReadTimer) (today: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource =\n    bbChainSourceWith\n        (Server.Budgeting.QueryHandlers.runningChainPortTimedWith\n            timer\n            Persistence.getConnection\n            (Server.Budgeting.QueryHandlers.timedLedgerInput timer liveLedgerInputPort))\n        today\n\n"
                  "                targetCheckWith target portFor (Server.Budgeting.QueryHandlers.bbTargetCheckPort (timedBbChainSource timer day)) day)\n"
                  "        let day, now = clock ()\n        return! syncBudgetMonthFor target monthKeyText portFor framePortFor (runningChain day) day now\n"
                  "    retryPushToYnab =\n        fun entryId ->\n            retryPushToYnabWith\n                (fun () -> YnabTarget.resolveWith Persistence.Settings.getSetting)\n                (entryPushFor (YnabClient.createTransactionOn YnabClient.sharedHttpClient))\n                Ledger.CommandHandlers.mirrorYnabBudget\n                entryId\n"
                  "    testYnabConnection = fun () -> testYnabConnectionWith Persistence.Settings.getSetting YnabClient.getBudgets YnabClient.getBudgetWithAccounts\n"
                  "    getBudgets = fun () -> withYnabToken Persistence.Settings.getSetting YnabClient.getBudgets\n"
                  "    leaveYnab =\n        fun withLastMirror ->\n            leaveYnabApiWith\n                Persistence.getConnection\n                Ledger.CommandHandlers.mirrorYnabBudget\n                Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n                (fun () -> DateTime.UtcNow)\n                berlinZone\n                withLastMirror\n\n"
                  "    getBudgetDetails = fun budgetId ->\n        withYnabToken Persistence.Settings.getSetting (fun token -> YnabClient.getBudgetWithAccounts token budgetId)\n"
                  "withYnabPort tokenOpt budgetOpt portFor (fun port -> Server.Budgeting.QueryHandlers.budgetMonth chain port now (Server.Budgeting.Domain.currentMonthKey today) key)\n"
                  "                    Server.Budgeting.QueryHandlers.syncMonth chain port framePort now (Server.Budgeting.Domain.currentMonthKey today) key)\n"
                  "let liveReferencePort : Server.Budgeting.ReferenceWorker.ReferencePort =\n    Server.Budgeting.ReferenceWorker.referencePortWith\n        Persistence.getConnection\n        (fun () -> ynabAccessWith Persistence.Settings.getSetting)\n        (fun token budgetId monthKey -> YnabClient.getMonth token budgetId monthKey)\n        (fun token budgetId -> YnabClient.getMonths token budgetId)\n        liveLedgerInputPort\n" ]
                @ [ for name, pushType, call in ynabPushFactories ->
                      $"let private {name} () : Async<Ledger.CommandHandlers.{pushType} option> =\n    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.{call} token budgetId)\n\n" ]
                @ [ for endpoint, factory, command in ledgerPushEndpoints ->
                      $"    {endpoint} = fun entryId -> async {{\n        let! push = {factory} ()\n        return! Ledger.CommandHandlers.{command} DateTime.UtcNow push (Ledger.Events.EntryId entryId)\n    }}\n" ]
                @ [ for kind in [ "Split"; "Transfer" ] ->
                      $"let private {kind.ToLowerInvariant()}WriteTools () : Async<Ledger.CommandHandlers.{kind}WriteTools option> =\n    ynabPushWith Persistence.Settings.getSetting connected{kind}WriteTools\n\n" ]
                @ [ for endpoint, bindings, command, args, _ in ledgerToolEndpoints ->
                      ledgerToolEndpointSource endpoint bindings command args ]
                // Lese-Endpoints mit „wartet auf YNAB“ (ledger-w3r9d), Gegenbeweise im eigenen Test.
                @ [ ledgerReadWiringSource ]
                |> String.concat "\n"
            let replaced (original: string) (replacement: string) = real.Replace(original, replacement)
            Expect.isEmpty (findMissingApiWirings real) "richtig"
            for original, replacement, label in
                [ "readSettingsForClient Persistence.Settings.getSetting", "readSettingsForClient (fun _ -> async.Return None)", "Einstellungen aus leerem Speicher"
                  "saveLenaFlagColorWith Ledger.CommandHandlers.saveLenaFlagColor", "saveLenaFlagColorWith (fun _ -> async.Return (Ok ()))", "Lena-Farbe speichert nichts"
                  "Persistence.Settings.getSetting) YnabClient.getBudgets", "Persistence.Settings.getSetting) (fun _ -> async.Return (Ok []))", "Token ohne Test gegen YNAB"
                  "saveYnabTokenWith (fun () -> YnabTarget.withoutYnabWith Persistence.Settings.getSetting)", "saveYnabTokenWith (fun () -> async.Return false)", "Token speichern ohne Schalter"
                  "getBudgets Persistence.Settings.setSetting", "getBudgets (fun _ _ _ -> async.Return ())", "Token wird nicht gespeichert"
                  "setDefaultBudgetWith Persistence.Settings.setSetting", "setDefaultBudgetWith (fun _ _ _ -> async.Return ())", "Standard-Budget wird nicht gespeichert"
                  "setDefaultAccountWith Persistence.Settings.setSetting", "setDefaultAccountWith (fun _ _ _ -> async.Return ())", "Import-Konto wird nicht gespeichert"
                  "setQuickAddAccountWith Persistence.Settings.setSetting", "setQuickAddAccountWith (fun _ _ _ -> async.Return ())", "Quick-Add-Konto wird nicht gespeichert"
                  "saveSyncSettingsWith Persistence.Settings.setSetting", "saveSyncSettingsWith (fun _ _ _ -> async.Return ())", "Sync-Einstellungen schreiben nichts"
                  "Import = liveImportPorts", "Import = fakeImportPorts", "automatischer Abruf mit anderen Ports"
                  "let! settings = loadAppSettings ()", "let! settings = async.Return fakeSettings", "Zeitplan ohne Einstellungen"
                  "Enabled = settings.Sync.AutoFetchEnabled", "Enabled = true", "Schalter fest an"
                  "IntervalMinutes = settings.Sync.AutoFetchIntervalMinutes", "IntervalMinutes = 1", "Intervall fest"
                  "referencePortWith\n        Persistence.getConnection", "referencePortWith\n        fakeConnection", "YNAB-Referenz auf fremder Datenbank"
                  "budgetId monthKey -> YnabClient.getMonth token budgetId monthKey)", "budgetId monthKey -> fakeMonth token budgetId monthKey)", "YNAB-Referenz ohne YNAB"
                  "(fun token budgetId -> YnabClient.getMonths token budgetId)\n        liveLedgerInputPort", "(fun token budgetId -> fakeMonths token budgetId)\n        liveLedgerInputPort", "YNAB-Referenz ohne Kettenende"
                  "        liveLedgerInputPort\n", "        fakeLedgerInputPort\n", "Ketten-Rücktest mit fremdem Kassenbuch"
                  "Ledger.Persistence.loadCategoryNames ()", "fakeCategoryNames ()", "Ketten-Rücktest ohne bekannte Kategorien"
                  "MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory", "MonthlyActivity = (fun _ _ -> async.Return Map.empty)", "Ketten-Rücktest ohne Aktivität"
                  "EntriesNotInYnab = Ledger.Persistence.loadEntriesNotLinkedToYnab", "EntriesNotInYnab = (fun () -> async.Return [])", "Ketten-Rücktest ohne Buchungen außerhalb YNAB"
                  "UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth", "UncategorizedByMonth = (fun _ -> async.Return [])", "Ketten-Rücktest ohne Unkategorisiertes"
                  "BalancesAtMonthEnds = Ledger.QueryHandlers.getAccountBalancesAtMonthEnds", "BalancesAtMonthEnds = (fun _ -> async.Return [])", "Kontrollsumme ohne Salden"
                  "InflowFromOutsideByMonth = Ledger.QueryHandlers.getInflowFromOutsideByMonth", "InflowFromOutsideByMonth = (fun _ -> async.Return [])", "Zu verteilen ohne Überträge von außerhalb"
                  "FirstEntryDate = Ledger.Persistence.loadFirstEntryDate", "FirstEntryDate = (fun () -> async.Return None)", "Bezugssummen des Ankers ohne Beginn des Kassenbuchs"
                  "runningChainPortWith Persistence.getConnection liveLedgerInputPort", "runningChainPortWith fakeConnection liveLedgerInputPort", "Kette auf fremder Datenbank"
                  "runningChainPortWith Persistence.getConnection liveLedgerInputPort", "runningChainPortWith Persistence.getConnection fakeLedgerInputPort", "Kette mit fremdem Kassenbuch"
                  "bbChainSourceWith liveRunningChainPort today", "bbChainSourceWith fakeRunningChainPort today", "Seite und Befehle mit fremder Kette"
                  "= bbChainSource day", "= bbChainSource (DateOnly.FromDateTime DateTime.Today)", "Kettenende am Prozess-Tag"
                  "destinationWith liveRunningChainPort Persistence.getConnection", "destinationWith fakeRunningChainPort Persistence.getConnection", "Befehle ohne Ziel mit fremder Kette"
                  "destinationWith liveRunningChainPort Persistence.getConnection", "destinationWith liveRunningChainPort fakeConnect", "Befehle ohne Ziel auf fremder Datenbank"
                  "berlinToday berlinZone now, now", "berlinToday berlinZone (utcNow ()), now", "Berliner Tag aus einem zweiten Uhr-Aufruf"
                  "portFor (timedBbChainSource timer day) day now", "portFor None day now", "Lesen ohne Kette"
                  "portFor (timedBbChainSource timer day) day now", "portFor (runningChain day) day now", "Lesen ohne Messung der Kette"
                  "runningChainPortTimedWith\n            timer", "runningChainPortTimedWith\n            Server.Budgeting.ReadTiming.ReadTimer.Off", "gemessene Kette ohne Timer"
                  "timer\n            Persistence.getConnection", "timer\n            fakeConnection", "gemessene Kette auf fremder Datenbank"
                  "timedLedgerInput timer liveLedgerInputPort", "timedLedgerInput timer fakeLedgerInputPort", "gemessene Kette mit fremdem Kassenbuch"
                  "timedLedgerInput timer liveLedgerInputPort", "timedLedgerInput Server.Budgeting.ReadTiming.ReadTimer.Off liveLedgerInputPort", "Kassenbuch der Kette ohne Messung"
                  "bbTargetCheckPort (timedBbChainSource timer day)", "bbTargetCheckPort (bbChainSource day)", "Targets prüfen ohne Messung der Kette"
                  "framePortFor (runningChain day) day now", "framePortFor None day now", "Nachziehen ohne Kette"
                  "clock ()\n        let timer = newTimer ()", "clock ()\n        let day = today ()\n        let timer = newTimer ()", "Lesen mit zweitem Uhr-Aufruf für den Tag"
                  "clock ()\n        return! syncBudgetMonthFor", "clock ()\n        let now = utcNow ()\n        return! syncBudgetMonthFor", "Nachziehen mit zweitem Uhr-Aufruf für den Zeitpunkt"
                  "LatestFetch = Persistence.SyncSessions.latestFinishedStartedAt", "LatestFetch = (fun () -> async.Return None)", "Fälligkeit ohne Historie"
                  "(fun () -> YnabTarget.resolveWith Persistence.Settings.getSetting)", "(fun () -> async.Return (Error YnabTarget.NoTarget.TokenMissing))", "Erneut senden ohne Ziel"
                  "YnabTarget.resolveWith Persistence.Settings.getSetting)", "YnabTarget.resolveWith (fun _ -> async.Return None))", "Erneut senden mit leeren Einstellungen"
                  "testYnabConnectionWith Persistence.Settings.getSetting", "testYnabConnectionWith (fun _ -> async.Return (Some \"t\"))", "Verbindungstest ohne Einstellungen"
                  "leaveYnabApiWith\n                Persistence.getConnection", "leaveYnabApiWith\n                fakeConnect", "Umschalten auf fremder Datenbank"
                  "Ledger.CommandHandlers.mirrorYnabBudget\n                Server.Budgeting", "(fun () -> async.Return (Ok ()))\n                Server.Budgeting", "Umschalten ohne letzten Spiegel-Lauf"
                  "Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n                (fun", "fakeLedgerActivityPort\n                (fun", "Umschalten mit fremdem Kassenbuch"
                  "(fun () -> DateTime.UtcNow)\n                berlinZone", "(fun () -> DateTime.MinValue)\n                berlinZone", "Umschalten mit fester Uhr"
                  "                berlinZone\n                withLastMirror", "                TimeZoneInfo.Utc\n                withLastMirror", "Umschalten mit fremder Zeitzone"
                  "                withLastMirror\n\n", "                true\n\n", "Umschalten immer mit letztem Abgleich"
                  "YnabClient.getBudgets YnabClient.getBudgetWithAccounts", "fakeBudgets YnabClient.getBudgetWithAccounts", "Verbindungstest ohne YNAB"
                  "withYnabToken Persistence.Settings.getSetting YnabClient.getBudgets", "withYnabToken (fun _ -> async.Return (Some \"t\")) YnabClient.getBudgets", "Budget-Liste ohne Einstellungen"
                  "withYnabToken Persistence.Settings.getSetting (fun token", "withYnabToken (fun _ -> async.Return (Some \"t\")) (fun token", "Budget-Details ohne Einstellungen"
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
                  "TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground\n", "TriggerMirror = ignore\n", "Abruf ohne Spiegel"
                  "BookImports = Ledger.CommandHandlers.pushBankImports", "BookImports = fakeBook", "Abruf ohne Kassenbuch"
                  "Record = Ledger.CommandHandlers.recordBankBalance", "Record = (fun _ _ -> async.Return ())", "Abruf ohne Bankstand"
                  "Option.map (fun t -> sendPrepared t.Token t.Budget)", "Option.map (fun _ -> fun _ -> async.Return (Ok emptyCreateResult))", "Abruf ohne Push"
                  "confirmEntryIsNewWith\n            Persistence.Settings.getSetting", "confirmEntryIsNewWith\n            (fun _ -> async.Return None)", "Ist neu ohne Settings"
                  "(YnabClient.createTransactionOn YnabClient.sharedHttpClient)\n            Ledger", "fakeCreate\n            Ledger", "Ist neu ohne YNAB"
                  "sharedHttpClient)\n            Ledger.CommandHandlers.triggerMirrorInBackground", "sharedHttpClient)\n            ignore", "Ist neu ohne Spiegel"
                  "YnabClient.getMonth token budgetId monthKey", "async.Return (Error fehler)", "Monat ohne YNAB"
                  "YnabClient.setAssigned token budgetId monthKey categoryId milliunits", "async.Return (Ok ())", "Zuweisen ohne YNAB"
                  "YnabClient.getCategoryGoals token budgetId", "async.Return (Ok [])", "Übernahme ohne Goals"
                  "YnabClient.patchCategoryGoal token budgetId categoryId patch", "async.Return (Ok ())", "Goal schreiben ohne YNAB"
                  "YnabClient.createCategory token budgetId groupId name", "async.Return (Ok groupId)", "Anlegen ohne YNAB"
                  "YnabClient.patchCategory token budgetId categoryId patch", "async.Return (Ok categoryId)", "Bearbeiten ohne YNAB"
                  "YnabClient.createCategoryGroup token budgetId name", "async.Return (Ok Guid.Empty)", "Gruppe anlegen ohne YNAB"
                  "YnabClient.updateCategoryGroup token budgetId groupId name", "async.Return (Ok groupId)", "Gruppe umbenennen ohne YNAB"
                  "categoryApiWith\n        Persistence.Settings.getSetting", "categoryApiWith\n        (fun _ -> async.Return None)", "Kategorien ohne Settings"
                  "Remoting.fromValue (categoryApi berlinZone)", "Remoting.fromValue fakeCategoryApi", "anderer Kategorien-Server"
                  "liveCategoryAdminPort\n        Persistence.getConnection", "liveCategoryAdminPort\n        fakeConnect", "Kategorien auf anderer Datenbank"
                  "        Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n        Guid.NewGuid", "        emptyLedger\n        Guid.NewGuid", "Deaktivieren ohne Kassenbuch"
                  "        Guid.NewGuid\n", "        (fun () -> Guid.Empty)\n", "Kategorien mit fester Id"
                  "        Guid.NewGuid\n        (fun () -> DateTime.UtcNow)", "        Guid.NewGuid\n        (fun () -> DateTime.MinValue)", "Kategorien mit fester Uhr"
                  "        (fun () -> DateTime.UtcNow)\n        berlinZone\n", "        (fun () -> DateTime.UtcNow)\n        TimeZoneInfo.Utc\n", "Kategorien in UTC"
                  "            Persistence.getConnection\n            liveLedgerInputPort", "            fakeConnect\n            liveLedgerInputPort", "Picker auf anderer Datenbank"
                  "            liveLedgerInputPort\n            Server.Budgeting.CommandHandlers.liveLedgerActivityPort", "            fakeLedgerInputPort\n            Server.Budgeting.CommandHandlers.liveLedgerActivityPort", "Picker-Kette mit fremdem Kassenbuch"
                  "Server.Budgeting.CommandHandlers.liveLedgerActivityPort\n            DateTime.UtcNow", "emptyLedger\n            DateTime.UtcNow", "Picker ohne Kassenbuch"
                  "            DateTime.UtcNow\n            liveBerlinZone.Value", "            DateTime.MinValue\n            liveBerlinZone.Value", "Picker mit fester Uhr"
                  "            liveBerlinZone.Value\n\n", "            TimeZoneInfo.Utc\n\n", "Picker in UTC"
                  "getCategories = fun _ ->\n        categoryPickerWith", "getCategories = fun _ ->\n        fakePicker", "Picker ohne Liste"
                  "FetchCategoryPlacements = fun () -> YnabClient.getCategoryPlacements token budgetId", "FetchCategoryPlacements = fun () -> async.Return (Ok [])", "Rahmen ohne YNAB-Platzierung"
                  "{ FetchMonths = fun () -> YnabClient.getMonths token budgetId", "{ FetchMonths = fun () -> async.Return (Ok [])", "Rahmen ohne YNAB-Fenster"
                  "budgetApiWith setting livePort", "budgetApiWith (fun _ -> async.Return None) livePort", "Budget-Seite ohne Settings"
                  "setting livePort liveFramePort", "setting emptyPort liveFramePort", "anderer YNAB-Port"
                  "setting livePort liveFramePort", "setting livePort emptyFramePort", "anderer Rahmen-Port"
                  "(fun () -> DateTime.UtcNow) berlinZone", "(fun () -> DateTime.MinValue) berlinZone", "feste Uhr"
                  "(fun () -> DateTime.UtcNow) berlinZone", "(fun () -> DateTime.UtcNow) TimeZoneInfo.Utc", "Budget-Seite in UTC"
                  "liveBudgetApi Persistence.Settings.getSetting", "liveBudgetApi (fun _ -> async.Return None)", "leere Settings"
                  "Remoting.fromValue (budgetApi berlinZone)", "Remoting.fromValue fakeBudgetApi", "anderer Server"
                  "ynabAccessWith Persistence.Settings.getSetting", "async.Return None", "Übernahme ohne Settings"
                  "YnabClient.getMonths token budgetId", "async.Return (Ok [])", "Übernahme ohne Fenster"
                  "fun token budgetId monthKey -> YnabClient.getMonth", "fun token budgetId monthKey -> fakeMonth", "Übernahme-Monat ohne YNAB"
                  "Budgeting.Persistence.loadTakenOverMonths", "(fun () -> async.Return (Ok Set.empty))", "nichts gilt als übernommen"
                  "Server.Budgeting.CommandHandlers.ensureTakenOver", "(fun _ _ _ -> async.Return (Ok AlreadyTakenOver))", "Übernahme ohne Übernahme"
                  "    Setting = Persistence.Settings.getSetting\n    LoadYnabCategories", "    Setting = (fun _ -> async.Return None)\n    LoadYnabCategories", "Erfassen ohne Settings"
                  "LoadYnabCategories = YnabClient.getCategories", "LoadYnabCategories = (fun _ _ -> async.Return (Ok []))", "Erfassen ohne YNAB-Kategorien"
                  "NewEntryId = Ledger.Events.newEntryId", "NewEntryId = (fun () -> festeId)", "Erfassen mit fester Id"
                  "TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground", "TriggerMirror = ignore", "Erfassen ohne Spiegel"
                  "(entryPushFor (YnabClient.createTransactionOn YnabClient.sharedHttpClient))", "(entryPushFor fakeCreate)", "Erneut senden ohne YNAB"
                  "(YnabClient.createTransactionOn YnabClient.sharedHttpClient)", "(YnabClient.createTransactionOn fakeHttp)", "Erneut senden mit anderem Client"
                  "addLedgerBookingWith liveLedgerBookingPorts", "addLedgerBookingWith fakeBookingPorts", "Erfassen mit anderen Ports"
                  "(liveBerlinDay ()) DateTime.UtcNow request", "DateTime.UtcNow DateTime.UtcNow request", "Erfassen mit UTC-Tag"
                  "discardCapturedBookingWith liveLedgerBookingPorts", "discardCapturedBookingWith fakeBookingPorts", "Rückgängig mit anderen Ports"
                  "Push = YnabClient.createTransactionOn http None None\n    Delete", "Push = fakeCreate\n    Delete", "Erfassen ohne Push"
                  "ledgerBookingPortsOn YnabClient.sharedHttpClient", "ledgerBookingPortsOn fakeHttp", "Erfassen mit anderem Client"
                  "Delete = YnabClient.deleteTransaction", "Delete = (fun _ _ _ -> async.Return (Ok ()))", "Rückgängig ohne Löschen"
                  "deleteEntryWith liveEntryDeletionPorts", "deleteEntryWith fakeDeletionPorts", "Löschen mit anderen Ports"
                  "restoreDeletedEntryWith liveEntryDeletionPorts", "restoreDeletedEntryWith fakeDeletionPorts", "Wiederherstellen mit anderen Ports"
                  "Create = createReplacementWithLedgerPayees\n    TriggerMirror", "Create = (fun _ _ _ -> async.Return (Ok \"x\"))\n    TriggerMirror", "Wiederherstellen ohne Neuanlage"
                  "createReplacementWithLedgerPayees token budget replacement\n                TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground", "createReplacementWithLedgerPayees token budget replacement\n                TriggerMirror = ignore", "Split-Schreibweg ohne Spiegel nach 409"
                  "Create = fun replacement -> createReplacementWithLedgerPayees token budget replacement", "Create = fun replacement -> async.Return (Ok \"x\")", "Split-Ersatz ohne Neuanlage"
                  "let! known = Ledger.CommandHandlers.loadKnownTransferPayees ()\n        return! YnabClient.createReplacement", "let! known = async.Return Map.empty\n        return! YnabClient.createReplacement", "Neuanlage ohne Payees aus dem Kassenbuch"
                  "let! known = Ledger.CommandHandlers.loadKnownTransferPayees ()\n                            return! YnabClient.updateSplits", "let! known = async.Return Map.empty\n                            return! YnabClient.updateSplits", "Aufteilen ohne Payees aus dem Kassenbuch"
                  "YnabClient.updateSplits known token", "YnabClient.updateSplits Map.empty token", "Aufteilen mit leerer Payee-Liste"
                  "YnabClient.createReplacement known token", "YnabClient.createReplacement Map.empty token", "Neuanlage mit leerer Payee-Liste"
                  "LoadYnabPayees = YnabClient.getPayees", "LoadYnabPayees = (fun _ _ -> async.Return (Ok []))", "Erfassen ohne YNAB-Payees"
                  "FetchPayees = ynab (fun token budget () -> ports.LoadYnabPayees token budget)", "FetchPayees = ynab (fun token budget () -> async.Return (Ok []))", "Erfassen ohne Payee-Rückfall"
                  "FetchPayees = fun () -> YnabClient.getPayees token budget", "FetchPayees = fun () -> async.Return (Ok [])", "Übertrag setzen ohne Payee-Rückfall"
                  "getLedgerBookingDefaultsWith Persistence.Settings.getSetting liveBerlinZone.Value", "getLedgerBookingDefaultsWith Persistence.Settings.getSetting TimeZoneInfo.Utc", "Vorbelegung in UTC"
                  "Persistence.Rules.getAllRules\n            payee", "(fun () -> async.Return [])\n            payee", "Kategorie zum Payee ohne Regeln"
                  "YnabClient.updatePayee token budgetId", "YnabClient.updateCategory token budgetId", "Payee über einen anderen Schreibweg" ]
                // Je Feld-Push-Fabrik (ledger-p4n7c): ohne echte Einstellungen, ohne YNAB, über einen anderen Schreibweg
                // und als Push ohne Option (ein Ersatz, der ohne YNAB-Ziel trotzdem einen Push baut).
                @ [ for name, pushType, call in ynabPushFactories do
                      let other = if call = "updateMemo" then "updateFlag" else "updateMemo"
                      yield
                          $"{pushType} option> =\n    ynabPushWith Persistence.Settings.getSetting",
                          $"{pushType} option> =\n    ynabPushWith (fun _ -> async.Return None)",
                          $"{name} ohne Settings"
                      yield $"YnabClient.{call} token budgetId)", "(fun _ _ -> async.Return (Ok ())))", $"{name} ohne YNAB"
                      yield $"YnabClient.{call} token budgetId)", $"YnabClient.{other} token budgetId)", $"{name} über einen anderen Schreibweg"
                      yield $"{name} () : Async<Ledger.CommandHandlers.{pushType} option>", $"{name} () : Async<Ledger.CommandHandlers.{pushType}>", $"{name} ohne Option" ]
                // Je Endpoint mit Feld-Push (Review ledger-p4n7c): `None` statt `push` und ein Push ohne Fabrik.
                @ [ for endpoint, factory, command in ledgerPushEndpoints do
                      yield
                          $"{command} DateTime.UtcNow push (",
                          $"{command} DateTime.UtcNow None (",
                          $"{endpoint}: None statt push"
                      yield
                          $"push = {factory} ()\n        return! Ledger.CommandHandlers.{command} ",
                          $"push = async.Return None\n        return! Ledger.CommandHandlers.{command} ",
                          $"{endpoint}: Push ohne Fabrik" ]
                // Split- und Übertrags-Werkzeuge (ledger-h5d2n): ohne echte Einstellungen, nie verbunden, ohne Option.
                @ [ for kind in [ "Split"; "Transfer" ] do
                      yield
                          $"ynabPushWith Persistence.Settings.getSetting connected{kind}",
                          $"ynabPushWith (fun _ -> async.Return None) connected{kind}",
                          $"{kind}-Werkzeuge ohne Settings"
                      yield
                          $"getSetting connected{kind}WriteTools\n",
                          $"getSetting (fun _ _ -> fake{kind}WriteTools)\n",
                          $"{kind}-Werkzeuge nie verbunden"
                      yield
                          $"CommandHandlers.{kind}WriteTools option> =",
                          $"CommandHandlers.{kind}WriteTools> =",
                          $"{kind}-Werkzeuge ohne Option" ]
                // Je Endpoint mit Werkzeugen (ledger-h5d2n): `None` statt der Werkzeuge und Werkzeuge ohne Fabrik.
                @ [ for endpoint, bindings, command, args, noneArgs in ledgerToolEndpoints do
                      for mutated in noneArgs do
                          yield
                              $"{command} DateTime.UtcNow {args} (",
                              $"{command} DateTime.UtcNow {mutated} (",
                              $"{endpoint}: {mutated}"
                      for name, factory in bindings do
                          yield
                              $"let! {name} = {factory} ()\n",
                              $"let! {name} = async.Return None\n",
                              $"{endpoint}: {name} ohne Fabrik" ] do
                Expect.isNonEmpty (findMissingApiWirings (replaced original replacement)) label
            Expect.isNonEmpty (findMissingApiWirings $"// {real}") "nur im Kommentar"

        testCase "Gegenbeweis: Lese-Endpoints des Kassenbuchs ohne das echte YNAB-Ziel werden gemeldet (ledger-w3r9d)" <| fun () ->
            let real = ledgerReadWiringSource
            let replaced (original: string) (replacement: string) = real.Replace(original, replacement)
            Expect.isEmpty (findMissingLedgerReadWirings real) "richtig"
            Expect.isEmpty
                (findMissingLedgerReadWirings (real.Replace("fun query ->", "fun () ->")))
                "auch mit `fun () ->`"
            for original, replacement, label in
                [ "YnabTarget.readWith Persistence.Settings.getSetting", "YnabTarget.readWith (fun _ -> async.Return None)", "Ziel aus leerem Speicher"
                  "return target.IsSome", "return true", "Ziel immer aktiv"
                  "return target.IsSome", "return target.IsNone", "Ziel verkehrt" ]
                @ [ for endpoint in ledgerReadEndpoints do
                      yield $"QueryHandlers.{endpoint} active", $"QueryHandlers.{endpoint} true", $"{endpoint}: festes true"
                      yield $"QueryHandlers.{endpoint} active", $"QueryHandlers.{endpoint} false", $"{endpoint}: festes false"
                      yield
                          $"let! active = ynabTargetActive ()\n        return! Ledger.QueryHandlers.{endpoint} ",
                          $"let! active = async.Return true\n        return! Ledger.QueryHandlers.{endpoint} ",
                          $"{endpoint}: ohne die Hilfe" ] do
                Expect.isNonEmpty (findMissingLedgerReadWirings (replaced original replacement)) label
            Expect.isNonEmpty (findMissingLedgerReadWirings $"// {real}") "nur im Kommentar"

        testCase "Bobs Push des Servers geht über botPushOn, das YNAB-Ziel kommt aus den echten Einstellungen" <| fun () ->
            let bot = serverSources "BotApi.fs" |> List.exactlyOne |> snd
            Expect.isTrue (isBotPushWired bot) "sonst pusht Bob nichts oder etwas anderes"

        testCase "Gegenbeweis: ein falsch verdrahteter Push für Bob wird gemeldet" <| fun () ->
            let real =
                "let liveDepsOn (berlinZone: TimeZoneInfo) (http: System.Net.Http.HttpClient) : BotDeps =\n    {\n        Token = fun () -> None\n        LoadCategoryList = fun () -> Budgeting.CategoryList.loadWith Persistence.getConnection\n        LoadCategoryLayout = Budgeting.Persistence.loadCategoryLayout\n        Setting = Persistence.Settings.getSetting\n        Push = botPushOn http\n        AddCashExpense = Ledger.CommandHandlers.addCashExpense\n    }\n\nlet liveDeps (berlinZone: TimeZoneInfo) : BotDeps = liveDepsOn berlinZone Server.YnabClient.sharedHttpClient\n"
            Expect.isTrue (isBotPushWired real) "richtig"
            for original, replacement, label in
                [ "Push = botPushOn http", "Push = (fun _ _ -> async.Return (Ok \"x\"))", "kein Push"
                  "Setting = Persistence.Settings.getSetting", "Setting = fun _ -> async.Return None", "feste Einstellungen"
                  "botPushOn http", "botPushOn fakeHttp", "anderer Client in der Fabrik"
                  "liveDepsOn berlinZone Server.YnabClient.sharedHttpClient", "liveDepsOn berlinZone fakeHttp", "anderer Client im Server"
                  "liveDepsOn berlinZone Server.YnabClient.sharedHttpClient", "liveDepsOn TimeZoneInfo.Utc Server.YnabClient.sharedHttpClient", "andere Zone" ] do
                Expect.isFalse (isBotPushWired (real.Replace(original, replacement))) label
            Expect.isFalse (isBotPushWired $"// {real}") "nur im Kommentar"
            // Der Eintrag steht nur in einem zweiten Record nach `liveDepsOn`.
            for line, label in
                [ "        Setting = Persistence.Settings.getSetting\n", "Einstellungen in einem späteren Record"
                  "        Push = botPushOn http\n", "Push in einem späteren Record" ] do
                let moved = real.Replace(line, "") + $"\nlet otherDeps : BotDeps =\n    {{\n{line}    }}\n"
                Expect.isFalse (isBotPushWired moved) label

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
                $"let livePorts: ConnectionPorts = {{\n    Refresh = {refresh}\n    FetchTransactions = {fetch}\n    FetchFirstTransactionsPage = {firstPage}\n    FetchBalances = {balances}\n    Store = {store}\n    LoadKeys = {keys}\n}}"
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
    @"\blivePorts\s*\(\)\s*:\s*IngSettingsPorts\s*=\s*\{\s*GetSetting\s*=\s*Persistence\.Settings\.getSetting\s+SetSetting\s*=\s*Persistence\.Settings\.setSetting\s+DeleteSetting\s*=\s*Persistence\.Settings\.deleteSetting\s+Sidecar\s*=\s*liveEndpoint\s*\(\)\s+HasEncryptionKey\s*=\s*Persistence\.Encryption\.hasConfiguredKey\s+Environment\.GetEnvironmentVariable\s+MirroredYnabAccounts\s*=\s*liveMirroredYnabAccounts\s+Log\s*=\s*eprintfn\s+\u0001\d+\u0002\s+Now\s*=\s*fun\s*\(\)\s*->\s*DateTime\.UtcNow\s+LoginGate\s*=\s*liveLoginGate\s*\}"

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
                    "    DeleteSetting = Persistence.Settings.deleteSetting"
                    "    Sidecar = liveEndpoint ()"
                    "    HasEncryptionKey = Persistence.Encryption.hasConfiguredKey Environment.GetEnvironmentVariable"
                    "    MirroredYnabAccounts = liveMirroredYnabAccounts"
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
                  "DeleteSetting = Persistence.Settings.deleteSetting", "DeleteSetting = (fun _ -> async.Return ())", "Sperre bleibt immer"
                  "Sidecar = liveEndpoint ()", "Sidecar = None", "ING immer abgeschaltet"
                  "Persistence.Encryption.hasConfiguredKey Environment.GetEnvironmentVariable", "true", "speichert ohne Schlüssel"
                  "Log = eprintfn \"%s\"", "Log = ignore", "Ablehnung nicht im Log"
                  "Now = fun () -> DateTime.UtcNow", "Now = fun () -> DateTime.MinValue", "feste Uhr"
                  "LoginGate = liveLoginGate", "LoginGate = IngLoginGate()", "ein Gate je Aufruf sperrt nichts"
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
    [ @"\bliveImportPorts\s*:\s*BankImport\.ImportPorts\s*=\s*\{\s*liveImportPortsWithoutIng\s+with\s+Ing\s*=\s*Server\.Ing\.IngImport\.ingFetchPortWith\s+liveIngImportPorts\s*\}"
      @"\bliveIngImportPorts\s*\(\)\s*:\s*Server\.Ing\.IngImport\.IngImportPorts\s*=\s*\{\s*Import\s*=\s*liveImportPortsWithoutIng\s+Settings\s*=\s*Server\.Ing\.IngSettings\.livePorts\s*\(\)\s+TargetOf\s*=\s*liveIngImportTargetWith\s+Persistence\.Settings\.getSetting\s+BookedOf\s*=\s*fun\s+account\s+days\s*->\s*Ledger\.Persistence\.loadIngBookedEntries\s+account\s+days\.From\s+days\.To\s*\}"
      // Das Ziel aus dem Importkonto (`Resolve`) prüft das Verhalten (`adapterTests` in LedgerCashBookingTests), hier
      // bleibt, dass es das Konto des Importkontos auflöst. Der Name des Ziels (banking-import-sw1zc) steht davor, sein
      // Wert ist per Verhalten geprüft (`DuplicateCandidateTests`). Seit banking-import-rw1j5 liest das Ziel YNAB nicht.
      @"\{\s*Name\s*=\s*[^\n]+\s+Resolve\s*=\s*fun\s*\(\)\s*->\s*liveResolveTargetOfAccountWith\s+setting\s+accountIdOpt\s*\}"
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
                    "let liveIngImportTargetWith (setting: string -> Async<string option>) (account: IngImportAccount) : BankImport.ImportTarget ="
                    "    let (YnabAccountId accountGuid) = account.YnabAccountId"
                    "    let accountIdOpt = Some (accountGuid.ToString())"
                    "    { Name = \"ING \" + Server.Ing.IngImport.kindName account.Kind"
                    "      Resolve = fun () -> liveResolveTargetOfAccountWith setting accountIdOpt }"
                    ""
                    "    AddBank = SyncSessionManager.addBank"
                    ""
                    "let internal liveIngImportPorts () : Server.Ing.IngImport.IngImportPorts = {"
                    "    Import = liveImportPortsWithoutIng"
                    "    Settings = Server.Ing.IngSettings.livePorts ()"
                    "    TargetOf = liveIngImportTargetWith Persistence.Settings.getSetting"
                    "    BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To"
                    "}"
                    ""
                    "let internal liveImportPorts : BankImport.ImportPorts ="
                    "    { liveImportPortsWithoutIng with Ing = Server.Ing.IngImport.ingFetchPortWith liveIngImportPorts }" ]
            Expect.isEmpty (findMissingIngFetchRunWirings real) "richtig"
            for original, replacement, label in
                [ "Ing = Server.Ing.IngImport.ingFetchPortWith liveIngImportPorts", "Ing = BankImport.ingNotSetUp", "Abrufen ohne ING"
                  "ingFetchPortWith liveIngImportPorts", "ingFetchPortWith fakeIngPorts", "ING mit anderen Ports"
                  "Settings = Server.Ing.IngSettings.livePorts ()", "Settings = fakeIngSettings", "ING ohne die Einstellungen des Servers"
                  "Import = liveImportPortsWithoutIng", "Import = fakeImportPorts", "ING bucht über andere Ports"
                  "TargetOf = liveIngImportTargetWith Persistence.Settings.getSetting", "TargetOf = fun _ -> fakeTarget", "ING ohne Ziel je Konto"
                  "liveIngImportTargetWith Persistence.Settings.getSetting", "liveIngImportTargetWith (fun _ -> async.Return None)", "ING-Ziel ohne Settings"
                  "liveResolveTargetOfAccountWith setting accountIdOpt", "liveResolveTargetOfAccountWith setting (Some comdirectAccount)", "ING bucht in ein anderes Konto"
                  "AddBank = SyncSessionManager.addBank", "AddBank = ignore", "Sitzung ohne Ergebnis je Bank"
                  "BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To", "BookedOf = fun _ _ -> async.Return []", "ING ohne Netz „Bei der ING geändert?“"
                  "loadIngBookedEntries account days.From days.To", "loadIngBookedEntries account days.To days.To", "Netz nur am heutigen Tag" ] do
                Expect.isNonEmpty (findMissingIngFetchRunWirings (real.Replace(original, replacement))) label
            let commented = real.Split('\n') |> Array.map (fun line -> "// " + line) |> String.concat "\n"
            Expect.equal (findMissingIngFetchRunWirings commented).Length 4 "nur im Kommentar"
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
