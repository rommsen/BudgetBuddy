/// Umbenennen und Anlegen in einer Namensliste der Einstellungen: gemeinsam für die Karten „Personen“
/// (factsheets-pqk6h) und „Nutzer“ (infrastructure-hndrc). Zustand und Texte liefert die Karte.
module Components.Settings.NameFields

open Fable.Core.JsInterop
open Feliz
open Client.DesignSystem

/// Enter speichert, Esc bricht ab (nur das Umbenennen). Schließt Enter oder Esc eine IME-Eingabe ab (`isComposing`),
/// gehört die Taste der Eingabe und löst nichts aus (wie `Modal.closesOnEscape`).
let onKeys (onEnter: unit -> unit) (onEscape: (unit -> unit) option) (e: Browser.Types.KeyboardEvent) =
    let composing: bool = e?isComposing
    match e.key, onEscape with
    | _ when composing -> ()
    | "Enter", _ ->
        e.preventDefault ()
        onEnter ()
    | "Escape", Some cancel ->
        e.preventDefault ()
        e.stopPropagation ()
        cancel ()
    | _ -> ()

let errorText (errors: string list) : string option =
    if errors.IsEmpty then None else Some (String.concat " " errors)

type RenameRow = {
    RowTestId: string
    /// Das Attribut mit der Id an der Zeile, Ziel des Fokus nach dem Umbenennen.
    DataId: string * string
    FieldId: string
    Label: string
    Input: string
    Errors: string list
    Saving: bool
    OnInput: string -> unit
    OnSave: unit -> unit
    OnCancel: unit -> unit
}

/// Eine Zeile beim Umbenennen: Feld mit dem Namen, direkt darunter ein Fehler, dann Speichern und Abbrechen. Während
/// des Speicherns nimmt das Feld keine Eingabe an (`ReadOnly`), der Fokus bleibt darin.
let renameRow (row: RenameRow) =
    let error = errorText row.Errors
    Html.li [
        prop.key (snd row.DataId)
        prop.custom ("data-testid", row.RowTestId)
        prop.custom row.DataId
        prop.className $"py-2 border-b {Tokens.Borders.subtle}"
        prop.children [
            // Am Handy steht das Feld allein in der Zeile, sein Fehler direkt darunter, „Speichern“ und „Abbrechen“ danach;
            // ab sm stehen die Knöpfe neben dem Feld.
            Html.div [
                prop.className "flex flex-wrap items-start gap-2"
                prop.children [
                    Html.div [
                        prop.className "w-full min-w-0 space-y-1.5 sm:w-auto sm:flex-1"
                        prop.children [
                            Input.text {
                                Input.textInputDefaults with
                                    Id = Some row.FieldId
                                    Value = row.Input
                                    OnChange = row.OnInput
                                    AriaLabel = Some (row.Label)
                                    State = (match error with Some e -> Input.Error e | None -> Input.Normal)
                                    AriaInvalid = error.IsSome
                                    DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId row.FieldId)
                                    ReadOnly = row.Saving
                                    AutoFocus = true
                                    EnterKeyHint = Some "done"
                                    ClassName = Some "w-full"
                                    OnKeyDown = Some (onKeys row.OnSave (Some row.OnCancel))
                            }
                            match error with
                            | Some text -> Html.div [ prop.id (Input.fieldErrorId row.FieldId); prop.children [ ErrorDisplay.inline' text ] ]
                            | None -> ()
                        ]
                    ]
                    Button.view {
                        Button.defaultProps with
                            Text = "Speichern"
                            Variant = Button.Outline
                            IsBusy = row.Saving
                            KeepsFocus = true
                            OnClick = row.OnSave
                    }
                    Button.ghost "Abbrechen" row.OnCancel
                ]
            ]
        ]
    ]

type NewNameForm = {
    FieldId: string
    Label: string
    FieldTestId: string option
    AddTestId: string option
    Value: string
    Errors: string list
    Adding: bool
    OnInput: string -> unit
    OnAdd: unit -> unit
}

/// Feld für einen neuen Namen mit „Hinzufügen“ daneben. Fehler stehen am Feld, die Eingabe bleibt.
let newNameForm (form: NewNameForm) =
    let error = errorText form.Errors
    Input.groupForSmallLabel
        form.FieldId
        form.Label
        error
        (Html.div [
            prop.className "flex items-center gap-2"
            prop.children [
                Html.div [
                    prop.className "flex-1 min-w-0"
                    prop.children [
                        Input.text {
                            Input.textInputDefaults with
                                Id = Some form.FieldId
                                Value = form.Value
                                OnChange = form.OnInput
                                Placeholder = "Name"
                                TestId = form.FieldTestId
                                State = (match error with Some e -> Input.Error e | None -> Input.Normal)
                                AriaInvalid = error.IsSome
                                DescribedBy = error |> Option.map (fun _ -> Input.fieldErrorId form.FieldId)
                                EnterKeyHint = Some "done"
                                ClassName = Some "w-full"
                                OnKeyDown = Some (onKeys form.OnAdd None)
                        }
                    ]
                ]
                Button.view {
                    Button.defaultProps with
                        Text = "Hinzufügen"
                        Variant = Button.Outline
                        IsBusy = form.Adding
                        KeepsFocus = true
                        OnClick = form.OnAdd
                        TestId = form.AddTestId
                }
            ]
        ])
