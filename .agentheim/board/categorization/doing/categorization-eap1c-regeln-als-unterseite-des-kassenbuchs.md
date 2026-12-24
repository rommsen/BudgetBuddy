---
id: categorization-eap1c
title: "Regeln raus aus den Tabs des Kassenbuchs: eigene Unterseite mit „Zurück“, erreichbar über einen Knopf im Kopf, nicht bei Wertpapierkonten"
status: doing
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
