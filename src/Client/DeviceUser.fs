/// Welcher Nutzer dieses Gerät ist (infrastructure-hndrc, ADR 0121): die Id liegt in `localStorage`. Der Header der
/// Remoting-Proxys steht beim Bau fest, deshalb lädt die Seite nach jeder Wahl neu, auch in den anderen offenen Tabs.
module DeviceUser

open System
open Shared.Domain

/// Der Schlüssel im Gerätespeicher.
[<Literal>]
let storageKey = "bb-user"

/// Die gemerkte Id aus ihrem Text, `None` ohne oder mit unlesbarem Wert.
let parse (stored: string option) : UserId option =
    stored
    |> Option.bind (fun text ->
        match Guid.TryParse text with
        | true, id -> Some (UserId id)
        | false, _ -> None)

/// Der gemerkte Nutzer. Sperrt der Browser den Speicher, ist keiner gemerkt.
let read () : UserId option =
    try Browser.Dom.window.localStorage.getItem storageKey |> Option.ofObj |> parse
    with _ -> None

/// Merkt den Nutzer und lädt die Seite neu, damit jeder Schreibbefehl seine Id trägt. Wirft bei gesperrtem Speicher, die
/// Seite lädt dann nicht neu.
let rememberAndReload (UserId id) : unit =
    Browser.Dom.window.localStorage.setItem (storageKey, string id)
    Browser.Dom.window.location.reload ()

/// Lädt diesen Tab neu, wenn ein anderer Tab den Nutzer wechselt (`storage` kommt nur in den anderen Tabs an).
let reloadOnChangeElsewhere () : unit =
    Browser.Dom.window.addEventListener (
        "storage",
        fun e ->
            if (e :?> Browser.Types.StorageEvent).key = storageKey then Browser.Dom.window.location.reload ()
    )
