module Tests.SettingsExpectedIncomesTests

// budgeting-sctz7, ADR 0127: die Karte „Erwartete Einnahmen“ und das Formular „Jeden Monat erwarten“, in der Karte und an
// einer Buchung. Vorbelegung, Fehler je Feld und Texte sind reine Funktionen; Auswahl, Speichern und Entfernen laufen durch
// das echte `update` mit Ersatz-Ports. Dazu die Zeile im Detail einer Buchung und der Weg über den Root. Alles erfunden.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Settings.ExpectedIncomes

module SettingsState = Components.Settings.State
module SettingsTypes = Components.Settings.Types
module LedgerState = Components.Ledger.State
module LedgerTypes = Components.Ledger.Types
module View = Components.Settings.ExpectedIncomesView

let private guidOf (n: int) = Guid($"00000000-0000-0000-0000-{n:D12}")
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private viewOf (n: int) (name: string) (day: int) : ExpectedIncomeView =
    { Income = { Id = guidOf n; Name = name; Amount = eur 500m; LatestDay = day; Payee = $"{name} Zahler" }
      State = IncomeOpen
      LastArrival = Some (DateTime(2026, 12, 12)) }

let private rent = viewOf 1 "Untermiete" 5
let private child = viewOf 2 "Kindergeld" 20
let private garage = viewOf 3 "Garagenmiete" 25
let private views = [ rent; child; garage ]
let private loaded = { init with Incomes = Success views }

let private newId = guidOf 99

let private candidate : IncomeCandidate =
    { Payee = "Familienkasse Süd"; Amount = eur 500m; Date = DateTime(2026, 12, 12); AccountName = "Girokonto" }

let private accountId = guidOf 700

let private booking : LedgerEntryView =
    { UserName = None; Id = guidOf 50; AccountId = accountId; Date = DateTime(2026, 12, 12); Amount = eur 487.5m
      Payee = Some " Familienkasse Süd "; Memo = None; CategoryName = None; CategoryId = None; CategoryGroupName = None
      Reconciled = false; SplitCategoryGroupNames = Map.empty; Splits = []; Origin = MirroredFromYnab
      Removal = None; NeedsReview = false; Flag = NoFlag; OpenQuestion = None; IsTransfer = false; TransferAccountId = None
      AmountLockReason = None; SplitLockReason = None
      ExternalLinks = []; PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }

type private Calls =
    { mutable Loads: int
      mutable Candidates: int
      mutable Saves: ExpectedIncomeSave list
      mutable Removed: Guid list
      mutable Focused: (Focus * Focus option) list
      mutable Revealed: string list }

let private newCalls () = { Loads = 0; Candidates = 0; Saves = []; Removed = []; Focused = []; Revealed = [] }

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

/// Ports, die sich das Gesendete merken. Die Schreib-Asyncs enden nie (die Antworten schickt der Test), das Lesen liefert
/// `reread`.
let private portsWith (calls: Calls) (reread: ExpectedIncomeView list) : ExpectedIncomesPorts =
    { LoadIncomes = fun () -> calls.Loads <- calls.Loads + 1; async { return Ok reread }
      LoadCandidates = fun () -> calls.Candidates <- calls.Candidates + 1; never
      SaveIncome = fun save -> calls.Saves <- calls.Saves @ [ save ]; never
      RemoveIncome = fun id -> calls.Removed <- calls.Removed @ [ id ]; never
      NewId = fun () -> newId
      MoveFocus = fun target from -> calls.Focused <- calls.Focused @ [ target, from ]
      RevealField = fun id -> calls.Revealed <- calls.Revealed @ [ id ] }

/// `update` mit Ersatz-Ports und den sofortigen Effekten seines Cmd (Fokus); Nachrichten daraus verworfen.
let private step (ports: ExpectedIncomesPorts) (model: Model) (msg: Msg) : Model =
    let next, cmd = updateWith ports msg model
    cmd |> List.iter (fun effect -> effect ignore)
    next

let private steps ports model msgs = msgs |> List.fold (step ports) model

let private formOf (model: Model) : Form =
    match model.Form with
    | Some form -> form
    | None -> failtest "ein offenes Formular erwartet"

/// Der laufende Auftrag des Formulars: mit ihm kommt die Antwort.
let private sent (model: Model) : ExpectedIncomeSave =
    match (formOf model).Save with
    | Saving save -> save
    | other -> failtest $"ein laufendes Speichern erwartet: {other}"

let private editChild : ExpectedIncomeSave =
    { Target = StoredExpectedIncome child.Income.Id; Name = "Kindergeld"; Amount = eur 500m; LatestDay = 20 }

[<Tests>]
let tests =
    testList "Einstellungen: Erwartete Einnahmen" [
        testList "Vorbelegung" [
            testCase "aus einer Buchung: Name gleich Payee, Betrag, Tag plus fünf, Payee fest" <| fun () ->
                let form = step (portsWith (newCalls ()) views) loaded (EntryRequested booking) |> formOf
                Expect.equal
                    form
                    { Place = AtEntry (booking.Id, "Familienkasse Süd, 12. Dezember")
                      Target = NewExpectedIncome (newId, "Familienkasse Süd")
                      Payee = "Familienkasse Süd"
                      Name = "Familienkasse Süd"
                      AmountText = "487,50"
                      LatestDay = 17
                      LastArrival = Some (DateTime(2026, 12, 12))
                      Errors = []
                      Save = NotSaving }
                    "vorbelegt"

            testCase "der vorbelegte Tag ist höchstens der 31." <| fun () ->
                Expect.equal (suggestedDay (DateTime(2026, 12, 26))) 31 "26 plus 5"
                Expect.equal (suggestedDay (DateTime(2026, 12, 27))) 31 "darüber"
                Expect.equal (suggestedDay (DateTime(2026, 12, 1))) 6 "am Ersten"

            testCase "ist der Payee schon hinterlegt, öffnet die Buchung das Bearbeiten mit den gespeicherten Werten" <| fun () ->
                let known = { child with Income = { child.Income with Payee = "FAMILIENKASSE SÜD" } }
                let form = step (portsWith (newCalls ()) []) { loaded with Incomes = Success [ rent; known ] } (EntryRequested booking) |> formOf
                Expect.equal form.Target (StoredExpectedIncome child.Income.Id) "die hinterlegte"
                Expect.equal (form.Name, form.AmountText, form.LatestDay) ("Kindergeld", "500,00", 20) "ihre Werte"
                Expect.equal form.Payee "FAMILIENKASSE SÜD" "ihr Payee"
                Expect.equal form.LastArrival child.LastArrival "für „Zuletzt am 12.“"

            testCase "aus der Auswahl und beim Bearbeiten steht das Formular in der Karte" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let chosen = steps ports loaded [ AddRequested; CandidateChosen candidate ]
                match cardContent chosen with
                | IncomeForm form ->
                    Expect.equal (form.Name, form.AmountText, form.LatestDay) ("Familienkasse Süd", "500,00", 17) "vorbelegt"
                    Expect.equal form.Target (NewExpectedIncome (newId, "Familienkasse Süd")) "neu"
                | other -> failtest $"Formular erwartet: {other}"
                match cardContent (step ports loaded (EditRequested garage.Income.Id)) with
                | IncomeForm form -> Expect.equal (form.Target, form.Name) (StoredExpectedIncome garage.Income.Id, "Garagenmiete") "hinterlegte"
                | other -> failtest $"Formular erwartet: {other}"

            testCase "ein Formular an einer Buchung zeigt die Karte nicht, es schließt mit dem Detail der Buchung" <| fun () ->
                let atEntry = step (portsWith (newCalls ()) views) loaded (EntryRequested booking)
                Expect.equal (cardContent atEntry) IncomeList "die Karte zeigt die Liste"
                Expect.equal (followEntry (Some booking.Id) atEntry) atEntry "dieselbe Buchung"
                Expect.isNone (followEntry (Some (guidOf 51)) atEntry).Form "eine andere"
                Expect.isNone (followEntry None atEntry).Form "keine"
                let inCard = step (portsWith (newCalls ()) views) loaded (EditRequested child.Income.Id)
                Expect.equal (followEntry None inCard) inCard "das Formular der Karte bleibt"
        ]

        testList "Speichern" [
            testCase "ohne Namen und ohne lesbaren Betrag stehen beide Fehler am Feld, der Server wird nicht gefragt" <| fun () ->
                let calls = newCalls ()
                let next = steps (portsWith calls views) loaded [ EditRequested child.Income.Id; NameTyped "  "; AmountTyped "12,345"; SaveRequested ]
                let form = formOf next
                Expect.equal (errorAt (AtField NameField) form) (Some ExpectedIncomeNameMissingText) "Name"
                Expect.equal (errorAt (AtField AmountField) form) (Some amountUnreadableText) "Betrag"
                Expect.isEmpty calls.Saves "kein Aufruf"
                Expect.equal calls.Revealed [ nameFieldId ] "das erste Feld kommt ins Bild"
                let fixed' = step (portsWith calls views) next (NameTyped "Kindergeld")
                Expect.isNone (errorAt (AtField NameField) (formOf fixed')) "Tippen nimmt den Fehler am Feld weg"
                Expect.equal (errorAt (AtField AmountField) (formOf fixed')) (Some amountUnreadableText) "der andere bleibt"

            testCase "leer heißt „fehlt“, 0 ist kein Betrag" <| fun () ->
                for text, reason in [ "", amountMissingText; " ", amountMissingText; "0", ExpectedIncomeAmountText; "0,00", ExpectedIncomeAmountText ] do
                    let form = { formOf (step (portsWith (newCalls ()) views) loaded (EditRequested child.Income.Id)) with AmountText = text }
                    Expect.equal (saveRequest form) (Error [ AtField AmountField, reason ]) $"„{text}“"

            testCase "gesendet werden die Werte des Entwurfs" <| fun () ->
                let calls = newCalls ()
                steps (portsWith calls views) loaded
                    [ EditRequested child.Income.Id; NameTyped "Familiengeld"; AmountTyped "510,5"; DayChosen 31; SaveRequested ]
                |> ignore
                Expect.equal
                    calls.Saves
                    [ { Target = StoredExpectedIncome child.Income.Id; Name = "Familiengeld"; Amount = eur 510.5m; LatestDay = 31 } ]
                    "ein Aufruf"

            testCase "eine Ablehnung steht rot an ihrem Feld, der Entwurf bleibt und die Liste wird neu gelesen" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls views
                let saving = steps ports loaded [ EntryRequested booking; AmountTyped "1"; SaveRequested ]
                let refused =
                    step ports saving (Saved (sent saving, Error [ ExpectedIncomeDayText; ExpectedIncomePayeeTakenText; "Nutzer unbekannt" ]))
                let form = formOf refused
                Expect.equal (form.AmountText, form.Save) ("1", NotSaving) "der Entwurf bleibt"
                Expect.equal (errorAt (AtField DayField) form) (Some ExpectedIncomeDayText) "Tag"
                Expect.equal (errorAt (AtField PayeeField) form) (Some ExpectedIncomePayeeTakenText) "Payee"
                Expect.equal (errorAt AboveButtons form) (Some "Nutzer unbekannt") "ohne Feld über den Knöpfen"
                Expect.equal calls.Revealed [ dayFieldId ] "der Tag kommt ins Bild"
                Expect.equal calls.Loads 1 "neu gelesen"

            testCase "jeder Satz der Grenze gehört an sein Feld" <| fun () ->
                let places =
                    [ ExpectedIncomeNameMissingText, AtField NameField
                      ExpectedIncomeAmountText, AtField AmountField
                      ExpectedIncomeAmountTooLargeText, AtField AmountField
                      ExpectedIncomeAmountCentText, AtField AmountField
                      ExpectedIncomeDayText, AtField DayField
                      ExpectedIncomePayeeMissingText, AtField PayeeField
                      ExpectedIncomePayeeTakenText, AtField PayeeField ]
                for text, place in places do
                    Expect.equal (errorPlace text) place text

            testCase "fehlt die Antwort, bleibt der Entwurf mit dem Grund, und ein zweites Speichern schickt dieselbe Id" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls views
                let saving = steps ports loaded [ EntryRequested booking; NameTyped "Kindergeld"; SaveRequested ]
                let lost = step ports saving (SaveAnswerLost (sent saving, "keine Verbindung zum Server"))
                Expect.equal (formOf lost).Save (SaveUnclear "keine Verbindung zum Server") "unklar"
                Expect.equal (formOf lost).Name "Kindergeld" "der Entwurf bleibt"
                Expect.equal calls.Loads 1 "neu gelesen"
                let typed = step ports lost (AmountTyped "500")
                Expect.equal (formOf typed).Save (SaveUnclear "keine Verbindung zum Server") "bleibt beim Tippen"
                step ports typed SaveRequested |> ignore
                Expect.equal
                    (calls.Saves |> List.map (fun save -> save.Target))
                    [ NewExpectedIncome (newId, "Familienkasse Süd"); NewExpectedIncome (newId, "Familienkasse Süd") ]
                    "dieselbe Einnahme"
                Expect.equal (saveUnclearText "keine Verbindung zum Server") "Ob die Einnahme gespeichert ist, ist unklar: keine Verbindung zum Server." "Satz"

            testCase "nach dem Speichern schließt das Formular mit der neuen Liste, die Zeile leuchtet und der Fokus geht zurück" <| fun () ->
                let after = views @ [ viewOf 99 "Familiengeld" 28 ]
                for label, opened, id, focus in
                    [ "an der Buchung", [ EntryRequested booking ], newId, FocusEntryRow
                      "neu in der Karte", [ AddRequested; CandidateChosen candidate ], newId, FocusAdd
                      "bearbeitet in der Karte", [ EditRequested child.Income.Id ], child.Income.Id, FocusEdit child.Income.Id ] do
                    let calls = newCalls ()
                    let ports = portsWith calls after
                    let saving = steps ports loaded (opened @ [ SaveRequested ])
                    let saved = step ports saving (Saved (sent saving, Ok (Ok after)))
                    Expect.isNone saved.Form $"{label}: zu"
                    Expect.equal saved.Incomes (Success after) $"{label}: neue Liste"
                    Expect.equal saved.Flash (Some id) $"{label}: leuchtet"
                    Expect.equal (List.tryLast calls.Focused) (Some (focus, None)) $"{label}: Fokus"
                    Expect.isNone (step ports saved (FlashEnded id)).Flash $"{label}: Leuchten vorbei"

            testCase "das Leuchten endet nach seiner Zeit" <| fun () ->
                let _, cmd = updateWith (portsWith (newCalls ()) views) (Saved (editChild, Ok (Ok views))) loaded
                Tests.CmdTiming.expectAfter flashDurationMs (FlashEnded child.Income.Id) cmd

            testCase "Speichern liest die Liste danach neu, ein gescheitertes Lesen ist kein gescheitertes Speichern" <| fun () ->
                let answer reread =
                    let ports = { portsWith (newCalls ()) views with SaveIncome = (fun _ -> async { return Ok () }); LoadIncomes = reread }
                    let opened = step ports loaded (EditRequested child.Income.Id)
                    let _, cmd = updateWith ports SaveRequested opened
                    fst (Tests.CmdTiming.firstDispatchedAfter 3000 cmd)
                Expect.equal (answer (fun () -> async { return Ok [ rent ] })) (Saved (editChild, Ok (Ok [ rent ]))) "neue Liste"
                match answer (fun () -> async { return failwith "weg" }) with
                | Saved (save, Ok (Error _)) -> Expect.equal save editChild "gespeichert, aber nicht gelesen"
                | other -> failtest $"gespeichert erwartet: {other}"

            testCase "eine Antwort zu einem geschlossenen Formular ändert ein neues nicht" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let saving = steps ports loaded [ EntryRequested booking; SaveRequested ]
                // Das Kassenbuch zeigt eine andere Buchung, dann öffnet sich das Bearbeiten einer anderen Einnahme.
                let other = step ports (followEntry None saving) (EditRequested garage.Income.Id)
                let save = sent saving
                for msg in [ Saved (save, Ok (Ok views)); Saved (save, Error [ ExpectedIncomeDayText ]); SaveAnswerLost (save, "weg") ] do
                    Expect.equal (step ports other msg).Form other.Form $"{msg}"

            testCase "die Antwort auf ein früheres Speichern schließt ein zweites derselben Einnahme nicht" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let first = steps ports loaded [ EditRequested child.Income.Id; AmountTyped "510"; SaveRequested ]
                let second = steps ports { first with Form = None } [ EditRequested child.Income.Id; AmountTyped "520"; SaveRequested ]
                Expect.equal (step ports second (Saved (sent first, Ok (Ok views)))).Form second.Form "läuft weiter"

            // Die nächste Karte im Durchgehen oder ein Seitenwechsel schließt das Formular, während es speichert.
            testCase "scheitert ein Speichern, dessen Formular zu ist, sagt es der Meldungsplatz, sonst das Formular" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let saving = steps ports loaded [ EntryRequested booking; NameTyped "Kindergeld"; SaveRequested ]
                let save, closed = sent saving, followEntry None saving
                let refused, lost = Saved (save, Error [ ExpectedIncomePayeeTakenText ]), SaveAnswerLost (save, "keine Verbindung zum Server")
                Expect.equal
                    (failedElsewhere refused closed)
                    (Some { Tone = FeedbackError; Title = "„Kindergeld“ nicht gespeichert"; Reason = ExpectedIncomePayeeTakenText })
                    "abgelehnt"
                Expect.equal
                    (failedElsewhere lost closed)
                    (Some { Tone = FeedbackWarning; Title = "Ob „Kindergeld“ gespeichert ist, ist unklar"; Reason = "keine Verbindung zum Server." })
                    "unklar"
                for msg in [ refused; lost ] do
                    Expect.isNone (failedElsewhere msg saving) "das offene Formular zeigt es selbst"
                Expect.isNone (failedElsewhere (Saved (save, Ok (Ok views))) closed) "gelungen: keine Meldung"

            testCase "eine ältere Antwort auf ein Lesen überschreibt die Liste nach dem Speichern nicht" <| fun () ->
                let after = views @ [ viewOf 99 "Familiengeld" 28 ]
                let ports = portsWith (newCalls ()) after
                let reading = step ports loaded Load
                let saving = steps ports reading [ EntryRequested booking; SaveRequested ]
                let saved = step ports saving (Saved (sent saving, Ok (Ok after)))
                Expect.equal (step ports saved (Loaded (reading.ReadVersion, Ok views))).Incomes (Success after) "bleibt neu"

            // Sonst hieße die Zeile an der Buchung weiter „Jeden Monat erwarten“, und ein zweites Anlegen würde abgelehnt.
            testCase "gespeichert, aber nicht neu gelesen: die Einnahme steht trotzdem in der Liste, mit Hinweis" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let saving = steps ports loaded [ EntryRequested booking; NameTyped " Kindergeld "; DayChosen 20; SaveRequested ]
                let saved = step ports saving (Saved (sent saving, Ok (Error "weg")))
                let income = { Id = newId; Name = "Kindergeld"; Amount = eur 487.5m; LatestDay = 20; Payee = "Familienkasse Süd" }
                Expect.equal saved.Incomes (Success (views @ [ { Income = income; State = IncomeOpen; LastArrival = None } ])) "neu"
                Expect.equal saved.StaleRead (Some "weg") "Hinweis"
                Expect.isTrue ((expectedPayees saved).Value.Keys.Contains "familienkasse süd") "das Kassenbuch kennt den Payee"
                let editing = steps ports loaded [ EditRequested child.Income.Id; AmountTyped "510"; SaveRequested ]
                let changed = step ports editing (Saved (sent editing, Ok (Error "weg")))
                Expect.equal
                    changed.Incomes
                    (Success [ rent; { child with Income = { child.Income with Amount = eur 510m } }; garage ])
                    "geändert"

            // Doktrin Punkt 20: während des Speicherns wirken weder Tippen noch Abbrechen noch ein zweites Speichern.
            testCase "in jeder Reihenfolge läuft höchstens ein Speichern, und der Entwurf steht währenddessen still" <| fun () ->
                let msgs = [ SaveRequested; SaveRequested; FormClosed; NameTyped "Anders"; Saved (editChild, Error [ "Nein" ]) ]
                let rec permutations =
                    function
                    | [] -> [ [] ]
                    | items ->
                        items
                        |> List.mapi (fun i item -> permutations (List.removeAt i items) |> List.map (fun rest -> item :: rest))
                        |> List.concat
                for order in permutations msgs do
                    let calls = newCalls ()
                    let ports = portsWith calls views
                    let mutable model = step ports loaded (EditRequested child.Income.Id)
                    // Das Orakel: offen, läuft, Name, Aufrufe.
                    let mutable opened, saving, name, sent = true, false, "Kindergeld", 0
                    for msg in order do
                        match msg with
                        | SaveRequested when opened && not saving -> saving <- true; sent <- sent + 1
                        | FormClosed when not saving -> opened <- false
                        | NameTyped typed when opened && not saving -> name <- typed
                        | Saved _ when name = "Kindergeld" -> saving <- false
                        | _ -> ()
                        model <- step ports model msg
                        Expect.equal (model.Form |> Option.map (fun f -> f.Name, isSaving f)) (if opened then Some (name, saving) else None) $"{order} nach {msg}"
                        Expect.equal calls.Saves.Length sent $"{order}: Aufrufe nach {msg}"
        ]

        testList "Auswahl" [
            testCase "„Einnahme hinzufügen“ lädt die Eingänge, Abbrechen führt zur Liste zurück" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls views
                let loading = step ports loaded AddRequested
                Expect.equal (cardContent loading) (CandidateChoice Loading) "lädt"
                Expect.equal calls.Candidates 1 "ein Aufruf"
                let shown = step ports loading (CandidatesLoaded (Ok [ candidate ]))
                Expect.equal (cardContent shown) (CandidateChoice (Success [ candidate ])) "zur Wahl"
                let back = step ports shown ChoiceCancelled
                Expect.equal (cardContent back) IncomeList "Liste"
                Expect.equal calls.Focused [ FocusChoice, None; FocusAdd, None ] "Fokus"
                Expect.equal (cardContent (step ports back (CandidatesLoaded (Ok [ candidate ])))) IncomeList "eine späte Antwort öffnet nichts"

            testCase "ein Ladefehler steht in der Auswahl" <| fun () ->
                let calls = newCalls ()
                let failed = steps (portsWith calls views) loaded [ AddRequested; CandidatesLoaded (Error "weg") ]
                Expect.equal (cardContent failed) (CandidateChoice (Failure "weg")) "mit Grund"
                Expect.equal calls.Focused [ FocusChoice, None ] "Fokus auf „Erneut versuchen“"

            // Das Formular ersetzt eine lange Liste: am Handy stand es sonst über dem Bild.
            testCase "nach der Auswahl und beim Bearbeiten geht der Fokus auf die Überschrift des Formulars" <| fun () ->
                for msg in [ CandidateChosen candidate; EditRequested child.Income.Id ] do
                    let calls = newCalls ()
                    step (portsWith calls views) loaded msg |> ignore
                    Expect.equal calls.Focused [ FocusForm, None ] $"{msg}"
        ]

        testList "Entfernen" [
            testCase "die Zeile geht mit der Antwort, der Fokus geht auf die nächste" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls views
                let removing = steps ports loaded [ Remove child.Income.Id; Remove rent.Income.Id ]
                Expect.equal calls.Removed [ child.Income.Id ] "höchstens eines läuft"
                let removed = step ports removing (Removed (child.Income.Id, Ok ()))
                Expect.equal removed.Incomes (Success [ rent; garage ]) "weg"
                Expect.isNone removed.Removing "frei"
                Expect.equal calls.Focused [ FocusRemove garage.Income.Id, Some (FocusRemove child.Income.Id) ] "nächste Zeile"

            testCase "das Entfernen schließt ein Formular zu derselben Einnahme, ein anderes bleibt" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let after edited = steps ports loaded [ Remove child.Income.Id; EditRequested edited; Removed (child.Income.Id, Ok ()) ]
                Expect.isNone (after child.Income.Id).Form "zu"
                Expect.isSome (after garage.Income.Id).Form "bleibt"

            testCase "der Fokus nach dem Entfernen: nächste, sonst vorige, sonst „Einnahme hinzufügen“" <| fun () ->
                Expect.equal (focusAfterRemove views rent.Income.Id) (FocusRemove child.Income.Id) "nächste"
                Expect.equal (focusAfterRemove views garage.Income.Id) (FocusRemove child.Income.Id) "vorige"
                Expect.equal (focusAfterRemove [ rent ] rent.Income.Id) FocusAdd "die letzte"

            // Ein Lesen, das vor dem Entfernen begann, brächte die entfernte Zeile wieder.
            testCase "eine ältere Antwort auf ein Lesen bringt die entfernte Zeile nicht zurück" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let reading = step ports loaded Load
                let removed = steps ports reading [ Remove child.Income.Id; Removed (child.Income.Id, Ok ()) ]
                let late = step ports removed (Loaded (reading.ReadVersion, Ok views))
                Expect.equal late.Incomes (Success [ rent; garage ]) "bleibt weg"

            testCase "eine Ablehnung steht rot, eine fehlende Antwort gelb mit neu gelesener Liste, bis zur nächsten Aktion" <| fun () ->
                let calls = newCalls ()
                let ports = portsWith calls views
                let removing = step ports loaded (Remove child.Income.Id)
                let refused = step ports removing (Removed (child.Income.Id, Error (Client.CallRefused "Nicht entfernt")))
                Expect.equal refused.RemoveFailure (Some (Client.CallRefused "Nicht entfernt")) "rot"
                Expect.equal calls.Loads 0 "kein Neulesen"
                let lost = step ports removing (Removed (child.Income.Id, Error (Client.CallBroken "weg")))
                Expect.equal lost.RemoveFailure (Some (Client.CallBroken "weg")) "gelb"
                Expect.isNone lost.Removing "frei"
                Expect.equal calls.Loads 1 "neu gelesen"
                Expect.isNone (step ports lost AddRequested).RemoveFailure "nächste Aktion"
        ]

        testList "Anzeige" [
            testCase "die Marke nennt den Stand mit seinem Ton" <| fun () ->
                let arrived = IncomeArrived { Day = DateTime(2027, 1, 4); Uncategorized = Some (eur 5m) }
                Expect.equal
                    ([ IncomeOpen; arrived; IncomeMissed ] |> List.map View.statusBadge)
                    [ "offen", Client.DesignSystem.Badge.Warning
                      "am 4. gekommen", Client.DesignSystem.Badge.Success
                      "ausgeblieben", Client.DesignSystem.Badge.Error ]
                    "drei Stände"

            testCase "neu lesen lässt die Liste stehen, das erste Lesen zeigt „wird geladen“" <| fun () ->
                let ports = portsWith (newCalls ()) views
                Expect.equal (step ports loaded Load).Incomes (Success views) "bleibt"
                Expect.equal (step ports init Load).Incomes Loading "lädt"

            testCase "ein gescheitertes Lesen zeigt den Grund, eine gelesene Liste bleibt mit Hinweis stehen" <| fun () ->
                let ports = portsWith (newCalls ()) views
                let failedRead model =
                    let reading = step ports model Load
                    step ports reading (Loaded (reading.ReadVersion, Error "weg"))
                let first = failedRead init
                Expect.equal (first.Incomes, first.StaleRead) (Failure "weg", None) "nie gelesen"
                let later = failedRead loaded
                Expect.equal (later.Incomes, later.StaleRead) (Success views, Some "weg") "die Liste bleibt"
                let reading = step ports later Load
                Expect.isNone (step ports reading (Loaded (reading.ReadVersion, Ok views))).StaleRead "gelesen: kein Hinweis"
        ]
    ]

// ============================================
// Die Zeile im Detail einer Buchung und der Weg über den Root
// ============================================

let private ledgerWith (onBudget: bool) : LedgerTypes.Model =
    let account : LedgerAccountView =
        { Id = accountId; Name = "Girokonto"; Kind = LedgerBankAccount; YnabAccountId = None; Closed = false; OnBudget = onBudget }
    { fst (LedgerState.init ()) with
        Accounts = Success { Accounts = [ account ]; DefaultAccountId = Some accountId }
        ExpectedPayees = Some { Keys = Set.empty; Flashing = None }
        DetailFor = Some booking }

/// Die Nachrichten, die ein Cmd sofort abschickt.
let private dispatched (cmd: Elmish.Cmd<State.Msg>) : State.Msg list =
    let collected = ResizeArray()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

[<Tests>]
let entryTests =
    testList "Kassenbuch: Jeden Monat erwarten" [
        testCase "die Zeile steht an einem Eingang mit Payee auf einem Konto im Budget, sonst nicht" <| fun () ->
            let label onBudget entry = LedgerState.expectedRowFor (ledgerWith onBudget) entry |> Option.map (fun row -> row.Label)
            Expect.equal (label true booking) (Some "Jeden Monat erwarten") "Eingang"
            Expect.isNone (label false booking) "Konto außerhalb des Budgets"
            for why, entry in
                [ "Ausgabe", { booking with Amount = eur -5m }
                  "Betrag 0", { booking with Amount = eur 0m }
                  "ohne Payee", { booking with Payee = None }
                  "leerer Payee", { booking with Payee = Some " " }
                  "Übertrag", { booking with IsTransfer = true }
                  "gelöscht", { booking with Removal = Some RemovedDeleted } ] do
                Expect.isNone (label true entry) why
            let unread = { ledgerWith true with ExpectedPayees = None }
            Expect.isNone (LedgerState.expectedRowFor unread booking) "solange unbekannt ist, was hinterlegt ist"

        testCase "ist der Payee hinterlegt, heißt sie „Wird jeden Monat erwartet“, nach dem Speichern leuchtet sie" <| fun () ->
            let known = { child with Income = { child.Income with Payee = "FAMILIENKASSE SÜD" } }
            let row flash =
                let payees = expectedPayees { loaded with Incomes = Success [ rent; known ]; Flash = flash }
                LedgerState.expectedRowFor { ledgerWith true with ExpectedPayees = payees } booking
            Expect.equal (row None) (Some { Label = "Wird jeden Monat erwartet"; Flashing = false }) "hinterlegt"
            Expect.equal (row (Some child.Income.Id)) (Some { Label = "Wird jeden Monat erwartet"; Flashing = true }) "gerade gespeichert"
            Expect.equal (row (Some rent.Income.Id)) (Some { Label = "Wird jeden Monat erwartet"; Flashing = false }) "eine andere gespeichert"

        testCase "der Root öffnet das Formular an der Buchung, und es schließt mit ihrem Detail" <| fun () ->
            let root = { RootModelFixture.rootModel Page.Ledger with Ledger = ledgerWith true }
            let _, cmd = State.update (State.LedgerMsg (LedgerTypes.ExpectFromEntryRequested booking.Id)) root
            let openMsg = State.SettingsMsg (SettingsTypes.ExpectedIncomesMsg (EntryRequested booking))
            Expect.contains (dispatched cmd) openMsg "angefordert"
            let opened, _ = State.update openMsg root
            Expect.isSome opened.Settings.ExpectedIncomes.Form "offen"
            let kept, _ = State.update (State.LedgerMsg LedgerTypes.RuleOfferDismissed) opened
            Expect.isSome kept.Settings.ExpectedIncomes.Form "das Detail bleibt offen"
            let closed, _ = State.update (State.LedgerMsg LedgerTypes.CloseDetail) opened
            Expect.isNone closed.Settings.ExpectedIncomes.Form "Detail zu"

        testCase "ein Seitenwechsel und „Regel anlegen“ an derselben Buchung schließen das Formular" <| fun () ->
            let root = { RootModelFixture.rootModel Page.Ledger with Ledger = ledgerWith true }
            let opened, _ = State.update (State.SettingsMsg (SettingsTypes.ExpectedIncomesMsg (EntryRequested booking))) root
            let left, _ = State.update (State.UrlChanged [ "budget" ]) opened
            Expect.isNone left.Settings.ExpectedIncomes.Form "Seite verlassen"
            let ruled, cmd = State.update (State.LedgerMsg (LedgerTypes.RuleFromEntryRequested booking.Id)) opened
            Expect.isNone ruled.Settings.ExpectedIncomes.Form "nur ein Formular an der Buchung"
            Expect.isNonEmpty (dispatched cmd) "die Regel geht auf"

        testCase "scheitert das Speichern nach dem Schließen, steht es im Meldungsplatz" <| fun () ->
            let root = { RootModelFixture.rootModel Page.Ledger with Ledger = ledgerWith true }
            let saving = steps (portsWith (newCalls ()) views) loaded [ EntryRequested booking; SaveRequested ]
            let closed = { root with Settings = { root.Settings with ExpectedIncomes = followEntry None saving } }
            let answer = SettingsTypes.ExpectedIncomesMsg (Saved (sent saving, Error [ "Nein" ]))
            let _, cmd = State.update (State.SettingsMsg answer) closed
            let shown = dispatched cmd |> List.choose (function State.ShowFeedback message -> Some (message.Tone, message.Detail) | _ -> None)
            Expect.equal shown [ FeedbackError, Some "Nein" ] "eine rote Meldung"

        testCase "an einer Buchung ohne die Zeile öffnet die Nachricht nichts" <| fun () ->
            let outside = ledgerWith false
            let _, cmd, external = LedgerState.update (LedgerTypes.ExpectFromEntryRequested booking.Id) outside
            Expect.equal external LedgerTypes.NoOp "kein Formular"
            Expect.isEmpty cmd "kein Aufruf"

        testCase "das Kassenbuch kennt die Payees, sobald die Einstellungen sie gelesen haben" <| fun () ->
            let root = RootModelFixture.rootModel Page.Ledger
            let answer = SettingsTypes.ExpectedIncomesMsg (Loaded (root.Settings.ExpectedIncomes.ReadVersion, Ok [ child ]))
            let after, _ = State.update (State.SettingsMsg answer) root
            Expect.equal after.Ledger.ExpectedPayees (Some { Keys = set [ "kindergeld zahler" ]; Flashing = None }) "übernommen"
            Expect.isNone (expectedPayees init) "vor dem ersten Lesen unbekannt"

        testCase "Kassenbuch, Durchgehen, Fragen und Einstellungen lesen die Einnahmen beim Betreten" <| fun () ->
            let load = State.SettingsMsg (SettingsTypes.ExpectedIncomesMsg Load)
            for page in [ Page.Ledger; Page.LedgerEntry booking.Id; Page.Review; Page.Questions; Page.Settings ] do
                Expect.contains (dispatched (State.pageLoadCmd page)) load $"{page}"

        testCase "ein offenes Formular in den Einstellungen verschiebt das Neuladen der App" <| fun () ->
            let root = RootModelFixture.rootModel Page.Settings
            let withIncomes incomes = { root with Settings = { root.Settings with ExpectedIncomes = incomes } }
            Expect.isFalse (State.isInputActive (withIncomes loaded)) "nur die Liste"
            let editing = step (portsWith (newCalls ()) views) loaded (EditRequested child.Income.Id)
            Expect.isTrue (State.isInputActive (withIncomes editing)) "mit Entwurf"

        testCase "kommt die App in den Vordergrund, lesen offene Einstellungen die Einnahmen neu" <| fun () ->
            let load = State.SettingsMsg (SettingsTypes.ExpectedIncomesMsg Load)
            let _, cmd = State.update (State.VisibilityChanged (DateTime(2027, 1, 21, 8, 0, 0), DateTime(2027, 1, 21))) (RootModelFixture.rootModel Page.Settings)
            Expect.contains (dispatched cmd) load "neu gelesen"

        testCase "eine Aktion in der Karte nimmt die Rückmeldung der Einstellungen weg" <| fun () ->
            let calls = newCalls ()
            let ports = { SettingsState.livePorts with ExpectedIncomes = portsWith calls views }
            let withNote =
                { fst (SettingsState.init ()) with
                    Feedback = Some (SettingsTypes.CardHead SettingsTypes.SyncSection, SettingsTypes.SettingsNote.Done "Gespeichert") }
            let feedbackAfter msg = (fst (SettingsState.updateWith ports (SettingsTypes.ExpectedIncomesMsg msg) withNote)).Feedback
            Expect.isNone (feedbackAfter AddRequested) "Aktion"
            Expect.equal (feedbackAfter Load) withNote.Feedback "Lesen lässt sie stehen"

        testCase "die Karte ruft die Ports aus SettingsPorts" <| fun () ->
            let calls = newCalls ()
            let ports = { SettingsState.livePorts with ExpectedIncomes = portsWith calls views }
            SettingsState.updateWith ports (SettingsTypes.ExpectedIncomesMsg Load) (fst (SettingsState.init ())) |> ignore
            Expect.equal calls.Loads 1 "gelesen über die Ports der Einstellungen"
    ]
