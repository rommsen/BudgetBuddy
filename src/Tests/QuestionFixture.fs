/// Rückfragen in den Tests (ledger-p2hd0): die Nutzer dieses Geräts und offene Fragen als Sicht. Das Gerät gehört Roman.
[<AutoOpen>]
module QuestionFixture

open System
open Shared.Domain
open Server.Users
open Types

let lenaUser : User = { Id = lenaUserId; Name = "Lena" }
let maxUser : User = { Id = UserId (Guid.Parse "7d0f6a3e-0000-4000-8000-0000000000aa"); Name = "Max" }
let romanUser : User = { Id = romanUserId; Name = "Roman" }

/// Die Nutzer, die BB in den Befehls-Tests kennt.
let knownUsers : UserNames = userNames [ romanUser; lenaUser; maxUser ]

/// Zwei Nutzer: Roman am Gerät, Lena als einzige andere.
let withLena : QuestionUsers = { Me = Some romanUserId; Others = [ lenaUser ]; Load = UsersReady }

/// Drei Nutzer: Roman am Gerät, Lena und Max.
let withLenaAndMax : QuestionUsers = { Me = Some romanUserId; Others = [ lenaUser; maxUser ]; Load = UsersReady }

/// Eine offene Frage von `by` an `asked`. Die Id leitet sich aus der Buchung und dem Gefragten ab.
let questionBetween (by: User) (asked: User) (entryId: Guid) : OpenQuestionView =
    let bytes = entryId.ToByteArray()
    let (UserId askedId) = asked.Id
    bytes.[0] <- bytes.[0] ^^^ askedId.ToByteArray().[0]
    { QuestionId = Guid bytes
      AskedUserId = asked.Id
      AskedUserName = asked.Name
      AskedByUserId = by.Id
      AskedByUserName = by.Name
      AskedAt = DateTime(2026, 12, 20, 19, 14, 0, DateTimeKind.Utc) }

/// Roman fragt Lena.
let toLena (entryId: Guid) : OpenQuestionView = questionBetween romanUser lenaUser entryId

/// Lena fragt Roman, das Gerät ist gefragt.
let toMe (entryId: Guid) : OpenQuestionView = questionBetween lenaUser romanUser entryId

/// Die Antwort, wenn die Frage einer Buchung von `before` auf `after` wechselt.
let questionOutcome (entryId: Guid) (before: OpenQuestionView option) (after: OpenQuestionView option) : QuestionOutcome =
    let idOf = Option.map (fun (q: OpenQuestionView) -> q.QuestionId)
    { Question = after
      Undo = Some { EntryId = entryId; ExpectedQuestionId = idOf after; PreviousQuestionId = idOf before } }

/// Roman hat Lena gefragt, vorher stand keine Frage da.
let lenaAsked (entryId: Guid) : QuestionOutcome = questionOutcome entryId None (Some (toLena entryId))

/// Der Weg zurück nach `lenaAsked`.
let undoLenaAsked (entryId: Guid) : QuestionUndo = (lenaAsked entryId).Undo.Value

/// Dieselbe Änderung als Eintrag einer Stapel-Antwort.
let batchChange (outcome: QuestionOutcome) : QuestionBatchChange = { Question = outcome.Question; Undo = outcome.Undo.Value }

/// Die Zähler je Gefragtem, wie eine Seite sie meldet.
let countsOf (counts: (UserId * int) list) : Map<Guid, int> =
    counts |> List.map (fun (UserId id, count) -> id, count) |> Map.ofList

/// Eine zu prüfende Buchung mit Kategorie, ohne Frage; `n` unterscheidet Id, Tag und Payee.
let questionEntry (n: int) : LedgerEntryView =
    { UserName = None
      Id = Guid.Parse $"0195f820-0000-7000-8000-{n:D12}"
      AccountId = Guid.Parse "0195e800-0000-7000-8000-0000000000aa"
      Date = DateTime(2026, 12, n)
      Amount = { Amount = -10m; Currency = "EUR" }
      Payee = Some $"Payee {n}"
      Memo = None
      CategoryName = Some "Lebensmittel"
      CategoryId = Some (Guid.Parse "0195d800-0000-7000-8000-0000000000f1")
      CategoryGroupName = Some "Alltag"
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = ImportedFromComdirect
      Removal = None
      NeedsReview = true
      Flag = NoFlag
      OpenQuestion = None
      IsTransfer = false
      TransferAccountId = None
      AmountLockReason = None
      SplitLockReason = None
      ExternalLinks = []
      PossibleDuplicate = None
      CategoryFromOrderId = false
      ReplacedCounterpartDate = None }
