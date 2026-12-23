---
id: design-system-b4k7r
title: "Die Zurücktaste am Handy schließt das offene Sheet, statt die Seite zu verlassen"
status: done
type: bug
context: design-system
created: 2026-12-23
completed:
depends_on: [design-system-001-styleguide, infrastructure-wk8wp]
blocks: []
tags: [bottomsheet, modal, handy, navigation, client]
related_adrs: [0005]
related_research: []
prior_art: [design-system-m4e7q]
---

## Why
Roman geht am Handy Buchungen durch, öffnet bei PayPal die Details und drückt die Zurücktaste, um das Sheet zu schließen. BB verlässt stattdessen das Durchgehen und zeigt die Übersicht. Das passiert ihm auch an anderen Stellen. Styleguide §7.15 verlangt schon „die Zurück-Geste schließt das Sheet“, gebaut ist es nicht: Ein offenes Sheet ist nur Zustand im Model, die Zurücktaste geht im Verlauf einen Schritt zurück, und der ist die Seite davor.

## What
Unter 1024 px schließt die Zurücktaste (oder Zurück-Geste) die oberste offene Ebene und sonst nichts. Das gilt für jedes `BottomSheet` und jeden `Modal`, gelöst im Design-System und nicht je Seite.

- **Wirkung:** dieselbe wie der Schließen-Weg der Ebene (`OnClose`). Ersetzt eine Auswahl den Inhalt des Sheets (Kategorie, Payee, Betrag, Regel-Formular), führt Zurück erst ins Sheet zurück, der nächste Druck schließt es. Eine Rückfrage über dem Sheet (`AboveSheet`) und die Rückfrage im Sheet (`ConfirmBlock`) brechen zuerst ab.
- **Ohne offene Ebene** bleibt Zurück, wie es ist.
- **Ab 1024 px** ändert sich nichts, auch nicht an Esc.
- **Technik (Vorschlag):** `CloseWatcher`. Das ist die Browser-Schnittstelle für „Schließen“ und reagiert auf Androids Zurücktaste, ohne den Verlauf anzufassen. Einträge per `history.pushState` sind die schlechtere Wahl: Sie stören `UrlRouter` und `trailAfter`, und nach × bliebe ein Eintrag übrig. Fehlt `CloseWatcher` im Browser, bleibt es beim heutigen Verhalten, ohne Fehler.
- **Eine gemeinsame Liste der offenen Ebenen** mit genau einem Watcher für die oberste. Mehrere Watcher ohne Nutzeraktion dazwischen fasst der Browser zusammen, ein Druck schlösse dann mehrere Ebenen. Ein Watcher ist nach dem Schließen verbraucht: Bleibt danach eine Ebene offen, auch dieselbe (Inhalt gewechselt, `OnClose` hat eine Rückfrage geöffnet oder nichts getan), braucht es einen neuen. Schließt die Ebene anders (×, Abdunklung, Speichern, Seitenwechsel), wird er mit `destroy()` entfernt.

## Acceptance criteria
- [ ] GIVEN im Durchgehen sind bei 412 px die Details offen WHEN eine Schließen-Anforderung des Browsers kommt THEN ist das Sheet zu, dieselbe Karte steht da und die Route ist weiter `#/review`.
- [ ] Steht im Detail-Sheet die Kategorie-Auswahl, führt die erste Anforderung ins Detail zurück, die zweite schließt es.
- [ ] Liegt eine Rückfrage über dem Sheet, schließt die erste Anforderung nur sie, das Sheet bleibt.
- [ ] Zweimal nacheinander öffnen und mit Zurück schließen geht, ebenso nach einem Schließen per ×. Nach × bleibt kein Watcher übrig: Der nächste Druck geht im Verlauf zurück.
- [ ] Lehnt `OnClose` das Schließen ab (laufendes Speichern), bleibt das Sheet offen und der nächste Druck trifft wieder das Sheet.
- [ ] Ein Sheet, das ohne Tipp aufgeht (Sheet „Minus ausgleichen“ aus „Zu tun“, nach dem Laden), schließt mit Zurück ebenso.
- [ ] Ist im Kassenbuch das Detail über seine Route `#/ledger/entry/<id>` offen, führt ein Druck zurück zur Liste, kein zweiter ist nötig und kein weiterer Druck öffnet das Detail wieder.
- [ ] Ab 1024 px entsteht kein Watcher. Mit Esc an einer Tastatur schließt unter 1024 px genau eine Ebene, nicht zwei.
- [ ] Ohne `CloseWatcher` im Browser läuft alles wie heute, ohne Fehler in der Konsole.
- [ ] Der Worker geht alle Aufrufer von `BottomSheet` und `Modal` durch und nennt im OUTCOME jeden, bei dem Zurück und der sichtbare Schließen-Weg verschieden wirken.
- [ ] Ein Browser-Test mit Kennung nach Test-Doktrin, vor dem Fix rot. Wie er die Anforderung auslöst, steht im OUTCOME.
- [ ] Styleguide §7.1 und §7.15 und die README von design-system beschreiben das Verhalten.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.
- [ ] Auf Romans Handy schließt die Zurücktaste in der installierten BB-App das Sheet im Durchgehen und im Budget. [human-eye]

## Notes
- Fundstellen: `BottomSheetInternal` und `ConfirmBlock` in `DesignSystem/BottomSheet.fs`, `ModalInternal` mit der Liste `openDialogs` in `DesignSystem/Modal.fs`, `UrlRouter.fs`, `trailAfter` in `src/Client/State.fs`.
- `BottomSheet.view` ist immer im DOM, offen heißt `IsOpen`. `viewBelowLg` ist ab 1024 px ausgeblendet.
- Geprüft an der WICG-Erklärung und MDN zu CloseWatcher (2026-12-23): Androids Zurücktaste und Zurück-Geste lösen ihn aus, Esc ebenso. Offen: ob `preventDefault()` auf der Taste Esc den Watcher aufhält (HTML-Standard, Abschnitt „Close requests and close watchers“). Die Stufen aus §7.8 nehmen Esc heute per `preventDefault`.
- Unterstützung: Chrome für Android ja. Für Samsung Internet nennen die gefundenen Tabellen Version 28. In welchem Browser Roman BB installiert hat, ist nicht bekannt, das zeigt die Prüfung am Handy (Punkt in der Prüfliste).
- Die Zurücktaste lässt sich im Desktop-Chromium von Playwright nicht drücken. Esc bei 412 px löst denselben Watcher aus, sofern kein Handler die Taste vorher nimmt.
- `design-system-cz7w7` (Bausteine ohne Aufrufer) ändert dasselbe Verzeichnis: nicht in derselben Welle bauen.

## Verifier note (iteration 1)
FAIL: Im Kassenbuch schloss Esc unter 1024 px weder „Konto“ noch „Abrufen“ (Kriterium 8), weil die Seite jedes Esc nahm; OUTCOME und ADR behaupteten das Gegenteil, und kein Test mit echtem Esc lief dort. Vom Conductor behoben: Die Seite lässt Esc liegen, wenn ein solches Sheet offen ist (`sheetOwnsEscape`), Browser-Test vorher rot.

## Outcome

Unter 1024 px schließt die Zurücktaste die oberste offene Ebene, die Seite bleibt. `src/Client/DesignSystem/CloseRequests.fs`
führt die gemeinsame Liste der offenen Ebenen und hält genau einen `CloseWatcher`. `BottomSheet`, `Modal` und die
Rückfragen im Sheet melden sich selbst an. Die Liste `openDialogs` in `Modal.fs` ist darin aufgegangen, für Esc am PC gilt
dieselbe Regel wie vorher (der zuletzt geöffnete Dialog).

**Offen:** die Prüfung auf Romans Handy ([human-eye]) und der eine Sweep-Lauf am Endstand (laut CLAUDE.md nach dem Review).

**Probe vor dem Bau** (Chromium 141 von Playwright): Ein Watcher ist nach dem Schließen verbraucht, ein neuer im
`close`-Ereignis trifft den nächsten Druck, auch viermal ohne Nutzeraktion. `preventDefault` auf Esc hält ihn auf.
`destroy()` entfernt ihn. Zwei Watcher ohne Nutzeraktion schlossen hier einzeln, das Zusammenfassen aus der Task trat also
nicht auf. Der eine Watcher macht BB davon unabhängig.

**Browser-Test** `scripts/zuruecktaste.test.mjs`, 7 Tests mit `[tastatur]`. Auslöser: echtes Esc bei 412 px. Ein Skript hält die
Taste vor allen Handlern der Seite an, ohne `preventDefault`; so erreicht sie nur den nativen Watcher. Ohne lebenden Watcher
geht der Test im Verlauf zurück, wie die Taste. Androids Taste selbst ist damit nicht geprüft.
- Vor dem Fix liefen 6 Tests, 5 waren rot. Einer davon (Rückfrage über „Neue Buchung“ und Route) scheiterte an seiner
  Vorbereitung, der Test zu Rückfrage im Sheet und Filter kam erst später dazu. Beide sind rot, wenn der Watcher abgeschaltet
  ist, ebenso die vier anderen. Der siebte (ohne `CloseWatcher`) ist das intakt-Szenario und vorher wie nachher grün.
- Weitere Gegenproben, je rot: Rückfrage im Sheet nicht als Ebene; ohne `preventDefault` im Memo-Feld, im Kategorie-Picker und in
  den Betragsfeldern des Tabs Geld. Das `preventDefault` in `FilterPopover` hat keinen eigenen Test.
- `src/Tests/CloseRequestsTests.fs`, 4 Tests: alle Folgen der Länge 5 aus Öffnen, Schließen, Druck, Speichern und Breite gegen
  ein eigenes Orakel, nie zwei Watcher zugleich.

**Aufrufer von `BottomSheet` und `Modal`:** Zurück ruft dasselbe `OnClose` wie ×. Verschieden wirkt oder auffällt:
- Filter-Sheet im Kassenbuch (Kategorie, Zeitraum, Sortieren): × schließt alles, Zurück führt erst zu den Filtern.
- Sheet „Abrufen“ beim Warten auf die TAN: „Abbrechen“ bricht den Abruf ab. Zurück wirkt wie ×, das Sheet geht zu, der Abruf
  läuft weiter.
- „Targets anwenden“ hat kein ×. Zurück wirkt wie „Abbrechen“ oder „Schließen“, während des Anwendens tut es nichts.
- Kategorie-Sheet der Karte im Durchgehen und „Kategorie setzen“ der Auswahl: ihr `OnClose` schluckt 350 ms lang den nächsten
  Tipp (Schutz vor dem Geisterklick). Das gilt auch nach Zurück.
- „Bank trennen?“ in den Einstellungen steht auf der Karte, nicht in einem Sheet: Zurück verlässt die Seite wie bisher.
- Alle übrigen Aufrufer wirken gleich, auch die Demos im Styleguide.

**Selbst entschieden (für die Prüfliste):**
- Filter-Sheet: Zurück führt aus der Auswahl erst zu den Filtern (neuer Baustein `BottomSheet.viewWithBack`), weil die Task das für
  jede Auswahl im Sheet verlangt. × blieb, wie es war (ledger-npqcb).
- „Bank trennen?“ zählt nicht als Ebene.
- Esc unter 1024 px schließt in Browsern mit `CloseWatcher` jetzt auch Sheets, die Esc bisher nicht hörten (Konto, Sortieren, Abrufen).
- Memo-Feld, Kategorie-Picker, Filter-Popover und die Betragsfelder im Tab Geld rufen bei Esc jetzt `preventDefault`. Sonst
  hätte ein Esc zwei Ebenen geschlossen.
- Wird das Gerät gedreht, gilt die Schwelle von 1024 px sofort auch für ein schon offenes Sheet.

**Nachgebessert nach dem Verifier (Iteration 1, vom Conductor):** Im Kassenbuch nahm die Seite jedes Esc, „Konto“, „Sortieren“ am
Sortier-Chip und „Abrufen“ blieben unter 1024 px offen. Jetzt lässt sie die Taste dort liegen (`sheetOwnsEscape`), der Browser schließt
das Sheet. Der Fall mit echtem Esc in `scripts/zuruecktaste.test.mjs` war vor dem Fix rot, dazu ein Test in `LedgerKeyboardTests`. Die
beiden Menü-Handler in den Reports rufen bei Esc jetzt ebenfalls `preventDefault`.

**Route `#/ledger/entry/<id>`:** ein Druck führt zur Liste, der nächste öffnet das Detail nicht wieder. Der Eintrag wird ersetzt wie bei
×. Stand die Liste schon davor im Verlauf, liegt sie danach zweimal dort, und der nächste Druck zeigt noch einmal die Liste.

**Kann-Sammlung design-system:** Popover und aufgeklappte Auswahlfelder sind keine Ebenen; Zurück schließt das Sheet darunter
oder verlässt die Seite.

**Kann-Sammlung ledger:** Am PC schließt Esc im Kassenbuch den Dialog „Abrufen“ nicht, weil die Seite die Taste nimmt (im Browser
nachgestellt). Das war schon vorher so, die Task schließt Änderungen ab 1024 px aus.

**Doku:** Styleguide §7.1 Punkt 5, §7.8 Punkt 6, §7.15 und Inventar `BottomSheet`. README-Deltas, alle mit Exit 0 geprüft
(„ganz nachlesen“ ohne Einträge):
- design-system: Block `README_DELTA`.
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-b4k7r.delta-ledger.iter-1.json`
- factsheets, eine Handänderung (der Satz zur Zurück-Geste stimmte nicht mehr): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-b4k7r.hand-factsheets.md`, Aufruf mit
  dem leeren Delta `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-b4k7r.delta-factsheets.iter-1.json`:
- ALT: Browser-Zurück gehen immer einen Schritt im Verlauf.
  NEU: Browser-Zurück gehen einen Schritt im Verlauf; unter 1024 px schließt die Zurück-Geste zuerst ein offenes Sheet (design-system-b4k7r).
- budgeting: `MovesView.fs` geändert, die README bleibt richtig.

**Gate:** `VERIFY: PASS` in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-b4k7r.gate.log`, es galt vor der Nachbesserung, das volle Gate läuft am Endstand auf `main`. Es war das zweite volle Gate. Das erste war rot
(`DesignSystemStartupTests`: der React-Kontext warf unter .NET beim Laden des Moduls), behoben mit `lazy`; Protokoll in
`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-b4k7r.gate.rot-1.log`.
