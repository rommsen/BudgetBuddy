/// Der heutige Kalendertag in Europe/Berlin (aus `Components.Overview.State` hierher gezogen in ledger-zfj78, damit
/// auch das Kassenbuch ihn nutzt, das vor der Übersicht kompiliert).
module Client.BerlinDate

#if FABLE_COMPILER
[<Fable.Core.Emit("new Date().toLocaleDateString('en-CA', { timeZone: 'Europe/Berlin' })")>]
let private berlinDateText () : string = Fable.Core.Util.jsNative
#endif

/// Der heutige Kalendertag in Europe/Berlin, unabhängig von der Zeitzone des Geräts. Unter .NET (Tests) die
/// Ortszeit, die Tests laufen mit `TZ=Europe/Berlin`.
let today () : System.DateTime =
#if FABLE_COMPILER
    match System.DateTime.TryParse(berlinDateText ()) with
    | true, day -> day.Date
    | _ -> System.DateTime.Today
#else
    System.DateTime.Today
#endif

/// Der Monat („YYYY-MM-01“), zu dem `day` gehört. Ohne Formatangabe wie `:D2`: die übersetzte Fable früher nicht
/// (`.claude/rules/fable-pitfalls.md`). Hierher gezogen aus `Components.Overview.Types` in ledger-rd7gb, damit auch das
/// Kassenbuch ihn nutzt.
let monthKey (day: System.DateTime) : string =
    (string day.Year).PadLeft(4, '0') + "-" + (string day.Month).PadLeft(2, '0') + "-01"
