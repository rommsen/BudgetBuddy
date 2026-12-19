/// Reine Regeln des Budgets (Context `budgeting`, budgeting-k7wmd): der laufende Monat, der Rahmen
/// der Seite und wie die rohen Kategorien eines Monats zu Gruppen werden. Kein I/O.
module Server.Budgeting.Domain

open System
open Shared.Domain
open Shared.Budgeting

/// Der Monatserste als "YYYY-MM-01". Tag und Uhrzeit spielen keine Rolle.
let monthKeyOf (day: DateTime) : string =
    day.ToString("yyyy-MM-01", Globalization.CultureInfo.InvariantCulture)

/// Der Kalendertag, auf den sich "dieser Monat" bezieht. Der Server läuft nicht zwingend in
/// Berliner Zeit: mit `DateTime.Today` wäre am Monatsersten bis 02:00 Uhr noch der Vormonat "dieser Monat".
/// Budget-Seite und Übernahme im Hintergrund nutzen ihn beide.
let berlinToday (berlinZone: TimeZoneInfo) (utcNow: DateTime) : DateOnly =
    DateOnly.FromDateTime(Ledger.Bot.Domain.berlinDayOf berlinZone utcNow)

/// Der laufende Monat als "YYYY-MM-01". `today` ist ein Kalendertag ohne Uhrzeit, in Berlin zu
/// bestimmen (`berlinToday`).
let currentMonthKey (today: DateOnly) : string =
    monthKeyOf (today.ToDateTime TimeOnly.MinValue)

/// Der Rahmen der Budget-Seite. Die Antwort von `GET /months` trägt keine verlässliche Folge,
/// deshalb wird aufsteigend sortiert.
let toBudgetFrame (today: DateOnly) (months: string list) (order: Guid list) : BudgetFrame =
    { CurrentMonth = currentMonthKey today
      Months = List.sort months
      CategoryOrder = order
      MonthStartHidden = [] }

/// Das Monatsfenster als YNAB-Stand (ADR 0101 Punkt 3): die Monate aus `GET /months` in YNABs Folge und der
/// Zeitpunkt dieses Lesens (UTC). Zustand, kein Ereignis (ADR 0083); das Nachlesen des Rahmens überschreibt ihn.
type YnabMonthWindow = {
    Months: string list
    FetchedAt: DateTime
}

/// Die Platzierung der Kategorien als YNAB-Stand (ADR 0101 Punkt 3): Gruppe und Kategorie in YNABs Folge aus
/// `GET /categories`, Grundlage für BBs Reihenfolge (ADR 0088 Punkt 3), und der Zeitpunkt dieses Lesens (UTC).
type YnabCategoryCatalog = {
    Placements: (Guid * Guid) list
    FetchedAt: DateTime
}

/// Der Monat nach "YYYY-MM-01".
let nextMonthKey (monthKey: string) : string =
    let first = DateTime.ParseExact(monthKey, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
    monthKeyOf (first.AddMonths 1)

/// Welchen Monat öffnet eine Rückschreibung im gehaltenen Fenster (ADR 0074 Punkt 4, ADR 0101 Punkt 6)? Nur eine
/// von YNAB bestätigte (`Written`) Zuweisung ungleich 0 (`newAssigned` in Milliunits) im letzten Monat des
/// Fensters öffnet den nächsten. BB rechnet die Grenze sonst nicht selbst: ein PATCH außerhalb gibt 404.
let monthOpenedBy (window: string list) (month: string) (newAssigned: int64) (outcome: LineOutcome) : string option =
    match outcome, window with
    | Written, _ :: _ when newAssigned <> 0L && month = List.max window -> Some (nextMonthKey month)
    | _ -> None

/// Soll die Kategorie angezeigt werden? Ausgeblendete, gelöschte und interne Kategorien
/// (Inflow: Ready to Assign) fallen weg.
let isVisible (category: YnabMonthCategory) : bool =
    not category.Hidden && not category.Deleted && not category.Internal

/// Der Stand einer Kategorie in einem Monat, wie BB ihn aus seinen Ereignissen faltet (ADR 0084, Nachtrag
/// zur Verfeinerung von qm5x9 und dgrp7). Beträge in Milliunits.
type AssignmentState = {
    /// Das Soll: was BB als Zugewiesen führt.
    Assigned: int64
    /// Der bestätigte Stand: was YNAB zuletzt bestätigt hat. Baseline der Echo-Regel.
    Confirmed: int64
    /// Die offene Rückschreibung: die Entscheidung, deren Wert noch nicht in YNAB bestätigt ist. Höchstens
    /// eine; Soll ungleich bestätigtem Stand nur mit ihr.
    Open: Guid option
    /// Weggeschoben (budgeting-pb4wf, ADR 0084 Punkt 7, Nachtrag 2026-12-01), Soll-Seite: die Beträge aus
    /// `MoneyMoved` mit der Kategorie als Quelle minus die mit ihr als Ziel, mit Vorzeichen. Ungleich
    /// `ConfirmedMovedAway` nur mit offener Rückschreibung, wie beim Soll.
    MovedAway: int64
    /// Weggeschoben, wie es YNAB zuletzt bestätigt hat.
    ConfirmedMovedAway: int64
}

/// Eine Kategorie ohne Eintrag in der Faltung: Soll, bestätigter Stand und Weggeschoben 0, nichts offen.
let unassigned : AssignmentState = { Assigned = 0L; Confirmed = 0L; Open = None; MovedAway = 0L; ConfirmedMovedAway = 0L }

// ============================================
// Targets anwenden (budgeting-h2zfn)
// ============================================

/// Die Vorschau von "Targets anwenden" aus dem Monatsmodell. Aufgenommen wird jede Kategorie
/// mit Fehlbetrag größer 0 und ohne pausiertes Target; neu = Soll + Fehlbetrag. Der Fehlbetrag ist BBs,
/// gerechnet gegen das Soll (`toBudgetMonthWith`, budgeting-hbhzf), deshalb gilt das auch bei offener
/// Rückschreibung. Pausierte Kategorien mit Fehlbetrag
/// größer 0 stehen getrennt in `Skipped`. Fehlbetrag 0 oder unbekannt fällt weg, eine in BB deaktivierte
/// Kategorie auch (`targetApplicationLines`, budgeting-t7dka). Zu verteilen
/// danach darf negativ sein. Liegt ein Betrag nicht auf 10 Milliunits, lehnt die Funktion ab,
/// weil YNAB sonst still rundet. Rein, ohne I/O.
let planTargetApplication (month: BudgetMonth) : Result<TargetPreview, string> =
    let lines, skipped = targetApplicationLines month

    let offGrid =
        lines |> List.tryFind (fun l -> not (isOnTenMilliunits l.OldAssigned && isOnTenMilliunits l.NewAssigned))

    match offGrid with
    | Some l ->
        Error $"Der Betrag für {l.CategoryName} liegt nicht auf 10 Milliunits (0,01 €) und würde beim Schreiben gerundet. BB wendet deshalb nichts an."
    | None ->
        let total = linesTotal month.ToBeBudgeted.Currency lines
        Ok
            { Month = month.Month
              Lines = lines
              Skipped = skipped
              Total = total
              ToBeBudgeted = month.ToBeBudgeted
              ToBeBudgetedAfter = { month.ToBeBudgeted with Amount = month.ToBeBudgeted.Amount - total.Amount }
              // Die Vorschau ist kein Befehl, die Id setzt der Client beim Übernehmen.
              CommandId = None }

// ============================================
// Target pausieren (budgeting-t6p8z, ADR 0073, ADR 0079)
// ============================================

/// Ein Pause-Ereignis (`TargetPaused`, `TargetPauseLifted`). Der Stand je Kategorie und Monat ist das jüngste. Ein Name je
/// Ereignis (budgeting-r3wq8): `PauseLifted` hieß in der früheren Spalte "Aufgehoben" und heißt in der Historie
/// `HistoryEntry.PauseLifted`.
[<RequireQualifiedAccess>]
type PauseKind =
    | Paused
    | PauseLifted

/// Was aus einem Auftrag Pausieren oder Aufheben wird.
type PausePlan = {
    /// Die Kategorie, wie der frisch gelesene Monat sie zeigt.
    Category: BudgetCategory
    /// Das festzuhaltende Ereignis. `None`: der Stand ist schon so, es entsteht keine Zeile.
    Event: PauseKind option
    /// Die Pause der Kategorie danach.
    After: PauseSource option
}

/// Die Ablehnung, wenn die Kategorie im Monat nicht sichtbar ist. Ohne Guid und Monatsschlüssel, die
/// Meldung liest ein Mensch (budgeting-r3wq8).
[<Literal>]
let CategoryNotVisibleText = "Die Kategorie ist in diesem Monat nicht sichtbar (ausgeblendet oder nicht vorhanden)."

/// Plant Pausieren oder Aufheben im übergebenen Monat. Die Monatsart prüft der Ablauf vorher.
/// `pausedInBbRaw` sind die gespeicherten BB-Pausen des Monats, auch die ohne Target: `toBudgetMonth`
/// meldet eine BB-Pause ohne Target nicht, sie wirkt nicht, aufheben lässt sie sich trotzdem
/// (budgeting-r3wq8). Abgelehnt werden eine im Monat nicht sichtbare Kategorie und Pausieren ohne
/// Target. Doppeltes Pausieren und Aufheben ohne BB-Pause ergeben kein Ereignis. Rein, ohne I/O.
let planPause (month: BudgetMonth) (pausedInBbRaw: Set<Guid>) (request: TargetPauseRequest) : Result<PausePlan, string> =
    let category =
        month.Groups
        |> List.collect (fun g -> g.Categories)
        |> List.tryFind (fun c -> c.Id = request.CategoryId)
    match category with
    | None -> Error CategoryNotVisibleText
    | Some c when request.Intent = PauseTarget && c.Target.IsNone ->
        Error $"{c.Name} hat kein Target. Pausieren geht nur mit Target."
    | Some c ->
        let inBb = pausedInBbRaw.Contains c.Id
        let event, pausedAfter =
            match request.Intent with
            | PauseTarget -> (if inBb then None else Some PauseKind.Paused), true
            | LiftPause -> (if inBb then Some PauseKind.PauseLifted else None), false
        Ok
            { Category = c
              Event = event
              After = (if pausedAfter then Some PausedInBb else None) }

/// Die Zeilen, die geschrieben werden, wenn die gezeigte Vorschau gegen die frisch geplante noch gilt; `None` heißt
/// "Stand hat sich geändert". Die gezeigte trägt nur die gewählten Zeilen (budgeting-m3x7f): jede muss in der frischen
/// mit Kategorie, altem und neuem Zugewiesen stehen, und Zu verteilen davor muss gleich sein. Abgewählte oder neu
/// hinzugekommene Zeilen der frischen zählen nicht, sie werden nicht geschrieben. Ohne gewählte Zeile gilt sie nicht.
/// Namen, Targets und pausierte Zeilen zählen nicht. Die Zeilen kommen aus der frischen, in ihrer Reihenfolge.
let chosenLinesIfCurrent (shown: TargetPreview) (fresh: TargetPreview) : TargetLine list option =
    let key (l: TargetLine) = l.CategoryId, l.OldAssigned, l.NewAssigned
    let freshKeys = fresh.Lines |> List.map key |> Set.ofList
    let current =
        shown.Month = fresh.Month
        && shown.ToBeBudgeted = fresh.ToBeBudgeted
        && not (List.isEmpty shown.Lines)
        && shown.Lines |> List.forall (fun l -> freshKeys.Contains (key l))
    if current then
        let chosen = shown.Lines |> List.map (fun l -> l.CategoryId) |> Set.ofList
        Some (fresh.Lines |> List.filter (fun l -> chosen.Contains l.CategoryId))
    else
        None

/// Der frühere Text der Herkunft einer Budget-Bewegung, gelesen von der Budget-Migration und in Meldungen.
let originText (origin: MovementOrigin) : string =
    match origin with
    | TargetsApplied -> "Targets anwenden"
    | MoneyMoved -> "Verschieben"
    | MoneyAssigned -> "Zuweisen"

/// Liest die Spalte. Ein unbekannter Text wird gemeldet, nicht auf eine Herkunft abgebildet.
let originOfText (text: string) : Result<MovementOrigin, string> =
    match [ TargetsApplied; MoneyMoved; MoneyAssigned ] |> List.tryFind (fun o -> originText o = text) with
    | Some origin -> Ok origin
    | None -> Error $"Unbekannte Herkunft einer Budget-Bewegung: {text}"

/// Hängen die Zeilen eines Durchlaufs aneinander? Nur bei der Verschiebung: Quelle vor Ziel
/// (ADR 0069 Punkt 3). Bei Targets anwenden steht jede Zeile für sich.
let sendsInOrder (origin: MovementOrigin) : bool =
    match origin with
    | MoneyMoved -> true
    | TargetsApplied
    | MoneyAssigned -> false

/// Steht die Zeile noch aus? Fehlgeschlagen oder ohne Stand (der Lauf brach vor ihr ab).
let isOpenLine (latest: LineOutcome option) : bool =
    match latest with
    | None
    | Some (Failed _) -> true
    | Some Written
    | Some ChangedInYnab
    | Some WithdrawnInBb -> false

// ============================================
// Geld verschieben und zuweisen (ADR 0069, ADR 0078)
// ============================================


/// Eine Kategorie eines Auftrags: bei Verschieben neu = alt ∓ Betrag, bei Zuweisen der gesetzte Wert.
type MoveLine = {
    CategoryId: Guid
    CategoryName: string
    OldAssigned: Money
    NewAssigned: Money
}

/// Was aus einem Auftrag wird. `Lines` stehen in Sendereihenfolge: erst die Quelle, dann das Ziel.
/// Zuweisen hat genau eine Zeile.
type MovePlan = {
    Origin: MovementOrigin
    Lines: MoveLine list
}

/// Die Herkunft eines Verschiebens: zwischen zwei Kategorien eine Verschiebung, mit Zu verteilen auf einer
/// Seite ein Zuweisen. Die eine Regel für Planung und Befehls-Id.
let moveOriginOf (request: MoveRequest) : MovementOrigin =
    match request.Source, request.Target with
    | CategorySide _, CategorySide _ -> MoneyMoved
    | ToBeBudgetedSide, _
    | _, ToBeBudgetedSide -> MoneyAssigned

/// Der Grund, wenn ein neues Zugewiesen neben dem 10-Milliunits-Raster läge (`verb`: „verschoben“ oder „geändert“). Mit
/// YNAB-Ziel nennt er YNABs Rundung, ohne Ziel (ynab-sync-hvgyk) nur die Nachkommastellen; die Prüfung ist dieselbe.
let offGridText (onlyInBb: bool) (categoryName: string) (verb: string) : string =
    if onlyInBb then
        $"Der Betrag für {categoryName} hat mehr als zwei Nachkommastellen, deshalb wird nichts {verb}."
    else
        $"Der Betrag für {categoryName} liegt nicht auf 10 Milliunits (0,01 €). YNAB würde ihn runden, deshalb wird nichts {verb}."

/// Plant eine Verschiebung relativ zum übergebenen Monat. Zwischen zwei Kategorien entstehen zwei
/// Zeilen, mit Zu verteilen auf einer Seite eine, denn Zu verteilen ergibt sich aus den
/// Zuweisungen. Ein negatives neues Zugewiesen ist gültig (die Kategorie lebt vom Vortrag), eine
/// Sperre gegen negatives Verfügbar gibt es nicht. Abgelehnt werden Betrag kleiner gleich 0,
/// Beträge neben dem 10-Milliunits-Raster, gleiche Quelle und Ziel und im Monat fehlende
/// Kategorien; alle Gründe werden gesammelt. Rein, ohne I/O.
let planMove (onlyInBb: bool) (month: BudgetMonth) (request: MoveRequest) : Result<MovePlan, string> =
    let categories = month.Groups |> List.collect (fun g -> g.Categories)

    let resolve side =
        match side with
        | ToBeBudgetedSide -> Ok None
        | CategorySide id ->
            match categories |> List.tryFind (fun c -> c.Id = id) with
            | Some c -> Ok (Some c)
            | None -> Error CategoryNotVisibleText

    let source = resolve request.Source
    let target = resolve request.Target
    let amount = request.Amount.Amount

    let line (sign: decimal) (c: BudgetCategory) : MoveLine =
        { CategoryId = c.Id
          CategoryName = c.Name
          OldAssigned = c.Assigned
          NewAssigned = { c.Assigned with Amount = c.Assigned.Amount + sign * amount } }

    let lines =
        match source, target with
        | Ok s, Ok t ->
            (s |> Option.map (line -1m) |> Option.toList) @ (t |> Option.map (line 1m) |> Option.toList)
        | _ -> []

    let errors =
        [ if amount <= 0m then "Der Betrag muss größer als 0 sein."
          elif not (isOnTenMilliunits request.Amount) then "Der Betrag muss auf den Cent genau sein."
          if request.Source = request.Target then "Quelle und Ziel müssen verschieden sein."
          match source with
          | Error e -> e
          | Ok _ -> ()
          match target with
          | Error e -> e
          | Ok _ -> ()
          for l in lines do
              if not (isOnTenMilliunits l.NewAssigned) then
                  offGridText onlyInBb l.CategoryName "verschoben" ]

    if List.isEmpty errors then
        Ok
            { Origin = moveOriginOf request
              Lines = lines }
    else
        Error (String.concat " " (List.distinct errors))

/// Plant das Setzen eines Zugewiesen (ADR 0078): der gelesene Wert ist der alte, der eingegebene gilt.
/// Steht der Monat schon auf dem Wert, gibt es nichts zu tun (`None`). Ein negatives neues Zugewiesen
/// ist gültig. Abgelehnt werden eine im Monat fehlende Kategorie und Beträge neben dem
/// 10-Milliunits-Raster, alle Gründe gesammelt. Rein, ohne I/O.
let planAssign (month: BudgetMonth) (request: AssignRequest) : Result<MovePlan option, string> =
    let category =
        month.Groups
        |> List.collect (fun g -> g.Categories)
        |> List.tryFind (fun c -> c.Id = request.CategoryId)
    let errors =
        [ if category.IsNone then CategoryNotVisibleText
          if not (isOnTenMilliunits request.Assigned) then "Der Betrag muss auf den Cent genau sein." ]
    match category with
    | Some c when List.isEmpty errors ->
        if c.Assigned.Amount = request.Assigned.Amount then
            Ok None
        else
            let line =
                { CategoryId = c.Id
                  CategoryName = c.Name
                  OldAssigned = c.Assigned
                  NewAssigned = { c.Assigned with Amount = request.Assigned.Amount } }
            Ok (Some { Origin = MoneyAssigned; Lines = [ line ] })
    | _ -> Error (String.concat " " errors)

/// Plant Ausgleichen (ADR 0104): mehrere Zuweisungen mit Gegenseite Zu verteilen, relativ zum übergebenen
/// Monat. `ToToBeBudgeted` nimmt den Betrag aus der Kategorie (neu = alt − Betrag), `FromToBeBudgeted` gibt ihn
/// ihr (neu = alt + Betrag). Eine Sperre gegen Verfügbar unter 0 gibt es nicht. Abgelehnt wird der ganze Lauf
/// bei leerer Liste, doppelter Kategorie, Betrag kleiner gleich 0 oder neben dem 10-Milliunits-Raster und bei
/// einer im Monat fehlenden Kategorie; alle Gründe gesammelt. Rein, ohne I/O.
let planAssignMany (onlyInBb: bool) (month: BudgetMonth) (request: AssignManyRequest) : Result<MovePlan, string> =
    let categories = month.Groups |> List.collect (fun g -> g.Categories)
    let sign =
        match request.Direction with
        | ToToBeBudgeted -> -1m
        | FromToBeBudgeted -> 1m
    let ids = request.Lines |> List.map (fun l -> l.CategoryId)
    let resolved =
        request.Lines
        |> List.map (fun l -> l, categories |> List.tryFind (fun c -> c.Id = l.CategoryId))
    let lines =
        resolved
        |> List.choose (fun (l, c) ->
            c
            |> Option.map (fun c ->
                { CategoryId = c.Id
                  CategoryName = c.Name
                  OldAssigned = c.Assigned
                  NewAssigned = { c.Assigned with Amount = c.Assigned.Amount + sign * l.Amount.Amount } }))
    let errors =
        [ if List.isEmpty request.Lines then "Es fehlt mindestens eine Kategorie."
          if (List.distinct ids).Length <> ids.Length then "Eine Kategorie steht mehrfach im Auftrag."
          if request.Lines |> List.exists (fun l -> l.Amount.Amount <= 0m) then
              "Der Betrag muss größer als 0 sein."
          elif request.Lines |> List.exists (fun l -> not (isOnTenMilliunits l.Amount)) then
              "Der Betrag muss auf den Cent genau sein."
          if resolved |> List.exists (fun (_, c) -> c.IsNone) then CategoryNotVisibleText
          for l in lines do
              if not (isOnTenMilliunits l.NewAssigned) then
                  offGridText onlyInBb l.CategoryName "geändert" ]
    if List.isEmpty errors then
        Ok { Origin = MoneyAssigned; Lines = lines }
    else
        Error (String.concat " " (List.distinct errors))

// ============================================
// Historie je Kategorie (budgeting-dyn8g)
// ============================================

/// Die Monatsersten der Ausgaben-Balken: die 6 Monate bis einschließlich `shown`, aufsteigend. Vor
/// dem Januar des Jahres 1 gibt es keinen Monat, dort werden es weniger.
let spendingMonths (shown: DateTime) : DateTime list =
    let index = shown.Year * 12 + shown.Month - 1
    [ for back in SpendingMonthCount - 1 .. -1 .. 0 do
          let i = index - back
          if i >= 12 then
              DateTime(i / 12, i % 12 + 1, 1) ]

/// Die Monatserste von Targets prüfen (budgeting-p2zr6, ADR 0082 Punkt 7): die 12 vollen Monate vor dem
/// Monat von `today`, aufsteigend, der laufende nie. Vor dem Januar des Jahres 1 werden es weniger.
let targetCheckMonths (today: DateTime) : DateTime list =
    let index = today.Year * 12 + today.Month - 1
    [ for back in 12 .. -1 .. 1 do
          let i = index - back
          if i >= 12 then
              DateTime(i / 12, i % 12 + 1, 1) ]

/// Welche Bewegungen die Historie liest (budgeting-dyn8g). `None` heißt: ohne diese Einschränkung.
/// budgeting-h7q4v liest so alle Kategorien und filtert nach Herkunft.
type MovementFilter = {
    CategoryId: Guid option
    /// "YYYY-MM-01".
    Month: string option
    Origin: MovementOrigin option
}

/// Die Monatssummen zu den Monaten der Balken. Ein Monat ohne Summe steht mit 0 da.
let spendingOf (months: DateTime list) (sums: (DateTime * Money) list) : MonthSpending list =
    let byMonth = Map.ofList sums
    months
    |> List.map (fun m ->
        { Month = monthKeyOf m
          Activity = byMonth |> Map.tryFind m |> Option.defaultValue { Amount = 0m; Currency = "EUR" } })

/// Bewegungen, Pause-Ereignisse und Target-Änderungen einer Kategorie gemischt, neueste zuerst
/// (budgeting-t6p8z, budgeting-k8wq3, zusammengelegt in budgeting-h7q4v). Alle drei Listen kommen schon
/// neueste zuerst. Ein stabiles Sortieren: bei gleichem Zeitpunkt steht die Bewegung vor der Pause und
/// die Pause vor der Target-Änderung.
let mergeHistory (movements: HistoryMovement list) (pauses: HistoryEntry list) (changes: HistoryTargetChange list) : HistoryEntry list =
    (movements |> List.map Movement) @ pauses @ (changes |> List.map TargetChanged)
    |> List.sortByDescending historyEntryTime

// ============================================
// Fehlbetrag in BB (budgeting-v7kfw, budgeting-hbhzf, ADR 0084 Punkt 7)
// ============================================

/// Der Fehlbetrag, wie BB ihn rechnet: gerechnet mit Betrag oder nicht gerechnet mit Grund.
type UnderfundedResult =
    | Computed of Money
    | NotComputed of reason: string

/// Nach welcher Formel BB den Fehlbetrag eines Targets rechnet (Zuordnungstabelle in budgeting-v7kfw).
type UnderfundedRule =
    /// NEED mit Datum und „Auffüllen bis“, ohne Wahl oder ohne Rhythmus, oder TBD: aufrunden auf Cent von (Betrag − Übertrag)
    /// / verbleibende Monate, dann − Zugewiesen.
    | DueDateRule of due: string
    /// NEED mit Datum, Rhythmus und „Zurücklegen“ (`NeedsWholeAmount = Some true`, budgeting-m4r3z): aufrunden auf Cent von
    /// (Betrag − Zuweisungen der Periodenmonate vor dem gelesenen Monat) / verbleibende Monate, dann − Zugewiesen.
    /// Der Übertrag zählt nicht.
    | SetAsideDueRule of due: string
    /// NEED "Refill up to" monatlich ohne Datum: Betrag − (Übertrag + Zugewiesen).
    | RefillRule
    /// NEED monatlich ohne Datum oder MF: Betrag − Zugewiesen.
    | MonthlyRule
    /// NEED wöchentlich mit Wochentag (0 Sonntag bis 6 Samstag): Vorkommen im Monat × Betrag − Zugewiesen.
    | WeeklyRule of day: int
    /// TB: Betrag − Verfügbar.
    | BalanceRule

/// Kehrt das Target wieder, mit einem Abstand über 0?
let private hasRhythm (rhythm: TargetRhythm) : bool =
    match rhythm with
    | Weeks n
    | Months n
    | Years n -> n > 0
    | NoRhythm -> false

/// Die Formel zu einem Target, in der Reihenfolge der Zuordnungstabelle geprüft. `Error` trägt den Grund,
/// warum BB dieses Target nicht rechnet.
let underfundedRuleOf (target: Target) : Result<UnderfundedRule, string> =
    match target.Kind, target.Date with
    // „Zurücklegen“ nur mit Rhythmus: ohne ihn gibt es keine Periodenmonate, und ein einmaliges Ziel forderte jeden
    // Monat neu. Ohne Rhythmus rechnet BB wie vor budgeting-m4r3z mit dem Übertrag (`DueDateRule`).
    | Need, Some due when target.NeedsWholeAmount = Some true && hasRhythm target.Rhythm -> Ok (SetAsideDueRule due)
    | Need, Some due
    | TargetBalanceByDate, Some due -> Ok (DueDateRule due)
    | TargetBalanceByDate, None -> Error "TBD ohne Datum"
    | Need, None ->
        match target.Rhythm, target.NeedsWholeAmount, target.Day with
        | Months 1, Some false, _ -> Ok RefillRule
        | Months 1, _, _ -> Ok MonthlyRule
        | Weeks 1, _, Some day when day >= 0 && day <= 6 -> Ok (WeeklyRule day)
        | Weeks 1, _, Some day -> Error $"NEED wöchentlich mit unbekanntem Wochentag {day}"
        | Weeks 1, _, None -> Error "NEED wöchentlich ohne Wochentag"
        | Weeks n, _, _ -> Error $"NEED alle {n} Wochen"
        | Months n, _, _ -> Error $"NEED alle {n} Monate ohne Datum"
        | Years n, _, _ -> Error $"NEED alle {n} Jahre ohne Datum"
        | NoRhythm, _, _ -> Error "NEED ohne Rhythmus"
    | MonthlyFunding, _ -> Ok MonthlyRule
    | TargetBalance, _ -> Ok BalanceRule
    | Debt, _ -> Error "DEBT rechnet BB nicht"
    | OtherKind goalType, _ -> Error $"Unbekannte Target-Art {goalType}"

let private monthIndexOf (text: string) : int option =
    // "YYYY-MM-DD" und "YYYY-MM-01": nur Jahr und Monat zählen.
    match DateTime.TryParseExact(text, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None) with
    | true, day -> Some (day.Year * 12 + day.Month - 1)
    | false, _ -> None

/// Die verbleibenden Monate vom gelesenen Monat bis zum Monat der Fälligkeit, beide eingeschlossen.
/// Eine Fälligkeit im gelesenen Monat oder davor ergibt 1.
let remainingMonths (month: string) (due: string) : Result<int, string> =
    match monthIndexOf month, monthIndexOf due with
    | Some m, Some d -> Ok (max 1 (d - m + 1))
    | None, _ -> Error $"Monat {month} nicht lesbar"
    | _, None -> Error $"Fälligkeit {due} nicht lesbar"

let private dayOf (text: string) : DateTime option =
    match DateTime.TryParseExact(text, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.None) with
    | true, day -> Some day
    | false, _ -> None

/// Ein Rhythmus als Verschiebung um k Schritte, immer vom gespeicherten Datum aus, damit ein Monatsende (31.)
/// nicht wandert. `None` ohne Rhythmus.
let private rhythmShift (rhythm: TargetRhythm) : (DateTime -> int -> DateTime) option =
    match rhythm with
    | Weeks n when n > 0 -> Some (fun date k -> date.AddDays(float (7 * n * k)))
    | Months n when n > 0 -> Some (fun date k -> date.AddMonths(n * k))
    | Years n when n > 0 -> Some (fun date k -> date.AddYears(n * k))
    | _ -> None

let private monthIndexOfDay (day: DateTime) : int = day.Year * 12 + day.Month - 1

/// Wie viele Rhythmus-Schritte vom gespeicherten Datum bis zur ersten Fälligkeit im Monat `monthIndex` oder danach.
let private stepsUntil (shift: DateTime -> int -> DateTime) (date: DateTime) (monthIndex: int) : int =
    Seq.initInfinite id |> Seq.find (fun k -> monthIndexOfDay (shift date k) >= monthIndex)

/// Die Fälligkeit für die Formel "Mit Fälligkeit" im gelesenen Monat `month` (budgeting-r4kqm). Bei einem
/// Target mit Rhythmus ist es die erste Fälligkeit ab dem gelesenen Monat: das gespeicherte Datum, so oft
/// um den Rhythmus verschoben, bis es im gelesenen Monat oder danach liegt. YNAB lässt das gespeicherte
/// Datum eines wiederkehrenden Ziels oft in der Vergangenheit stehen, schiebt es bei manchen Zielen aber jedes
/// Jahr weiter (budgeting-ejezq); `dueFrom` rechnet in beiden Fällen die erste Fälligkeit ab dem gelesenen Monat.
/// Ohne Rhythmus oder mit unlesbarem Datum bleibt das gespeicherte Datum.
let dueFrom (rhythm: TargetRhythm) (month: string) (due: string) : string =
    match dayOf due, rhythmShift rhythm, monthIndexOf month with
    | Some date, Some shift, Some monthIndex ->
        (shift date (stepsUntil shift date monthIndex)).ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
    | _ -> due

/// Die Monate der laufenden Periode vor dem gelesenen Monat `month` (budgeting-b9869), aufsteigend als
/// "YYYY-MM-01". Die Periode beginnt im späteren von zwei Monaten (budgeting-ejezq, Entscheidung Roman):
/// dem Monat nach der vorigen Fälligkeit (die Fälligkeit aus `dueFrom`, um einen Rhythmus-Schritt zurück) und,
/// wenn lesbar, dem Anlegemonat `createdIn` ("YYYY-MM-01"). Der Monat der vorigen Fälligkeit gehört zur vorigen
/// Periode: Die Zahlung, die sie abschließt, geht meist dort ab und würde sonst die neue Periode gleich mit
/// decken (ein Jahrestarget stand dann das ganze Jahr auf erfüllt, Fehlbetrag 0). Der Anlegemonat begrenzt nur
/// ein Ziel, das jünger als ein Rhythmus ist; ob das gespeicherte Datum verschoben ist, spielt keine Rolle, weil
/// YNAB es bei manchen Zielen jedes Jahr weiterschiebt. YNAB rechnet ab dem Monat der vorigen Fälligkeit und vor
/// der ersten Fälligkeit ab dem Anlegemonat (budgeting-pf8n7); BB weicht hier bewusst ab (ADR 0084 Punkt 7,
/// Nachtrag 2026-12-04). Der gelesene Monat gehört nicht dazu: seine Aktivität steckt nicht im Übertrag, ihre
/// Ausgaben zählten sonst doppelt. Ohne Rhythmus oder mit unlesbarem Datum: keine Monate.
let periodMonthsBefore (rhythm: TargetRhythm) (createdIn: string option) (month: string) (due: string) : string list =
    match dayOf due, rhythmShift rhythm, monthIndexOf month with
    | Some date, Some shift, Some monthIndex ->
        let afterPreviousDue = monthIndexOfDay (shift date (stepsUntil shift date monthIndex - 1)) + 1
        let start =
            match createdIn |> Option.bind monthIndexOf with
            | Some created -> max created afterPreviousDue
            | None -> afterPreviousDue
        [ start .. monthIndex - 1 ]
        |> List.map (fun index -> DateTime(index / 12, index % 12 + 1, 1).ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture))
    | _ -> []

/// Die früheren Monate, deren Aktivität BB für den Fehlbetrag eines Targets im gelesenen Monat braucht: nur
/// bei "Mit Fälligkeit" mit Rhythmus, „Auffüllen bis“ oder ohne Wahl, sonst keine.
let periodMonthsOf (target: Target) (month: string) : string list =
    match underfundedRuleOf target with
    | Ok (DueDateRule due) -> periodMonthsBefore target.Rhythm target.CreatedIn month due
    | _ -> []

/// Die früheren Monate, deren Zuweisungen BB für den Fehlbetrag eines Targets im gelesenen Monat braucht
/// (budgeting-m4r3z): nur bei „Zurücklegen“ mit Fälligkeit und Rhythmus, sonst keine. Der Periodenbeginn ist
/// derselbe wie bei den Ausgaben (`periodMonthsBefore`).
let setAsideMonthsOf (target: Target) (month: string) : string list =
    match underfundedRuleOf target with
    | Ok (SetAsideDueRule due) -> periodMonthsBefore target.Rhythm target.CreatedIn month due
    | _ -> []

/// Der Grund, wenn für einen Monat der laufenden Periode keine Aktivität vorliegt: er liegt vor der ersten
/// Buchung des Kassenbuchs (budgeting-k5q2w).
[<Literal>]
let PeriodActivityMissingText = "Aktivität der Periode fehlt"

/// Der Grund, wenn für einen Monat der laufenden Periode keine Zuweisungen vorliegen (budgeting-m4r3z): der Monats-Stream
/// hat kein Ereignis, und der Monat liegt nicht nach dem Monat des geltenden Ankers, BB hat ihn also vielleicht nie
/// gelesen. Ein leerer Monat nach dem Anker zählt 0 (budgeting-wjcqg, ADR 0084 Nachtrag 2026-12-17).
[<Literal>]
let PeriodAssignedMissingText = "Zuweisungen der Periode fehlen"

/// Die Ausgaben der Periode: minus die Summe der Aktivität in `months`, Zuflüsse senken sie nicht unter 0.
/// `earlierActivity` ist die Aktivität der Kategorie je Monat ("YYYY-MM-01"). Fehlt ein Monat: `Error`.
let private periodSpending (months: string list) (earlierActivity: Map<string, Money>) : Result<decimal, string> =
    let found = months |> List.choose (fun m -> earlierActivity |> Map.tryFind m)
    if found.Length < months.Length then
        Error PeriodActivityMissingText
    else
        Ok (max 0m (-(found |> List.sumBy (fun a -> a.Amount))))

/// Die Zuweisungen der Periode: die Summe des Zugewiesen in `months`. `earlierAssigned` ist das Zugewiesen der
/// Kategorie je Monat ("YYYY-MM-01") aus `Assignments.periodAssignedOf`. Fehlt ein Monat: `Error` (budgeting-m4r3z).
let private periodAssignedSum (months: string list) (earlierAssigned: Map<string, Money>) : Result<decimal, string> =
    let found = months |> List.choose (fun m -> earlierAssigned |> Map.tryFind m)
    if found.Length < months.Length then
        Error PeriodAssignedMissingText
    else
        Ok (found |> List.sumBy (fun a -> a.Amount))

/// Wie oft der Wochentag `day` (0 Sonntag bis 6 Samstag, wie `DayOfWeek`) im Monat vorkommt.
let weekdayCount (month: string) (day: int) : Result<int, string> =
    match monthIndexOf month with
    | None -> Error $"Monat {month} nicht lesbar"
    | Some index ->
        let year = index / 12
        let monthNumber = index % 12 + 1
        [ 1 .. DateTime.DaysInMonth(year, monthNumber) ]
        |> List.filter (fun d -> int (DateTime(year, monthNumber, d).DayOfWeek) = day)
        |> List.length
        |> Ok

/// Auf den Cent aufgerundet. Nur für die Formel mit Fälligkeit, damit der Betrag auf 10 Milliunits liegt.
let private ceilingToCent (amount: decimal) : decimal =
    Math.Ceiling(amount * 100m) / 100m

/// BBs Fehlbetrag eines Targets im gelesenen Monat `month` ("YYYY-MM-01"), ohne I/O (ADR 0084 Punkt 7).
/// Übertrag = Verfügbar − Zugewiesen − Aktivität, also Verfügbar = Übertrag + Zugewiesen + Aktivität. Ein
/// negatives Ergebnis ist 0. Eine Pause spielt hier keine Rolle, ihre Wirkung entscheidet der Aufrufer.
/// `earlierActivity` ist die Aktivität der Kategorie in früheren Monaten ("YYYY-MM-01"). "Mit Fälligkeit" zählt
/// die Ausgaben der laufenden Periode als gedeckt (budgeting-b9869): gedeckt = Übertrag + Ausgaben der Periode vor
/// dem gelesenen Monat (`periodMonthsOf`; Periodenbeginn nach `periodMonthsBefore`, beim Beginn bewusst abweichend
/// von YNAB, ADR 0084 Nachtrag 2026-12-04). Fehlt dafür ein Monat, ist das Ergebnis nicht gerechnet. Bei
/// „Zurücklegen“ (`SetAsideDueRule`, budgeting-m4r3z) zählen statt Übertrag und Ausgaben nur die Zuweisungen der
/// Periodenmonate vor dem gelesenen Monat (`earlierAssigned`, Zugewiesen je Monat aus BBs Faltung, `setAsideMonthsOf`);
/// fehlt ein Monat, ist das Ergebnis nicht gerechnet (`PeriodAssignedMissingText`).
/// `movedAway` ist das Weggeschoben des Monats (budgeting-pb4wf): bei Monatlich und Wöchentlich zählt es, nicht unter 0,
/// zum Zugewiesen, weil verschobenes Geld verwendet ist wie eine Ausgabe. Hier weicht BB bewusst von YNAB ab.
let underfunded
    (target: Target)
    (month: string)
    (assigned: Money)
    (movedAway: Money)
    (carryover: Money)
    (activity: Money)
    (earlierActivity: Map<string, Money>)
    (earlierAssigned: Map<string, Money>)
    : UnderfundedResult =
    let goal = target.Goal.Amount
    let available = carryover.Amount + assigned.Amount + activity.Amount
    let assignedWithMovedAway = assigned.Amount + max 0m movedAway.Amount
    let amount =
        match underfundedRuleOf target with
        | Error reason -> Error reason
        | Ok (DueDateRule due) ->
            periodSpending (periodMonthsOf target month) earlierActivity
            |> Result.bind (fun spent ->
                remainingMonths month (dueFrom target.Rhythm month due)
                |> Result.map (fun months ->
                    ceilingToCent ((goal - (carryover.Amount + spent)) / decimal months) - assigned.Amount))
        | Ok (SetAsideDueRule due) ->
            periodAssignedSum (setAsideMonthsOf target month) earlierAssigned
            |> Result.bind (fun covered ->
                remainingMonths month (dueFrom target.Rhythm month due)
                |> Result.map (fun months -> ceilingToCent ((goal - covered) / decimal months) - assigned.Amount))
        | Ok RefillRule -> Ok (goal - (carryover.Amount + assigned.Amount))
        | Ok MonthlyRule -> Ok (goal - assignedWithMovedAway)
        | Ok (WeeklyRule day) -> weekdayCount month day |> Result.map (fun count -> decimal count * goal - assignedWithMovedAway)
        | Ok BalanceRule -> Ok (goal - available)
    match amount with
    | Ok value -> Computed { Amount = max 0m value; Currency = target.Goal.Currency }
    | Error reason -> NotComputed reason

/// Die früheren Monate, die `monthsOf` für die Targets im Monat `month` nennt, jeder Monat einmal, aufsteigend. Rein.
let private monthsNeededBy (monthsOf: Target -> string -> string list) (targets: Map<Guid, Target>) (month: string) : string list =
    targets
    |> Map.toList
    |> List.collect (fun (_, t) -> monthsOf t month)
    |> List.distinct
    |> List.sort

/// Die Kategorien, für deren Target `monthsOf` im Monat `month` mindestens einen Monat nennt, jede einmal. Rein.
let private categoriesNeededBy (monthsOf: Target -> string -> string list) (targets: Map<Guid, Target>) (month: string) : Guid list =
    targets
    |> Map.toList
    |> List.filter (fun (_, t) -> not (List.isEmpty (monthsOf t month)))
    |> List.map fst

/// Die früheren Monate, deren Aktivität der Fehlbetrag im Monat `month` braucht (budgeting-b9869): die
/// Periodenmonate aller Targets (`periodMonthsOf`), jeder Monat einmal, aufsteigend. Hängt nur an BBs Targets und am Monat,
/// damit die Ausgaben vor dem Monatsmodell geladen werden können (budgeting-hbhzf). Rein, ohne I/O.
let periodMonthsNeeded (targets: Map<Guid, Target>) (month: string) : string list =
    monthsNeededBy periodMonthsOf targets month

/// Die Kategorien, deren Target Periodenmonate braucht (`periodMonthsOf`, budgeting-k5q2w), jede einmal. Rein.
let periodCategoriesNeeded (targets: Map<Guid, Target>) (month: string) : Guid list =
    categoriesNeededBy periodMonthsOf targets month

/// Die früheren Monate, deren Zuweisungen der Fehlbetrag im Monat `month` braucht (budgeting-m4r3z): die
/// Periodenmonate aller Targets mit „Zurücklegen“ (`setAsideMonthsOf`), jeder Monat einmal, aufsteigend. Rein.
let setAsideMonthsNeeded (targets: Map<Guid, Target>) (month: string) : string list =
    monthsNeededBy setAsideMonthsOf targets month

/// Die Kategorien, deren Target die Zuweisungen früherer Periodenmonate braucht (`setAsideMonthsOf`), jede einmal. Rein.
let setAsideCategoriesNeeded (targets: Map<Guid, Target>) (month: string) : Guid list =
    categoriesNeededBy setAsideMonthsOf targets month

let private firstOfMonth (monthKey: string) : DateTime =
    DateTime.ParseExact(monthKey, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)

/// Formt die Monatssummen aus dem Kassenbuch in die Aktivität je Kategorie und Monat ("YYYY-MM-01"), die
/// `toBudgetMonthWith` nimmt (budgeting-k5q2w). Lückenlos: ein Monat ohne Buchung der Kategorie steht mit 0
/// da. Nur ein Monat vor dem Monat der ersten Buchung (`firstEntry`) fehlt, ohne Buchung fehlt jeder. Rein.
let periodActivityFromLedger
    (categoryIds: Guid list)
    (months: string list)
    (firstEntry: DateTime option)
    (sums: Map<Guid, (DateTime * Money) list>)
    : Map<Guid, Map<string, Money>> =
    let covered =
        match firstEntry with
        | None -> []
        | Some first ->
            let start = DateTime(first.Year, first.Month, 1)
            months |> List.filter (fun m -> firstOfMonth m >= start)
    categoryIds
    |> List.distinct
    |> List.map (fun id ->
        let byMonth = sums |> Map.tryFind id |> Option.defaultValue [] |> Map.ofList
        id,
        covered
        |> List.map (fun m -> m, byMonth |> Map.tryFind (firstOfMonth m) |> Option.defaultValue { Amount = 0m; Currency = TargetCurrency })
        |> Map.ofList)
    |> Map.ofList

let private toBudgetCategory
    (month: string)
    (assignments: Map<Guid, AssignmentState> option)
    (periodActivity: Map<Guid, Map<string, Money>> option)
    (periodAssigned: Map<Guid, Map<string, Money>>)
    (targets: Map<Guid, Target>)
    (pausedInBb: Set<Guid>)
    (c: YnabMonthCategory)
    : BudgetCategory =
    let target = targets |> Map.tryFind c.Id
    let state = assignments |> Option.map (fun m -> m |> Map.tryFind c.Id |> Option.defaultValue unassigned)
    // Zugewiesen ist BBs Soll. Aktivität und Verfügbar kommen aus `c`: beim Lesen der Seite BBs abgeleitete Werte
    // (`bbMonthOf`, ADR 0101 Punkt 4), in den Befehlen YNABs.
    let assigned =
        match state with
        | Some s -> euroOfMilliunits s.Assigned
        | None -> c.Assigned
    // Der Übertrag (Vortrag) aus `c`, unabhängig vom Soll (ADR 0084 Punkt 7). Aus `bbMonthOf` ist er der des Stands.
    let carryover = { c.Available with Amount = c.Available.Amount - c.Assigned.Amount - c.Activity.Amount }
    // Weggeschoben aus der Faltung (budgeting-pb4wf); ohne Faltung gibt es keine BB-Verschiebung, also 0.
    let movedAway =
        match state with
        | Some s -> euroOfMilliunits s.MovedAway
        | None -> { c.Assigned with Amount = 0m }
    // BBs Fehlbetrag gegen das Soll (budgeting-hbhzf). Nicht gerechnet heißt kein Fehlbetrag, wie ohne Target.
    let underfundedOf (rule: Target) =
        periodActivity
        |> Option.bind (fun activity ->
            let earlier = activity |> Map.tryFind c.Id |> Option.defaultValue Map.empty
            let earlierAssigned = periodAssigned |> Map.tryFind c.Id |> Option.defaultValue Map.empty
            match underfunded rule month assigned movedAway carryover c.Activity earlier earlierAssigned with
            | Computed value -> Some value
            | NotComputed _ -> None)
    { Id = c.Id
      Name = c.Name.Trim()
      Assigned = assigned
      Activity = c.Activity
      Available = c.Available
      Underfunded = target |> Option.bind underfundedOf
      // Das Target ist BBs Regel für diesen Monat, YNABs Goal zählt nicht (budgeting-eh8xe, ADR 0084 Punkt 6).
      Target = target
      // Eine BB-Pause ohne Target wirkt nicht und wird nicht gemeldet (budgeting-r3wq8). Eine Pause in YNAB wirkt
      // nicht (budgeting-eh8xe, Nachtrag ADR 0079).
      Pause = (if target.IsSome && pausedInBb.Contains c.Id then Some PausedInBb else None)
      OpenWriteBack = state |> Option.bind (fun s -> s.Open)
      // Das Target gegenüber YNAB setzt `withTargetInYnab` (budgeting-e2z7v).
      TargetInYnab = None
      Deactivated = None
      // YNABs Aktivität aus dem Stand setzt nur das Lesen der Seite (`withActivityInYnab`, budgeting-m5pqn).
      ActivityInYnab = None
      // YNABs Vortrag als Vergleich setzt nur das Lesen der Seite (`withYnabComparison`, budgeting-mz7gg).
      CarryoverInYnab = None }

/// Gruppiert die sichtbaren Kategorien nach Kategoriegruppe. Die Folge ist die der Monatsantwort
/// und damit ungeordnet (ADR 0074 Punkt 6): `toBudgetMonth` dient den Server-Abläufen, die Seite
/// ordnet mit `orderGroups`. Eine Gruppe ohne sichtbare Kategorie erscheint nicht.
///
/// `pausedInBb` sind die Kategorien, deren Target in BB für diesen Monat pausiert ist, `targets` BBs Regeln
/// im Monat (budgeting-eh8xe). Hier und nur hier kommen YNAB-Monat, BB-Pause und Target zusammen (ADR 0079
/// Punkt 3). Eine Id, die im Monat fehlt, ändert nichts.
///
/// `assignments` ist BBs Faltung des Monats (budgeting-dgrp7): mit ihr zeigt Zugewiesen das Soll und eine
/// offene Rückschreibung ihre Markierung; eine Kategorie ohne Eintrag hat Soll 0. `None` zeigt YNABs
/// Zugewiesen ohne Markierung, etwa wenn das Lesen die Faltung nicht festhalten konnte.
///
/// `periodActivity` sind die Ausgaben der Periodenmonate je Kategorie aus dem Kassenbuch (`periodMonthsNeeded`,
/// `periodActivityFromLedger`). Damit trägt jede Kategorie mit Target BBs Fehlbetrag (`underfunded`, gegen
/// Zugewiesen, budgeting-hbhzf); rechnet BB ihn nicht, ist er `None`. `None` statt der Ausgaben heißt: kein
/// Fehlbetrag in keiner Zeile, etwa wenn das Kassenbuch nicht lesbar war.
let toBudgetMonthWith
    (assignments: Map<Guid, AssignmentState> option)
    (periodActivity: Map<Guid, Map<string, Money>> option)
    (periodAssigned: Map<Guid, Map<string, Money>>)
    (targets: Map<Guid, Target>)
    (pausedInBb: Set<Guid>)
    (month: YnabMonth)
    : BudgetMonth =
    let groups =
        month.Categories
        |> List.filter isVisible
        |> List.fold
            (fun (order: string list, byGroup: Map<string, BudgetCategory list>) c ->
                let name = c.GroupName.Trim()
                let order' = if Map.containsKey name byGroup then order else name :: order
                let existing = byGroup |> Map.tryFind name |> Option.defaultValue []
                order', Map.add name (toBudgetCategory month.Month assignments periodActivity periodAssigned targets pausedInBb c :: existing) byGroup)
            ([], Map.empty)
        |> fun (order, byGroup) ->
            order
            |> List.rev
            |> List.map (fun name -> { Name = name; Categories = byGroup[name] |> List.rev })

    { Month = month.Month
      ToBeBudgeted = month.ToBeBudgeted
      Groups = groups
      CopiedAt = None
      ToBeBudgetedInYnab = None
      MonthOverspent = None
      PreviousMonthOverspent = None
      MonthOverspentParts = None
      PreviousMonthOverspentParts = None }

/// Der Monat mit YNABs Zugewiesen, ohne BBs Faltung und ohne Ausgaben der Periode (Targets prüfen, das den
/// Fehlbetrag nicht nutzt). Ein Target, das Periodenmonate braucht, bleibt hier ohne Fehlbetrag.
let toBudgetMonth (targets: Map<Guid, Target>) (pausedInBb: Set<Guid>) (month: YnabMonth) : BudgetMonth =
    toBudgetMonthWith None (Some Map.empty) Map.empty targets pausedInBb month

// ============================================
// YNAB-Stand und abgeleitete Werte (budgeting-m5pqn, ADR 0101)
// ============================================

/// Ob der YNAB-Stand eines Monats noch gilt (ADR 0101 Punkt 6, budgeting-ffjk9).
[<RequireQualifiedAccess>]
type SnapshotValidity =
    /// So, wie YNAB den Monat beim letzten Beobachten lieferte. Jedes Beobachten schreibt den Stand so.
    | Current
    /// Veralteter YNAB-Stand: ein Budget-Befehl auf einem früheren Monat hat danach in YNAB geschrieben, der
    /// Vortrag kann sich geändert haben. Das nächste Nachziehen beobachtet den Monat, gleich wie alt der Stand ist.
    | Outdated

/// Der YNAB-Stand eines Monats (ADR 0101 Punkt 3): eine Kopie von YNABs Rechnung und Stammdaten, keine
/// Entscheidung. Zustand, kein Ereignis (ADR 0083); das Beobachten überschreibt ihn. `Raw` ist der Monat, wie
/// YNAB ihn beim Beobachten lieferte, `FetchedAt` der Zeitpunkt dieses Lesens (UTC), `Validity`, ob er seitdem
/// veraltet ist (`SnapshotValidity`).
type YnabMonthSnapshot = {
    Raw: YnabMonth
    FetchedAt: DateTime
    Validity: SnapshotValidity
}

/// Wie alt der Stand eines Monats höchstens sein darf, bevor das Nachziehen ihn beobachtet (ADR 0101 Punkt 6).
let MonthSnapshotMaxAge : TimeSpan = TimeSpan.FromSeconds 60.

/// Wie alt Fenster und Platzierung höchstens sein dürfen, bevor das Nachziehen sie nachliest (ADR 0101 Punkt 6).
let FrameStateMaxAge : TimeSpan = TimeSpan.FromMinutes 5.

/// Muss das Nachziehen den Monat beobachten? Ohne Stand, bei einem veralteten Stand oder einem, der älter ist als
/// `MonthSnapshotMaxAge`, gemessen an `now` (UTC). Genau 60 s alt zählt noch als frisch.
let monthSyncDue (now: DateTime) (snapshot: YnabMonthSnapshot option) : bool =
    match snapshot with
    | None -> true
    | Some s ->
        match s.Validity with
        | SnapshotValidity.Outdated -> true
        | SnapshotValidity.Current -> now - s.FetchedAt > MonthSnapshotMaxAge

/// Muss das Nachziehen einen Teil des Rahmens nachlesen? Ohne Stand oder wenn sein `FetchedAt` älter ist als
/// `FrameStateMaxAge`.
let frameStateDue (now: DateTime) (fetchedAt: DateTime option) : bool =
    match fetchedAt with
    | None -> true
    | Some at -> now - at > FrameStateMaxAge

/// Der Vortrag einer Kategorie aus dem Stand: YNABs Verfügbar minus Zugewiesen minus Aktivität, alle drei aus
/// demselben Stand (ADR 0101 Punkt 3). Hängt weder am Soll noch am Kassenbuch.
let carryoverOf (c: YnabMonthCategory) : Money =
    { c.Available with Amount = c.Available.Amount - c.Assigned.Amount - c.Activity.Amount }

/// Führt das Kassenbuch die Aktivität des Monats ("YYYY-MM-01")? Ab dem Monat seiner ersten Buchung
/// (`firstEntry`) ja, davor und ohne Buchung nein (ADR 0101 Punkt 2), wie `periodActivityFromLedger`.
let ledgerCoversMonth (firstEntry: DateTime option) (monthKey: string) : bool =
    match firstEntry with
    | None -> false
    | Some first -> firstOfMonth monthKey >= DateTime(first.Year, first.Month, 1)

/// Die Aktivität je Kategorie des Stands im Monat (ADR 0101 Punkt 2): führt das Kassenbuch den Monat, seine
/// Summe (`ledgerSums`, eine Kategorie ohne Buchung hat 0), sonst die Aktivität aus dem Stand. Rein.
let monthActivity (firstEntry: DateTime option) (ledgerSums: Map<Guid, Money>) (snapshot: YnabMonth) : Map<Guid, Money> =
    let fromLedger = ledgerCoversMonth firstEntry snapshot.Month
    snapshot.Categories
    |> List.map (fun c ->
        c.Id,
        if fromLedger then
            ledgerSums |> Map.tryFind c.Id |> Option.defaultValue { Amount = 0m; Currency = c.Activity.Currency }
        else
            c.Activity)
    |> Map.ofList

/// Verfügbar = Vortrag + Soll + Aktivität (ADR 0101 Punkt 4).
let derivedAvailable (carryover: Money) (assigned: Money) (activity: Money) : Money =
    { carryover with Amount = carryover.Amount + assigned.Amount + activity.Amount }

/// Zu verteilen = Zu verteilen des Stands minus die Summe von (Soll minus YNABs Zugewiesen im Stand) über alle
/// Kategorien des Monats (ADR 0101 Punkt 4), auch über ausgeblendete und solche, die nur in der Faltung stehen.
/// Eine Verschiebung zwischen zwei Kategorien ändert die Summe nicht. Gerechnet in Milliunits.
let derivedToBeBudgeted (assignments: Map<Guid, AssignmentState>) (snapshot: YnabMonth) : Money =
    let inSnapshot = snapshot.Categories |> List.map (fun c -> c.Id, toMilliunits c.Assigned) |> Map.ofList
    let ids = Set.union (inSnapshot |> Map.keys |> Set.ofSeq) (assignments |> Map.keys |> Set.ofSeq)
    let soll id =
        match assignments |> Map.tryFind id with
        | Some s -> s.Assigned
        | None -> unassigned.Assigned
    let difference =
        ids |> Seq.sumBy (fun id -> soll id - (inSnapshot |> Map.tryFind id |> Option.defaultValue 0L))
    { snapshot.ToBeBudgeted with Amount = decimal (toMilliunits snapshot.ToBeBudgeted - difference) / 1000m }

/// Der Monat aus BBs Sicht, gebaut aus dem Stand (ADR 0101 Punkt 4): je Kategorie Zugewiesen gleich dem Soll aus
/// `assignments`, Aktivität aus `activity` (`monthActivity`) und Verfügbar abgeleitet (`derivedAvailable`), dazu
/// Zu verteilen abgeleitet (`derivedToBeBudgeted`). Name, Gruppe, Goal und Merkmale bleiben die des Stands. Ohne
/// Faltung (`None`) gilt YNABs Zugewiesen und Zu verteilen. Das Ergebnis geht an `toBudgetMonthWith`, das daraus
/// den Vortrag wieder gleich dem des Stands rechnet. Rein.
let bbMonthOf (assignments: Map<Guid, AssignmentState> option) (activity: Map<Guid, Money>) (snapshot: YnabMonth) : YnabMonth =
    let withBb (c: YnabMonthCategory) =
        let assigned =
            match assignments with
            | Some m -> euroOfMilliunits (m |> Map.tryFind c.Id |> Option.defaultValue unassigned).Assigned
            | None -> c.Assigned
        let spent = activity |> Map.tryFind c.Id |> Option.defaultValue c.Activity
        { c with
            Assigned = assigned
            Activity = spent
            Available = derivedAvailable (carryoverOf c) assigned spent }
    { snapshot with
        ToBeBudgeted =
            (match assignments with
             | Some m -> derivedToBeBudgeted m snapshot
             | None -> snapshot.ToBeBudgeted)
        Categories = snapshot.Categories |> List.map withBb }

/// Trägt je Kategorie YNABs Aktivität des Monats aus `snapshot` (dem YNAB-Stand) als `ActivityInYnab` ein
/// (budgeting-m5pqn, ADR 0101). Auf der Budget-Seite ist `Activity` die des Kassenbuchs; der Hinweis „Abweichung
/// Kassenbuch/YNAB“ im Detail vergleicht gegen dieses Feld. Eine Kategorie, die im Stand fehlt, bekommt `None`. Rein.
let withActivityInYnab (snapshot: YnabMonth) (month: BudgetMonth) : BudgetMonth =
    let inYnab = snapshot.Categories |> List.map (fun c -> c.Id, c.Activity) |> Map.ofList
    let withActivity (c: BudgetCategory) = { c with ActivityInYnab = inYnab |> Map.tryFind c.Id }
    { month with Groups = month.Groups |> List.map (fun g -> { g with Categories = g.Categories |> List.map withActivity }) }

// ============================================
// Übernahme im Hintergrund (budgeting-dkjc5, ADR 0084 Punkt 5)
// ============================================

/// Die Reihenfolge, in der der Hintergrunddienst Monate übernimmt: der laufende Monat (Berliner Kalendermonat),
/// dann die künftigen aus `GET /months` aufsteigend, dann die älteren absteigend. Schon übernommene Monate fallen
/// heraus. Fehlt der laufende Monat in `months`, steht er trotzdem vorn. Alle Monate als "YYYY-MM-01".
let takeoverQueue (currentMonth: string) (months: string list) (takenOver: Set<string>) : string list =
    let later = months |> List.filter (fun m -> m > currentMonth) |> List.distinct |> List.sort
    let earlier = months |> List.filter (fun m -> m < currentMonth) |> List.distinct |> List.sortDescending
    currentMonth :: later @ earlier |> List.filter (fun m -> not (takenOver.Contains m))

/// Was bei einem gescheiterten Schritt schiefging. Die Fälle können Meldungen mit Daten tragen; ins Log kommt nur
/// der Fall- oder Typname (`TakeoverWorker.logLine`).
[<RequireQualifiedAccess>]
type TakeoverFailure =
    /// YNAB antwortet mit einem anderen Fehler als 401 und 429.
    | Ynab of YnabError
    /// Die übernommenen Monate waren lokal nicht lesbar.
    | TakenOverUnreadable
    /// Der Schritt warf eine Ausnahme dieses Typs.
    | Crashed of typeName: string

/// Was ein Schritt des Hintergrunddienstes ergab.
[<RequireQualifiedAccess>]
type TakeoverOutcome =
    /// Der Monat ist übernommen (oder lag beim Prüfen unter der Sperre schon übernommen im Stream).
    | TookOver of month: string
    /// YNAB kennt den Monat nicht (404). Er wird in diesem Durchlauf übersprungen.
    | MonthNotOpen of month: string
    /// Kein Monat mehr offen. Der nächste Durchlauf holt die Liste neu.
    | NothingLeft
    /// YNAB meldet 429.
    | RateLimited
    /// YNAB meldet 401: das Token gilt nicht (mehr).
    | Unauthorized
    /// Token oder Budget fehlen in den Settings.
    | NotConfigured
    /// BB läuft ohne YNAB (Schalter „ohne YNAB“, ynab-sync-t62zr): kein YNAB-Aufruf, keine Log-Zeile.
    | WithoutYnab
    /// Etwas anderes ging schief. Scheiterte die Übernahme eines Monats, überspringt der Durchlauf ihn.
    | Failed of TakeoverFailure

/// Die Wartezeit nach einem Schritt (budgeting-dkjc5, Takt von Roman entschieden): nach einem Monatsaufruf eine
/// Minute, also höchstens 60 Monatsaufrufe je Stunde; nach 429, 401, einem Fehler oder fehlenden Settings 15 Minuten;
/// ist nichts mehr offen, 6 Stunden. Die Wartezeit aus `RateLimitExceeded` zählt nicht.
let nextDelay (outcome: TakeoverOutcome) : TimeSpan =
    match outcome with
    | TakeoverOutcome.TookOver _
    | TakeoverOutcome.MonthNotOpen _ -> TimeSpan.FromMinutes 1.0
    | TakeoverOutcome.RateLimited
    | TakeoverOutcome.Unauthorized
    | TakeoverOutcome.Failed _
    | TakeoverOutcome.NotConfigured -> TimeSpan.FromMinutes 15.0
    | TakeoverOutcome.NothingLeft
    | TakeoverOutcome.WithoutYnab -> TimeSpan.FromHours 6.0

// ============================================
// Vortrag und Zu verteilen als Kette, Ein-Schritt-Rücktest (budgeting-r6c4t, ADR 0107)
// ============================================

/// Die Kategorie der Zuflüsse: die `internal`-Kategorie mit diesem Namen (ADR 0107 Punkt 1).
[<Literal>]
let InflowCategoryName = "Inflow: Ready to Assign"

/// Die Kategorie der unkategorisierten Buchungen: die `internal`-Kategorie mit diesem Namen.
[<Literal>]
let UncategorizedCategoryName = "Uncategorized"

/// Die Art der Vergleichszeilen des Ein-Schritt-Rücktests in `budget_balance_comparisons`.
[<Literal>]
let OneStepBacktestKind = "Rücktest-Einschritt"

/// Zu verteilen, gerechnet oder mit Grund nicht gerechnet (Milliunits).
[<RequireQualifiedAccess>]
type BudgetFigure =
    | Computed of int64
    | NotComputed of reason: string

/// Zugewiesen und Aktivität einer Kategorie in einem Monat (Milliunits).
type CategoryInput = {
    Id: Guid
    Assigned: int64
    Activity: int64
}

/// Die Eingaben eines Monats für `stepMonth`. `Categories` sind alle zählenden Kategorien, auch ausgeblendete und
/// gelöschte, ohne `internal`. `Inflow` sind die Zuflüsse auf „Inflow: Ready to Assign“, ein `Error` sagt, warum BB
/// die Kategorie nicht eindeutig kennt. `Uncategorized` ist die Aktivität ohne Kategorie.
type MonthInputs = {
    Month: string
    Categories: CategoryInput list
    Inflow: Result<int64, string>
    Uncategorized: int64
}

/// Der Stand eines Monats nach BBs Regeln (Milliunits): je zählender Kategorie Vortrag und Verfügbar (mit
/// Vorzeichen), Uncategorized als eigene Kategorie ohne Zuweisung mit Vortrag und Verfügbar (budgeting-n4k8s) und Zu
/// verteilen als Stand am Monatsende C(M) (budgeting-f9m2x, ADR 0107 Nachtrag zur Probe). YNABs gemeldeten Wert
/// liefert erst `toBeBudgetedAsReported`.
type MonthBalance = {
    Month: string
    Carryover: Map<Guid, int64>
    Available: Map<Guid, int64>
    UncategorizedCarryover: int64
    UncategorizedAvailable: int64
    EndOfMonthToBeBudgeted: BudgetFigure
}

let private milli (money: Money) : int64 = toMilliunits money

/// Verfügbar auf Cent gerundet wie in YNAB (12345 wird 12350), Hälften weg von 0.
let roundToCent (milliunits: int64) : int64 =
    int64 (Math.Round(decimal milliunits / 10m, MidpointRounding.AwayFromZero)) * 10L

let private isInflow (c: YnabMonthCategory) = c.Internal && c.Name = InflowCategoryName
let private isUncategorized (c: YnabMonthCategory) = c.Internal && c.Name = UncategorizedCategoryName

/// Die Inflow-Kategorie eines YNAB-Monats: genau eine `internal`-Kategorie „Inflow: Ready to Assign“. Fehlt sie oder
/// gibt es sie mehrfach, ein `Error` mit Grund.
let inflowCategoryOf (month: YnabMonth) : Result<YnabMonthCategory, string> =
    match month.Categories |> List.filter isInflow with
    | [ one ] -> Ok one
    | [] -> Error $"Inflow-Kategorie „{InflowCategoryName}“ fehlt"
    | many -> Error $"Inflow-Kategorie „{InflowCategoryName}“ gibt es {List.length many}-mal"

/// Die Eingaben eines YNAB-Monats: Zugewiesen und Aktivität der zählenden Kategorien, Zuflüsse aus der Aktivität der
/// Inflow-Kategorie (fehlt sie oder gibt es sie mehrfach, ein `Error` mit Grund), die Aktivität ohne Kategorie.
let inputsOfYnabMonth (month: YnabMonth) : MonthInputs =
    { Month = month.Month
      Categories =
        month.Categories
        |> List.filter (fun c -> not c.Internal)
        |> List.map (fun c -> { Id = c.Id; Assigned = milli c.Assigned; Activity = milli c.Activity })
      Inflow = inflowCategoryOf month |> Result.map (fun c -> milli c.Activity)
      Uncategorized = month.Categories |> List.filter isUncategorized |> List.sumBy (fun c -> milli c.Activity) }

/// YNABs Vortrag einer Kategorie, aus dem Monat zurückgerechnet: Verfügbar − Zugewiesen − Aktivität.
let private ynabCarryover (c: YnabMonthCategory) : int64 = milli c.Available - milli c.Assigned - milli c.Activity

/// YNABs Lesart von Zu verteilen (ADR 0107, Nachtrag zur Probe budgeting-t6w3b): min(C(M), max(0, C(L))), mit C(M)
/// dem Stand am Monatsende und C(L) dem Stand am Ende der Kette. Ein Monat im Minus zeigt sein eigenes Minus, jeder
/// andere ist durch das gedeckelt, was am Ende der Kette frei ist. Nur für den Vergleich mit YNABs `to_be_budgeted`
/// und die Anzeige; Kette, Startwerte und Kontrollsumme rechnen mit C.
let toBeBudgetedAsReported (chainEnd: int64) (endOfMonth: int64) : int64 =
    min endOfMonth (max 0L chainEnd)

/// Die Summe der Überziehungen eines YNAB-Monats aus YNABs Verfügbar (negativ oder 0): jedes Minus einer zählenden
/// Kategorie, auch ausgeblendet und gelöscht, und von Uncategorized, wie `overspentOf`.
let overspentOfYnabMonth (month: YnabMonth) : int64 =
    month.Categories
    |> List.filter (fun c -> not c.Internal || isUncategorized c)
    |> List.sumBy (fun c -> min 0L (milli c.Available))

/// Der Stand am Monatsende C(M) je YNAB-Monat, rückwärts gerechnet ab dem letzten Monat L (ADR 0107, Nachtrag zur
/// Probe, Weg a): C(L) ist YNABs `to_be_budgeted` von L, dann C(K−1) = C(K) − Zuflüsse(K) + Summe Zugewiesen(K) −
/// Überziehungen(K−1). `months` ist ältester zuerst, der letzte ist L. Jeder gegebene Monat steht im Ergebnis:
/// gerechnet für den lückenlosen Schwanz bis L, davor nicht gerechnet mit Grund (Lücke in der Monatsfolge, doppelter
/// Monat, keine eindeutige Inflow-Kategorie in Monat K für alle Monate vor K). Nie gerundet.
let endOfMonthToBeBudgeted (months: YnabMonth list) : Map<string, BudgetFigure> =
    match List.rev months with
    | [] -> Map.empty
    | last :: earlier ->
        let step (later: YnabMonth, laterFigure: BudgetFigure, found: (string * BudgetFigure) list) (month: YnabMonth) =
            let figure =
                match laterFigure with
                | BudgetFigure.NotComputed reason -> BudgetFigure.NotComputed reason
                | BudgetFigure.Computed _ when month.Month = later.Month ->
                    BudgetFigure.NotComputed $"Monat {month.Month} steht doppelt in der Referenz"
                | BudgetFigure.Computed _ when nextMonthKey month.Month <> later.Month ->
                    BudgetFigure.NotComputed $"Lücke in der Monatsfolge zwischen {month.Month} und {later.Month}"
                | BudgetFigure.Computed endOfLater ->
                    let inputs = inputsOfYnabMonth later
                    match inputs.Inflow with
                    | Error reason -> BudgetFigure.NotComputed $"{later.Month}: {reason}"
                    | Ok inflow ->
                        let assigned = inputs.Categories |> List.sumBy (fun c -> c.Assigned)
                        BudgetFigure.Computed (endOfLater - inflow + assigned - overspentOfYnabMonth month)
            month, figure, (month.Month, figure) :: found
        let atEnd = BudgetFigure.Computed (milli last.ToBeBudgeted)
        let _, _, found = earlier |> List.fold step (last, atEnd, [ last.Month, atEnd ])
        // `found` steht ältester zuerst. Umgedreht gewinnt bei einem doppelten Monat der zuletzt gerechnete Eintrag,
        // also "nicht gerechnet".
        found |> List.rev |> Map.ofList

/// Der Startwert aus einem YNAB-Monat: YNABs Verfügbar und Vortrag je zählender Kategorie, Verfügbar ohne Kategorie
/// und der Stand am Monatsende `endOfMonth` (aus `endOfMonthToBeBudgeted`). YNABs gemeldeter Wert ist nie Startwert:
/// für abgeschlossene Monate ist er gedeckelt.
let balanceOfYnabMonth (endOfMonth: BudgetFigure) (month: YnabMonth) : MonthBalance =
    let counting = month.Categories |> List.filter (fun c -> not c.Internal)
    { Month = month.Month
      Carryover = counting |> List.map (fun c -> c.Id, ynabCarryover c) |> Map.ofList
      Available = counting |> List.map (fun c -> c.Id, milli c.Available) |> Map.ofList
      UncategorizedCarryover = month.Categories |> List.filter isUncategorized |> List.sumBy ynabCarryover
      UncategorizedAvailable = month.Categories |> List.filter isUncategorized |> List.sumBy (fun c -> milli c.Available)
      EndOfMonthToBeBudgeted = endOfMonth }

/// Die Summe Verfügbar eines Monats (budgeting-n4k8s): alle zählenden Kategorien samt ausgeblendeten und gelöschten
/// und Uncategorized, jeweils mit Vorzeichen. „Inflow: Ready to Assign“ zählt nicht. Aufrufer ist die Kontrollsumme
/// des Ketten-Rücktests (`controlSumGap`).
let totalAvailable (balance: MonthBalance) : int64 =
    (balance.Available |> Map.toSeq |> Seq.sumBy snd) + balance.UncategorizedAvailable

/// Summe der Überziehungen eines Monats (negativ oder 0): jedes Minus einer zählenden Kategorie und ohne Kategorie.
let private overspentOf (balance: MonthBalance) : int64 =
    (balance.Available |> Map.toSeq |> Seq.sumBy (fun (_, v) -> min 0L v)) + min 0L balance.UncategorizedAvailable

/// Der Folgemonat nach ADR 0107 Punkt 1: Vortrag = max(0, Verfügbar des Vormonats), Verfügbar = Vortrag + Zugewiesen
/// + Aktivität auf Cent gerundet, Stand am Monatsende = Vormonat + Zuflüsse − Summe Zugewiesen + Überziehungen des
/// Vormonats. Eine Kategorie des Vormonats ohne Eingaben trägt ihren Vortrag weiter. Ohne gerechneten Stand im
/// Vormonat oder ohne eindeutige Inflow-Kategorie ist Zu verteilen nicht gerechnet, der Vortrag schon.
let stepMonth (previous: MonthBalance) (inputs: MonthInputs) : MonthBalance =
    let carry id = max 0L (previous.Available |> Map.tryFind id |> Option.defaultValue 0L)
    let given = inputs.Categories |> List.map (fun c -> c.Id, c) |> Map.ofList
    let ids = Seq.append (Map.keys previous.Available) (Map.keys given) |> Seq.distinct |> List.ofSeq
    let carryover = ids |> List.map (fun id -> id, carry id) |> Map.ofList
    let available =
        ids
        |> List.map (fun id ->
            let assigned, activity =
                match given.TryFind id with
                | Some c -> c.Assigned, c.Activity
                | None -> 0L, 0L
            id, roundToCent (carryover[id] + assigned + activity))
        |> Map.ofList
    let toBeBudgeted =
        match previous.EndOfMonthToBeBudgeted, inputs.Inflow with
        | BudgetFigure.NotComputed reason, _ -> BudgetFigure.NotComputed reason
        | _, Error reason -> BudgetFigure.NotComputed reason
        | BudgetFigure.Computed before, Ok inflow ->
            BudgetFigure.Computed (before + inflow - (inputs.Categories |> List.sumBy (fun c -> c.Assigned)) + overspentOf previous)
    { Month = inputs.Month
      Carryover = carryover
      Available = available
      UncategorizedCarryover = max 0L previous.UncategorizedAvailable
      UncategorizedAvailable = roundToCent (max 0L previous.UncategorizedAvailable + inputs.Uncategorized)
      EndOfMonthToBeBudgeted = toBeBudgeted }

/// `stepMonth` über die Monate, in der gegebenen Folge. Der Stand jedes Monats, ohne `start`. Die Kette rechnet nur
/// aus den Eingaben und hält keinen Zwischenstand fest: Nach einem Kategorisieren ergibt sie dasselbe, als hätte die
/// Buchung von Anfang an in der Kategorie gestanden.
let chainMonths (start: MonthBalance) (months: MonthInputs list) : MonthBalance list =
    List.scan stepMonth start months |> List.tail

/// Die Lücke der Kontrollsumme (ADR 0107 Punkt 2, Nachtrag zur Probe): Salden aller Konten bis Monatsende − Summe
/// Verfügbar − Stand am Monatsende C(M). Passen Kassenbuch und Stand zusammen, ist sie 0, auch im Minus. Ist C(M)
/// nicht gerechnet, ist es die Lücke auch.
let controlSumGap (accountBalancesAtMonthEnd: int64) (balance: MonthBalance) : BudgetFigure =
    match balance.EndOfMonthToBeBudgeted with
    | BudgetFigure.Computed endOfMonth -> BudgetFigure.Computed (accountBalancesAtMonthEnd - totalAvailable balance - endOfMonth)
    | BudgetFigure.NotComputed reason -> BudgetFigure.NotComputed reason

/// Wofür eine Vergleichszeile steht: eine Kategorie (auch die unkategorisierten Buchungen), Zu verteilen oder die
/// Kontrollsumme (nur im Ketten-Rücktest).
[<RequireQualifiedAccess>]
type ComparisonKey =
    | Category of Guid
    | ToBeBudgeted
    | ControlSum

/// Die Ursache einer Vergleichszeile.
[<RequireQualifiedAccess>]
type ComparisonCause =
    | Equal
    /// Abweichung unter 10 Milliunits.
    | Rounding
    | Unexplained
    /// BB rechnet den Wert nicht, mit Grund.
    | NotComputed of reason: string
    /// Eine `internal`-Kategorie mit Aktivität, die weder Inflow noch Uncategorized ist: BB zählt sie nicht.
    | InternalWithActivity
    /// BB kennt die Kategorie aus dem Vormonat, YNABs Monat nicht.
    | MissingInYnab
    /// Ketten-Rücktest: das Soll weicht von YNABs Zugewiesen ab, die Rückschreibung ist offen.
    | OpenWriteBack
    /// Ketten-Rücktest: die Aktivität weicht um genau die Buchungen ab, die noch nicht in YNAB sind.
    | NotYetInYnab
    /// Ketten-Rücktest: BB kennt die Kategorie (Kassenbuch, Soll oder Vormonat), YNABs Monat nicht.
    | CategoryUnknown

/// Eine Vergleichszeile (Milliunits). `Breakdown` ist die Zerlegung als benannte Teile.
type BalanceComparison = {
    Month: string
    Key: ComparisonKey
    Bb: int64 option
    Ynab: int64 option
    Breakdown: (string * int64) list
    Cause: ComparisonCause
}

/// Die Ursache aus zwei gerechneten Werten.
let private causeOf (bb: int64) (ynab: int64) : ComparisonCause =
    match abs (bb - ynab) with
    | 0L -> ComparisonCause.Equal
    | diff when diff < 10L -> ComparisonCause.Rounding
    | _ -> ComparisonCause.Unexplained

let private ynabParts (c: YnabMonthCategory) =
    [ "Zugewiesen YNAB", milli c.Assigned; "Aktivität YNAB", milli c.Activity; "Verfügbar YNAB", milli c.Available ]

/// Die Zeile `to-be-budgeted`: BB in YNABs Lesart aus dem Kettenende `chainEnd` und BBs Stand am Monatsende `bb`,
/// gegen YNABs `to_be_budgeted`. Ist einer der beiden nicht gerechnet, ist es die Zeile mit dem Grund.
let private toBeBudgetedRow (chainEnd: BudgetFigure) (previous: MonthBalance) (inputs: MonthInputs) (bb: MonthBalance) (ynab: YnabMonth) : BalanceComparison =
    let ynabValue = milli ynab.ToBeBudgeted
    let parts =
        [ match previous.EndOfMonthToBeBudgeted with
          | BudgetFigure.Computed before -> yield "Zu verteilen Vormonat", before
          | BudgetFigure.NotComputed _ -> ()
          match inputs.Inflow with
          | Ok inflow -> yield "Zuflüsse", inflow
          | Error _ -> ()
          yield "Summe Zugewiesen", inputs.Categories |> List.sumBy (fun c -> c.Assigned)
          yield "Überziehungen Vormonat", overspentOf previous
          match bb.EndOfMonthToBeBudgeted with
          | BudgetFigure.Computed endOfMonth -> yield "Zu verteilen BB am Monatsende", endOfMonth
          | BudgetFigure.NotComputed _ -> ()
          match chainEnd with
          | BudgetFigure.Computed atEnd -> yield "Kettenende BB", atEnd
          | BudgetFigure.NotComputed _ -> ()
          yield "Zu verteilen YNAB", ynabValue ]
    let row value cause =
        { Month = ynab.Month; Key = ComparisonKey.ToBeBudgeted; Bb = value; Ynab = Some ynabValue; Breakdown = parts; Cause = cause }
    match bb.EndOfMonthToBeBudgeted, chainEnd with
    | BudgetFigure.NotComputed reason, _
    | _, BudgetFigure.NotComputed reason -> row None (ComparisonCause.NotComputed reason)
    | BudgetFigure.Computed endOfMonth, BudgetFigure.Computed atEnd ->
        let value = toBeBudgetedAsReported atEnd endOfMonth
        row (Some value) (causeOf value ynabValue)

/// Vergleicht BBs Folgemonat aus `previous` und `inputs` mit YNABs Monat: je Kategorie den Vortrag (zählende
/// Kategorien samt ausgeblendeten und gelöschten, die unkategorisierten Buchungen, jede andere `internal`-Kategorie
/// mit Aktivität mit eigener Ursache, jede nur BB bekannte Kategorie als fehlend in YNAB) und je Monat Zu verteilen in
/// YNABs Lesart mit dem Kettenende `chainEnd` (budgeting-f9m2x).
let compareMonth (chainEnd: BudgetFigure) (previous: MonthBalance) (inputs: MonthInputs) (ynab: YnabMonth) : BalanceComparison list =
    let bb = stepMonth previous inputs
    let given = inputs.Categories |> List.map (fun c -> c.Id, c) |> Map.ofList
    let row key bbValue ynabValue breakdown cause =
        { Month = ynab.Month; Key = key; Bb = bbValue; Ynab = ynabValue; Breakdown = breakdown; Cause = cause }
    let counting =
        ynab.Categories
        |> List.filter (fun c -> not c.Internal)
        |> List.map (fun c ->
            let carry = bb.Carryover |> Map.tryFind c.Id |> Option.defaultValue 0L
            let assigned, activity =
                match given.TryFind c.Id with
                | Some i -> i.Assigned, i.Activity
                | None -> 0L, 0L
            let parts =
                [ "Vortrag BB", carry
                  "Zugewiesen BB", assigned
                  "Aktivität BB", activity
                  "Verfügbar BB", bb.Available |> Map.tryFind c.Id |> Option.defaultValue 0L ]
                @ ynabParts c
            row (ComparisonKey.Category c.Id) (Some carry) (Some (ynabCarryover c)) parts (causeOf carry (ynabCarryover c)))
    let inYnab = ynab.Categories |> List.map (fun c -> c.Id) |> Set.ofList
    let missing =
        bb.Carryover
        |> Map.toList
        |> List.filter (fun (id, _) -> not (inYnab.Contains id))
        |> List.map (fun (id, carry) ->
            row (ComparisonKey.Category id) (Some carry) None [ "Vortrag BB", carry ] ComparisonCause.MissingInYnab)
    let uncategorized =
        ynab.Categories
        |> List.filter isUncategorized
        |> List.map (fun c ->
            let carry = bb.UncategorizedCarryover
            let parts = [ "Vortrag BB", carry; "Aktivität BB", inputs.Uncategorized; "Verfügbar BB", bb.UncategorizedAvailable ] @ ynabParts c
            row (ComparisonKey.Category c.Id) (Some carry) (Some (ynabCarryover c)) parts (causeOf carry (ynabCarryover c)))
    let otherInternal =
        ynab.Categories
        |> List.filter (fun c -> c.Internal && not (isInflow c) && not (isUncategorized c) && milli c.Activity <> 0L)
        |> List.map (fun c ->
            row (ComparisonKey.Category c.Id) None (Some (ynabCarryover c)) (ynabParts c) ComparisonCause.InternalWithActivity)
    counting @ uncategorized @ otherInternal @ missing @ [ toBeBudgetedRow chainEnd previous inputs bb ynab ]

/// Die Referenz aus YNAB (ADR 0107 Punkt 3): die nachgelesenen Monate, ältester zuerst, der Zeitpunkt des Lesens (UTC)
/// und das Kettenende L, der späteste Monat aus `GET /months` (budgeting-f9m2x). `None` bei einer Referenz von vor
/// budgeting-f9m2x. Zustand.
type YnabReference = {
    Months: YnabMonth list
    FetchedAt: DateTime
    ChainEnd: string option
}

/// Wie lange eine Referenz gilt, bevor der Dienst sie neu liest.
let referenceMaxAge = TimeSpan.FromDays 7.0

/// Die Monate der Referenz zum laufenden Monat: die 24 abgeschlossenen davor und der laufende, ältester zuerst.
let referenceMonths (currentMonth: string) : string list =
    let first = DateTime.ParseExact(currentMonth, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
    [ for back in 24 .. -1 .. 0 -> monthKeyOf (first.AddMonths(-back)) ]

/// Wie weit das Kettenende höchstens hinter dem laufenden Monat liegen darf, damit die Referenz die Monate dazwischen
/// liest (ADR 0107, Nachtrag zur Verfeinerung Punkt 3).
[<Literal>]
let MaxMonthsAfterCurrent = 12

/// Die Monate nach dem laufenden bis zum Kettenende L, die die Referenz zusätzlich liest, ältester zuerst. Leer, wenn
/// L nicht nach dem laufenden Monat liegt. Liegt L mehr als zwölf Monate dahinter, ein `Error` mit Grund.
let monthsUntilChainEnd (currentMonth: string) (chainEnd: string) : Result<string list, string> =
    let parse (key: string) = DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
    let current = parse currentMonth
    let last = parse chainEnd
    let distance = (last.Year - current.Year) * 12 + last.Month - current.Month
    if distance <= 0 then
        Ok []
    elif distance > MaxMonthsAfterCurrent then
        Error $"Kettenende {chainEnd} liegt {distance} Monate nach dem laufenden Monat, höchstens {MaxMonthsAfterCurrent}"
    else
        Ok [ for ahead in 1 .. distance -> monthKeyOf (current.AddMonths ahead) ]

/// Was der Monat am Kettenende trägt, obwohl er nach YNABs Fensterregel keine Eingaben hat (ADR 0107, offene Frage a
/// in budgeting-f9m2x): „Zugewiesen“, „Aktivität“, „negatives Verfügbar“. Leer im Normalfall. Ohne Beträge.
let chainEndInputs (month: YnabMonth) : string list =
    let counting = month.Categories |> List.filter (fun c -> not c.Internal || isUncategorized c)
    [ if counting |> List.exists (fun c -> milli c.Assigned <> 0L) then "Zugewiesen"
      if month.Categories |> List.exists (fun c -> milli c.Activity <> 0L) then "Aktivität"
      if counting |> List.exists (fun c -> milli c.Available < 0L) then "negatives Verfügbar" ]

/// Gilt die gehaltene Referenz noch? Nein ohne Referenz, wenn sie 7 Tage oder älter ist, den laufenden Monat nicht
/// enthält (das Fenster ist weitergerückt) oder ihr Kettenende nicht kennt (gelesen vor budgeting-f9m2x).
let referenceIsFresh (now: DateTime) (currentMonth: string) (held: YnabReference option) : bool =
    match held with
    | Some reference ->
        now - reference.FetchedAt < referenceMaxAge
        && reference.Months |> List.exists (fun m -> m.Month = currentMonth)
        && reference.ChainEnd.IsSome
    | None -> false

/// Der Stand am Monatsende je Referenzmonat (`endOfMonthToBeBudgeted`), wenn die Referenz bis zu ihrem Kettenende
/// reicht. Sonst ist jeder Monat nicht gerechnet, mit Grund.
let endOfMonthOfReference (reference: YnabReference) : Map<string, BudgetFigure> =
    let months = reference.Months |> List.sortBy (fun m -> m.Month)
    let notComputed reason =
        months |> List.map (fun m -> m.Month, BudgetFigure.NotComputed reason) |> Map.ofList
    match reference.ChainEnd, List.tryLast months with
    | Some chainEnd, Some last when last.Month = chainEnd -> endOfMonthToBeBudgeted months
    | Some chainEnd, _ -> notComputed $"Kettenende {chainEnd} fehlt in der Referenz"
    | None, _ -> notComputed "Kettenende der Referenz unbekannt"

let private figureIn (figures: Map<string, BudgetFigure>) (month: string) : BudgetFigure =
    figures
    |> Map.tryFind month
    |> Option.defaultValue (BudgetFigure.NotComputed $"Monat {month} fehlt in der Referenz")

/// Zwei Lesungen desselben YNAB-Monats sind gleich, wenn alles gleich ist, was die Referenz festhält (Monat, Zu
/// verteilen und je Kategorie Id, Name, Gruppe, Zugewiesen, Aktivität, Verfügbar, ausgeblendet, gelöscht, intern),
/// unabhängig von der Folge der Kategorien. Target und Gruppen-Id hält die Referenz nicht, ein Wechsel dort
/// verwirft den Lauf nicht.
let sameYnabMonth (a: YnabMonth) (b: YnabMonth) : bool =
    let held (m: YnabMonth) =
        m.Month,
        m.ToBeBudgeted,
        m.Categories
        |> List.sortBy (fun c -> c.Id)
        |> List.map (fun c -> c.Id, c.Name, c.GroupName, c.Assigned, c.Activity, c.Available, c.Hidden, c.Deleted, c.Internal)
    held a = held b

/// Der Ein-Schritt-Rücktest: für jedes Paar aufeinander folgender Referenzmonate YNABs Vormonat plus YNABs Eingaben
/// des Monats gegen YNABs Monat. Zu verteilen des Vormonats ist C(M−1) aus der Rückrechnung ab dem Kettenende
/// (`endOfMonthOfReference`), verglichen wird in YNABs Lesart mit C(L). Weil C aus denselben Eingaben rückwärts
/// gerechnet ist, prüft die Zeile `to-be-budgeted` hier nur die Lesart, nicht die Kettenformel; die Kategorie-Zeilen
/// prüfen die Regeln. Je Monat die Vergleichszeilen, ältester zuerst. Ein Monat ohne Vormonat wird nicht verglichen.
let oneStepBacktest (reference: YnabReference) : (string * BalanceComparison list) list =
    let figures = endOfMonthOfReference reference
    let chainEnd =
        match reference.ChainEnd with
        | Some last -> figureIn figures last
        | None -> BudgetFigure.NotComputed "Kettenende der Referenz unbekannt"
    let byMonth = reference.Months |> List.map (fun m -> m.Month, m) |> Map.ofList
    byMonth
    |> Map.toList
    |> List.choose (fun (key, previous) ->
        byMonth
        |> Map.tryFind (nextMonthKey key)
        |> Option.map (fun month ->
            let start = balanceOfYnabMonth (figureIn figures key) previous
            month.Month, compareMonth chainEnd start (inputsOfYnabMonth month) month))

// ============================================
// Ketten-Rücktest mit BBs Soll und Kassenbuch (budgeting-f9m2x, ADR 0107 Punkt 3)
// ============================================

/// Die Art der Vergleichszeilen des Ketten-Rücktests in `budget_balance_comparisons`.
[<Literal>]
let ChainBacktestKind = "Rücktest-Kette"

/// BBs Eingaben eines Monats für den Ketten-Rücktest (Milliunits), geladen in `QueryHandlers.bbMonthsWith`.
type BbMonth = {
    Month: string
    /// Das Soll je Kategorie aus der Faltung des Monats-Streams, `None` ohne Ereignis im Stream.
    Assignments: Map<Guid, AssignmentState> option
    /// Die Aktivität je Kategorie aus dem Kassenbuch, auch die der Inflow-Kategorie. Eine Kategorie ohne Buchung fehlt.
    Activity: Map<Guid, int64>
    /// Der Teil der Aktivität je Kategorie aus Buchungen, die noch nicht in YNAB sind.
    NotInYnab: Map<Guid, int64>
    /// Die Aktivität ohne Kategorie aus dem Kassenbuch.
    Uncategorized: int64
    /// Die Überträge von außerhalb ins Budget (budgeting-wbvzn, ADR 0117 Punkt 8): Zufluss nach Zu verteilen wie die
    /// Aktivität der Inflow-Kategorie.
    InflowFromOutside: int64
    /// Die Salden aller Konten bis Monatsende, ein `Error` mit Grund, wenn sie nicht lesbar waren.
    AccountBalances: Result<int64, string>
}

/// BBs Eingaben eines Monats für `stepMonth`: je Kategorie das Soll und die Aktivität aus dem Kassenbuch, die Zuflüsse
/// als Aktivität der Inflow-Kategorie `inflowId` plus die Überträge von außerhalb ins Budget, das Unkategorisierte aus dem Kassenbuch. `inflowId` und
/// `internalIds` zählen nicht als Kategorie. Die Kette ab dem Anker (budgeting-q2h9k) nimmt `inflowId` aus dem Anker
/// und `internalIds` aus dem YNAB-Stand des gezeigten Monats.
let inputsOfBbMonthFor (inflowId: Guid) (internalIds: Set<Guid>) (bb: BbMonth) : MonthInputs =
    let excluded = internalIds.Add inflowId
    let assignments = bb.Assignments |> Option.defaultValue Map.empty
    let activityOf id = bb.Activity |> Map.tryFind id |> Option.defaultValue 0L
    let ids =
        Seq.append (Map.keys assignments) (Map.keys bb.Activity)
        |> Seq.distinct
        |> Seq.filter (fun id -> not (excluded.Contains id))
        |> List.ofSeq
    { Month = bb.Month
      Categories =
        ids
        |> List.map (fun id ->
            { Id = id
              Assigned = (assignments |> Map.tryFind id |> Option.defaultValue unassigned).Assigned
              Activity = activityOf id })
      Inflow = Ok (activityOf inflowId + bb.InflowFromOutside)
      Uncategorized = bb.Uncategorized }

/// BBs Eingaben eines Monats für den Ketten-Rücktest: wie `inputsOfBbMonthFor`, die Inflow-Kategorie (Id aus der
/// Referenz, wie `inputsOfYnabMonth`) und die `internal`-Kategorien aus YNABs Monat. Fehlt die Inflow-Kategorie oder
/// gibt es sie mehrfach, tragen die Zuflüsse den Grund.
let inputsOfBbMonth (ynab: YnabMonth) (bb: BbMonth) : MonthInputs =
    let internalIds = ynab.Categories |> List.filter (fun c -> c.Internal) |> List.map (fun c -> c.Id) |> Set.ofList
    match inflowCategoryOf ynab with
    | Ok inflow -> { inputsOfBbMonthFor inflow.Id internalIds bb with Month = ynab.Month }
    | Error reason -> { inputsOfBbMonthFor Guid.Empty internalIds bb with Month = ynab.Month; Inflow = Error reason }

/// Die Vergleichszeilen eines Monats der Kette. Je Kategorie Verfügbar BB gegen YNAB mit der Zerlegung (Abweichung
/// bei Vortrag, Zugewiesen und Aktivität) und einer Ursache: offene Rückschreibung, noch nicht in YNAB, Kategorie
/// unbekannt, Rundung oder unerklärt. Dazu `to-be-budgeted` wie in `compareMonth` mit der Abweichung bei den
/// Zuflüssen und `control-sum`: Wert BB Salden − Summe Verfügbar, Wert YNAB leer. Die Ursache von
/// `control-sum` kommt aus der Lücke (Wert BB minus Stand am Monatsende, `controlSumGap`), nicht aus Wert BB gegen
/// Wert YNAB.
let private chainMonthRows
    (chainEnd: BudgetFigure)
    (previous: MonthBalance)
    (inputs: MonthInputs)
    (bbMonth: BbMonth)
    (ynab: YnabMonth)
    : BalanceComparison list =
    let bb = stepMonth previous inputs
    let given = inputs.Categories |> List.map (fun c -> c.Id, c) |> Map.ofList
    let assignments = bbMonth.Assignments |> Option.defaultValue Map.empty
    let row key bbValue ynabValue breakdown cause =
        { Month = ynab.Month; Key = key; Bb = bbValue; Ynab = ynabValue; Breakdown = breakdown; Cause = cause }
    let bbOf id =
        let assigned, activity =
            match given.TryFind id with
            | Some i -> i.Assigned, i.Activity
            | None -> 0L, 0L
        bb.Carryover |> Map.tryFind id |> Option.defaultValue 0L,
        assigned,
        activity,
        bb.Available |> Map.tryFind id |> Option.defaultValue 0L
    let bbParts (carry, assigned, activity, available) =
        [ "Vortrag BB", carry; "Zugewiesen BB", assigned; "Aktivität BB", activity; "Verfügbar BB", available ]
    let counting =
        ynab.Categories
        |> List.filter (fun c -> not c.Internal)
        |> List.map (fun c ->
            let carry, assigned, activity, available = bbOf c.Id
            let deltaAssigned = assigned - milli c.Assigned
            let deltaActivity = activity - milli c.Activity
            let parts =
                bbParts (carry, assigned, activity, available)
                @ ynabParts c
                @ [ "Abweichung Vortrag", carry - ynabCarryover c
                    "Abweichung Zugewiesen", deltaAssigned
                    "Abweichung Aktivität", deltaActivity ]
            let notInYnab = bbMonth.NotInYnab |> Map.tryFind c.Id |> Option.defaultValue 0L
            let cause =
                match causeOf available (milli c.Available) with
                | ComparisonCause.Unexplained when deltaAssigned <> 0L && (assignments |> Map.tryFind c.Id |> Option.bind (fun s -> s.Open)).IsSome ->
                    ComparisonCause.OpenWriteBack
                | ComparisonCause.Unexplained when deltaActivity <> 0L && deltaActivity = notInYnab -> ComparisonCause.NotYetInYnab
                | other -> other
            row (ComparisonKey.Category c.Id) (Some available) (Some (milli c.Available)) parts cause)
    let inYnab = ynab.Categories |> List.map (fun c -> c.Id) |> Set.ofList
    let unknown =
        bb.Available
        |> Map.toList
        |> List.filter (fun (id, _) -> not (inYnab.Contains id))
        |> List.choose (fun (id, available) ->
            let values = bbOf id
            let carry, assigned, activity, _ = values
            if carry = 0L && assigned = 0L && activity = 0L && available = 0L then
                None
            else
                Some (row (ComparisonKey.Category id) (Some available) None (bbParts values) ComparisonCause.CategoryUnknown))
    let uncategorized =
        ynab.Categories
        |> List.filter isUncategorized
        |> List.map (fun c ->
            let parts =
                [ "Vortrag BB", bb.UncategorizedCarryover
                  "Aktivität BB", inputs.Uncategorized
                  "Verfügbar BB", bb.UncategorizedAvailable ]
                @ ynabParts c
                @ [ "Abweichung Vortrag", bb.UncategorizedCarryover - ynabCarryover c
                    "Abweichung Aktivität", inputs.Uncategorized - milli c.Activity ]
            row (ComparisonKey.Category c.Id) (Some bb.UncategorizedAvailable) (Some (milli c.Available)) parts (causeOf bb.UncategorizedAvailable (milli c.Available)))
    let otherInternal =
        ynab.Categories
        |> List.filter (fun c -> c.Internal && not (isInflow c) && not (isUncategorized c) && milli c.Activity <> 0L)
        |> List.map (fun c -> row (ComparisonKey.Category c.Id) None (Some (milli c.Available)) (ynabParts c) ComparisonCause.InternalWithActivity)
    let toBeBudgeted =
        let plain = toBeBudgetedRow chainEnd previous inputs bb ynab
        match inputs.Inflow, (inputsOfYnabMonth ynab).Inflow with
        | Ok inBb, Ok inYnabMonth -> { plain with Breakdown = plain.Breakdown @ [ "Abweichung Zuflüsse", inBb - inYnabMonth ] }
        | _ -> plain
    let controlSum =
        match bbMonth.AccountBalances with
        | Error reason -> row ComparisonKey.ControlSum None None [] (ComparisonCause.NotComputed reason)
        | Ok balances ->
            let total = totalAvailable bb
            let parts = [ "Salden", balances; "Summe Verfügbar", total ]
            match bb.EndOfMonthToBeBudgeted, controlSumGap balances bb with
            | BudgetFigure.Computed endOfMonth, BudgetFigure.Computed gap ->
                row
                    ComparisonKey.ControlSum
                    (Some (balances - total))
                    None
                    (parts @ [ "Zu verteilen BB am Monatsende", endOfMonth; "Lücke", gap ])
                    (causeOf gap 0L)
            | _, BudgetFigure.NotComputed reason
            | BudgetFigure.NotComputed reason, _ -> row ComparisonKey.ControlSum (Some (balances - total)) None parts (ComparisonCause.NotComputed reason)
    counting @ uncategorized @ otherInternal @ unknown @ [ toBeBudgeted; controlSum ]

/// Das Ergebnis des Ketten-Rücktests: Hinweise ohne Beträge, warum die Kette später oder gar nicht beginnt (fürs Log),
/// und je verglichenem Monat die Zeilen, ältester zuerst.
type ChainBacktest = {
    Notes: string list
    Months: (string * BalanceComparison list) list
}

/// BBs Eingaben eines Monats aus `bbMonths`. Fehlt der Monat, sind sie leer: kein Soll, keine Aktivität, Salden nicht
/// lesbar. Nach `chainBacktest` kann das nur das Kettenende L treffen.
let private bbMonthIn (bbMonths: Map<string, BbMonth>) (month: string) : BbMonth =
    bbMonths
    |> Map.tryFind month
    |> Option.defaultValue
        { Month = month
          Assignments = None
          Activity = Map.empty
          NotInYnab = Map.empty
          Uncategorized = 0L
          InflowFromOutside = 0L
          AccountBalances = Error $"Kontosalden für {month} nicht geladen" }

/// Der Ketten-Rücktest (ADR 0107 Punkt 3): Startwert ist der älteste Referenzmonat mit gerechnetem Stand am
/// Monatsende (`balanceOfYnabMonth` mit C aus `endOfMonthOfReference`). Fehlt für einen späteren Monat vor dem
/// Kettenende L die Übernahme, beginnt die Kette beim Monat danach. Fehlt sie nur für L, ist das kein Schnitt: nach
/// YNABs Fensterregel hat L keine Eingaben, L rechnet mit leerem Soll (auch wenn L in `bbMonths` ganz fehlt), und
/// `Notes` nennt den Fall. Ab dem Start `chainMonths` mit BBs Eingaben bis L; das Kettenende im Vergleich ist BBs
/// C(L), damit `to-be-budgeted` BBs eigene Abweichung zeigt. Ohne YNAB-Aufruf.
let chainBacktest (reference: YnabReference) (bbMonths: Map<string, BbMonth>) : ChainBacktest =
    let months = reference.Months |> List.sortBy (fun m -> m.Month)
    let figures = endOfMonthOfReference reference
    let computed (m: YnabMonth) =
        match figures |> Map.tryFind m.Month with
        | Some (BudgetFigure.Computed _) -> true
        | _ -> false
    match months |> List.skipWhile (computed >> not) with
    | [] ->
        let reason =
            match months |> List.tryLast |> Option.bind (fun m -> figures |> Map.tryFind m.Month) with
            | Some (BudgetFigure.NotComputed reason) -> $": {reason}"
            | _ -> ""
        { Notes = [ $"Ketten-Rücktest rechnet nicht, kein Referenzmonat mit gerechnetem Stand am Monatsende{reason}" ]
          Months = [] }
    | first :: following ->
        let withoutTakeover (m: YnabMonth) =
            match bbMonths |> Map.tryFind m.Month with
            | Some { Assignments = Some _ } -> false
            | _ -> true
        // Ohne Übernahme in L rechnet L mit leerem Soll; den Schnitt nur unter den Monaten vor L suchen.
        let beforeEnd, endNotes =
            match List.tryLast following with
            | Some last when withoutTakeover last ->
                List.take (List.length following - 1) following,
                [ $"Ketten-Rücktest: Übernahme für {last.Month} fehlt, das Kettenende rechnet mit leerem Soll" ]
            | _ -> following, []
        let start, chained, notes =
            match beforeEnd |> List.tryFindIndexBack withoutTakeover with
            | Some index ->
                let lacking = following[index]
                lacking,
                List.skip (index + 1) following,
                [ $"Ketten-Rücktest: Übernahme für {lacking.Month} fehlt, die Kette beginnt danach" ] @ endNotes
            | None -> first, following, endNotes
        match chained with
        | [] -> { Notes = notes @ [ $"Ketten-Rücktest: kein Monat nach dem Startmonat {start.Month}" ]; Months = [] }
        | _ ->
            let startBalance = balanceOfYnabMonth (figureIn figures start.Month) start
            let inputs = chained |> List.map (fun m -> inputsOfBbMonth m (bbMonthIn bbMonths m.Month))
            let balances = chainMonths startBalance inputs
            let chainEnd = (List.last balances).EndOfMonthToBeBudgeted
            let previous = startBalance :: balances |> List.take (List.length chained)
            { Notes = notes
              Months =
                List.zip3 previous inputs chained
                |> List.map (fun (before, monthInputs, ynab) ->
                    ynab.Month, chainMonthRows chainEnd before monthInputs (bbMonthIn bbMonths ynab.Month) ynab) }

/// Die Log-Zeile eines verglichenen Monats: Anzahlen je Ursache, ohne Beträge. `label` nennt den Rücktest.
let backtestLogLine (label: string) (month: string) (rows: BalanceComparison list) : string =
    let count predicate = rows |> List.filter (fun r -> predicate r.Cause) |> List.length
    let equal = count (fun c -> c = ComparisonCause.Equal)
    let rounding = count (fun c -> c = ComparisonCause.Rounding)
    let unexplained = count (fun c -> c = ComparisonCause.Unexplained)
    let notComputed = count (function ComparisonCause.NotComputed _ -> true | _ -> false)
    let internalRows = count (fun c -> c = ComparisonCause.InternalWithActivity)
    let missing = count (fun c -> c = ComparisonCause.MissingInYnab)
    let openWriteBack = count (fun c -> c = ComparisonCause.OpenWriteBack)
    let notYetInYnab = count (fun c -> c = ComparisonCause.NotYetInYnab)
    let unknown = count (fun c -> c = ComparisonCause.CategoryUnknown)
    $"{label} {month}: {List.length rows} Zeilen, {equal} gleich, {rounding} Rundung, {unexplained} abweichend, {notComputed} nicht gerechnet, {internalRows} intern mit Aktivität, {missing} fehlt in YNAB, {openWriteBack} offene Rückschreibung, {notYetInYnab} noch nicht in YNAB, {unknown} Kategorie unbekannt"

// ============================================
// Anker aus YNABs Vormonat (budgeting-j5v7a, ADR 0107 Punkt 4 mit den Nachträgen)
// ============================================

/// Der Monat vor "YYYY-MM-01".
let previousMonthKey (monthKey: string) : string =
    let first = DateTime.ParseExact(monthKey, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
    monthKeyOf (first.AddMonths -1)

/// Eine Kategorie im Anker: Id, Name und YNABs Verfügbar mit Vorzeichen im Ankermonat (Milliunits).
type AnchoredCategory = {
    Id: Guid
    Name: string
    Available: int64
}

/// Die Rückrechnung des Stands am Monatsende C(A) ab YNABs letztem Monat L (ADR 0107, Nachtrag zur Probe), als fünf
/// Werte, aus denen C(A) allein nachprüfbar ist: C(A) = `ChainEndToBeBudgeted` − `Inflow` + `Assigned` − `Overspent`.
/// `Inflow` und `Assigned` sind die Summen von A+1 bis L, `Overspent` die Summe der Überziehungen von A bis L−1
/// (negativ oder 0). Milliunits, Monate als "YYYY-MM-01".
type AnchorDerivation = {
    ChainEnd: string
    ChainEndToBeBudgeted: int64
    Inflow: int64
    Assigned: int64
    Overspent: int64
}

/// Die Bezugssummen eines Ankers aus BBs Daten, alle Monate bis einschließlich des Ankermonats (Milliunits): je
/// Kategorie die Kassenbuch-Aktivität und das Soll, die Zuflüsse auf „Inflow: Ready to Assign“ und das
/// Unkategorisierte. Dieselbe Form tragen die heutigen Summen, gegen die `balanceOfAnchor` nachführt. Eine Kategorie
/// ohne Wert fehlt in der Map und zählt als 0.
type AnchorTotals = {
    Activity: Map<Guid, int64>
    Assigned: Map<Guid, int64>
    Inflow: int64
    Uncategorized: int64
}

/// Bezugssummen ohne Wert, bis der Dienst die echten geladen hat.
let noAnchorTotals : AnchorTotals = { Activity = Map.empty; Assigned = Map.empty; Inflow = 0L; Uncategorized = 0L }

/// Der Anker (Ereignis `BudgetAnchoredFromYnab`): YNABs Stand des Vormonats A als Startwert der eigenen Rechnung.
/// `Month` ist A als "YYYY-MM-01", `ReadAt` der Zeitpunkt des Lesens (UTC), `EndOfMonthToBeBudgeted` der Stand am
/// Monatsende C(A) samt `Derivation`, `Categories` alle Kategorien außer `internal` (auch ausgeblendete und gelöschte),
/// `Uncategorized` YNABs Verfügbar von „Uncategorized“ in A und `Totals` die Bezugssummen zum Lesezeitpunkt.
type BudgetAnchor = {
    Month: string
    ReadAt: DateTime
    InflowCategoryId: Guid
    EndOfMonthToBeBudgeted: int64
    Derivation: AnchorDerivation
    Categories: AnchoredCategory list
    Uncategorized: int64
    Totals: AnchorTotals
}

/// Der Anker aus YNABs Monaten A bis L (ältester zuerst, der erste ist A, der letzte L), ohne Bezugssummen
/// (`noAnchorTotals`, der Dienst setzt sie nach dem Vergleich mit dem jüngsten Anker). C(A) kommt aus
/// `endOfMonthToBeBudgeted`; ist er nicht gerechnet (Lücke, keine eindeutige Inflow-Kategorie zwischen A+1 und L) oder
/// fehlt die Inflow-Kategorie in A, ein `Error` mit Grund.
let anchorOf (readAt: DateTime) (months: YnabMonth list) : Result<BudgetAnchor, string> =
    match months with
    | [] -> Error "kein YNAB-Monat gelesen"
    | anchorMonth :: later ->
        let last = List.last months
        match endOfMonthToBeBudgeted months |> Map.tryFind anchorMonth.Month, inflowCategoryOf anchorMonth with
        | None, _ -> Error $"Stand am Monatsende für {anchorMonth.Month} fehlt"
        | Some (BudgetFigure.NotComputed reason), _ -> Error reason
        | _, Error reason -> Error $"{anchorMonth.Month}: {reason}"
        | Some (BudgetFigure.Computed endOfMonth), Ok inflowCategory ->
            let laterInputs = later |> List.map inputsOfYnabMonth
            // Die Zuflüsse von A+1 bis L, ohne stillen Default: ein Monat ohne eindeutige Inflow-Kategorie wird zum
            // Fehlerfall von `anchorOf`, sonst stimmte die Probe C(A) = gemeldet(L) − Zuflüsse + Zugewiesen −
            // Überziehungen im Ereignis nicht mehr. Heute ist der Zweig nicht erreichbar, weil
            // `endOfMonthToBeBudgeted` für A in diesem Fall schon `NotComputed` liefert (oben); er sichert einen
            // späteren Umbau dieser Funktion ab.
            let inflow =
                laterInputs
                |> List.fold
                    (fun sum inputs ->
                        match sum, inputs.Inflow with
                        | Error reason, _ -> Error reason
                        | Ok _, Error reason -> Error $"{inputs.Month}: {reason}"
                        | Ok total, Ok value -> Ok (total + value))
                    (Ok 0L)
            let beforeEnd = months |> List.take (List.length months - 1)
            inflow
            |> Result.map (fun inflow ->
                { Month = anchorMonth.Month
                  ReadAt = readAt
                  InflowCategoryId = inflowCategory.Id
                  EndOfMonthToBeBudgeted = endOfMonth
                  Derivation =
                    { ChainEnd = last.Month
                      ChainEndToBeBudgeted = milli last.ToBeBudgeted
                      Inflow = inflow
                      Assigned = laterInputs |> List.sumBy (fun i -> i.Categories |> List.sumBy (fun c -> c.Assigned))
                      Overspent = beforeEnd |> List.sumBy overspentOfYnabMonth }
                  Categories =
                    anchorMonth.Categories
                    |> List.filter (fun c -> not c.Internal)
                    |> List.map (fun c -> { Id = c.Id; Name = c.Name; Available = milli c.Available })
                  Uncategorized = anchorMonth.Categories |> List.filter isUncategorized |> List.sumBy (fun c -> milli c.Available)
                  Totals = noAnchorTotals })

/// Braucht es einen neuen Anker? Ja, wenn es für den Monat noch keinen gibt oder C(A), ein Verfügbar je Kategorie
/// (auch eine neue oder verschwundene Kategorie) oder das Unkategorisierte vom jüngsten Anker abweicht. Ändern sich
/// nur L, YNABs Wert für L, die Summen der Rückrechnung, Namen oder Bezugssummen, nein.
let anchorChanged (latest: BudgetAnchor option) (fresh: BudgetAnchor) : bool =
    let available (a: BudgetAnchor) = a.Categories |> List.map (fun c -> c.Id, c.Available) |> Map.ofList
    match latest with
    | None -> true
    | Some held ->
        held.EndOfMonthToBeBudgeted <> fresh.EndOfMonthToBeBudgeted
        || held.Uncategorized <> fresh.Uncategorized
        || available held <> available fresh

/// Der Startwert der Kette aus einem Anker (`MonthBalance` des Ankermonats): YNABs Werte aus dem Anker, nachgeführt um
/// die Differenz zwischen den heutigen Summen `today` und den Bezugssummen des Ankers (ADR 0107, Nachtrag Punkt 3).
/// Verfügbar je Kategorie ändert sich um die Differenz bei Aktivität und Soll, das Unkategorisierte um seine Differenz,
/// der Stand am Monatsende um die Differenz bei den Zuflüssen abzüglich der Differenz beim Soll über alle Kategorien.
/// Die Differenz wird im Ankermonat angesetzt. Vortrag kennt der Anker nicht, er bleibt leer; `stepMonth` braucht vom
/// Vormonat nur Verfügbar und Stand am Monatsende.
let balanceOfAnchor (anchor: BudgetAnchor) (today: AnchorTotals) : MonthBalance =
    let valueIn (sums: Map<Guid, int64>) (id: Guid) = sums |> Map.tryFind id |> Option.defaultValue 0L
    let reference = anchor.Totals
    let activityDelta id = valueIn today.Activity id - valueIn reference.Activity id
    let assignedDelta id = valueIn today.Assigned id - valueIn reference.Assigned id
    let anchored = anchor.Categories |> List.map (fun c -> c.Id, c.Available) |> Map.ofList
    let ids =
        [ Map.keys anchored; Map.keys today.Activity; Map.keys today.Assigned; Map.keys reference.Activity; Map.keys reference.Assigned ]
        |> Seq.concat
        |> Seq.distinct
        |> List.ofSeq
    let available =
        ids
        |> List.choose (fun id ->
            let delta = activityDelta id + assignedDelta id
            match anchored.TryFind id with
            | Some value -> Some (id, value + delta)
            | None when delta <> 0L -> Some (id, delta)
            | None -> None)
        |> Map.ofList
    let assignedTotal = ids |> List.sumBy assignedDelta
    { Month = anchor.Month
      Carryover = Map.empty
      Available = available
      UncategorizedCarryover = 0L
      UncategorizedAvailable = anchor.Uncategorized + today.Uncategorized - reference.Uncategorized
      EndOfMonthToBeBudgeted =
        BudgetFigure.Computed (anchor.EndOfMonthToBeBudgeted + today.Inflow - reference.Inflow - assignedTotal) }

// ============================================
// Laufender Vergleich ab dem Anker (budgeting-q2h9k, ADR 0107 Punkt 5)
// ============================================

/// Die Art der Vergleichszeilen des laufenden Vergleichs in `budget_balance_comparisons`.
[<Literal>]
let RunningComparisonKind = "laufend"

/// Der Monat `count` Monate nach "YYYY-MM-01".
let private monthsAfter (count: int) (monthKey: string) : string =
    let first = DateTime.ParseExact(monthKey, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
    monthKeyOf (first.AddMonths count)

/// Die Monate nach dem Ankermonat, für die BB seine Eingaben lädt: von A+1 bis zwölf Monate nach dem späteren von
/// laufendem und gezeigtem Monat (`MaxMonthsAfterCurrent`, wie die Referenz). Leer, wenn A nicht davor liegt.
let runningChainMonths (anchorMonth: string) (currentMonth: string) (shownMonth: string) : string list =
    let last = monthsAfter MaxMonthsAfterCurrent (max currentMonth shownMonth)
    List.unfold (fun m -> if m > last then None else Some (m, nextMonthKey m)) (nextMonthKey anchorMonth)

/// Hat BB in dem Monat Eingaben? Ein Soll ungleich 0, Kassenbuch-Aktivität in einer Kategorie, Zuflüsse oder
/// Unkategorisiertes.
let private hasInputs (inputs: MonthInputs) : bool =
    inputs.Categories |> List.exists (fun c -> c.Assigned <> 0L || c.Activity <> 0L)
    || (match inputs.Inflow with
        | Ok inflow -> inflow <> 0L
        | Error _ -> false)
    || inputs.Uncategorized <> 0L

/// Das Kettenende BB (ADR 0107, Nachtrag zur Verfeinerung Punkt 2): der Monat nach max(laufender Monat, P_BB), P_BB
/// der letzte Monat mit BB-Eingaben in `inputs`. So steht die Überziehung des laufenden Monats immer im Kettenende.
/// Das Monatsfenster aus YNAB zählt nicht.
let bbChainEnd (currentMonth: string) (inputs: MonthInputs list) : string =
    inputs |> List.filter hasInputs |> List.map (fun i -> i.Month) |> List.fold max currentMonth |> nextMonthKey

/// BBs Kette ab dem Anker: `Start` ist der Stand des Ankermonats (`balanceOfAnchor`), `Months` je Monat ab A+1 die
/// Eingaben und der Stand, ältester zuerst, bis zum späteren von Kettenende und dem gezeigten Monat. `ChainEnd` ist der
/// Monat des Kettenendes BB, `ChainEndToBeBudgeted` dessen Stand am Monatsende C_BB(L). `CurrentMonth` ist der
/// laufende Monat H (Berliner Kalendermonat), dessen offene Überziehung im Deckel der Monate bis H nicht zählt
/// (budgeting-v7r2k).
type RunningChain = {
    Start: MonthBalance
    Months: (MonthInputs * MonthBalance) list
    ChainEnd: string
    ChainEndToBeBudgeted: BudgetFigure
    CurrentMonth: string
}

/// Rechnet BBs Kette (budgeting-q2h9k): ab `start` mit `chainMonths` über `inputs` (ab A+1 lückenlos, ältester
/// zuerst) bis zum Kettenende BB (`bbChainEnd`) und mindestens bis `shownMonth`. Fehlt einem Monat bis dahin die
/// Eingabe, rechnet er ohne Eingaben; nach dem Kettenende gibt es nach Definition keine.
let runningChain (currentMonth: string) (shownMonth: string) (start: MonthBalance) (inputs: MonthInputs list) : RunningChain =
    let chainEnd = bbChainEnd currentMonth inputs
    let last = max chainEnd shownMonth
    let given = inputs |> List.map (fun i -> i.Month, i) |> Map.ofList
    let empty month = { Month = month; Categories = []; Inflow = Ok 0L; Uncategorized = 0L }
    let months =
        List.unfold (fun m -> if m > last then None else Some (m, nextMonthKey m)) (nextMonthKey start.Month)
        |> List.map (fun m -> given |> Map.tryFind m |> Option.defaultValue (empty m))
    let balances = chainMonths start months
    let paired = List.zip months balances
    { Start = start
      Months = paired
      ChainEnd = chainEnd
      CurrentMonth = currentMonth
      ChainEndToBeBudgeted =
        paired
        |> List.tryFind (fun (i, _) -> i.Month = chainEnd)
        |> Option.map (fun (_, b) -> b.EndOfMonthToBeBudgeted)
        |> Option.defaultValue (BudgetFigure.NotComputed $"Kettenende {chainEnd} nicht gerechnet") }

/// Vormonat, Eingaben und Stand des Monats `month` in der Kette, `None` für den Ankermonat und davor.
let private chainStepOf (chain: RunningChain) (month: string) : (MonthBalance * MonthInputs * MonthBalance) option =
    let previousOf index = if index = 0 then chain.Start else snd chain.Months[index - 1]
    chain.Months
    |> List.tryFindIndex (fun (i, _) -> i.Month = month)
    |> Option.map (fun index ->
        let inputs, balance = chain.Months[index]
        previousOf index, inputs, balance)

/// Die offene Überziehung O(H) der Kette (budgeting-v7r2k, ADR 0107 Nachtrag 2026-12-15): die Summe aller Verfügbar
/// unter 0 im laufenden Monat H (`overspentOf`, negativ oder 0), aus dem Stand von H in der Kette. Gebraucht wird sie
/// nur für einen Kettenmonat M ≤ H, dann liegt H selbst in der Kette. Ist H der Ankermonat oder liegt davor, ist kein
/// Kettenmonat ≤ H und O(H) zählt nie, deshalb liest sie den Ankermonat nicht.
let private openOverspent (chain: RunningChain) : int64 =
    chainStepOf chain chain.CurrentMonth
    |> Option.map (fun (_, _, balance) -> overspentOf balance)
    |> Option.defaultValue 0L

/// BBs Zu verteilen des Monats (budgeting-v7r2k, ADR 0107 Nachtrag 2026-12-15): min(C_BB(M), max(0, K)). Bis zum
/// laufenden Monat H (M ≤ H) ist der Deckel K = C_BB(L) − O(H): Die offene Überziehung O(H) geht erst am Ersten des
/// Folgemonats ab und zählt bis dahin nicht im Deckel. Ab H+1 ist K = C_BB(L), YNABs Lesart
/// (`toBeBudgetedAsReported`), denn dort steckt O(H) schon in C (der Folgemonat zieht die Überziehungen des Vormonats
/// ab); mit dem Deckel ohne O(H) gäbe ein Monat nach H Geld frei, das verplant ist. Überziehungen nach H zählen immer
/// (ein Minus dort stammt aus einer Zuweisung unter den Vortrag). `None`, wenn der Monat nicht nach dem Anker liegt
/// oder einer der beiden Werte nicht gerechnet ist.
let toBeBudgetedByBb (chain: RunningChain) (month: string) : int64 option =
    match chainStepOf chain month, chain.ChainEndToBeBudgeted with
    | Some (_, _, balance), BudgetFigure.Computed atEnd ->
        match balance.EndOfMonthToBeBudgeted with
        | BudgetFigure.Computed endOfMonth ->
            // Monatsschlüssel "YYYY-MM-01" vergleichen sich als Text in Kalenderfolge.
            let cap = if month <= chain.CurrentMonth then atEnd - openOverspent chain else atEnd
            Some (toBeBudgetedAsReported cap endOfMonth)
        | BudgetFigure.NotComputed _ -> None
    | _ -> None

/// Die Überziehung des Monats O(M) und die des Vormonats O(M−1) aus der Kette (budgeting-v7r2k), je negativ oder 0,
/// mit „Uncategorized“, ausgeblendeten und gelöschten Kategorien. Für den Monat nach dem Anker ist der Vormonat der
/// Ankermonat. `None` für den Ankermonat und davor.
let overspentByBb (chain: RunningChain) (month: string) : (int64 * int64) option =
    chainStepOf chain month |> Option.map (fun (previous, _, balance) -> overspentOf balance, overspentOf previous)

/// Der Name einer überzogenen Kategorie, die BBs Kategorienliste nicht kennt (budgeting-hv4t8).
[<Literal>]
let UnknownOverspentCategoryName = "Unbekannte Kategorie"

/// Die Teile der Überziehung eines Monats (budgeting-hv4t8) aus seinem Stand `balance` in der Kette: Verfügbar ohne
/// Kategorie unter 0 mit `uncategorizedCount` Buchungen ohne Kategorie und jede zählende Kategorie mit Verfügbar unter
/// 0, mit Name und Ort aus `categories` (BBs Kategorienliste in der Form eines YNAB-Monats) und in deren Folge. Eine
/// Kategorie, die `categories` nicht kennt, heißt `UnknownOverspentCategoryName` und gilt als gelöscht; sie steht am
/// Ende. Die Summe aller Teile ist `overspentOf balance`. Rein.
let overspentPartsOf (categories: YnabMonthCategory list) (uncategorizedCount: int) (balance: MonthBalance) : OverspentParts =
    let known = categories |> List.filter (fun c -> not c.Internal)
    let byId = known |> List.map (fun c -> c.Id, c) |> Map.ofList
    let rank = known |> List.mapi (fun index c -> c.Id, index) |> Map.ofList
    let placeOf (c: YnabMonthCategory) =
        if c.Deleted then OverspentDeleted
        elif c.Hidden then OverspentHidden
        else OverspentListed
    let overspent =
        balance.Available
        |> Map.toList
        |> List.filter (fun (_, available) -> available < 0L)
        |> List.sortBy (fun (id, _) -> rank |> Map.tryFind id |> Option.defaultValue Int32.MaxValue)
        |> List.map (fun (id, available) ->
            match byId.TryFind id with
            | Some c -> { Id = id; Name = c.Name; Amount = euroOfMilliunits available; Place = placeOf c }
            | None -> { Id = id; Name = UnknownOverspentCategoryName; Amount = euroOfMilliunits available; Place = OverspentDeleted })
    let uncategorized = min 0L balance.UncategorizedAvailable
    { Uncategorized = euroOfMilliunits uncategorized
      UncategorizedCount = (if uncategorized < 0L then uncategorizedCount else 0)
      Categories = overspent }

/// Die Monate, für die `overspentPartsByBb` die Zahl der Buchungen ohne Kategorie braucht: der Monat und der Vormonat,
/// je nur mit Verfügbar ohne Kategorie unter 0. Leer für den Ankermonat und davor. Rein.
let uncategorizedCountMonths (chain: RunningChain) (month: string) : string list =
    match chainStepOf chain month with
    | Some (previous, _, balance) ->
        [ if previous.UncategorizedAvailable < 0L then previous.Month
          if balance.UncategorizedAvailable < 0L then balance.Month ]
    | None -> []

/// Die Teile der Überziehung des Monats und des Vormonats aus der Kette (budgeting-hv4t8, `overspentPartsOf`), passend
/// zu `overspentByBb`. `counts` liefert die Buchungen ohne Kategorie je Monat; für jeden Monat aus
/// `uncategorizedCountMonths` muss ein Eintrag da sein, sonst `Error` mit dem Monat. `None` für den Ankermonat und
/// davor. Rein.
let overspentPartsByBb
    (chain: RunningChain)
    (month: string)
    (categories: YnabMonthCategory list)
    (counts: Map<string, int>)
    : Result<OverspentParts * OverspentParts, string> option =
    let countOf (balance: MonthBalance) =
        if balance.UncategorizedAvailable >= 0L then Ok 0
        else
            match Map.tryFind balance.Month counts with
            | Some count -> Ok count
            | None -> Error $"Zahl der Buchungen ohne Kategorie für {balance.Month} fehlt"
    chainStepOf chain month
    |> Option.map (fun (previous, _, balance) ->
        match countOf balance, countOf previous with
        | Ok count, Ok countBefore ->
            Ok (overspentPartsOf categories count balance, overspentPartsOf categories countBefore previous)
        | Error cause, _
        | _, Error cause -> Error cause)

/// BBs Vortrag je Kategorie im Monat aus der Kette, `None` für den Ankermonat und davor. Eine Kategorie ohne Eintrag
/// hat Vortrag 0.
let carryoverByBb (chain: RunningChain) (month: string) : Map<Guid, int64> option =
    chainStepOf chain month |> Option.map (fun (_, _, balance) -> balance.Carryover)

/// Der Monat `month` aus BBs Kette ab dem Anker in der Form eines YNAB-Monats (budgeting-mz7gg, ADR 0107 Nachtrag
/// Stufe 2), damit Lesen der Seite, Kategorie-Picker, Targets prüfen und die Befehle ohne YNAB-Ziel ihn wie einen Stand
/// verarbeiten. `categories` liefert Name, Gruppe und Merkmale (aus BBs Kategorienliste), ihre Beträge zählen nicht. Je
/// Kategorie Zugewiesen und Aktivität aus BBs Eingaben des Monats und Verfügbar = Vortrag aus der Kette + Zugewiesen +
/// Aktivität; „Uncategorized“ mit seinem Vortrag und der Aktivität ohne Kategorie, „Inflow: Ready to Assign“ mit den
/// Zuflüssen. Zu verteilen ist BBs Wert mit dem Deckel (`toBeBudgetedByBb`): Ein Minus ohne Kategorie und eine
/// Überziehung im laufenden Monat senken es dort nicht, erst im Folgemonat, der den Abzug sofort zeigt (budgeting-v7r2k).
/// Kein Goal. Eine Kategorie, die nur in der Kette steht, fehlt.
/// `None` für den Ankermonat und davor oder wenn Zu verteilen oder die Zuflüsse nicht gerechnet sind. Rein.
let monthOfChain (chain: RunningChain) (month: string) (categories: YnabMonthCategory list) : YnabMonth option =
    match chainStepOf chain month, toBeBudgetedByBb chain month with
    // Nicht gerechnete Zuflüsse (`Inflow = Error`) fallen in `| _ -> None`, statt still als 0 zu zählen. Heute machen
    // sie schon Zu verteilen zu `NotComputed`, `toBeBudgetedByBb` liefert dann `None`.
    | Some (_, ({ MonthInputs.Inflow = Ok inflow } as inputs), balance), Some toBeBudgeted ->
        let given = inputs.Categories |> List.map (fun c -> c.Id, c) |> Map.ofList
        let filled (c: YnabMonthCategory) =
            let carryover, assigned, activity =
                if isUncategorized c then
                    balance.UncategorizedCarryover, 0L, inputs.Uncategorized
                elif isInflow c then
                    0L, 0L, inflow
                elif c.Internal then
                    0L, 0L, 0L
                else
                    let input = given |> Map.tryFind c.Id
                    balance.Carryover |> Map.tryFind c.Id |> Option.defaultValue 0L,
                    input |> Option.map (fun i -> i.Assigned) |> Option.defaultValue 0L,
                    input |> Option.map (fun i -> i.Activity) |> Option.defaultValue 0L
            { c with
                Assigned = euroOfMilliunits assigned
                Activity = euroOfMilliunits activity
                Available = euroOfMilliunits (carryover + assigned + activity)
                Target = None }
        Some { Month = month; ToBeBudgeted = euroOfMilliunits toBeBudgeted; Categories = categories |> List.map filled }
    | _ -> None

/// Trägt YNABs Werte aus dem YNAB-Stand `ynab` als Vergleich in den Monat der Seite ein (budgeting-mz7gg): Zu verteilen
/// als `ToBeBudgetedInYnab`, je Kategorie YNABs Vortrag (`carryoverOf`) als `CarryoverInYnab`. Eine Kategorie, die im
/// Stand fehlt, bekommt `None`. Nur mit YNAB-Ziel und nur für einen Monat, dessen Zahlen aus BBs Kette kommen. Rein.
let withYnabComparison (ynab: YnabMonth) (month: BudgetMonth) : BudgetMonth =
    let carryovers = ynab.Categories |> List.map (fun c -> c.Id, carryoverOf c) |> Map.ofList
    let withCarry (category: BudgetCategory) = { category with CarryoverInYnab = carryovers |> Map.tryFind category.Id }
    { month with
        ToBeBudgetedInYnab = Some ynab.ToBeBudgeted
        Groups = month.Groups |> List.map (fun g -> { g with Categories = g.Categories |> List.map withCarry }) }

/// Das Monatsfenster ohne YNAB-Ziel (budgeting-mz7gg): die Monate des gehaltenen Fensters `held`, der laufende Monat und
/// der nächste, lückenlos vom frühesten bis zum spätesten. Ohne YNAB wächst das Fenster so mit dem Kalender, ein neuer
/// Monat entsteht ohne Übernahme. Aufsteigend, alle Monate als "YYYY-MM-01". Rein.
let monthWindowWithoutYnab (held: string list) (currentMonth: string) : string list =
    let months = currentMonth :: nextMonthKey currentMonth :: held
    let first, last = List.min months, List.max months
    List.unfold (fun m -> if m > last then None else Some (m, nextMonthKey m)) first

/// Die Zeilen des laufenden Vergleichs für den Monat `ynab` (YNABs frischer Stand): wie im Ketten-Rücktest je
/// Kategorie Verfügbar mit der Zerlegung (Abweichung bei Vortrag, Zugewiesen, Aktivität) und Ursache, Zu verteilen in
/// YNABs Lesart mit dem Kettenende C_BB(L) und die Kontrollsumme gegen C_BB(M). Leer für einen Monat bis
/// einschließlich des Ankermonats.
let runningComparison (chain: RunningChain) (bbMonth: BbMonth) (ynab: YnabMonth) : BalanceComparison list =
    match chainStepOf chain ynab.Month with
    | None -> []
    | Some (previous, inputs, _) -> chainMonthRows chain.ChainEndToBeBudgeted previous inputs bbMonth ynab

// ============================================
// Report „Einnahmen und Ausgaben“ (budgeting-t5ke3)
// ============================================

/// Höchstens so viele Monate umfasst ein Report.
[<Literal>]
let MaxReportMonths = 120

/// Der Name der Zeile für das Unkategorisierte in den Ausgaben.
[<Literal>]
let WithoutCategoryRowName = "Ohne Kategorie"

/// Ein Ausreißer liegt mindestens um diesen Faktor über dem Durchschnitt ...
let OutlierFactor = 1.5m

/// ... und mindestens um diesen Betrag (€).
let OutlierMinimumGap = 50m

/// Die Monatsersten von `first` bis `last`, beide einschließlich, aufsteigend.
let reportMonthFirsts (first: DateTime) (last: DateTime) : DateTime list =
    let start = DateTime(first.Year, first.Month, 1)
    let stop = DateTime(last.Year, last.Month, 1)
    List.unfold (fun (m: DateTime) -> if m > stop then None else Some (m, m.AddMonths 1)) start

/// Der Monat des Reports zum Monatsersten `firstDay`, mit seiner Art gegen den Monat des Berliner Kalendertags `today`
/// (vergangen, laufend, künftig).
let reportMonth (today: DateOnly) (firstDay: DateTime) : ReportMonth =
    let key = monthKeyOf firstDay
    { Month = key; Kind = monthKind (currentMonthKey today) key }

/// Die Monate von `first` bis `last` (Monatserste, beide einschließlich), je mit ihrer Art (`reportMonth`).
let reportMonths (first: DateTime) (last: DateTime) (today: DateOnly) : ReportMonth list =
    reportMonthFirsts first last |> List.map (reportMonth today)

/// Ist der Monat voll? Nur vergangene Monate: der laufende und künftige zählen nicht in den Durchschnitt.
let private isFullMonth (m: ReportMonth) : bool = m.Kind = PastMonth

let private euro (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

/// Die Zahlen einer Zeile aus ihren Beträgen je Monat (in der Folge von `months`): Summe über alle Monate, Durchschnitt
/// über die vollen (nur die vergangenen, Monate ohne Buchung mit 0), auf Cent gerundet, Hälften weg von 0. Ohne
/// vollen Monat kein Durchschnitt.
let reportFigures (months: ReportMonth list) (amounts: decimal list) : ReportFigures =
    let full = List.zip months amounts |> List.filter (fun (m, _) -> isFullMonth m) |> List.map snd
    { ByMonth = amounts |> List.map euro
      Total = euro (List.sum amounts)
      Average =
        match full with
        | [] -> None
        | values -> Some (euro (Math.Round(List.sum values / decimal (List.length values), 2, MidpointRounding.AwayFromZero))) }

/// Ist der Betrag eines vollen Monats ein Ausreißer gegen den Durchschnitt `average`? Mindestens das 1,5-Fache und
/// mindestens 50 € darüber, nur bei Durchschnitt über 0.
let isOutlier (average: decimal) (amount: decimal) : bool =
    average > 0m && amount >= average * OutlierFactor && amount >= average + OutlierMinimumGap

/// Die vollen Monate einer Zeile, die Ausreißer sind (`isOutlier`). Der laufende und künftige Monate sind nie einer.
let outlierMonths (months: ReportMonth list) (figures: ReportFigures) : string list =
    match figures.Average with
    | None -> []
    | Some average ->
        List.zip months figures.ByMonth
        |> List.filter (fun (m, amount) -> isFullMonth m && isOutlier average.Amount amount.Amount)
        |> List.map (fun (m, _) -> m.Month)

/// Die Eingaben des Reports. `Income` sind die Anteile auf „Inflow: Ready to Assign“ je Payee (roh, `None` ohne Payee)
/// und Monatserstem, `Groups` die Gruppen mit Name und ihren Kategorien (Id, Name), beide schon in der Folge der
/// Budget-Seite, `Activity` die Netto-Aktivität je Kategorie und Monat wie auf der Budget-Seite, `Uncategorized`
/// das Unkategorisierte je Monat, beide mit dem Vorzeichen des Kassenbuchs (Ausgabe negativ). `FirstBooking` ist der
/// Tag der ersten Buchung im Kassenbuch überhaupt (`None` ohne Buchung).
type IncomeExpenseInputs = {
    Months: ReportMonth list
    FirstBooking: DateTime option
    Income: (string option * DateTime * Money) list
    Groups: (string * (Guid * string) list) list
    Activity: Map<Guid, (DateTime * Money) list>
    Uncategorized: (DateTime * Money) list
}

/// Die Beträge je Monat (Folge von `months`) aus Paaren Monatserster und Betrag; ein Monat ohne Paar ist 0.
let private amountsByMonth (months: ReportMonth list) (sums: (DateTime * Money) list) : decimal list =
    let byMonth =
        sums
        |> List.groupBy (fun (day, _) -> monthKeyOf day)
        |> List.map (fun (key, pairs) -> key, pairs |> List.sumBy (fun (_, money) -> money.Amount))
        |> Map.ofList
    months |> List.map (fun m -> byMonth |> Map.tryFind m.Month |> Option.defaultValue 0m)

/// Die Summe je Monat über Zeilen, die je Monat einen Betrag tragen (Folge von `months`).
let private columnSums (months: ReportMonth list) (rows: decimal list list) : decimal list =
    rows |> List.fold (List.map2 (+)) (months |> List.map (fun _ -> 0m))

/// Ein leerer oder nur aus Leerzeichen bestehender Payee zählt als „ohne Payee“.
let private payeeKey (payee: string option) : string option =
    payee |> Option.map (fun p -> p.Trim()) |> Option.filter (fun p -> p <> "")

/// Der Report „Einnahmen und Ausgaben“ aus seinen Eingaben (budgeting-t5ke3). Einnahmen je Payee, größte Summe zuerst.
/// Ausgaben mit umgekehrtem Vorzeichen der Aktivität; eine Kategorie, deren Beträge im Zeitraum alle 0 sind, fehlt, eine
/// Gruppe ohne Kategorie ebenso. „Ohne Kategorie“ nur mit Beträgen. Summen je Gruppe, Summe der Ausgaben (mit „Ohne
/// Kategorie“) und Netto je Monat; Durchschnitt, Summe und Ausreißer wie `reportFigures` und `outlierMonths`. Rein.
let incomeExpenseReport (inputs: IncomeExpenseInputs) : IncomeExpenseReport =
    let months = inputs.Months
    let figures = reportFigures months
    let expenseRow (id: Guid option) (name: string) (sums: (DateTime * Money) list) : (ExpenseRow * decimal list) option =
        let amounts = amountsByMonth months sums |> List.map (fun a -> -a)
        if amounts |> List.forall (fun a -> a = 0m) then
            None
        else
            let f = figures amounts
            Some ({ CategoryId = id; Name = name; Figures = f; Outliers = outlierMonths months f }, amounts)
    let incomeRows =
        inputs.Income
        |> List.groupBy (fun (payee, _, _) -> payeeKey payee)
        |> List.map (fun (payee, shares) ->
            let amounts = amountsByMonth months (shares |> List.map (fun (_, day, money) -> day, money))
            payee, amounts)
        |> List.filter (fun (_, amounts) -> amounts |> List.exists (fun a -> a <> 0m))
        |> List.sortBy (fun (payee, amounts) -> -(List.sum amounts), payee.IsNone, payee)
    let groups =
        inputs.Groups
        |> List.choose (fun (groupName, categories) ->
            let rows =
                categories
                |> List.choose (fun (id, name) ->
                    expenseRow (Some id) name (inputs.Activity |> Map.tryFind id |> Option.defaultValue []))
            match rows with
            | [] -> None
            | rows ->
                let sum = columnSums months (rows |> List.map snd)
                Some ({ ExpenseGroup.Name = groupName; Categories = rows |> List.map fst; Sum = figures sum }, sum))
    let uncategorized = expenseRow None WithoutCategoryRowName inputs.Uncategorized
    let incomeSum = columnSums months (incomeRows |> List.map snd)
    let expenseSum =
        columnSums months ((groups |> List.map snd) @ (uncategorized |> Option.map snd |> Option.toList))
    { Months = months
      FullMonths = months |> List.filter isFullMonth |> List.length
      FirstBookingMonth = inputs.FirstBooking |> Option.map monthKeyOf
      Income = incomeRows |> List.map (fun (payee, amounts) -> { Payee = payee; Figures = figures amounts })
      IncomeSum = figures incomeSum
      Expenses = groups |> List.map fst
      Uncategorized = uncategorized |> Option.map fst
      ExpenseSum = figures expenseSum
      Net = figures (List.map2 (-) incomeSum expenseSum) }

// ============================================
// Historie ohne YNAB-Ziel (budgeting-h4r7n)
// ============================================

/// Die Historie ohne YNAB-Ziel (ADR 0112 Punkt 3 und 4): ein fehlendes Ergebnis heißt „geschrieben“, wie im Bericht nach
/// dem Befehl (`CommandHandlers.unsentOutcome`). Ohne Ziel schreibt ein Budget-Befehl nur seine Entscheidung in BB, ein
/// Ergebnis-Ereignis entsteht nie, und nichts wartet auf YNAB. Betroffen sind nur Bewegungen aus einer Entscheidung in BB
/// ohne Ergebnis und ohne ersetzende Entscheidung sowie Target-Änderungen des Altbestands, die nach YNAB gingen.
/// Vorhandene Ergebnisse (auch „fehlgeschlagen“ aus der Zeit mit Ziel), Bewegungen aus YNAB, Pausen und Änderungen nur
/// in BB bleiben, wie sie sind.
let historyWithoutYnab (entries: HistoryEntry list) : HistoryEntry list =
    let filled (latest: LineOutcome option) = latest |> Option.orElse (Some Written)
    entries
    |> List.map (fun entry ->
        match entry with
        | Movement m when not (isFromYnab m.Origin) && m.ReplacedBy.IsNone -> Movement { m with Latest = filled m.Latest }
        | TargetChanged c when c.SentToYnab ->
            let latest = filled c.Latest
            // Schritt 2 (Datum) zählt nur hinter einem geschriebenen Schritt 1. Fehlt sein Ergebnis, ist er ohne Ziel
            // ebenso geschrieben; bei einer Änderung ohne Schritt 2 ändert `Some Written` am Stand nichts
            // (`targetChangeStatus`).
            let dateStep = if latest = Some Written then filled c.DateStep else c.DateStep
            TargetChanged { c with Latest = latest; DateStep = dateStep }
        | other -> other)
