---
id: design-system-cz7w7
title: "Bausteine und CSS-Klassen ohne Aufrufer aus dem Design-System entfernen"
status: done
type: refactor
context: design-system
created: 2026-12-23
completed:
depends_on: [infrastructure-pdp2v]
blocks: []
tags: [aufraeumen, design-system]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Der Styleguide zeigt Bausteine, die keine Seite benutzt. Wer dort nachschlägt, baut mit etwas, das nie im Alltag geprüft wurde.

## What
Entfernen samt Tests, Galerie und Styleguide-Zeilen:
- `ErrorDisplay.warning`, `Loading.pageOverlay`, `neonPulse`, `progressBar`, `progressBarWithLabel`, `Money.accountListRow` und `accountListRowWith`, `Input.ComboBox`, `PageHeader.iconButtonBusy`, der Ton `FeedbackRunning` samt seinen Zweigen in `Client/Types.fs`, `Client/View.fs` und `Ledger/View.fs` (kein Aufrufer setzt ihn).
- In `styles.css`: `.filters`, `.filter-btn`, `.action-bar*`, `.action-chip`, `.btn-cancel`.
- `Modal.CloseOnBackdropClick` wirkt nie (der zentrierende Behälter fängt den Klick ab): Feld, Klick und Satz in der Galerie weg.
- `Settings.Types.ExternalMsg` hat nur `NoOp`: Rückgabewert und `match` in `src/Client/State.fs` weg.
- `YnabCategory.Hidden` ist immer falsch und wird im Client nicht gelesen: weg (nicht verwechseln mit `Hidden` der Monatsdaten in `Shared/Budgeting.fs`, das der Server speichert und filtert, das bleibt), F#- und Playwright-Fixtures im selben Schritt.

## Acceptance criteria
- [ ] Je Eintrag eine Suche ohne Aufrufer außerhalb von Galerie, Test und eigener Datei. Mit Aufrufer bleibt er und steht im Outcome.
- [ ] Klassen, `@keyframes` und Tokens, die nur ein gelöschter Baustein nutzte, sind mit weg (`animate-neon-pulse`). Kommentare nennen keinen gelöschten Baustein mehr (`Report.fs` und `token-guard.mjs` tun es heute).
- [ ] Keine Seite sieht anders aus: Sweeps einmal am Endstand grün.
- [ ] Styleguide-Inventar und `/styleguide` stimmen mit dem Code überein.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Aus der Backlog-Triage vom selben Tag. Nach infrastructure-pdp2v, beide ändern `Segmented`, `ChipBar`, `styles.css` und die Galerie.

## Verifier note (iteration 1)
FAIL: `scripts/measure-ledger-sort.fsx` baute noch `YnabCategory` mit `Hidden`, das Gate übersetzt keine `.fsx`. Vom Conductor behoben, dazu drei ältere Fehler im selben Skript; es läuft wieder durch.

## Outcome

Alle Einträge der Task sind entfernt. Vor dem Löschen lief je Eintrag eine Suche über `src`, `scripts`, `standards`, `design` und `fints-sidecar`. Keiner hatte einen Aufrufer außerhalb von Galerie, Test und eigener Datei, keiner musste stehen bleiben.

**Bausteine.** Mit `Input.ComboBox` gingen seine Hilfen (`comboBox`, `comboBoxGrouped`, `sectionHeader`, `toComboBoxOptions`, `comboBoxDefaults`), mit `neonPulse` der Token `Animations.neonPulse`, die Klasse `animate-neon-pulse` und ihre `@keyframes`. Die Ausnahme für `style.fontSize` in `scripts/token-guard-exceptions.json` sinkt von 3 auf 2. `Money.balanceUnavailable` und `Loading.amountSkeleton` haben Aufrufer auf Seiten und stehen in der Galerie jetzt für sich.

**Klick neben den Dialog.** Im Browser vor und nach der Änderung geprüft (390, 412, 1280 px, je sechs Punkte neben und über der Karte): `Modal.simple` blieb beide Male offen, `Modal.confirmDangerWith` schloss beide Male. Die Aussage der Task stimmt. Die Galerie sagt jetzt, dass ein Klick daneben den Beispiel-Dialog nicht schließt. Styleguide §5 nennt `confirmDangerWith` als einzige Ausnahme.

**`FeedbackRunning`** ist samt Zweigen weg, `FeedbackSlot.autoDismisses` fragt nur noch nach dem PWA-Hinweis. Der Ton `Feedback.Tone.Running` im Design-System bleibt: `Budget/TargetsPause.fs` nutzt ihn für „Pause bei … wird aufgehoben …“. Styleguide §7.13 passt unverändert, nachgezogen ist der Satz zum Toast in §6.

**Einstellungen.** `Settings.State.update` liefert nur noch Modell und Befehl. Die Prüfungen „kein Toast“ in den Tests der Einstellungen sind damit entfallen, weil die Seite keine Meldung mehr an die Wurzel schicken kann.

**`YnabCategory.Hidden`** ist weg, F#- und Playwright-Fixtures (`layout-states.mjs`, `ledger-filter-bar.mjs`, `report-fixture.mjs`) sind mitgezogen, ebenso das Messskript `scripts/measure-ledger-sort.fsx` (Verifier, Iteration 1, vom Conductor). Es war schon vorher kaputt (Budget-Achse am Konto, Konto des Übertrags, Tabelle der Nutzer) und läuft jetzt wieder durch. `Hidden` der Monatsdaten in `Shared/Budgeting.fs` ist unberührt. Dass eine früher in YNAB ausgeblendete Kategorie im Picker und bei Bob wählbar ist, prüfen `CategoryPickerListTests` und `BotApiTests` weiter über `HiddenInYnab` der Kategorienliste.

**CSS.** Der Vergleich des gebauten CSS vor und nach der Änderung zeigt nur entfernte Regeln: die der Task und Tailwind-Klassen, die nur die gelöschten Bausteine nutzten. Kommentare in `Report.fs`, `Table.fs`, `Types.fs`, `styles.css`, `token-guard.mjs` und `token-guard.test.mjs` nennen keinen gelöschten Baustein mehr.

**Tests.** Keine neuen. Zwei umbenannt: `ErrorDisplay.notice` in `FarbrollenTests`, „Eine Meldung plant den Abgang des Toasts“ in `FeedbackSlotTests` (vorher zusammen mit „Läuft“). Dass der PWA-Hinweis keinen Abgang plant, prüfen `PwaTests` und `FeedbackSlotTests` wie bisher.

**Zu beachten beim Deploy.** Die Antwort von `getCategories` verliert ein Feld. Ein vorher geöffneter Client kann die Kategorien vermutlich bis zum Neuladen nicht lesen (gefolgert aus der Laufzeitfalle in CLAUDE.md, nicht ausprobiert).

**Prüfungen**
- Gate: `VERIFY: PASS` (dotnet 7406, node 589), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-cz7w7.gate.log`, danach nur das Messskript geändert. Das volle Gate läuft am Endstand auf `main`.
- Offen für den Endstand: Die Sweeps liefen nach Vorgabe nicht. Das Kriterium „Sweeps einmal am Endstand grün“ steht noch aus.
- Bilder von `/styleguide`, je `-412.png` und `-1280.png`: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/cz7w7-geld`, `cz7w7-laden`, `cz7w7-fehler`, `cz7w7-kopf`, `cz7w7-dialog-nach-klick-daneben`. Andere Seiten habe ich nicht fotografiert.

**README-Deltas.** Es gibt nur Handänderungen. Der Block `README_DELTA` ist leer, für die Prüfung dient `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-cz7w7.delta-leer.json` als `--delta`. Alle drei liefen mit `--also` für die beiden anderen durch `check:readme-delta`, je Exit 0, ohne `--keep`, „Ganz nachlesen“ ohne Einträge:
- design-system: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-cz7w7.hand-design-system.md`
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-cz7w7.hand-ledger.md`
- budgeting: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-cz7w7.hand-budgeting.md`

Die READMEs von categorization, banking-import und factsheets nennen nichts Entferntes.

**Kann-Sammlung**
- design-system: Ohne Aufrufer in Seiten und Galerie sind auch `Loading.ring`, `dots`, `cardLoading`, `buttonSpinner`, `progressIndeterminate`, `withShimmerNeon`, `withShake`, `successMessage` sowie `Modal.alert`, `loading`, `fullScreen`, `custom`, `footerWithLeft`. `PageHeader.calm` steht nur in der Galerie.
- design-system: In `styles.css` nutzt keine F#-Datei `.progress-track`, `.progress-segment` und ihre Farben, `.tx-actions`, `.tx-payee-edit`, `.top-action-bar*`.
