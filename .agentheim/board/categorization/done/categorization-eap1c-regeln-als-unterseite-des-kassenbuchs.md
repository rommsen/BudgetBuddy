---
id: categorization-eap1c
title: "Regeln raus aus den Tabs des Kassenbuchs: eigene Unterseite mit „Zurück“, erreichbar über einen Knopf im Kopf, nicht bei Wertpapierkonten"
status: done
type: feature
context: categorization
created: 2026-12-24
completed:
depends_on: [design-system-001]
blocks: []
tags: [frontend, regeln, kassenbuch, navigation]
related_adrs: [0087]
related_research: []
prior_art: [categorization-n3sxw]
---

## Why
Roman, 2026-12-24: Beim Wechsel auf den Tab „Regeln“ springt alles. Kontozeile, Saldo und der Bankvergleich fehlen, die Tabs rutschen
nach oben, der Inhalt ist eine andere Ansicht. „Buchungen“ und „Positionen“ zeigen das gewählte Konto, die Regeln gelten für alle
Konten. Bei einem Depot ergeben sie keinen Sinn.

## What
Die Regeln werden eine Unterseite des Kassenbuchs nach dem Muster „Kategorien verwalten“ im Budget: ein Knopf im Kopf
(`Button.headTool`) führt hin, „Zurück“ im Kopf der Unterseite führt zurück. Die Route `#/ledger/rules` bleibt. Als Tabs bleiben
„Buchungen“ und „Positionen“ bei einem Wertpapierkonto. Bei allen anderen Konten bliebe ein einzelner Tab, dort entfällt die Leiste.

Liste, Panel, Sheet, Formular, Muster-Test, Löschen und Tasten der Regeln ändern sich nicht.

Vorlage ist der gebaute Budget-Kopf samt Unterseite „Kategorien“ (`Components/Budget/View.fs`, `CategoriesView.fs`), keine eigene Skizze.

## Acceptance criteria

### Kassenbuch
- [ ] In den Tabs gibt es kein „Regeln“ mehr. Bei einem Wertpapierkonto stehen „Buchungen“ und „Positionen“ (`ledger-tabs`), bei jedem
      anderen Konto und bei „Alle im Budget“ steht keine Tab-Leiste und an ihrer Stelle keine leere Lücke.
- [ ] Im Kopf steht `Button.headTool` mit `data-testid="ledger-rules-button"`, Symbol `Icons.rules`, Text und `aria-label` „Regeln“:
      ab 1280 px Symbol und Text, darunter nur das Symbol, am Handy 48 × 48 px. Er steht als erste Aktion, vor „Abrufen“.
- [ ] Bei einem gewählten Wertpapierkonto fehlt der Knopf, auf „Buchungen“ wie auf „Positionen“, auf jeder Breite. `headerActionsFor`
      legt das rein fest, ein .NET-Test deckt beide Fälle ab.
- [ ] Reihenfolge am PC: „Regeln“, „Abrufen“, „n durchgehen“ (nur bei n > 0), „+ Buchung“. Bei 320, 412, 768, 1024 und 1440 px
      läuft der Kopf nicht über, auch mit langem Kontonamen.

### Unterseite „Regeln“
- [ ] Der Kopf ist `PageHeader.top` mit „Zurück“ (`aria-label` „Zurück zum Kassenbuch“), Titel „Regeln“, Untertitel „N Regeln, M aktiv“
      und ab `md` „+ Neue Regel“ als Hauptknopf. Am Handy bleibt „+ Neue Regel“ unter der Liste. Keine Tabs, keine Kontozeile, kein „Abrufen“.
- [ ] Am PC endet der Kopf wie heute mit der Listenspalte links vom Panel (`Tokens.PanelWidths.headInset`).
- [ ] `#/ledger/rules` und der alte Pfad `#/rules` öffnen die Unterseite. Die Navigation markiert „Kassenbuch“.
- [ ] GIVEN Buchungen mit gewähltem Konto, Filter, Auswahl und gescrollter Liste WHEN Roman „Regeln“ und dann „Zurück“ wählt THEN stehen
      Konto, Filter, Auswahl und Scrollstand wie vorher. Browser-Zurück führt ebenso zu den Buchungen.
- [ ] Bei einem Direktaufruf von `#/ledger/rules` führt „Zurück“ ins Kassenbuch, und dieses lädt seine Buchungen.
- [ ] „‹ Steckbriefe“ und „‹ Budget“ führen nach dem Umweg über die Regeln weiter ans genannte Ziel (`FactsheetsLinkingTests`).

### Aufräumen und Belege
- [ ] Was nur dem Tab diente, ist entfernt: `RulesTab` und `RulesTabParts` im Kassenbuch, `ShowRules` und `TabActions` in ihrer Tab-Rolle,
      `PageHeader.SubtitleDesktopOnly`, wenn es keinen Nutzer mehr hat. Namen und Kommentare sprechen nicht mehr vom Tab „Regeln“.
- [ ] `scripts/regeln-tab.test.mjs` geht über den Knopf und „Zurück“ statt über Tabs, der Scroll-Test bleibt. Die Zustände in
      `scripts/layout-states.mjs` sind nachgezogen (`handyFilterStays` nutzt heute `ledger-tabs`), ohne neue Zustände über `MAX_LAYOUT_STATES`.
- [ ] `standards/frontend/styleguide.md` ist nachgezogen: §7.4 (Regeln als Unterseite), `PageHeader`, `Button.headTool` (zweiter
      Nutzer), Loading, Tabs-Beispiel; ebenso die Demo mit dem Tab „Regeln“ auf `/styleguide`.
- [ ] README-Deltas für categorization (Tab „Regeln“ wird Seite „Regeln“), ledger (Tab „Positionen“, übrige Nennungen) und factsheets
      (Umweg „Tab Regeln“).
- [ ] Der Kopf wirkt mit vier Aktionen am PC und zwei Symbolen am Handy ruhig. [human-eye]

## Notes
- Fundstellen: `Components/Ledger/View.fs` (`tabsBar`, `headerActionsFor`, `LedgerTabs`, `view`), `Components/Rules/View.fs`
  (`subtitle`, `headerActions`, `content`), `src/Client/View.fs` (`ledgerTabs`, Zweig `LedgerRules`), `src/Client/State.fs`
  (`urlChangedPageCmd`, `RulesTabLeft`), `src/Client/Types.fs` (`pageKey`, `backTarget`).
- Der Scrollstand wird heute beim Klick auf den Tab gemerkt (`BookingsScrollRemembered`), der Knopf muss dasselbe tun.
- Folge für die Ansicht: Zwischen Depot und anderem Konto wechselt die Höhe über der Liste um die Tab-Leiste.
- Verworfen: Regeln in die Einstellungen legen. Man braucht sie beim Durchsehen der Buchungen, und Budget löst denselben Fall über den Kopf.
- ADR 0087 Punkt 9 („Regeln sind ein Tab im Kassenbuch“) ist per Nachtrag 2026-12-24 geändert.

## Verifier note (iteration 1)
VERDICT: FAIL, nur Texte. Das Kriterium „Namen und Kommentare sprechen nicht mehr vom Tab „Regeln““ war an sechs Stellen in Client und
Tests nicht erfüllt (Kommentare, `LedgerTabs.Fetch`, Testname `inTab`), dazu ein kaputter Satz in `RulesCategoriesReloadTests.fs` und
„seine“ statt „ihre“ im ledger-Delta. ITERATION_HINT: likely-fixable. Der Conductor hat die Stellen im Worktree behoben.

## Outcome

Die Regeln sind eine Unterseite des Kassenbuchs nach dem Muster „Kategorien verwalten“. Gate: `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-eap1c.gate.log`, danach keine Datei geändert. Die Sweeps liefen nicht, sie stehen für den Endstand noch aus.

**Kassenbuch** (`src/Client/Components/Ledger/View.fs`): `Button.headTool` mit `ledger-rules-button` steht als erste Aktion im Kopf. `headerActionsFor` bekommt `offersRules`, den Wert rechnet `Components.Ledger.State.offersRules`. Die Tab-Leiste gibt es nur bei einem Wertpapierkonto. `LedgerTabs` heißt jetzt `LedgerHead`.

**Seite „Regeln“** (`Components.Rules.View.view`): `PageHeader.top` mit „Zurück“, Untertitel und „+ Neue Regel“ ab `md`. Das Ziel von „Zurück“ rechnet `backTarget`. Liste, Panel, Sheet und Formular sind unverändert.

**Entschieden, weil die Task es offen ließ**
- Ist ein einzelnes Konto gewählt und sind die Konten nicht geladen (auch nach einem Ladefehler), fehlt „Regeln“, sonst stünde der Knopf kurz an einem Depot. Bei einem gewöhnlichen Konto erscheint er dadurch erst mit den Konten; die übrigen Knöpfe verschieben sich nicht, er steht ganz links.
- `pageKey` zählt die Regeln weiter zur Kassenbuch-Seite. So überstehen die Meldung und die Zeile „gelöscht“ wie bisher den Weg zu den Regeln und zurück. Einen neuen Eintrittseffekt gibt es deshalb nicht.
- „Regeln“ ist mit 36 px niedriger als die Knöpfe daneben (42 px) und steht auf ihrer Mitte (`self-center`).
- Die Testdatei heißt weiter `scripts/regeln-tab.test.mjs`, weil die Task sie so nennt.

**Entfernt:** `RulesTab`, `RulesTabParts`, `LedgerTab`, `TabActions`, `ShowBookings` und `PageHeader.SubtitleDesktopOnly` samt Demo. Umbenannt: `RulesTabLeft` in `RulesLeft`, `FromRulesTab` in `FromRulesPage`, `forTab` in `forPage`, `data-testid` `rules-tab` in `rules-page`. Kein neuer Layout-Zustand.

**Tests:** Neu ist ein .NET-Test zu „Regeln“ im Kopf (Bankkonto, „Alle im Budget“, Depot auf beiden Tabs, Konten nicht geladen). Der Scroll-Test prüft jetzt „Zurück“ und Browser-Zurück. `RoutingTests` und `FactsheetsLinkingTests` laufen über `backTarget`. Zwei Tests zum Kopf auf dem früheren Tab sind entfallen. Der neue Test entstand zusammen mit dem Code, vorher rot habe ich ihn nicht gesehen. Gegenproben danach: `offersRules` ohne Ladeprüfung und `offersRules` immer wahr machen ihn rot, ohne gemerkten Scrollstand ist der Scroll-Test rot (vorher 700, nachher 0).

**Kopf gemessen** bei 320, 412, 768, 1024, 1280 und 1440 px, mit Konto, langem Kontonamen, Depot und Regeln: überall 0 px Überlauf. Mit dem langen Namen bricht die Zeile unter dem Titel bei 1024 px in zwei Zeilen um.

**Bilder** (erfundene Daten) in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-eap1c-shots/`: `kassenbuch-konto`, `kassenbuch-depot` und `regeln` je mit 412 und 1440 px, dazu `kassenbuch-langer-name` mit 412, 1024 und 1440 px.

**Für Romans Blick:** Am Handy ist das Symbol „Regeln“ 20 px groß, „Abrufen“ daneben 22 px (beide Flächen 48 × 48 px). Am PC endet das Panel der Regeln am Seitenanfang 48 px über dem unteren Rand, weil die Tabs darüber fehlen; Höhe und Aufbau sind dieselben wie auf der Seite Kategorien.

**README-Deltas**
- categorization: Block `README_DELTA`, dazu eine Handänderung in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-eap1c.hand-categorization.md`:
- ALT: („Rückgängig“ im Tab „Regeln“)
  NEU: („Rückgängig“ auf der Seite „Regeln“)
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-eap1c.delta-ledger.iter-1.json`
- factsheets: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-eap1c.delta-factsheets.iter-1.json`

Alle drei enden im Gate mit Exit 0, je mit `--task categorization-eap1c` und den Deltas der anderen BCs über `--also`. categorization braucht `--keep "Buchungen"`: das Wort steht in Zeile 5 und 25 allgemein und meint keinen Tab. „Ganz nachlesen“ in ledger: SplitSetzen, BuchungLöschen, PapierEinordnen, EntryMergedIntoOtherObservedInYnab, EntryDetailsChangeObservedInYnab und CashExpenseAdded passen, keiner nennt den Tab „Regeln“ oder den Kopf.

**Nachbesserung (Iteration 2, Conductor):** sechs Dateien, nur Kommentare und ein lokaler Testname, dazu „ihre“ statt „seine“ im ledger-Delta. 108 betroffene Tests grün. Verifier danach PASS.
