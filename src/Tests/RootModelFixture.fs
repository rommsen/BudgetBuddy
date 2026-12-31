/// Ein frisches Root-Modell auf einer Seite für Tests des Root-`update` (Übersicht, Bankvergleich). Eine Stelle statt
/// je einer Kopie pro Testdatei, damit ein neues Feld in `State.Model` nur hier nachgezogen wird.
module RootModelFixture

open Types

/// Ein Fenster ohne Kopf: Buddys Gesicht liest nichts.
let noFacePorts : BudgetFace.Ports =
    { HeadShown = (fun () -> false)
      LoadMonth = (fun _ -> async { return Error "nicht gefragt" })
      Show = ignore }

let rootModel (page: Page) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    { CurrentPage = page
      Feedback = None
      Pwa = Pwa.initialState
      Settings = settingsModel
      Fetch = Components.Fetch.Types.init
      Rules = rulesModel
      Ledger = ledgerModel
      Budget = Components.Budget.Types.init ()
      Overview = Components.Overview.Types.init
      Reports = Components.Reports.Types.initAt (System.DateTime(2026, 12, 1))
      Wealth = Components.Reports.WealthTypes.initAt (System.DateTime(2026, 12, 1))
      Trend = Components.Reports.TrendTypes.initAt (System.DateTime(2026, 12, 1))
      Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
      SettingsReturn = Overview; Linking = State.noLinking; BudgetFace = BudgetFace.init }
