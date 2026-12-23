/// „Wer bist du?“ und der Inhalt der Karte „Nutzer“ in den Einstellungen (infrastructure-hndrc, Skizzen
/// `design/skizzen/infrastructure-hndrc/`). Logik steht rein in `Components.Settings.Users`.
module Components.Settings.UsersView

open Feliz
open Types
open Client.DesignSystem
open Components.Settings.Users

/// Die ganze Seite, solange BB nicht weiß, wer das Gerät benutzt: ohne Navigation, die Wahl gilt mit dem Tipp.
let whoPage (model: Model) (users: Shared.Domain.User list) (dispatch: Msg -> unit) =
    Html.main [
        prop.className "flex min-h-screen items-center justify-center p-4"
        prop.children [
            Card.still "who-page" "flex w-full max-w-md flex-col gap-4" [
                Html.div [
                    prop.className "flex flex-col gap-1"
                    prop.children [
                        Html.h1 [
                            prop.custom ("data-testid", "who-title")
                            prop.className $"{Tokens.Fonts.display} {Tokens.FontSizes.placeTitle} {Tokens.FontWeights.semibold} {Tokens.Colors.textPrimary}"
                            prop.text "Wer bist du?"
                        ]
                        Html.p [
                            prop.custom ("data-testid", "who-intro")
                            prop.className $"{Tokens.FontSizes.sm} {Tokens.Colors.textSecondary}"
                            prop.text "BB merkt sich das auf diesem Gerät. Was du hier buchst und änderst, trägt deinen Namen."
                        ]
                    ]
                ]
                Html.div [
                    prop.className "flex flex-col gap-2"
                    prop.children [
                        for user in users do
                            Button.choiceRow (userKey user) "who-user" user.Name (fun () -> dispatch (ChooseDeviceUser user.Id))
                    ]
                ]
                if model.DeviceNotRemembered then ErrorDisplay.inline' deviceNotRememberedText
                Html.p [
                    prop.custom ("data-testid", "who-hint")
                    prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                    prop.text "Ändern und weitere Nutzer anlegen: Einstellungen, „Nutzer“."
                ]
            ]
        ]
    ]

let private deviceFieldId = "settings-device-user"

/// „Auf diesem Gerät bist du“: eine Wahl gilt sofort, die Seite lädt neu.
let private deviceField (model: Model) (users: Shared.Domain.User list) (dispatch: Msg -> unit) =
    Input.groupForWithHelp
        deviceFieldId
        "Auf diesem Gerät bist du"
        "Was du hier buchst und änderst, trägt diesen Namen."
        None
        (Input.select {
            Input.selectDefaults with
                Id = Some deviceFieldId
                TestId = Some deviceFieldId
                Value = deviceUser model |> Option.map userKey |> Option.defaultValue ""
                Options = users |> List.map (fun user -> { Value = userKey user; Label = user.Name; Disabled = false })
                ClassName = Some "w-full"
                OnChange =
                    fun value ->
                        users
                        |> List.tryFind (fun user -> userKey user = value)
                        |> Option.iter (fun user -> dispatch (ChooseDeviceUser user.Id))
        })

/// Eine Zeile im Lesemodus: Name, am Nutzer dieses Geräts „dieses Gerät“, Umbenennen.
let private readRow (model: Model) (user: Shared.Domain.User) (dispatch: Msg -> unit) =
    Html.li [
        prop.key (userKey user)
        prop.custom ("data-testid", "settings-user-row")
        prop.custom ("data-user", userKey user)
        prop.className $"flex items-center gap-2 min-h-14 border-b {Tokens.Borders.subtle}"
        prop.children [
            Html.span [
                prop.className $"flex-1 min-w-0 truncate {Tokens.FontSizes.body} {Tokens.Colors.textPrimary}"
                prop.title user.Name
                prop.text user.Name
            ]
            if model.Device = Some user.Id then
                Html.span [
                    prop.custom ("data-testid", "settings-user-here")
                    prop.className $"whitespace-nowrap {Tokens.FontSizes.xs} {Tokens.Colors.accent}"
                    prop.text "dieses Gerät"
                ]
            Button.rowIconAction
                "settings-user-rename"
                (renameLabel user.Name)
                Button.RowIconIdle
                (Icons.edit Icons.Row Icons.Inherit)
                (fun () -> dispatch (StartRename user.Id))
        ]
    ]

let private renameRow (rename: Rename) (user: Shared.Domain.User) (dispatch: Msg -> unit) =
    NameFields.renameRow
        { RowTestId = "settings-user-rename-row"
          DataId = "data-user", userKey user
          FieldId = $"settings-user-rename-{userKey user}"
          Label = renameLabel user.Name
          Input = rename.Input
          Errors = rename.Errors
          Saving = rename.Saving
          OnInput = RenameInputTyped >> dispatch
          OnSave = fun () -> dispatch SaveRename
          OnCancel = fun () -> dispatch CancelRename }

let private usersList (model: Model) (users: Shared.Domain.User list) (dispatch: Msg -> unit) =
    Html.ul [
        prop.ariaLabel "Nutzer"
        prop.className "pt-3"
        prop.children [
            for user in users do
                match model.Rename with
                | Some rename when rename.UserId = user.Id -> renameRow rename user dispatch
                | _ -> readRow model user dispatch
        ]
    ]

let private newUserForm (model: Model) (dispatch: Msg -> unit) =
    NameFields.newNameForm
        { FieldId = newUserFieldId
          Label = "Neuer Nutzer"
          FieldTestId = Some newUserFieldId
          AddTestId = Some "settings-user-add"
          Value = model.NewName
          Errors = model.AddErrors
          Adding = model.Adding.IsSome
          OnInput = NewNameTyped >> dispatch
          OnAdd = fun () -> dispatch Add }

/// Der Inhalt der Karte „Nutzer“ unter ihrem Kopf.
let body (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "p-4 space-y-1.5"
        prop.custom ("data-testid", "settings-users")
        prop.children [
            match model.Users with
            | NotAsked
            | Loading -> Loading.cardSkeleton ()
            | Failure reason ->
                ErrorDisplay.cardCompact $"Nutzer konnten nicht geladen werden: {reason}" (Some (fun () -> dispatch Load))
            | Success users ->
                deviceField model users dispatch
                if model.DeviceNotRemembered then ErrorDisplay.inline' deviceNotRememberedText
                usersList model users dispatch
                // Der Platz steht immer da (leere Live-Region), wie in der Karte „Personen“.
                ErrorDisplay.attentionNoteSlotXs hintSlotId (hintText model)
                Html.div [ prop.className "pt-2.5"; prop.children [ newUserForm model dispatch ] ]
                Html.p [
                    prop.custom ("data-testid", "settings-users-note")
                    prop.className $"pt-1 {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"
                    prop.text "Alle sehen und dürfen dasselbe. Es gibt kein Passwort."
                ]
        ]
    ]
