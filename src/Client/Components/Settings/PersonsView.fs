/// Der Inhalt der Karte „Personen“ in den Einstellungen (factsheets-pqk6h, Skizze „Personen in den Einstellungen“).
/// Logik (Zahl, Sperre, Texte) steht rein in `Components.Settings.Persons`, die View ruft sie nur auf.
module Components.Settings.PersonsView

open Feliz
open Types
open Client.DesignSystem
open Components.Settings.Persons

let introText = "Für „läuft auf“ im Steckbrief. Hat mit der Anmeldung nichts zu tun."

let private renameFieldId (row: PersonRow) = $"settings-person-rename-{row.Person.Id}"

/// Eine Zeile im Lesemodus: Name, Zahl der Steckbriefe, Umbenennen und Löschen.
let private readRow (model: Model) (row: PersonRow) (dispatch: Msg -> unit) =
    let name = row.Person.Name
    let removeState =
        if model.Removing = Some row.Person.Id then Button.RowIconBusy
        elif removeBlocked row then
            Button.RowIconBlocked (if hintedPerson model = Some row.Person.Id then Some hintSlotId else None)
        elif model.Removing.IsSome then Button.RowIconLocked
        else Button.RowIconIdle
    Html.li [
        prop.key (string row.Person.Id)
        prop.custom ("data-testid", "settings-person-row")
        prop.custom ("data-person", string row.Person.Id)
        prop.className $"flex items-center gap-2 min-h-14 border-b {Tokens.Borders.subtle}"
        prop.children [
            Html.span [ prop.className $"flex-1 min-w-0 truncate {Tokens.FontSizes.body} {Tokens.Colors.textPrimary}"; prop.title name; prop.text name ]
            match factsheetCountText row.Factsheets with
            | Some text -> Html.span [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textSecondary} whitespace-nowrap"; prop.text text ]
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

/// Die Zeile beim Umbenennen (`NameFields.renameRow`).
let private renameRow (rename: Rename) (row: PersonRow) (dispatch: Msg -> unit) =
    NameFields.renameRow
        { RowTestId = "settings-person-rename-row"
          DataId = "data-person", string row.Person.Id
          FieldId = renameFieldId row
          Label = renameLabel row.Person.Name
          Input = rename.Input
          Errors = rename.Errors
          Saving = rename.Saving
          OnInput = RenameInputTyped >> dispatch
          OnSave = fun () -> dispatch SaveRename
          OnCancel = fun () -> dispatch CancelRename }

let private rowsView (model: Model) (rows: PersonRow list) (dispatch: Msg -> unit) =
    if rows.IsEmpty then
        // Leerer Zustand (§7.12): ein gedämpfter Satz, die Aktion ist das Feld „Neue Person“ darunter.
        Html.p [
            prop.custom ("data-testid", "settings-persons-empty")
            prop.className $"pt-1.5 {Tokens.ListRoles.muted}"
            prop.text emptyText
        ]
    else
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

/// Feld „Neue Person“ mit „Hinzufügen“ daneben (`NameFields.newNameForm`).
let private newPersonForm (model: Model) (dispatch: Msg -> unit) =
    NameFields.newNameForm
        { FieldId = newPersonFieldId
          Label = "Neue Person"
          FieldTestId = None
          AddTestId = None
          Value = model.NewName
          Errors = model.AddErrors
          Adding = model.Adding.IsSome
          OnInput = NewNameTyped >> dispatch
          OnAdd = fun () -> dispatch Add }

/// Der Inhalt der Karte „Personen“ unter ihrem Kopf.
let body (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "p-4 space-y-1.5"
        prop.custom ("data-testid", "settings-persons")
        prop.children [
            Html.p [ prop.className $"{Tokens.FontSizes.xs} leading-normal {Tokens.Colors.textSecondary}"; prop.text introText ]
            match model.Rows with
            | NotAsked
            | Loading -> Loading.cardSkeleton ()
            | Failure reason ->
                ErrorDisplay.cardCompact $"Personen konnten nicht geladen werden: {reason}" (Some (fun () -> dispatch Load))
            | Success rows -> rowsView model rows dispatch
            // Der Platz des gelben Hinweises steht immer da (leere Live-Region), damit auch der Screenreader den Grund hört.
            ErrorDisplay.attentionNoteSlotXs
                hintSlotId
                (match hintView model with
                 | Some (HintAttention text) -> Some text
                 | _ -> None)
            match hintView model with
            | Some (HintFailed text) -> ErrorDisplay.inline' text
            | _ -> ()
            Html.div [ prop.className "pt-2.5"; prop.children [ newPersonForm model dispatch ] ]
        ]
    ]
