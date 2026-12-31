module Components.Fetch.View

open Feliz
open Client.DesignSystem
open Components.Fetch.Types

// Das Sheet „Abrufen“ (Prototyp Version 17, Sheet `import`): am Handy ein `BottomSheet`, ab 1024 px ein
// Dialog (`Modal`), jeweils über der aktuellen Seite (ADR 0043, `Viewport.isInspectorPanelViewport`).

let private title = "Abrufen"

/// Eine Bankzeile als Zeile des DS-Ergebnisses. „TAN nötig“ trägt den Knopf zur Karte Consors, dem einzigen Ort für die
/// Eingabe.
let private resultRow (dispatch: Msg -> unit) (line: BankLine) : Card.ResultRow =
    { Label = line.Name
      Value = line.Status
      Tone = resultRowTone line.Tone
      Note = line.Note
      Action = if line.Tone = BankLineTanNeeded then Some (tanEntryText, fun () -> dispatch TanEntryRequested) else None }

/// Der Fuß des Sheets aus `sheetFooter`. Neben der Hauptaktion steht der zweite Knopf ohne Füllung (`Button.Outline`,
/// §5), beide gleich breit; allein („Schließen“) nimmt er die volle Breite ein und bleibt `Secondary`.
let private footerButtons (footer: SheetFooter) (dispatch: Msg -> unit) =
    let secondaryText, secondaryMsg = footer.Secondary
    Html.div [
        prop.className (if footer.Primary.IsSome then "grid grid-cols-2 gap-3 w-full" else "grid grid-cols-1 w-full")
        prop.children [
            Button.view
                { Button.defaultProps with
                    Text = secondaryText
                    Variant = (if footer.Primary.IsSome then Button.Outline else Button.Secondary)
                    ClassName = Some "w-full"
                    OnClick = fun () -> dispatch secondaryMsg }
            match footer.Primary with
            | Some (text, msg) ->
                Button.view
                    { Button.defaultProps with
                        Text = text
                        Variant = Button.Primary
                        ClassName = Some "w-full"
                        OnClick = fun () -> dispatch msg }
            | None -> ()
        ]
    ]

/// Inhalt und Fuß des Sheets je Zustand (Fuß aus `sheetFooter`).
let private content (model: Model) (daysToFetch: int) (dispatch: Msg -> unit) : ReactElement list * ReactElement option =
    let screen = sheetScreen model
    let body =
        match screen with
        | TanScreen ->
            [ Html.div [
                  prop.custom ("data-testid", "fetch-tan")
                  prop.className "flex flex-col gap-4"
                  prop.children [
                      ErrorDisplay.noticeWithLead Components.BankConnectionBadge.tanLead Components.BankConnectionBadge.tanText
                      Html.p [
                          prop.className "text-sm text-text-secondary"
                          prop.text (tanExplanation daysToFetch)
                      ]
                  ]
              ] ]
        | RunningScreen ->
            [ Card.sheetMessageBusy "fetch-running" "Rufe ab…" "Umsätze werden geladen und mit Regeln kategorisiert." ]
        // Blau, ein Hinweis: der Abruf läuft auf dem Server weiter, zu tun ist nichts (banking-import-bf3v9, Farbe
        // banking-import-gjm4f).
        | StillRunningScreen ->
            [ Html.div [
                  prop.custom ("data-testid", "fetch-still-running")
                  prop.children [ ErrorDisplay.infoWithLead stillRunningLead stillRunningText ]
              ] ]
        | DoneScreen (counts, banks) ->
            [ Card.sheetResult
                  "fetch-done"
                  (counts.NewEntries > 0)
                  (resultTitle banks counts)
                  (resultSentence banks counts)
                  (bankLines banks |> List.map (resultRow dispatch)) ]
        | ErrorScreen message ->
            [ Html.div [
                  prop.custom ("data-testid", "fetch-error")
                  prop.children [ ErrorDisplay.card message None ]
              ] ]
    body, sheetFooter screen |> Option.map (fun footer -> footerButtons footer dispatch)

/// Am Handy immer gerendert, damit das Sheet ein- und ausfährt (§7.10); beim Ausfahren hält es den letzten
/// Inhalt. Der Dialog am PC fährt nicht aus, er erscheint nur offen. `subtitle` nennt die eingerichteten Banken
/// (`fetchSubtitle`).
let view (model: Model) (subtitle: string option) (daysToFetch: int) (dispatch: Msg -> unit) : ReactElement =
    let close () = dispatch Closed
    if Viewport.isInspectorPanelViewport () then
        if not model.IsOpen then
            Html.none
        else
            let body, footer = content model daysToFetch dispatch
            Modal.view
                { Modal.defaultProps with
                    IsOpen = true
                    OnClose = close
                    Size = Modal.Large
                    Title = Some title
                    Subtitle = subtitle }
                [ Modal.body body
                  match footer with
                  | Some f -> Modal.footer [ f ]
                  | None -> () ]
    else
        let body, footer = if model.IsOpen then content model daysToFetch dispatch else [], None
        BottomSheet.viewHeld
            { IsOpen = model.IsOpen
              OnClose = close
              Title = title
              Subtitle = subtitle
              Footer = footer |> Option.map List.singleton }
            body
