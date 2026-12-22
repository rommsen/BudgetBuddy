/// Der Urheber in den Tests: Roman, sofern der Fall keinen anderen Nutzer braucht.
[<AutoOpen>]
module DecisionFixture

open System
open Server.Users

/// Roman entscheidet zum Zeitpunkt `at`.
let romanAt (at: DateTime) : Decision = { At = at; User = romanUserId }

/// Lena entscheidet zum Zeitpunkt `at`.
let lenaAt (at: DateTime) : Decision = { At = at; User = lenaUserId }

/// Der Actor eines Ereignisses, das Roman in BB entschieden hat.
let romanInBb = Ledger.Events.UserInBb romanUserId
