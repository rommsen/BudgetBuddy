/// Der Inhalt der Karte „Personen“ in den Einstellungen (factsheets-pqk6h, Skizze „Personen in den Einstellungen“).
/// Logik (Zahl, Sperre, Texte) steht rein in `Components.Settings.Persons`, die View ruft sie nur auf.
module Components.Settings.PersonsView

open Feliz
open Types
open Client.DesignSystem
open Components.Settings.Persons

let introText = "Für „läuft auf“ im Steckbrief. Hat mit der Anmeldung nichts zu tun."

let private newPersonFieldId = "settings-person-new"

let private renameFieldId (row: PersonRow) = $"settings-person-rename-{row.Person.Id}"

/// Enter speichert, Esc bricht ab (nur das Umbenennen).
let private onKeys (onEnter: unit -> unit) (onEscape: (unit -> unit) option) (e: Browser.Types.KeyboardEvent) =
    match e.key, onEscape with
    | "Enter", _ ->
        e.preventDefault ()
        onEnter ()
    | "Escape", Some cancel ->
        e.preventDefault ()
        e.stopPropagation ()
        cancel ()
    | _ -> ()

let private errorText (errors: string list) : string option =
    if errors.IsEmpty then None else Some (String.concat " " errors)

/// Eine Zeile im Lesemodus: Name, Zahl der Steckbriefe, Umbenennen und Löschen.
let private readRow (model: Model) (row: PersonRow) (dispatch: Msg -> unit) =
    let name = row.Person.Name
    let removeState =
        if model.Removing = Some row.Person.Id then Button.RowIconBusy
        elif removeBlocked row then Button.RowIconBlocked
        elif model.Removing.IsSome then Button.RowIconLocked
        else Button.RowIconIdle
    Html.li [
        prop.key (string row.Person.Id)
        prop.custom ("data-testid", "settings-person-row")
        prop.className "flex items-center gap-2 min-h-14 border-b border-border-subtle"
        prop.children [
            Html.span [ prop.className $"flex-1 min-w-0 truncate {Tokens.FontSizes.body} text-text-primary"; prop.title name; prop.text name ]
            match factsheetCountText row.Factsheets with
            | Some text -> Html.span [ prop.className "text-xs text-text-secondary whitespace-nowrap"; prop.text text ]
            | None -> ()
            Button.rowIconAction
                "settings-person-rename"
                (renameLabel name)
                Button.RowIconIdle
                (Icons.edit Icons.Row Icons.Inherit)
                (fun () -> dispatch (StartRename row.Person.Id))
            Button.rowIconAction
                "settings-person-remove"
                (removeLabel name)
                removeState
                (Icons.x Icons.Row Icons.Inherit)
                (fun () -> dispatch (Remove row.Person.Id))
        ]
    ]

/// Eine Zeile beim Umbenennen: Feld mit dem Namen, Speichern und Abbrechen. Fehler stehen am Feld.
let private renameRow (rename: Rename) (row: PersonRow) (dispatch: Msg -> unit) =
    let fieldId = renameFieldId row
    let error = errorText rename.Errors
    Html.li [
        prop.key (string row.Person.Id)
        prop.custom ("data-testid", "settings-person-rename-row")
        prop.className "py-2 space-y-1.5 border-b border-border-subtle"
        prop.children [
            // Am Handy steht das Feld allein in der Zeile, „Speichern“ und „Abbrechen“ darunter; ab sm daneben.
            Html.div [
                prop.className "flex flex-wrap items-center gap-2"
                prop.children [
                    Html.div [
                        prop.className "w-full min-w-0 sm:w-auto sm:flex-1"
                        prop.children [
                            Input.text {
                                Input.textInputDefaults with
                                    Id = Some fieldId
                                    Value = rename.Input
                                    OnChange = SetRenameInput >> dispatch
                                    AriaLabel = Some (renameLabel row.Person.Name)
                                    State = (match error with Some e -> Input.Error e | None -> Input.Normal)
                                    AriaInvalid = error.IsSome
                                    DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId fieldId)
                                    AutoFocus = true
                                    EnterKeyHint = Some "done"
                                    ClassName = Some "w-full"
                                    OnKeyDown = Some (onKeys (fun () -> dispatch SaveRename) (Some (fun () -> dispatch CancelRename)))
                            }
                        ]
                    ]
                    Button.view {
                        Button.defaultProps with
                            Text = "Speichern"
                            Variant = Button.Outline
                            IsBusy = rename.Saving
                            KeepsFocus = true
                            OnClick = fun () -> dispatch SaveRename
                    }
                    Button.ghost "Abbrechen" (fun () -> dispatch CancelRename)
                ]
            ]
            match error with
            | Some text -> Html.div [ prop.id (Input.fieldErrorId fieldId); prop.children [ ErrorDisplay.inline' text ] ]
            | None -> ()
        ]
    ]

let private rowsView (model: Model) (rows: PersonRow list) (dispatch: Msg -> unit) =
    Html.ul [
        prop.ariaLabel "Personen"
        prop.className "pt-1.5"
        prop.children [
            for row in rows do
                match model.Rename with
                | Some rename when rename.PersonId = row.Person.Id -> renameRow rename row dispatch
                | _ -> readRow model row dispatch
        ]
    ]

/// Feld „Neue Person“ mit „Hinzufügen“ daneben. Fehler stehen am Feld, die Eingabe bleibt.
let private newPersonForm (model: Model) (dispatch: Msg -> unit) =
    let error = errorText model.AddErrors
    Input.groupForSmallLabel
        newPersonFieldId
        "Neue Person"
        error
        (Html.div [
            prop.className "flex items-center gap-2"
            prop.children [
                Html.div [
                    prop.className "flex-1 min-w-0"
                    prop.children [
                        Input.text {
                            Input.textInputDefaults with
                                Id = Some newPersonFieldId
                                Value = model.NewName
                                OnChange = SetNewName >> dispatch
                                Placeholder = "Name"
                                State = (match error with Some e -> Input.Error e | None -> Input.Normal)
                                AriaInvalid = error.IsSome
                                DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId newPersonFieldId)
                                EnterKeyHint = Some "done"
                                ClassName = Some "w-full"
                                OnKeyDown = Some (onKeys (fun () -> dispatch Add) None)
                        }
                    ]
                ]
                Button.view {
                    Button.defaultProps with
                        Text = "Hinzufügen"
                        Variant = Button.Outline
                        IsBusy = model.Adding
                        KeepsFocus = true
                        OnClick = fun () -> dispatch Add
                }
            ]
        ])

/// Der Inhalt der Karte „Personen“ unter ihrem Kopf.
let body (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "p-4 space-y-1.5"
        prop.custom ("data-testid", "settings-persons")
        prop.children [
            Html.p [ prop.className "text-xs leading-normal text-text-secondary"; prop.text introText ]
            match model.Rows with
            | NotAsked
            | Loading -> Loading.cardSkeleton ()
            | Failure reason ->
                ErrorDisplay.cardCompact $"Personen konnten nicht geladen werden: {reason}" (Some (fun () -> dispatch Load))
            | Success rows -> rowsView model rows dispatch
            match hintView model with
            | Some (HintAttention text) -> ErrorDisplay.attentionNote text
            | Some (HintFailed text) -> ErrorDisplay.inline' text
            | None -> ()
            Html.div [ prop.className "pt-2.5"; prop.children [ newPersonForm model dispatch ] ]
        ]
    ]
