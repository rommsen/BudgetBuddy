---
id: design-system-k8s2m
title: "Kann-Sammlung design-system"
status: backlog
type: chore
context: design-system
created: 2026-11-07
completed:
depends_on: []
blocks: []
tags: [review, design, a11y, styleguide]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Kann-Sammlung des BC nach der Regel Backlog-Disziplin in CLAUDE.md. Funde ohne Geld-, Daten-, Sicherheits- oder Alltagsfehler kommen als Zeile hierher. Sie wird nie automatisch gebaut.

## What
Geschnitten und priorisiert wird im Refinement.

## Aus dem Review-Lauf nach design-system-bcdqy und infrastructure-nx14s (2026-11-07)
- Fokusring des Schalters „Geprüft“ (`src/Client/DesignSystem/Detail.fs`, `reviewedSwitch`): am Handy liegt er auf dem unsichtbaren 48-px-Quadrat statt auf der Schiene. Abhilfe: Klasse an der Schiene und `button:focus-visible > .switch-track`.
- Styleguide §4 und §7.14 „höchstens drei Schriftgrößen je Ansicht“: die Budget-Seite hat mit `FontSizes.compact`, `microPlus`, Titel und Text wohl mehr. Prüfen und, falls ja, als Zeile in Etappe 3 des Fahrplans.
- Untere Navigation bei 320 px: zwischen den sechs Einträgen hängt der Abstand an `justify-around`, die 8 px aus §7.15 misst der Sweep nicht. Erledigt sich mit „Navigation nur mit den drei Orten“ (Etappe 3).
- `grid-cols-[1fr_2fr]` im Tab Target (`TargetFormView.fs`) ist ein freier Wert; bei 320 px bleiben dem Betragsfeld rund 90 px. Am Bildschirm prüfen.
- `src/Client/DesignSystem/ErrorDisplay.fs:355` zeigt den sichtbaren Text „Dismiss“, englisch (Styleguide §8). Aufgefallen beim Review-Lauf, außerhalb seines Rahmens.
- Rohe 48-px-Klassen außerhalb von `TouchTargets` bestehen noch in `Button.fs:75`, `:76`, `:489`, `Input.fs:36` und `Components/Budget/TargetsView.fs:34` (`min-h-12 md:min-h-10`). Auf `TouchTargets.mobileMinHeight` umstellen (Review-Lauf nach jc1y1).

## Aus design-system-dak16 (2026-11-08, Palette 2)
- PC-Statusspalte im Kassenbuch: „zu prüfen“ plus ein zweites Kennzeichen stößt an den Betrag (Zeilen „Rückfrage und Prüfung“, „Markiert und zu prüfen“ im Sweep-Zustand `kassenbuch` bei 1440); der Sweep meldet es nicht. Schon vorher so eng.
- `Loading.neonPulse` und `Loading.progressBar` glühen noch; nach ADR 0087 Punkt 6 nur Hauptaktion und Rückmeldung.
- Styleguide §1 („Glow … positive Beträge, fokussierte Karten“, „Neon-Akzente“) auf ADR 0087 bringen.
- App-Icons (`src/Client/public/icon-master.svg`, `favicon.svg`, Raster unter `public/icons/`) tragen noch den alten Verlauf Teal→Grün→Orange.
- `Detail.amount` und `MultiSelect.amountClassName` haben keinen eigenen Test auf die neutrale Betragsfarbe (Verifier dak16).

## Aus dem Review-Lauf nach design-system-dak16 (2026-11-08)
- Settings „Nicht konfiguriert“: roter Punkt mit gelbem Text, zwei Rollen für einen Zustand (ADR 0087).
- Settings: Ist Comdirect nicht eingerichtet, steht dessen Formular offen, und „Zugangsdaten speichern“ ist primär, auch wenn eine andere Karte bearbeitet wird (zwei Hauptaktionen).
- `TextGlowTokenTests.fs` ist mit dem Modul `TextGlows` gelöscht (Bugbezug design-system-tg2wn); ein Rückdreh-Beleg nach Doktrin Punkt 8 fehlt, weil es den Code nicht mehr gibt.
- Review-Lauf 2026-11-10 (design-system-ak97z): `KeepsFocus` sitzt je `Segment`, an allen Nutzern hat aber die ganze Leiste denselben Wert; ein Parameter je Leiste (`Segmented.viewKeepingFocus`) ließe sich nicht halb setzen. Erst sinnvoll, wenn mehr Leisten mit `KeepsFocus` dazukommen.
- Review-Lauf 2026-11-10 (design-system-ak97z): Das Warten auf das Ende von `:active` am Knopf "Speichern" (`scripts/layout-states.mjs`, Zustand `kassenbuch-betrag-feldfehler`) gehört allgemein in `settle` (`scripts/layout-invariants.mjs`): vor jeder Messung warten, bis kein Element mehr `:active` ist (`active:scale-*` verkleinert die Trefferfläche kurz).
- Review-Lauf 2026-11-10 (design-system-ak97z): Die Fokus-Prüfungen im Layout-Sweep laufen unter dem Testnamen `[layout] Sweep: …`, sind der Aussage nach `[fokus]`.
- design-system-k6kfw (2026-11-11): Styleguide-Galerie und Export-Bundle laden ohne Backend einen Aufruf für die Konten der Seitenleiste, der still scheitert.
- design-system-k6kfw (2026-11-11): Die Budget-Liste wechselt neben Seitenleiste und Panel bei 1024 bis rund 1150 px auf Zeilen wie am Handy; eine Tabelle mit weniger Spalten könnte das ersetzen.
- design-system-k6kfw (2026-11-11): Eine DS-Knopfvariante „klein, 10 px Radius, 36 px hoch“ (Prototyp `.btn.sm`) für „Abrufen“ am PC; heute ist es `Button` `Secondary`/`Small` als Pille.
- Review-Lauf 2026-11-11 (design-system-k6kfw): Antworten der Übersicht (`AccountsLoaded`, `BalancesLoaded`, Monat) tragen keine Version; eine ältere Antwort kann eine neuere aus `syncNavAccounts` überschreiben. Risiko gering (dieselbe Quelle), eine Generation wie im Budget wäre billig.
- Review-Lauf 2026-11-11 (design-system-k6kfw): `Components/Overview` greift auf Geschwistermodule zu (`Components.Budget.Month`/`Types`, `Components.Ledger.Types`/`View`), gegen `.claude/rules/elmish-state.md`. Geteilte Helfer (`filterCount`, `buildAccountCards`, `formatEntryDate`, `categoryLabel`, `isWithoutCategory`) in ein gemeinsames Modul ziehen oder die Ausnahme in der Regel festhalten.
- Review-Lauf 2026-11-11 (design-system-k6kfw): Unterseiten im Budget (Kategorien, Historie, Targets prüfen) haben das neue „Zurück“, aber den Titel im alten Stil; Einstellungen, Regeln und Styleguide nutzen `PageHeader.top` mit Display-Schrift. Angleichen.
- banking-import-d0fey (2026-11-12): `ErrorDisplay.noticeWithLead` hat ein Warnsymbol, der TAN-Hinweis im Prototyp nicht. Eine Variante ohne Symbol, falls die Skizze genau gelten soll.
- Review-Lauf 2026-11-12: `/styleguide` zeigt `Card.sheetMessageBusy` und `BottomSheet.viewHeld` noch nicht als Beispiel.
- Review-Lauf 2026-11-12: Der Layout-Sweep erkennt keinen Text, der mit `white-space: nowrap` über einen Knopf hinausläuft (gemessen an `durchgehen-duplikat` bei 320 px mit dem alten `Button.Choice`: Text 155 px im 140 px breiten Knopf, keine Verletzung). Neue Invariante mit Gegenbeweis.
- Review-Lauf 2026-11-12: Die Namen in `Tokens.Radius` passen nicht zu `styles.css` (`Radius.md` = `rounded-lg` = 16 px, `Radius.lg` = `rounded-xl` = 24 px, die Kommentare sagen 8 und 12 px). Kommentare oder Zuordnung angleichen; die Karte des Durchgehens nutzt deshalb `rounded-[14px]` und `rounded-[12px]`.
- Review-Lauf 2026-11-12: `rounded-[5px]` an `kbd` (ReviewCard) und sechsmal `text-base md:text-sm` roh: als Tokens `Radius.kbd` und `FontSizes.value` (mittlere Stufe aus §7.14) benennen.
- Review-Lauf 2026-11-13 (categorization-n3sxw): Microcopy „Bitte ausfüllen: …“ an allen `Form.submitButton*` ist eine Höflichkeitsfloskel (§8); knapper „Fehlt: Muster, Kategorie“. Betrifft alle Formulare.
- Review-Lauf 2026-11-13 (categorization-n3sxw): Panelbreite steht mehrfach roh (`md:pr-[420px]`, `lg:pr-[444px]` in `Components/Rules/View.fs` und `Components/Ledger/View.fs` neben `Detail.panel`). Mit design-system-gcpws (30 % für alle Panels) eine gemeinsame Konstante in `Detail` oder `Tokens`.
- Review-Lauf 2026-11-13 (categorization-n3sxw): Neue Tokens `ListRoles.selectedFill`, `selectedEdge`, `selectedRow` (gewählte Zeile wie die Buchung). Die Buchungszeile in `src/Client/Components/Ledger/View.fs` (~506, 520, 523, 776, 880, 881) nutzt dieselben Klassen noch roh; auf die Tokens umstellen. `/styleguide` zeigt `ListRoles.selectedRow` und `Loading.cardListSkeleton` noch nicht.
- Aus design-system-taytp (aufgegangen in ledger-ea70s, 2026-11-13): ADR 0011 Decision 3 nennt positive Available-Beträge grün, `Money.fs:225` und Styleguide §2 färben sie neutral. Nachtrag zu ADR 0011 oder Code angleichen.
- Review-Lauf 2026-11-14 (ledger-ea70s): `/styleguide` Abschnitt 19 „Kategorienauswahl“ zeigt nach dem Wegfall von `BottomSheet.categoryPicker` dasselbe `CategoryPicker.sheet` wie Abschnitt 26; er bleibt nur wegen der Export-Karte `components-categorypicker`. Karte in Abschnitt 26 verlegen, 19 streichen.
- Review-Lauf 2026-11-14 (ledger-hg5m5): `Modal.CloseOnEscape` wird nirgends ausgewertet; jeder Aufrufer muss Esc selbst verdrahten (für das Regel-Formular im Durchgehen ist es jetzt über `reviewKeyRoute` gelöst). Entweder im `Modal` auswerten oder das Feld entfernen.
- Review-Lauf 2026-11-14 (ledger-ea70s): Für den `CategoryPicker` sichert nach dem Aufräumen in `AuswahlTests.fs` nur noch `PickerParts.row` (`CategoryPickerTests.fs` ~:316) ab; Gruppenkopf und „kein `Money.available`“ sind für ihn nicht mehr zugesichert.
- work-Lauf 2026-11-15 (design-system-gcpws): verbliebene seitenweise Tastentests in den Tasten-Sweep ziehen, etwa Esc mit Fokus-Rückkehr für Payee (`ledger-payee` 157) und Angepinnt (`kategorie-anpinnen` 81) als weitere `DIALOGS` in `scripts/key-invariants.mjs`. Die Kann-Zeile zu `Modal.CloseOnEscape` (Review 2026-11-14) ist jetzt Ticket design-system-m4e7q.
- Review-Lauf 2026-11-15 (design-system-gcpws): kurze Auswahl (`PickerParts.shortChoiceRow`, auch `Money.accountListRowWith` in „Neue Buchung“) meldet die gewählte Option mit `aria-current`; besser `role="radiogroup"` am Container und `role="radio"` mit `aria-checked` an den Zeilen, der Fokus-Selektor hängt dann an `aria-checked`.
- Review-Lauf 2026-11-15 (design-system-gcpws): `CategoryMultiSelect.fs:~98` rechnet die Zeilen-Indizes zweimal (als `rows` und über einen veränderlichen `counter` beim Rendern); einmal mit `List.indexed` vorberechnen und je Abschnitt filtern.
- Review-Lauf 2026-11-15 (design-system-gcpws): `ListKeysTests.fs:104` („Esc schließt erst das Panel …“) prüft nur, was die Aufzählung schon enthält; kann weg.
- Work-Lauf 2026-11-19 (ledger-zf6zg): `Money.accountListRow` und `accountListRowWith` haben außer `/styleguide` keinen Nutzer mehr, seit „Neue Buchung“ `Money.accountChoiceRow` nutzt; entfernen oder als Variante begründen.
- Review-Lauf 2026-11-19 (ledger-zf6zg): §5 „Detail“ nennt für `titleHead` und `formHead` „Titel 17 px halbfett“, der Code nimmt `FontSizes.lg` (16 px, ab md 18 px). Doku oder Token angleichen.
- Work-Lauf 2026-11-20 (design-system-x045q): der Layout-Sweep ist ein einzelner Test mit rund 300 Läufen und braucht jetzt eine eigene Höchstdauer (360 s in `scripts/layout-invariants.test.mjs`). In zwei Tests teilen (Handy, PC), damit er unter Last wieder unter die gemeinsame Höchstdauer passt.
- Work-Lauf 2026-11-20 (design-system-ytgnc): der Hinweistext `note` der Styleguide-Galerie (`text-text-muted/80`) hat 3,99:1 und steht deshalb als Ausnahme der Invariante 10 im Zustand `styleguide-rueckmeldung`.
- Work-Lauf 2026-11-20 (design-system-gkded): Ausnahme `kassenbuch-kategorie-toast` @ 1280, Invariante 5, `[data-testid="detail-history-toggle"]`: der PC-Toast steht 5 s über „Historie“ am Ende des Details (gleiche Lage wie vorher). Fällt weg, sobald ledger-p5y9s die Kategorie am Feld bestätigt; dann die Ausnahme streichen.
- Work-Lauf 2026-11-20 (design-system-gkded): `scripts/browser-usage.mjs` `FLOWS` nennt bei `verschiebung-erneut-senden` noch „über den Toast“.
- Work-Lauf 2026-11-20 (banking-import-ns4re): der Schließen-Knopf des PC-Dialogs heißt `aria-label="Close modal"` (englisch, `Modal.fs`); der Sweep-Zustand `abrufen-fertig-leiste` sucht ihn unter diesem Namen.
- Work-Lauf 2026-11-20 (mehrere Verifier): der Layout-Sweep flackert unter Last (Load 20 bis 50, parallele Worktrees) in wechselnden Zuständen (`regeln-panel` Invariante 5, `kassenbuch-viele-konten-auswahl` Invariante 10, `durchgehen-memo-lang` @ 320); einzeln wiederholt jeweils grün. Wartezeiten der Zustände unter Last prüfen.
- Review-Lauf 2026-11-20 (624bf480..): zwei Bausteine für die Bestätigung unter einem Feld: `Feedback.fieldNote`/`fieldNoteWith` (Detail) und `ReviewCard.fieldNote` (Karte, mit Betrag in Mono, flach über `-my-3`); auf einen Baustein mit optionalem Betrag und einer Regel für die Trefferfläche zusammenführen, §7.13 Platz 1 nennt das falsche Beispiel.
- Review-Lauf 2026-11-20: „Zustand der Seite mit Aktion“ gibt es zweimal: Regeln bauen „Regeln nicht neu geladen“ mit `Detail.notice` (ohne Laufzustand), Budget/Kategorien/Targets/Historie mit `Feedback.stateHint`; eine Form in §7.13 festlegen. Die Wörter weichen ab („nicht neu geladen“ gegen „nicht neu gelesen“ aus Skizze 32).
- Review-Lauf 2026-11-20: Live-Regionen von `sheetLine`, `fieldNoteWith`, `removedRow` und `ReviewCard.fieldNote` kommen mit ihrem Inhalt; viele Screenreader lesen den ersten Inhalt einer neu eingefügten Region nicht vor. Dauerhafte Hülle mit `aria-live` wie bei `bar`.
- Review-Lauf 2026-11-20: sieben eigene Konstanten für die Dauer des Leuchtens (700 bzw. 900 ms gegen 0,7 s Animation) und drei nachgebaute Schlaf-Cmds statt `Debounce.delayed`; Rules und Settings beenden das Leuchten über die Id statt über eine Zählung (zweimal kurz nacheinander endet das zweite zu früh). Eine Konstante `Feedback.flashMs`.
- Review-Lauf 2026-11-20: vier Formen für denselben Weg in den Meldungsplatz (`ShowToast`, `ShowToastWithAction`, `PostFeedback of FeedbackNote`, `ShowFeedback of tone*action*detail`); alle Seiten auf `FeedbackNote` umstellen, dann fallen `ToastType`, `FeedbackSlot.ofToast`, `splitWith`, `ToastSeparator` weg. Heute entstehen ungleiche Texte für denselben Fall („Lena gefragt, nicht in YNAB“ gegen „Lena gefragt. Flag nicht in YNAB“).
- Review-Lauf 2026-11-20: die Zeile „gelöscht“ hat zwei Hüllen (Regeln `p-2`, Kassenbuch `px-3 py-1.5`); eine Hülle im DS. Wiederholen heißt „Erneut“, „Erneut versuchen“ und (fachlich) „Erneut senden“; zwischen den ersten beiden entscheiden.
- Review-Lauf 2026-11-20: `.review-swipe-card` hat dauerhaft `will-change: transform` (Containing Block für fixed-Kinder); nur während der Geste setzen oder Kommentar „keine fixed-Kinder“.
- Review-Lauf 2026-11-20: `Settings.Types.ExternalMsg` hat nur noch `NoOp`; Rückgabewert und `match` in `src/Client/State.fs` entfernen (rund 70 Rückgabestellen in `Settings/State.fs`, Tests prüfen `external = NoOp`).
- Review-Lauf 2026-12-03 (banking-import-bf3v9): `ErrorDisplay.notice` und `noticeWithLead` tragen `role="alert"`, auch für gelbe Hinweise ohne Fehler („Der Abruf läuft noch.“, „Push-TAN bestätigen.“); dort `role="status"` mit `aria-live="polite"` wie bei `Card.sheetMessage`.
- Review-Lauf 2026-12-03 (banking-import-kqj13): `ErrorDisplay.hintWithLink` gibt dem Link 48 px Trefferfläche mit `-my-4`; steht der Link bei 412 px mitten im Satz, reicht die Fläche über die Nachbarzeilen. Link ans Satzende oder als eigene Zeile wie `Detail.externalLinkRow`.
- Review-Lauf 2026-12-05 (budgeting-baw01): Dem Layout-Sweep fehlt eine Invariante „Text ragt nicht über den Rand seines Bedienelements“. Invariante 4 meldet nur Text, den ein Vorfahr mit `overflow` abschneidet; `Button.tile` hat kein `overflow`. Bei 412 px füllt „-12.345,67“ die Kachel bis auf rund 2 px, ein sechsstelliges Minus liefe über die Kante, ohne dass der Sweep rot wird. Abhilfe an der Kachel wäre `truncate` mit `title`.
- Review-Lauf 2026-12-05 (design-system-r7kfe): `DateField` (`src/Client/DesignSystem/DateField.fs` um Zeile 161 bis 175) setzt bei ungültigem Datum `State = Input.Error` und damit `input-invalid-edge`, aber kein `AriaInvalid`. Fix wäre `AriaInvalid = props.Invalid`; dazu ein Sweep-Zustand mit ungültigem Datum, damit Invariante 14 es hält. `Textarea` und `AutoGrowTextarea` nutzen bei `State = Error` nur `border-error` ohne Fehlerklasse und ohne `aria-invalid`.
- work-Lauf 2026-12-05 (design-system-m4e7q): Kategorie-Picker im Dialog „Neue Buchung“ (Übersicht, PC): nach Esc steht der Fokus je nach Weg auf `body` (nach vorheriger Kontoliste) oder im Feld Kategorie (frisch geöffnet), dann braucht der Dialog ein Esc mehr.
- work-Lauf 2026-12-05 (design-system-m4e7q): `Input.fs` (um 1178 und 1583): die Auswahlfelder setzen bei Esc immer `preventDefault`, auch wenn ihre Liste zu ist. Steht der Fokus in so einem Feld in einem `Modal`, schließt Esc den Dialog nicht.
- work-Lauf 2026-12-05 (design-system-m4e7q): Der Rücksprung des Fokus nach dem Schließen per Knopf oder Hintergrund fehlt bei `Modal` weiterhin; steht als Frage auf der Prüfliste.
- Review-Lauf 2026-12-05 (design-system-m4e7q, review-design): `Modal` hat weder `role="dialog"` noch `aria-modal` oder `aria-labelledby` auf den Titel; die Rückfrage im BottomSheet hat das (`BottomSheet.fs` um 392).
- Review-Lauf 2026-12-05 (design-system-m4e7q, review-tests): Für „Esc schließt nur den obersten Dialog“ (größte Id in `openDialogs`) gibt es keinen Test, weil kein Aufrufer zwei `Modal` stapelt. Mit dem ersten Stapel einen Eintrag im Tasten-Sweep ergänzen.
- Review-Lauf 2026-12-05 (design-system-m4e7q, review-frontend): Styleguide Zeile 347 sagt „Ein offenes Modal bekommt die Tasten zuerst“. Im Code läuft der Handler des Modals als letzter und nimmt nur ein Esc, das niemand genommen hat. Vorschlag für den Satz: „Esc schließt das oberste Modal, sofern kein Baustein darin die Taste genommen hat“.
- Review-Lauf 2026-12-05 (design-system-m4e7q, review-tests): T9 hat zwei Gegenbeweise (zu viel geschlossen, zu wenig geschlossen), der Dateikopf von `scripts/key-invariants.test.mjs` sagt „je Invariante ein Gegenbeweis“. Zusammenlegen oder den Kopf anpassen.
- Review-Lauf 2026-12-05 (ledger-zqst5): In `src/Client/styles.css` steht bei `.filters`, `.date-header` und `.action-bar` `backdrop-filter` vor `-webkit-backdrop-filter`. In dieser Reihenfolge behält der Bau nur die Form mit Präfix, Chrome zeigt dann keine Unschärfe (bei den haftenden Leisten in diesem Lauf behoben, Invariante 15 misst es dort). `.date-header` nutzt nur das Lade-Skelett (`DesignSystem/Loading.fs`); `.filters` und `.action-bar` haben im Client keinen Aufrufer und können wohl weg.
- Work-Lauf 2026-12-06 (design-system-bh4kx, Worker): `Pause.pauseButtonState` und `TargetFormCore.formSaveButton`/`formRemoveButton` rechnen `not busy &&` noch selbst heraus. Seit dem Vorrang von `IsBusy` ist das überflüssig und könnte samt Tests vereinfacht werden.
- Work-Lauf 2026-12-06 (design-system-bh4kx, Worker): `Button.pillWhen` kennt keinen `title`.
- Review-Lauf 2026-12-06 (design-system-bh4kx, review-design): Eine gesperrte Split-Zeile dämpft auf drei Arten (Felder und Ziel `opacity-60 cursor-default`, Pille `opacity-50 cursor-not-allowed`, „×“ mit echtem `disabled`). `pillWhen`/`amountStepWhen` im gesperrten Zustand an ReadOnly angleichen, für „×“ `aria-disabled`.
- Review-Lauf 2026-12-06 (design-system-bh4kx, review-design): `Form.submitButton` und `submitButtonBusy` unterscheiden sich nur noch durch `isLocked`, zusammenlegen.
- Review-Lauf 2026-12-14 (design-system-y63wj, review-frontend): Der Schließen-Knopf in `Detail.backRow` baut den privaten `closeButton` fast nach (nur `md:h-9 md:w-9`, `rounded-lg`, `md:mr-0` anders). Gemeinsame Basis mit Größen-Parameter, damit Hover und Abstand nicht auseinanderlaufen.
- Review-Lauf 2026-12-14 (design-system-y63wj, review-design): `Money.availablePill` nutzt `rounded-[13px]`/`md:rounded-xl` und `md:py-[3px]` als Einzelwerte. Ein Token `Radius.pill` (13/12 px, Skizze) verhindert, dass der Wert in der Budget-Zeile ein zweites Mal entsteht.
- Review-Lauf 2026-12-14 (design-system-y63wj, review-design): `Stats.panelFigure` nimmt den Wert als rohes Element, das Styleguide-Demo übergibt einen Betrag ohne `Money`. Vor dem Einsatz in budgeting-me13q (Panel ohne Auswahl) klären, welcher `Money`-Baustein hineingehört (etwa eine schlanke Variante mit Ton aus `availableTone` ohne eigene Größe), und das Demo darauf umstellen.
- Review-Lauf 2026-12-14 (ledger-gssdy, review-design und review-tests): `Input.selectFieldWithAmount` entscheidet „Kontostand negativ Rot“ selbst (`if value < 0m then Colors.error`), getrennt von `Money`, und kein Test prüft das. Die Klasse vom Aufrufer aus einer `Money`-Funktion mitgeben (etwa `Money.balanceFigureClass`), dann steht die Regel an einer Stelle und ist unter .NET testbar; dazu `accountFieldBalance` (kein Stand beim Laden und nach Fehler) testen.
- Review-Lauf 2026-12-15 (budgeting-xq9zb, review-design): Die getönten Flächen von `Button.figureBlock` (`bg-success/13`, `border-success/45`), `dueEntry` (`bg-attention/14`, `border-attention/50`) und aktiv (`bg-accent/12`) stehen roh im Baustein. Wie bei `pill-success-fill` als Tokens anlegen und ihre Schriftpaare in `scripts/contrast-guard.test.mjs` aufnehmen (überschlagen 8:1 bis 9:1, kein akuter Fehler).
- Work-Lauf 2026-12-15 (design-system-hcexn, Worker): Der Fokusrand einer Karte (2 px Akzent mit Abstand, global) und der Rand der gewählten Karte (1 px Akzent) sehen sich ähnlich. Prüfen, ob eine gewählte Karte mit Fokus deutlich genug ist.
