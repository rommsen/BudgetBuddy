# design-system

## Purpose
Stellt die **visuelle Sprache und das Komponenten-Inventar** bereit, mit dem alle
fachlichen BCs ihre UI bauen. Der Code existiert bereits vollständig unter
`src/Client/DesignSystem/` (20 Komponenten + Token-Layer); dieser BC kodifiziert ihn
*retroaktiv* zu einem reviewbaren **Styleguide** und hält ihn als Gate für künftige
UI-Arbeit konsistent.

## Classification
**supporting / frontend-infrastructure** — kein fachlicher Differenzierer für sich, aber
dient direkt dem Vision-Ziel "Roman fühlt den Workflow als angenehmer als YNAB-Web" (formuliert in der Zeit mit YNAB, bis ADR 0119):
das neon-on-dark-Look-and-Feel und die mobile-festen Muster sind Teil dieses Gefühls.
First-class BC für Frontend-Infrastruktur (analog `infrastructure` für Backend/Runtime);
**nicht** ein konkurrierender UI-Infra-BC daneben.

## Actors
- **Roman** — reviewt den Styleguide (das Gate), baut UI gegen ihn.
- **Alle fachlichen BCs** (banking-import, categorization, ledger, budgeting, factsheets; bis zur Stilllegung mit ynab-sync-h9s8f auch ynab-sync) — Konsumenten:
  ihre View-Schichten verwenden die DS-Komponenten und -Tokens.

## Ubiquitous language
- **Styleguide** — das reviewbare Dokument (`standards/frontend/styleguide.md`), das die
  visuelle Sprache, Farbsemantik, das Komponenten-Inventar, Muster, Motion und Voice
  festhält. Die **Single Source of Truth** für UI-Entscheidungen. *Das Gate* (s.u.).
- **Token** — benannte Tailwind-Klasse in `Tokens.fs` (Farben, Glow-Shadows,
  Spacing, Fonts, Presets). UI referenziert Tokens statt hartkodierter Klassen.
- **Visuelle Sprache: neon-on-dark** — dunkler Grund, Farbrollen der Palette 2 (ADR 0087) statt einzelner Neon-Farben, Glow nur an Hauptaktion und Rückmeldung, Mono-Font für Zahlen/Daten.
- **Farbsemantik (ADR 0087)** — eine Farbe, eine Bedeutung, auf jeder Seite, ohne Seitenausnahmen. Theme-Tokens in `styles.css`: `accent` `#28d6df` (Hauptaktion und Auswahl/Navigation, Text darauf `on-accent` = `bg-app`), `attention` `#cdb27a` (braucht dich, kein Fehler, immer mit Wort), `error` `#fd4f75` (Fehler und Minus), `success` `#5be479` (gelungen), `info` `#7ab8ff` (Hinweis), `border-strong` `#6a6c86` (Rand eines Bedienelements und Fokusring). Orange, Pink, Lila und `calm-violet` gibt es nicht mehr. In `Tokens.fs`: `Colors.accent/attention/error/success/info`, `Colors.onAccent`, `Backgrounds.accent`, `Borders.strong`, `Glows.accent/success`.
- **DS-Komponente** — eine der 23 Feliz-Komponenten unter `src/Client/DesignSystem/`
  (Button, Card, Badge, Input, Modal, Toast, Stats, Money, Table, Loading, ErrorDisplay,
  Icons, Navigation, PageHeader, Primitives, Tokens, Form, BottomSheet, Swipe, Viewport,
  ChipBar, FilterPopover, CategoryMultiSelect).
  Inline-Feliz für etwas, das eine DS-Komponente abdeckt, gilt als **Drift**.
- **Muster (Pattern)**: projektweite Interaktions-Konvention oberhalb einzelner
  Komponenten: **visual-viewport-Sheet + Click-Commit** (ADR 0005, mobile-keyboard-fest),
  **Konto-/Picker-Auswahl** (ADR 0004), Spring-Easing/Skeleton (Mobile-Polish),
  **Toast-Platzierung + sanfter Zwei-Phasen-Abgang** (ADR 0007, seit ADR 0098 nur ab 1024 px: höchstens ein Toast
  unten rechts, *exiting*-markieren → nach Exit-Animation ausblenden; unter 1024 px die Meldungsleiste, §7.13).
  Dazu die Muster aus ADR 0087 in Styleguide §7.4 bis §7.15 (design-system-bcdqy), je mit Regel,
  Wann, Wann nicht und Quelle: **drei Orte** (Übersicht, Kassenbuch, Budget; Navigation nur Orte),
  **Auswahl** (Umschalter nur für höchstens vier feste Optionen, Angelegtes als Auswahlfeld,
  gesetzte Filter als Chips), **Liste mit Panel** (ab 1024 px, siehe **Panel neben der Liste**, Dialog nur für
  kurze Frage oder Auswahl), **Mehrfachauswahl** mit Zusammenfassung im Panel, **Tastatur** (eine Regel für alle
  Listen mit Panel, siehe **Tastenregel**), **Auswahl-Dialog** (Fokus in der Suche am PC, kurze Auswahl ohne Suche
  mit Fokus auf der gewählten Option, siehe **Kurze Auswahl**), **Bewegung** am Öffnen, eine Form der **Historie**, **leerer Zustand**,
  **Rückmeldung** ohne Verdecken, **Seitenaufbau** (eine Hauptaktion, feste Höhe vor variabler) und
  die **Layout-Regeln** für Handy und PC aus der Recherche `seitenlayout-liste-detail-2026-11-07`.
- **Drift** — Abweichung des realen View-Codes vom Styleguide: hartkodierte Farben statt
  Tokens, inline-Feliz statt DS-Komponente, abweichende Muster.
- **Eager ausgewertete Top-Level-Werte** — ein parameterloses `let` auf Modulebene, das sofort eine Feliz-Komponente rendert statt eine Funktion zu sein, gilt als **Drift**: unter `dotnet test` (echtes .NET, kein Fable/Feliz-Laufzeitkontext) lässt sich ein `(string, obj)`-Tupel nicht auf `Feliz.IReactProperty`/`Feliz.ISvgAttribute` casten, und der erste Feldzugriff löst .NETs Modul-Startup-Code aus, der ALLE Top-Level-Werte initialisiert. Betrifft auch Werte in verschachtelten Modulen (`module Spacer =`, `module Divider =`), die ein an Spalte 0 verankerter Grep nicht findet. Für alle 23 DS-Komponenten unter `src/Client/DesignSystem/` mechanisch durchgesetzt, nicht nur dokumentiert: `src/Tests/DesignSystemStartupTests.fs` erzwingt per Reflection jeden `<StartupCode$Client>.$Client.DesignSystem.*`-Typinitialisierer plus den einen Sonderfall `<StartupCode$Client>.$ErrorDisplay` (ErrorDisplay.fs nutzt ein inneres `module ErrorDisplay =` statt `module Client.DesignSystem.ErrorDisplay` und trägt deshalb nicht den sonst üblichen Namenspräfix) und scheitert mit dem betroffenen Modulnamen, sobald ein neuer eager Wert dazukommt (design-system-bq4tz).
- **Tailwind-Klassen-Wächter**: `scripts/tailwind-class-guard.mjs`, mechanisiert als Teil von `dotnet test` (`TailwindClassGuardTests.fs`) und `npm run guard:classes`/`npm run test:scripts`. Prüft jeden `prop.className`-Klassen-Token unter `src/Client/**/*.fs` gegen den echten Tailwind-4-Compiler (`@tailwindcss/node`) und gegen jeden in `styles.css` selbst definierten Selektor. Ein Token, das keins von beidem ist, muss mit Begründung in `scripts/tailwind-class-guard-exceptions.json` stehen oder lässt den Lauf scheitern, mechanisierte Durchsetzung des in ADR 0031 gefundenen Musters.
- **Token-Wächter**: `scripts/token-guard.mjs`, mechanisiert als `npm run guard:tokens` und Teil von `npm run test:scripts` (`scripts/token-guard.test.mjs`). Prüft jede `.fs` unter `src/Client/` auf fünf verbotene Muster: Hex-Arbitrary-Werte, rgb/rgba/hsl-Arbitrary-Werte, Standard-Tailwind-Paletten, inline `style.color`/`backgroundColor`/`borderColor`/`fontSize` und `text-[Npx]`/`text-[Nrem]`. Außerhalb von `src/Client/DesignSystem/` gilt null Toleranz; innerhalb stehen die gezählten Treffer mit Datei, Muster, Anzahl und Grund in `scripts/token-guard-exceptions.json`, ein Eintrag ohne passenden Treffer (oder mit abweichender Anzahl) lässt den Lauf scheitern. Konvention: Feature-Code nutzt keine Farb- oder Schriftwerte außerhalb der Tokens.
- **Ruhige Listen (ADR 0049)**: Bausteine für Listen mit wiederkehrenden Zeilen: `Tokens.ListRoles` (Typografie-Rollen, `statusEdge` als 3px-Kante in Gelb (`attention`, ADR 0087) per inset-Schatten, Zeilenhöhe 44px, Spaltenkopf 42px), `Money.listAmount`/`listAmountClass` (Mono 500, neutral, auch ein Eingang, ADR 0087), `Money.accountBalanceClass` (neutral, nur negativ Red), `Table.roleCell`/`amountCell`/`calmHeaderCell`/`calmRow` mit `Table.CellRole`, `RowProps.StatusEdge`, `Primitives.Container.full`, `PageHeader.calm`. Jede Rolle ist als reine Klassenfunktion testbar. Ausrichtung in `Table.cell`/`headerCell` läuft über `cellAlignClass`/`headerAlignClass` mit wörtlichen Klassen.
- **Auswahl-Bausteine (PickerParts)** — gemeinsame Bausteine der Kategorie-Auswahlen: Picker-Zeile (Name in `ListRoles.primary`, einzeilig gekürzt, Betrag rechts in fester Breite), Gruppenkopf, kompaktes Suchfeld (`Input.Small`: 16px Handy, 14px PC), Footer mit kompaktem Übernehmen ohne Glow (Zahl nur bei Auswahl). `CategoryMultiSelect` (Popover, Mehrfach) und `BottomSheet.categoryPicker` (Sheet, Einfach) nutzen beide dieselben Bausteine, das Verhalten bleibt getrennt. `Money.available` ist dort neutral (positiv text-primary, 0 text-muted, nur negativ Rot). `Input.searchableSelect` gliedert Optionen der Form "Gruppe: Name" nach Gruppen.
- **Kategorie-Picker (Einfachauswahl)**: `CategoryPicker` (`DesignSystem/CategoryPicker.fs`): ein Inhalt (Suche, Zeile Ohne Kategorie, Abschnitt Vorgeschlagen zum Payee mit höchstens drei Einträgen, Gruppen mit Available rechts, optionale Stand-Zeile; den Abschnitt „Versteckt (n)“ gibt es seit ynab-sync-h9s8f nicht mehr), zwei Hüllen (`popover` am PC, `sheet` am Handy; in einem schon offenen Sheet ersetzt `sheetContent` dessen Inhalt, §7.15, ledger-ea70s). Klick übernimmt sofort, `OnSelect` meldet `PickerChoice`: `ChoseCategory` mit `YnabCategoryId option` (`None` = Ohne Kategorie) oder `ChoseAccount` (nur im Ziel-Picker), `categoryChoice` packt die Kategorie-Wahl für Aufrufer ohne Konten aus; Pfeile, Enter und Esc (Esc schließt nur den Picker). Die Listenregeln liegen in reinen Funktionen (`layoutForPicker`, `suggestedCategories`, `keyAction`). Mit `Accounts` wird daraus der Ziel-Picker (siehe dort).
- **CategoryChangeCard**: rein darstellende Karte Budget nach dem Wechsel (`CategoryPicker.CategoryChangeCard.view`): je Zeile Label, alter Wert durchgestrichen, Pfeil, neuer Wert, fertig formatierte Texte vom Aufrufer; eine leere Liste rendert nichts.
- **Datumsfeld (DateField)**: DS-Baustein `DesignSystem/DateField.fs`: deutsches Textfeld "TT.MM.JJJJ" in `Input.Small`-Maßen mit Kalender-Knopf (verstecktes natives `<input type="date">` über `showPicker()`, Rückfall `focus()`/`click()`). Reine Funktionen `parseGermanDate`, `formatGermanDate`, `isoToGerman`, `germanToIso`, `classifyDateText` (ohne Kultur, ohne `DateTime.Parse`); Ausgang `DateEntry = EmptyDate | ValidDate | InvalidDate`. Ungültige Eingabe zeigt den Hinweis "Datum als TT.MM.JJJJ"; `PickerParts.applyButtonWhen` sperrt dann Übernehmen. Die Schrift trägt `text-base! md:text-sm!`, weil `.input-field` in `styles.css` sonst 14px am Handy erzwingt.
- **Ziel-Picker (Split-Zeile)**: der `CategoryPicker` mit `Accounts`, das eine Ziel-Feld einer Split-Zeile im Kassenbuch (design-system-bym4m, ADR 0006). Unter den Kategorien steht der Abschnitt Übertrag auf Konto mit Zeilen "→ Name"; die Suche läuft über Kategorien und Konten, das Präfix "Konto:" zeigt nur Konten. Die Wahl meldet `PickerChoice` (`ChoseCategory` oder `ChoseAccount`). Die Konten kommen seit ledger-pjqs6 als `PickerAccount` (Id und Name), `ChoseAccount` meldet die Id; seit ledger-fb961 ist sie bei jedem Aufrufer (Kassenbuch-Detail, „Neue Buchung“, Split-Editor) die Kassenbuch-Konto-Id (`LedgerAccountId`, ebenso `CurrentAccount`). Konten stehen nie unter Vorgeschlagen oder Zuletzt verwendet. Ohne `Accounts` bleibt es der reine Kategorie-Picker; `OfferWithout = false` blendet Ohne Kategorie aus (Steckbriefe, Regeln, Verschiebungen im Budget).
- **Kennzeichen der Rückfrage (ADR 0087 Punkt 8, ADR 0122)** (ledger-p2hd0): `Badge.questionMark text`: Flag-Symbol (`Icons.flag` mit `Icons.Question`) und neutraler Text („an Lena“, „an dich“), ohne farbiges Badge. Die Farbe ist das feste Token `--color-question`, keine Einstellung. Sie steht nur im Symbol und im Block der offenen Frage (`Detail.question`: Rand und Tönung), nie als Schrift; `guard:tokens` meldet sie anderswo (Muster `frage-farbe`). Vor einem Eintrag zu Fragen in „Zu tun“ und oben auf der Karte „Fragen an dich“ (`ReviewCard.askedBy`) steht dasselbe Symbol in 16 px (ledger-g6jy5). Beim Durchgehen steht es gefüllt im Kasten `ReviewCard.questionNote` („Lena ist gefragt …“, „Lena fragt dich“), bei einer Frage an den Nutzer des Geräts mit dem Link „Erledigt“ (`Feedback.stateAct`, ledger-xh9mz). `Detail.question` trägt den Knopf „Erledigt“ nur, wenn der Aufrufer ihn übergibt, gefüllt oder als `Outline` (`primary`, im Panel neben der Karte im Durchgehen `Outline`, ledger-nhaa2). Dazu im Detail `Detail.questionAsked` (eine Zeile „Du hast Lena gefragt“) und `Detail.AskMenu`, die Auswahl „Fragen“ ab drei Nutzern, geöffnet von `Detail.rowActionWith` oder einem Knopf mit `Button.MenuOpen` (Durchgehen beim Prüfen, Auswahl-Leiste, Zusammenfassung; Pfeil, `aria-haspopup`, `aria-expanded`): sie rückt beim Öffnen ganz ins Bild, der erste Eintrag nimmt den Fokus, ↑ und ↓ wandern, Esc schließt und gibt den Fokus zurück.
- **Kontrast-Wächter** — `scripts/contrast-guard.test.mjs` (Teil von `npm run test:scripts`) liest die Farbwerte aus `src/Client/styles.css` und prüft nach WCAG 2: Text- und Rollenfarben mindestens 4,5:1 gegen `bg-card`, `bg-elevated`, `bg-hover`; `border-strong` und die Farbe der Rückfrage mindestens 3:1; `on-accent` auf dem Akzent und auf `success` mindestens 4,5:1; die Pillen-Flächen tragen je nur eine Schriftfarbe, `success-soft` auf `pill-success-fill` und `error` auf `pill-error-fill`, je mindestens 4,5:1 (`text-muted` fiele auf der grünen Fläche darunter, deshalb kein Präfix `surface-`). Für die Zeile einer Auswahlliste liest er die Klassen `inPopover` und `markedInPopover` aus `src/Client/DesignSystem/Tokens.fs` und prüft mit den dort umgesetzten Farben: Fläche mindestens 1,2:1 gegen `bg-elevated`, jeder Text 4,5:1, Rand des Kästchens 3:1 (design-system-wvcej).
- **Entfallene Farben im Token-Wächter** — das Muster `entfallene-farbe` in `scripts/token-guard.mjs` meldet `neon-pink/orange/purple`, `neonPink/Orange/Purple`, `calm-violet` (auch zusammengeschrieben) und `Stats.Pink` überall unter `src/Client/`, auch im DesignSystem und ohne Eintrag in der Ausnahmeliste. Es ersetzt `budget-ohne-pink` und die Farbregel des Layout-Sweeps (Regression zu Fix 264909b).
- **Ort und Navigation (design-system-k6kfw)** — BB hat drei Orte: Übersicht (`/`), Kassenbuch und Budget; Quick Add steht als vierter Eintrag, bis `ledger-ea70s` es ablöst. `Types.placeOf` ordnet jede Seite ihrem Ort zu (Buchungsdetail und Regeln unter Kassenbuch; Budget-Historie, Targets prüfen und Kategorien unter Budget); Einstellungen und Styleguide hängen an keinem Ort, sie liegen hinter dem Zahnrad. `Navigation.fs` zeigt die Orte am Handy als Leiste unten, von 768 bis 1023 px als Rail ohne Konten und ab 1024 px als Seitenleiste mit Marke, Konten und Einstellungen; in Leiste und Rail trägt die Übersicht statt eines Symbols **Buddys Gesicht** (design-system-jynde); oben steht keine Leiste mehr (`--nav-height` ist 0). Jede Unterseite hat im Kopf „Zurück“ (`PageHeader.backButton`, Prototyp `.back`), aus den Einstellungen zur zuvor offenen Seite (`Types.settingsReturn`). „Abrufen“ in der Übersicht öffnet das Sheet „Abrufen“ (banking-import-d0fey), eine Seite `/sync` gibt es nicht mehr.
- **Gehaltenes Sheet** (Review-Lauf 2026-11-12): `BottomSheet.viewHeld` ist wie `view` immer gerendert, fährt über `IsOpen` ein und aus und hält beim Ausfahren seinen letzten Inhalt samt Fuß, zu nicht bedienbar (`inert`, `aria-hidden`); genutzt vom Sheet „Angepinnt“ und vom Sheet „Abrufen“, der Inspektor läuft über denselben Mechanismus. `Card.sheetMessage` trägt `role status`, `Card.sheetMessageBusy` zeigt dazu einen Spinner. Suchfelder in Auswahl-Listen tragen das Combobox-Muster über `Input.TextInputProps.Combobox` (`ComboboxAria`).
- **Panel neben der Liste** (design-system-gcpws, §7.6) — ab 1024 px steht rechts neben jeder Liste mit Detail dieselbe Hülle `Detail.panelWith`: sie beginnt unter dem Seitenkopf und haftet dort (`.list-panel`, `--list-panel-top`), mit Rand links und dem Seitenrand rechts, ohne Karte (im Report „Ausgabenentwicklung“ auf `surface-app` statt der Kartenfläche, `Detail.panelWithAppSurface`, budgeting-s0shb), wie im Kassenbuch seit ledger-cnaz3 (Abweichung (c) vom Prototyp, der das Panel von oben bis an den Fensterrand zieht; Roman, G12). `data-list-panel` markiert sie für Tests. Die Breite ist 30 % des Fensters, 380 bis 520 px (`clamp` wie Prototyp Version 17), aus einer reinen Funktion `Tokens.PanelWidths.panelWidthFor`: `Viewport.start` schreibt sie als CSS-Variable `--panel-w`, die Klassen in `Tokens.PanelWidths` (`panel`, `fixedRight`, `columnInset`, `columnInsetWide`, `columnInsetPlain`, `headInset`, `panelContent`) lesen sie, die Spaltenwahl im Kassenbuch (`panelColumnPadding`) rechnet mit derselben Funktion. Feste Breiten gibt es nicht mehr; der Wächter `scripts/panel-width-guard.test.mjs` meldet jede Klasse `w-[NNNpx]`, `pr-[NNNpx]` oder `md:`/`lg:pr-[NNNpx]` mit 300 bis 600 px in `src/Client/`, Ausnahmen stehen mit Grund in `EXCEPTIONS`. Wann es steht: Kassenbuch (Buchungen, Regeln) und Budget immer, Targets prüfen nach „Anpassen …“, Kategorien mit offenem Formular; das Detail im Durchgehen nur in derselben Breite. Rückfälle bei wenig Breite: Kompaktliste (Kassenbuch), zweizeilige Zeilen (Regeln, Container unter 560 px), Zeilen wie am Handy (Budget, unter 40rem Liste, bei 16 px Grundschrift also die Tabelle erst ab rund 1340 px Fenster; Abweichung (a) vom Prototyp, Roman, G11), gestapelte Zeilen (Targets prüfen, unter 840 px).
- **Tastenregel** (design-system-gcpws, §7.8) — eine reine Funktion `ListKeys.actionFor` für alle Listen mit Panel: aus `Traits` (Mehrfachauswahl, Tabs, Suche, Tippen in die Suche) und `Situation` (Taste, Fokus Suche/Feld/sonst, Alt/Strg/Cmd, Umschalt, schon genommen, offene Ebene, gewählte Zeile, Panel offen, Mehrfachauswahl) wird `FirstRow`, `LastRow`, `StepRow`, `StepTab`, `ExtendSelection`, `ClosePanel`, `ClearSelection`, `FocusSearch`, `TypeIntoSearch` oder `Leave`. Esc folgt `ListKeys.escapeStep`: erst das Panel, die Auswahl bleibt, dann die Auswahl (ADR 0096 Punkt 2), auch aus einem Feld, das Esc nicht selbst nimmt. Die Seiten bilden ihre eigenen Tasten davor ab (Kassenbuch J/K, G, L, Enter, Leertaste; das Kassenbuch tippt nicht in die Suche, „/“ springt hinein; Budget und Regeln tippen hinein) und hängen über `PageKeys.OnDocument` oder einen eigenen Handler am Dokument. Kategorien: ↑↓ öffnen die nächste Kategorie im Panel, bei offener Auswahl der Gruppe schließt Esc nur diese (`CloseGroupChoice`); Targets prüfen belegt nur Esc; Budget und „Neue Buchung“ im Kassenbuch schließen mit Esc. Geprüft als Aufzählung gegen ein Orakel aus §7.8 (`src/Tests/ListKeysTests.fs`) und im Browser vom **Tasten-Sweep**.
- **Tasten-Sweep** (design-system-gcpws) — `scripts/key-invariants.test.mjs` mit `scripts/key-invariants.mjs`: jede Liste mit Panel (Kassenbuch, Regeln, Budget, Kategorien, Targets prüfen) bei 1024 und 1440 px über die Zustände aus `layout-states.mjs`, Invarianten T1 bis T8 (erste/letzte und nächste Zeile, ein Druck ein Schritt, Pfeile aus der Suche und nicht im Feld, Tippen in die Suche, oberste Ebene zuerst samt Fokus zurück auf den Auslöser, Esc-Reihenfolge, Zeile im Bild, unter 1024 px keine Seitentasten), dazu ein `[fokus]`-Test für die Auswahl-Dialoge (P1 Fokus in der Suche, bei einer kurzen Auswahl auf der gewählten Option, P2 ↓ markiert per `aria-activedescendant`, P3 Enter wählt genau einmal). Je Invariante ein Gegenbeweis mit einem Skript, das die Verdrahtung bricht. Eine neue Liste mit Panel bekommt einen Eintrag in `LISTS`, ein neuer Auswahl-Dialog einen in `DIALOGS`, keinen eigenen Tastentest. Diese Regel ist prose-only (nicht mechanisch erzwungen): kein Test merkt eine fehlende Liste.
- **Kurze Auswahl** (design-system-gcpws, §7.9, F7, G13) — eine Auswahl ohne Suche aus wenigen Optionen: `PickerParts.ShortChoiceFor` setzt am PC beim Öffnen den Fokus auf die gewählte Option (`aria-current`), ↑↓ bewegen ihn (`shortChoiceTarget`), Enter wählt genau einmal; mit `returnFocusTo` geht der Fokus beim Schließen zurück auf das Feld, das sie geöffnet hat. Die Zeile ist `PickerParts.shortChoiceRow` (Name, darunter ein Zusatz, Haken an der gewählten). Beispiele: das Konto in „Neue Buchung“ und die Gruppe in „Kategorie bearbeiten“. Dort ist die Gruppe ein Feld mit Pfeil (`Input.pickerField`) wie im Prototyp (`cegroup`), kein natives Select: am PC öffnet ein Dialog, am Handy ersetzt die Auswahl den Inhalt des Sheets; je Gruppe die Zahl ihrer aktiven Kategorien (`categoryCountText`), darunter „Neue Gruppe“. Esc schließt nur die Auswahl, das Formular bleibt.
- **Feld als Block** (design-system-x045q, Skizze ledger-vf5h6 Bild 11): `Detail.fieldBlock` für einen mehrzeiligen Text im Detail wie das Memo: oben links die Bezeichnung, rechts die Aktion als Text mit Pfeil (`Detail.fieldBlockAction`, „Bearbeiten ›“ bzw. „hinzufügen ›“ in `text-muted`), darunter der ganze Text über die volle Breite (`Detail.blockText`), gesperrt der Grund linksbündig darunter (`Detail.blockLockHint`). Einzeilige Werte bleiben `fieldRow`. Das Eingabefeld dazu ist `Input.AutoGrowTextarea`: startet einzeilig, wächst mit dem Text bis `max-h-32` und scrollt darüber in sich; Enter (auch „Fertig“ der Bildschirmtastatur über `beforeinput`) ruft `OnEnter`, ohne Umbruch im Text.
- **Rückmeldung (Feedback, ADR 0098, §7.13)**: Regel R3: am Handy (unter 1024 px) kein Toast, jede Rückmeldung hat einen festen Platz: (1) am Ort (`Feedback.flash` lässt Feld, Zeile oder Wert rund 0,7 s im Akzent leuchten, `Feedback.fieldNote` bestätigt darunter mit „Rückgängig“, `Feedback.removedRow` hinterlässt „„Regel drei“ gelöscht · Rückgängig“ am Platz; scheitert das Zurückholen, wird die Zeile rot, `RestoreFailed`, bei unklarem Ausgang gelb, `RestoreUnclear`), (2) bei offenem Sheet `Feedback.sheetLine` über dem Hauptknopf, (3) sonst die **Meldungsleiste** `Feedback.bar` über der Navigation, die auf Seiten mit „+ Buchung“ den Knopf trägt (breit ohne Meldung, rund mit Meldung, `addShape`) und ohne Knopf nur mit Meldung steht (`barVisible`). Eine Meldung (`Message`: `Tone` Ok, Warning, Error, Running, Info; `Action` oben, nie gekürzt; `Detail` darunter, gekürzt mit „…“, bei Fehler und Warnung umbrechend, in `Feedback.line` nur bei der Warnung, dort Aktion und Grund als ein Satz auf bis zu drei Zeilen; `Act` als Knopf), ohne ✕ und ohne Zeitlimit; Eingang `msgIn` 180 ms. Am PC gelten Platz 1 und 2 genauso, der Toast unten rechts nur für Meldungen ohne Ort (höchstens einer, 5 s, ✕). Baustein in `src/Client/DesignSystem/Feedback.fs` (design-system-ytgnc). **Meldungsplatz** (design-system-gkded): die App hält genau eine Meldung `Model.Feedback: FeedbackMessage option` (`Types.fs`; `FeedbackTone`, `Action`, `Detail`, `Act`, `Group`, dazu `ToastHidden`/`ToastExiting` nur für den Toast am PC). `FeedbackSlot.post` ersetzt die alte Meldung oder fasst gleiche Wische (`FeedbackGroup` `ReviewedBySwipe`) zu „{n} geprüft“ mit einem Rückgängig über `UndoReviewMarkBatch` zusammen; `FeedbackSlot.ofToast` und `splitText` übersetzen die Texte der Seiten (`ShowToast`, Übergang, geteilt am ersten „: “ oder „ · “), `ShowFeedback` setzt Aktion und Detail getrennt. `FeedbackActClicked` wirkt nur für die aktuelle Id; ein Seitenwechsel (anderer `pageKey`) leert den Platz; der PWA-Hinweis steht im selben Platz und gilt beim Ersetzen als geschlossen. Unter 1024 px zeigt ihn die Leiste (Kassenbuch und Übersicht mit „+ Buchung“, über Navigation, Rand oder Auswahl-Leiste, Höhe in `--feedback-bar-height`), ab 1024 px `Toast.single` (5 s, ✕).
- **Roter Rand am ungültigen Feld** (design-system-r7kfe, Styleguide §2 und §5): ein ungültiges Betragsfeld trägt über `Input.amountFieldClass hero true` rote Ziffern (`input-invalid`) und den roten Rand (`input-invalid-edge`, auch mit Fokus), bei allen Aufrufern: „Neue Buchung“ und Sheet „Betrag“ im Kassenbuch, Betragsfilter „Betrag von/bis“, Split-Editor, Zuweisen, Holen und Abgeben, Target-Formular und über `amountFieldEndClass` das Sheet „Minus ausgleichen“. Die Klasse selbst schüttelt nicht; ohne Schütteln sind deshalb alle diese Felder außer dem Betragsfilter. Der Betragsfilter setzt zusätzlich `State = Input.Error` (`Ledger/View.fs`), schüttelt deshalb über `animate-shake` und hatte den roten Rand über `Input.text` schon vor dieser Task. Textfelder mit `State = Error` tragen denselben Rand seit banking-import-n4z2a. Erzwungen durch Invariante 14 des Layout-Sweeps (`measureInvalidEdge` in `scripts/layout-invariants.mjs`): jedes sichtbare Element mit `aria-invalid="true"` in einem Zustand aus `scripts/layout-states.mjs` hat an allen vier Seiten einen Rand in `--color-error`, mit und ohne Fokus (ein Feld ohne Rand wird gemeldet), und jedes sichtbare Element mit `input-invalid`, `input-invalid-edge` oder `select-invalid` trägt `aria-invalid="true"`. Sie läuft am Ende eines Laufs, weil sie den Fokus wechselt. Felder, die kein Zustand mit Fehler zeigt, prüft sie nicht: das ungültige `DateField` setzt `input-invalid-edge` ohne `aria-invalid` und fällt heute nicht auf. Ein Fehlerzustand ganz ohne diese Klassen und ohne `aria-invalid` (etwa `Textarea` mit `State = Error`) bleibt ihr ebenfalls verborgen; dort ist „ein ungültiges Feld trägt `aria-invalid`“ nur Prosa, nicht erzwungen (ADR 0059).
- **Esc am Dialog** (design-system-m4e7q, §7.8 Punkt 6): `Modal.view` hängt, solange der Dialog offen ist, einen Handler für Esc an das Dokument und schließt mit `OnClose`, wenn `CloseOnEscape` gilt, er der zuletzt geöffnete offene `Modal` ist (`CloseRequests.isTopmostDialog`) und kein Baustein die Taste schon genommen hat (`defaultPrevented`: Picker im Dialog, `CaptureDialogEscape` bei „Neue Buchung“ auf der Übersicht, Tasten der Seite). So wirkt Esc auch, wenn der Fokus nicht im Dialog steht (per Mausklick geöffnet), und ein Druck schließt genau eine Stufe. Schließt sich der Dialog auf ein Esc hin, auch wenn ein anderer Handler die Taste genommen und ihn selbst geschlossen hat (etwa `CaptureDialogEscape`), geht der Fokus auf das Element, das ihn beim Öffnen hatte, sofern er mit dem Dialog auf `body` gefallen ist und der Auslöser noch im DOM hängt. Nach Schließen per Knopf oder per Klick neben den Dialog (nur `Modal.confirmDangerWith`, `CloseOnClickBeside`), nach einer anderen Taste oder einem Zeigerdruck dazwischen bleibt der Fokus, wo er ist. Geprüft im Tasten-Sweep über die Ebene „Targets anwenden“ der Budget-Liste (Fokus im Dialog, Esc führt zum Auslöser zurück; nach „Abbrechen“ kein Rücksprung; ein vom Aufrufer gesetzter Fokus bleibt) und über die Dialog-Stufen T9 (`DIALOG_STEPS` in `scripts/key-invariants.mjs`): in „Neue Buchung“ auf der Übersicht schließt jedes Esc genau eine Stufe: die offene Kontoliste oder den Kategorie-Picker, dann das Feld mit dem Fokus, dann den Dialog, und der Fokus steht danach auf „Neue Buchung“.
- **Laufender Aufruf (IsBusy und ReadOnly)** (design-system-bh4kx, Styleguide §5): ein Knopf zeigt seinen eigenen Aufruf nur über `Button.IsBusy` (Spinner, `aria-busy` und `aria-disabled`, kein `disabled`, der Fokus bleibt); einen Ladezustand mit `disabled` gibt es nicht mehr, `IsLoading`, die `*Loading`-Knöpfe und `Form.LoadingCall` sind entfernt, die `Form.submitButton*` zeigen ihren Aufruf über `IsBusy`. `IsBusy` geht vor `IsDisabled` (`Button.buttonState`): rechnet ein Aufrufer den eigenen Lauf in seine Sperre ein, dreht trotzdem der Spinner. `Input.AutoGrowTextarea` kennt `ReadOnly` statt `disabled`; das Memo im Detail ist beim Speichern `ReadOnly`, „Speichern“ dort `IsBusy`. Im Split-Editor sperrt `SplitEditor.LineProps.Locked` beim Speichern die Zeile: Betrag und Memo `ReadOnly`, das Ziel-Feld per `aria-disabled`, „Rest“ als `Button.pillWhen` mit dem zugänglichen Namen „Rest für {Ziel}“, ohne Ziel „Rest für Zeile {n}“ (`SplitEditor.restButtonAriaLabel`), sichtbar „Rest“; „Speichern“ hat `KeepsFocus`, ein gescheitertes Speichern steht als `Feedback.sheetLine` über „Speichern“ (`SplitEditor.saveError`: rot „Aufteilung nicht gespeichert“ und dahinter der Grund, gelb der unklare Ausgang, ledger-y73w7). Gewollt mit `disabled` bleiben `Segment.Disabled`, „Abbrechen“ neben einem laufenden Speichern und `select`-Felder.
- **Id am Datumsfeld und `Input.groupForProps`** (banking-import-gc66m, Styleguide §2 und §5): `DateFieldProps.Id` geht an das Textfeld von `DateField`, damit ein Label per `for` darauf zeigt (`Input.groupFor`); heute nutzt es „Ab (Stichtag)“ der Karte ING mit einer Id je IBAN, alle übrigen Aufrufer geben `Id = None`. `Input.groupForProps` ist `groupFor` mit allen Angaben von `group` (Pflichtmarke, Erklärsatz, Fehler); es trägt die Zugangsdaten der Karten Comdirect und ING.
- **Gedämpftes Grün und Panel-Bausteine** (design-system-y63wj, Skizze „Auge führen“ vom 14.12.2026, ADR 0087 Nachtrag 2026-12-14): Bausteine für Budget und Kassenbuch, heute ohne Aufrufer in der Produktion außer `/styleguide` (design-system-y63wj); eingesetzt erst mit budgeting-c9z7h, budgeting-xq9zb und ledger-dxxj7. Der Token `success-soft` `#78dc90` (`Colors.successSoft`) heißt Geld da. `Money.availablePill` zeigt Verfügbar als Pille, den Ton wählt die reine Funktion `Money.availableTone` (`HasMoney` über 0, `Zero` bei genau 0, `Minus` unter 0): Geld da in `success-soft` auf `pill-success-fill` (`#192831`), 0 in `text-muted` auf `surface-elevated`, Minus in `error` auf `pill-error-fill` (`#2d1831`). `Button.SuccessFill` ist der grün gefüllte Knopf mit Schrift `on-accent`, ohne Glow, nur für „Verteilen“ im Budget. `Detail.backRow` ist der Rückweg oben im Panel: „‹ <Ziel>“ im Akzent und Schließen, beide führen zurück. `Stats.panelFigure` ist die Summen-Kachel im Panel ohne Auswahl, ohne Hover, die Farbe des Werts setzt der Aufrufer. `Money.available` bleibt in Picker, Inspektor und Verschieben.
- **Karte eines Steckbriefs und Sammeltopf** (design-system-hcexn, Skizze der Steckbriefe vom 15.12.2026, ADR 0116): Bausteine für die Seite der Steckbriefe, heute ohne Aufrufer in der Produktion außer `/styleguide` (design-system-hcexn), eingesetzt erst mit factsheets-rxszj. `Card.factsheet` ist die Karte eines Steckbriefs als `button`: Kachel 40 px mit dem Anfangsbuchstaben des Anbieters (`Card.factsheetInitial`), Anbieter, „Kategorie · Art“, rechts Betrag und Rhythmus (ohne Target nichts), darunter die Plakette des Zustands (`Card.FactsheetState`: läuft und beendet grau, gekündigt gelb getönt) und der Termin. Die reine Funktion `Card.factsheetDue` entscheidet für diese Karte, ob ein Termin bald ist: in den nächsten 30 Tagen (heute eingeschlossen) hängt sie „in N Tagen“ an („in 1 Tag“, „heute“) und die Karte zeigt ihn in Gelb. `Card.factsheetGroup` ist der **Sammeltopf**: gestrichelter Rand `border-strong`, der Betrag der Kategorie steht einmal im Kopf mit „Rhythmus, gemeinsam“, die Steckbriefe darin tragen keinen eigenen Betrag, nur die Person, auf die sie laufen. Beide nehmen ihre Werte als Parameter und hängen nicht von `Shared` ab. **Anheben** (`Lift.card`, Styleguide §6) trägt nur diese beiden Bausteine, ist also ebenfalls ohne Aufrufer in der Produktion außer `/styleguide` und kommt erst mit factsheets-rxszj auf die Seite der Steckbriefe: dort hebt sich eine Karte unter dem Mauszeiger um 3 px mit dem Schatten `shadow-card-lift` (nur unter `@media (hover: hover)`) und schrumpft beim Drücken auf 99 %, mit `prefers-reduced-motion: reduce` bleibt nur der Schatten.
- **Hand-Cursor für Klickbares** (design-system-mwbje, Styleguide §4): eine globale Regel im Layer `base` von `src/Client/styles.css` gibt am PC jedem aktivierten `button`, jedem `[role="button"]` und jedem Link mit `href` den Hand-Cursor; gesperrte (`disabled`, `aria-disabled="true"`) behalten ihren Cursor. Tailwind 4 setzt ihn für `button` nicht mehr, vorher zeigte jeder Knopf ohne eigenes `cursor-pointer` den Pfeil. Invariante 17 des Layout-Sweeps (`scripts/layout-invariants.mjs`) prüft das in den Zuständen des Sweeps bei jeder Breite ohne Touch. `JumpRow.inspector` und `JumpRow.detail` heben am PC die Fläche beim Darüberfahren wie die Zeilen in „Braucht dich“ (`hover:bg-surface-hover` mit `transition-colors`).
- **Hover ganzer Zeilen** (design-system-r7e1m, Styleguide-Inventar bei Button, Input, Report, CategoryPicker): Zeilen, die als Ganzes klickbar sind, heben sich am PC beim Darüberfahren wie die Zeilen in „Braucht dich“ über `Tokens.RowHover.row` (`hover:bg-surface-hover` mit `transition-colors` und `touch-manipulation`). Das tragen `Input.valueRow` (Filter-Sheet des Kassenbuchs), der Kopf eines Abschnitts oder einer Gruppe im Report (die ganze Kopfzelle `th`, die jetzt auch selbst klappt); die Kopfzeile „Versteckt (n)“ in `CategoryPicker` und `CategoryMultiSelect` trug es bis ynab-sync-h9s8f, seitdem gibt es sie nicht mehr. Der klappbare Gruppenkopf des Budgets (`Button.budgetGroupHead` am Handy, die ganze Tabellenzeile am PC) steht schon auf `surface-hover` und hebt sich deshalb mit `Tokens.RowHover.onHoverSurface` auf `surface-hover-strong`; der statische Kopf bei Suche oder Filter hat kein Hover. Am Handy greift `hover:` nicht. In den Auswahllisten (`CategoryPicker`, `PayeePicker`, `CategoryMultiSelect`) liegt die Zeile unter der Maus oder per Pfeiltaste markiert über `Tokens.RowHover.popoverRow` auf `surface-hover-strong` (design-system-wvcej), weil `surface-hover` sich auf `surface-elevated` mit 1,05:1 nicht abhebt. Die Zeile setzt dabei die Farben ihres Inhalts um: Gedämpftes steht in `text-secondary`, ein Minus in `text-primary` mit seinem Vorzeichen, der Rand des Kästchens in `text-secondary`. In `CategoryMultiSelect` schaltet ein Klick überall auf der Zeile die Kategorie um. `FilterPopover.menuItem`, heute nur in `/styleguide` zu sehen, nimmt dieselbe Fläche.
- **Bausteine der Depot-Ansicht** (ledger-qj7tk, Skizze `design/skizzen/ledger-qj7tk/`): `Navigation.sidebarGroupHead` (Kopf einer Kontengruppe der Seitenleiste; die Seitenleiste trennt die Konten über `SidebarAccountGroups` in „Budget“ ohne Summe und „Vermögen“ mit der Summe der Konten außerhalb des Budgets), `Card.valuationGap` (Bewertungslücke eines Wertpapierkontos, neutral mit Rand `border-subtle`, Zeilen `ValuationGapRow` mit Betrag in Mono oder Wort), `Card.unassignedTrade` (Hinweis „Kauf oder Verkauf nicht zugeordnet“ mit optionaler Aktion), `Table.calmRowTwoLine` (zweizeilige Zeile der ruhigen Tabelle, 56 px, gewählt `bg-surface-hover` mit `aria-selected`). Dazu für die Depot-Ansicht des Kassenbuchs: `Detail.overviewWordRow`, `Detail.overviewTileText`, `Detail.fieldRowStacked` und `Detail.titleHeadWith` (Kopf wie `titleHead` mit eigener Unterzeile), `Badge.warningSmallWithTestId`, `Button.ButtonProps.TestId`, `Modal.ModalProps.TestId` und `BottomSheet.viewBelowLg` (Sheet nur unter 1024 px, `data-testid` nur am offenen Sheet, Scroll-Sperre nur unter 1024 px; steht ab 1024 px ein Dialog mit Feldern an seiner Stelle, rendert die Seite je Breite nur eine Hülle). Die vier neuen Bausteine und die Erweiterungen aus `Detail` und `BottomSheet` stehen auf `/styleguide` und im Komponenten-Inventar des Styleguides.
- **Buddys Flug** (design-system-bf7ry, design-system-jynde, Styleguide §6, Skizzen `design/skizzen/design-system-bf7ry/` und `design/skizzen/design-system-jynde/`): Buddy klettert aus seinem Kopf in der Navigation, fliegt als 3D-Figur über den Bildschirm und landet wieder dort. Leiste unten, Rail und Seitenleiste stehen zugleich im Dokument, er startet vom sichtbaren Kopf. Zwei Auslöser: Ruht der Mauszeiger 1 Sekunde auf dem Kopf oder hält der Finger 1 Sekunde auf dem Ort „Übersicht“ in Leiste oder Rail, fliegt er die Route „Runde“ (`BuddyFlight.hold`; Zeiger vorher weg, Klick, Loslassen, mehr als 10 px Wegziehen oder Scrollen: kein Flug). Das Loslassen nach dem Start führt nicht zur Übersicht. In der Seitenleiste löst nur die Maus aus. Weicht beim Laden die **Version des Servers** (`ServerInfoApi.getServerVersion`) von der in `localStorage` gemerkten ab, fliegt er einmal „Nah vorbei“ und merkt sie nach der Landung (`DeployFlight.decide`, `src/Client/DeployFlight.fs`); beim ersten Besuch merkt der Client sie ohne Flug, ohne Version (lokal, Fehler) passiert nichts. Steht ein Neuladen für einen neuen Service Worker an (`Pwa.newWorkerPending`, ADR 0057), fliegt er erst danach. Läuft gerade ein Wechsel seines Gesichts, wartet der Flug nach einem Deploy das Ende ab, das Halten startet währenddessen nichts. Ohne sichtbaren Kopf (am Handy ausgeblendete Leiste, „Wer bist du?“), mit `prefers-reduced-motion: reduce` und ohne WebGL 2 gibt es keinen Flug; verschwindet der Kopf unterwegs, endet der Flug, und die Version bleibt ungemerkt. Aus der Leiste unten fliegt er die Bahnen `runde-hoch` und `nah-hoch` fürs Hochformat. Unterwegs trägt er **Buddys Gesicht**. Die Bühne `Navigation.buddyFlight` nimmt keine Klicks an und ist außerhalb von Flug und Wechsel unsichtbar. Der Zeichner `src/Client/DesignSystem/buddy/buddy-flug.mjs` (WebGL 2 ohne Bibliothek) und seine Bilder laden erst beim Halten (mit dem Finger nach 200 ms, ein kurzer Tipp lädt nichts) oder vor dem Flug nach einem Deploy.
- **Bausteine für den Nutzer** (infrastructure-hndrc, Skizzen `design/skizzen/infrastructure-hndrc/`): `Button.choiceRow` (eine Antwort über die volle Breite, 56 px, gilt mit dem Tipp) und `Card.still` (Karte als `section` ohne Hover und Übergang) auf „Wer bist du?“, `Navigation.userName` über `Props.UserName` (Name des Nutzers dieses Geräts rechts am Eintrag „Einstellungen“ der Seitenleiste). Das Kürzel der Historie (`HistoryList.whoTag`) trägt für Entscheidungen in BB den Namen des Nutzers (ledger-xh9mz) und bricht bei einem langen Namen um.
- **Zurücktaste am Handy** (design-system-b4k7r, Styleguide §7.1 Punkt 5): unter 1024 px schließt Androids Zurücktaste oder Zurück-Geste die oberste offene Ebene, die Seite bleibt. `DesignSystem/CloseRequests.fs` führt eine gemeinsame Liste der offenen Ebenen (`LayerKind`: `Sheet`, `Dialog`, `DialogAboveSheet`, `Question`); `BottomSheet`, `Modal` und die Rückfragen `BottomSheet.confirm` und `confirmDanger` melden sich selbst an (`useLayer`, `useQuestionLayer`), der Aufrufer tut nichts. Eine Rückfrage zählt nur in einem offenen Sheet oder Dialog, die Rückfrage „Bank trennen?“ auf der Karte in den Einstellungen nicht. Oben liegt ein Dialog über dem Sheet (`AboveSheet`), sonst die zuletzt geöffnete Ebene (`topmost`). Solange eine Ebene offen ist, lebt genau ein `CloseWatcher` des Browsers; meldet er sich, ruft BB das `OnClose` der obersten Ebene (beim Sheet mit `BottomSheet.viewWithBack` dessen eigenen Rückweg, heute nur das Filter-Sheet im Kassenbuch) und legt einen neuen an, falls noch etwas offen ist. Ab 1024 px und ohne offene Ebene gibt es keinen, die Schwelle gilt auch beim Drehen des Geräts. Kennt der Browser ihn nicht, geht Zurück weiter im Verlauf zurück. Auch Esc löst den Watcher aus: ein Baustein, der Esc nimmt, ruft deshalb `preventDefault`, sonst schlösse unter 1024 px ein Druck zwei Ebenen. Reihenfolgen zählt `CloseRequestsTests` auf, den Browser prüft `scripts/zuruecktaste.test.mjs`.
- **Gewählte Zeile, Seitenbreite und Balken** (budgeting-wnkgj, Styleguide §2, §5 und §7.15): `ListRoles.selectedRow` (blasser Akzent und Kante 2 px, beim Darüberfahren gleich) gilt für die gewählte Zeile in Regeln, Budget-Liste (auch über `Button.selectableBudgetRow`) und Targets prüfen. `PageWidths.subPage` begrenzt eine Unterseite ohne Panel auf 860 px. `Input.searchFieldClearable` ist die Suche mit Lupe und „Suche leeren“ (Budget-Seite, Regeln), ohne `type=search`, damit Esc das Feld nicht leert. `Detail.sheetHead` nimmt die Unterzeile als Option und sperrt Schließen, solange das Formular speichert. `Loading.bar` ist ein Balken mit eigenen Maßen, `Loading.barOnElevated` derselbe auf `surface-elevated` und `surface-hover`.
- **Rot und Gelb am Ort** (ledger-y73w7, Styleguide §8 „Aufruf gescheitert“): eine Ablehnung ist rot, ein unklarer Ausgang nach einem abgebrochenen Aufruf gelb. `Detail.notice` hat dafür `NoticeRed` (mit `role="alert"`) neben `NoticeYellow` und `NoticeNeutral`; `ErrorDisplay.FieldProblem` (`Refused`, `Unclear`) trägt die Farbe an ein Eingabefeld (`ErrorDisplay.fieldProblem` in `PayeePicker`, `MemoEditorProps.Problem`): nur `Refused` macht das Feld ungültig (`aria-invalid`, roter Rand).
- **Buddys Gesicht** (design-system-de2yr, design-system-jynde, Styleguide §2 und §6, Skizzen `design/skizzen/design-system-de2yr/` und `design/skizzen/design-system-jynde/`): Buddy lächelt grün, schaut gelb neutral oder rot traurig, je nach **Budgetstatus** des laufenden Monats (Regel in der README von budgeting). Es steht auf jeder Seite mit Navigation: ab 1024 px in der Kachel der Seitenleiste, darunter freigestellt am Ort „Übersicht“ in Leiste oder Rail, auch wenn BB nicht auf der Übersicht startet. `BudgetFace` (`src/Client/BudgetFace.fs`) liest den Monat dafür selbst: beim Start, nach jeder Antwort, die das Budget geändert haben kann (`State.budgetMayHaveChanged`, dazu ein Abruf der Bank), im Vordergrund mit einem Stand älter als zwei Minuten, wenn ein neuer Monat beginnt und wenn eine Seite den laufenden Monat mit anderem Status liest oder das eigene Lesen bisher scheiterte. Es liest auch, wenn gerade kein Kopf zu sehen ist: kommt die Leiste am Handy zurück, trägt der Kopf das aktuelle Gesicht. Ändert sich der Status, läuft am sichtbaren Kopf genau ein **Wechsel** (1,5 s, der Kopf wächst auf 120 px, aus der Leiste unten nach oben, blinzelt und tauscht das Gesicht), im Flug ein Blinzeln von 300 ms ohne zweiten Wechsel nach der Landung. Welches Gesicht wann kommt, entscheidet `BuddyFace` (rein: `want`, `ended`, `takeOff`, `swappedInFlight`), `BuddyFlight.showFace` führt es aus, den Wechsel zeichnet `src/Client/DesignSystem/buddy/buddy-wechsel.mjs`, geladen vor dem ersten Wechsel. Das zuletzt gezeigte Gesicht liegt je Gerät in `localStorage` (`bb-buddy-gesicht`), BB startet damit. Beim ersten Besuch, ohne sichtbaren Kopf, mit `prefers-reduced-motion: reduce` und wenn der Wechsel nicht lädt, tauscht nur das Bild. Ist der Monat nicht lesbar, bleibt das letzte Gesicht ohne Meldung.
- **Bausteine der Regeln** (categorization-k57rh, Styleguide §5): `Button.disclosureTableRow` ist eine Tabellenzeile, die einen Block darunter aufklappt; Spaltenkopf und Zeilen im Block teilen mit ihr die Spalten aus `Tokens.DisclosureTable`, ab 560 px Breite der Liste in einer Zeile, darunter zweizeilig. `Form.conflictQuestion` ist eine gelbe Karte am Ende eines Formulars mit einer Frage, die das Speichern aufhält: zwei Antworten als Radio-Gruppe, keine vorgewählt, gesperrt gedämpft, `Form.submitButtonBlock` bleibt bis zur Antwort gesperrt (`isLocked`). `Detail.precedenceRow` zeigt den Vorrang gegen andere Regeln, `Detail.ruleHits` die letzten Treffer, `Detail.bookingLine` eine Buchung auf einer Zeile. `Button.RowAccent` ist der Ton von `rowTextButton` im Akzent ohne Rand. Auf der Karte im Durchgehen (categorization-gkrpn) stellt `ReviewCard.conflict` die Frage, welche Regel gewinnt: je Regel ein Knopf ohne Kreis, der sofort wirkt, anders als in `Form.conflictQuestion`. `Feedback.outcomeNote` nennt danach das Ergebnis mit „Rückgängig“ oder den Fehler mit „Erneut“ im Textfluss. `Feedback.offerContent` ist der Inhalt eines Angebots für `Detail.offerRow` und `ReviewCard.offerRow`, mit laufendem Zustand und Fehler an derselben Stelle. `Feedback.KeepFocus` gibt den Fokus der Tastatur an ein Feld weiter, wenn ein solcher Block mit ihm darin verschwindet; nach Klick oder Tipp nicht.

## The styleguide gate
Der Styleguide (`design-system-001`) ist das **Gate** für UI-Arbeit projektweit:
- Jeder neu erfasste Frontend-/UI-Task in **jedem** BC muss `design-system-001` in
  `depends_on` führen.
- Kein UI-Task wird nach `todo/` promotet, bevor der Styleguide done **und mit Roman
  reviewt** ist.
- Der Styleguide-Task selbst ist vom Gate ausgenommen (er *ist* das Gate).

Bestehende UI-Arbeit (Quick Add, Mobile-Overhaul) ist bereits done und wird nicht
rückwirkend blockiert; der einzige offene UI-Task `ynab-002` (ynab-sync) hängt ab jetzt
am Gate (Hard-Enforcement, gewählt 2026-06-13).

## Relationships with other contexts
- **Supplier für** banking-import, categorization, ledger, budgeting und factsheets (ynab-sync ist seit ynab-sync-h9s8f stillgelegt) — liefert die UI-Bausteine,
  gegen die deren View-Schichten bauen (Customer-Supplier; DS ist upstream der UI).
- **Conformist gegenüber** Tailwind 4 (Token-Layer ordnet sich dessen Klassen-Modell
  unter). **Kein DaisyUI:** trotz `CLAUDE.md`s früherer Tech-Stack-Zeile nie installiert
  (nicht in `package.json`/`node_modules`); sieben Stellen setzten trotzdem inerte
  DaisyUI-Klassen (`table-sm`/`-lg`/`-zebra`, `range`/`range-sm`), unbemerkt seit dem Bau
  der `Table`-Komponente. Entscheidung Roman: nachrüsten verworfen, ein zweites
  Gestaltungssystem neben dem eigenen Token-Layer würde die Frage aufwerfen, welches
  gewinnt (`design-system-fq8dn`, ADR 0031).
- Voller Kontext-Überblick: `../../context-map.md`.

## Drift-Audit-Ergebnis (design-system-002, 2026-06-18)
Erstes Audit des View-Codes gegen den Styleguide-Gate. **Befund: wenig Token-/viel
Komponenten-Drift.**
- *Sauber:* Standard-Tailwind-Palette-Farben (0), inline `style.color/fontSize` (0) — der
  Token-Layer hält an den Farb-/Spacing-Call-Sites.
- *Konsolidiert (Token-Drift, risikoarm):* rohe Hex `text-[#0a0a0f]` (dunkle Schrift auf
  Neon) → neue Tokens (heute `Colors.onAccent`); arbitrary `text-[10px]/[11px]` → neues
  `FontSizes.micro`/`microPlus` (**ADR 0009**) — sowohl in den fachlichen Views als auch
  DS-komponenten-intern (`Badge.fs`, `Navigation.fs`, `Stats.fs`). Re-Audit: **0**
  token-gedeckte Residuen. Gerenderter CSS-String byte-identisch, kein visueller Change.
- *Gesplittet (Komponenten-Drift, per-BC-Risiko):* ~34 rohe `Html.button` (teils bewusst
  custom: Click-Commit/ADR 0005, Swipe, ein inzwischen gelöschter Aktions-Chip) → `design-system-006`; 4 rohe
  `Html.svg` → `Icons` → `design-system-007`. Bewusst NICHT gemega-refactored.

## App-Mark / Branding (design-system-008, 2026-06-19)
Der **App-Mark** (Buddy, seit design-system-x1abn) ist die Marken-Identität von BudgetBuddy fürs
Home-Screen-/PWA-Icon — gehört dem Design-System, geht durchs Styleguide-Gate.
- **Konzept:** seit design-system-x1abn ist Buddy die Marke, die Figur aus Romans Gemini-Mastern unter `standards/frontend/brand/master/` (ganze Figur mit €-Münze und Düse, Kopf, flacher Mikro-Kopf, dazu Kopf und Figur mit gelbem und rotem Gesicht). BB zeichnet nichts nach, einzige Ausnahme ist die 3D-Figur im Flug (design-system-bf7ry, `npm run brand:teile` mit `scripts/teile.mjs`, Rückseiten neu gestaltet): `npm run brand:icons` (`scripts/brand-icons.mjs`) prüft jeden Master (quadratisch, mindestens 2048 px, Gelb und Rot mindestens 1024 px), setzt den randverbundenen Grund auf genau `#08081a` (weicher Übergang bis Abweichung 24, damit der Schein der Flamme ohne Kante ausläuft), schneidet eng auf das Motiv zu und skaliert per Flächenmittel. Dazu schreibt es die Schichten für den Wechsel von **Buddys Gesicht** (Kopf ohne Gesicht, Augen und Mund je Farbe, vom Visier gelöst mit `scripts/gesicht-loesen.mjs`; `brand:teile` nutzt dieselbe Rechnung für Augen und Mund im Flug) und legt sie für Leiste und Rail zu drei freigestellten Köpfen übereinander (`public/brand/buddy-kopf-frei-*.webp`, 128 px, im Precache, design-system-jynde). Regeln in `standards/frontend/brand/README.md`.
- **Farbe:** Die Figur behält Farben, Glanz und Verläufe des Masters, auch das Orange von Ohren, Gelenken und Düse. Ihre Farben sind keine UI-Farben (ADR 0087): kein Token aus der Figur, keine UI-Fläche in ihrem Grün oder Orange. Der Schriftzug folgt der App, „Budget“ in `text-primary`, „Buddy“ im Akzent; die CSS-Klasse `.gradient-text` gibt es seit ADR 0087 nicht mehr.
- **`theme_color` = `background_color` = `#08081a`** (`--bg-app`, echte App-Surface). Löst
  das generische `#0f172a`-Slate-Drift in `index.html` ab — die Verdrahtung (Manifest +
  Meta-Tags + Generator-Config) macht `infra-002`.
- **Zeichen der Marke (`Navigation.brandMark`):** Buddys Kopf, eng zugeschnitten aus `buddy-kopf-2048.jpeg` (`public/brand/buddy-kopf-64.png` und `-128.png`, der Browser wählt per `srcSet`), in Gelb und Rot aus den Köpfen in diesen Farben (`buddy-kopf-gelb-*.png`, `buddy-kopf-rot-*.png`, gleicher Zuschnitt), als Kachel auf `Backgrounds.void'` (`--bg-app`) ohne Rand, mit Radius `BrandMark.radius` (seit design-system-f7pe3, ADR 0087 Nachtrag 2026-12-18; der Akzent steht als Marke nur im Schriftzug „Buddy“). Größen `MarkSmall` 24 px, `MarkSide` 30 px, `MarkLarge` 64 px (`Tokens.BrandMark`). In der App steht die Kachel heute nur in der Marke der Seitenleiste ab 1024 px, daneben der Schriftzug. Leiste unten und Rail tragen am Ort „Übersicht“ denselben Kopf freigestellt ohne Kachel und ohne Schriftzug, 36 px (`BrandMark.free`, design-system-jynde). Die Kachel der Seitenleiste zeigt **Buddys Gesicht** zum Budgetstatus und löst beim Halten **Buddys Flug** aus, der Knopf der Marke hat deshalb `aria-label`, aber keinen `title`. `/styleguide` zeigt alle drei Größen und alle drei Gesichter, dazu Leiste und Rail mit dem freigestellten Kopf.
- **Raster-Set:** `src/Client/public/icons/` mit `icon-192.png`, `icon-512.png` und `apple-touch-icon.png` (ganze Figur auf 84 % der Kante), `maskable-512.png` (Figur auf 76 %), `favicon-32.png` (Kopf), `favicon-16.png` (flacher Kopf) und `favicon.ico` mit beiden; `favicon.svg` enthält den Kopf als eingebettetes PNG (64 px). Alle deckend auf `#08081a`, Dateinamen und Manifest wie zuvor. Unter 64 px steht nur der Kopf, nie die ganze Figur.

## Export-Bundle für Claude Design (design-system-t82sg, 2026-09-11)
`npm run export:design-system` (`scripts/export-design-system.mjs`) erzeugt unter
`dist/design-system/` (git-ignoriert) ein wiederholbares Bundle im Format, das Claude
Design für Design-System-Projekte erwartet: Tokens plus die Kassenbuch-relevanten
Komponenten, **nur in diese Richtung** (Repo → Claude Design, nie zurück).
- **Rendern statt nachbauen.** Das Skript baut die App (`vite build`), startet sie
  headless (`vite preview` + Playwright) und schneidet je Sektion das gerenderte HTML
  aus `/#/styleguide` heraus (kein von Hand geschriebenes Komponenten-Markup im
  Skript). Läuft ohne Backend (rein präsentationale Route).
- **`data-ds-card`**: stabiles Attribut in
  `src/Client/Components/Styleguide/View.fs`, markiert eine Sektion als Export-Ziel.
  Deckt inzwischen fast jede Sektion der Route ab (Liste und Ausnahmen:
  `design-system-y6gkd`, ADR 0027); Komponenten, die per `createPortal` nach
  `document.body` rendern (`BottomSheet`, Kategorienauswahl, `Modal`), werden über
  `data-ds-card-trigger` + Klick gesondert eingesammelt und danach wieder geschlossen,
  bevor die nächste Portal-Karte öffnet.
- **`@dsCard`-Marker**: Zeile 1 jeder `preview/*.html` (`<!-- @dsCard group="…" -->`),
  das Format, über das Claude Design die Karten im Design-System-Bereich baut. Gruppen
  im Bundle: "Colors" (Neon-Palette, Flächen), "Type" (Font-Proben), "Components"
  (Card, Money, Badge, Table, Navigation, Button, Stats, Icons, PageHeader,
  Primitives, Swipe, ChipBar, FilterPopover, BottomSheet, Kategorienauswahl,
  Kategorienauswahl (Mehrfachauswahl), Modal), "Feedback" (Loading,
  ErrorDisplay, Toast), "Forms" (Input, Form), "Brand" (App-Icon). Vollständige Liste
  und Ausnahmen: `design-system-y6gkd`, ADR 0027.
- **`colors_and_type.css`**: der `@theme`-Block aus `src/Client/styles.css` plus die
  Basis-Variablen, auf die er per `var()` verweist, vollständig aufgelöst (das Skript
  bricht ab, wenn eine referenzierte Variable fehlt), plus drei `@font-face`-Regeln
  (Inter, JetBrains Mono, Space Grotesk) auf die mitkopierten Font-Dateien. Die
  "Colors"-/"Type"-Preview-Karten werden aus genau diesen Werten generiert, nicht von
  Hand gepflegt.
- **Fonts laden lokal.** `fonts/` im Bundle enthält die drei Variable-Font-Dateien
  (Subset "latin", SIL Open Font License 1.1) plus `LICENSE.md`, kopiert aus
  `src/Client/public/fonts/`. `colors_and_type.css` bindet sie per `@font-face` ein;
  die Preview-Dateien binden ohnehin schon `colors_and_type.css` und laden die Fonts
  damit ohne Netzzugriff, genau wie die App selbst. Details: ADR 0026 (löst ADR 0024
  Decision 3 ab).
- **Bekannter App-Bug: behoben durch design-system-f7k2p.** Der frühere
  Google-Fonts-`@import` in `src/Client/styles.css` stand hinter dem `@theme`-Block,
  verstieß damit gegen die CSS-Regel, dass `@import` vor allen anderen Regeln außer
  `@charset`/`@layer` stehen muss, und wurde vom Build deshalb verworfen. Die App
  liefert die drei Schriften jetzt selbst aus (`@font-face`, `public/fonts/`), kein
  Google-Fonts-Import mehr.
- **Navigation-Preview-Varianten** (`Navigation.bottomBarPreview`/`sidebarPreview`, `src/Client/DesignSystem/Navigation.fs`, seit design-system-k6kfw): dieselben Einträge wie `bottomBar`/`sidebar`, aber ohne `fixed`-Positionierung, zum Einbetten in begrenzte Container (Styleguide-Galerie, Export-Bundle). Bewusst additive Funktionen statt eines `transform`-Containment-Tricks auf den echten (fixen) Navigationskomponenten (siehe `.claude/rules/css-animation-safety.md`).
- Verifikation: automatisiert über `npm run test:scripts`
  (`scripts/export-design-system.test.mjs`, design-system-w4n9r). Browserfrei geprüft:
  `resolveOutDir`, `expectedBundleFiles`, `findMissingBundleFiles` (dieselbe Funktion,
  die `main()` im Skript selbst am Ende jedes Exports aufruft und den Export
  fehlschlagen lässt, wenn eine erwartete Bundle-Datei fehlt oder leer ist) sowie ein
  Regressionsanker auf die 16 bekannten Komponenten-Karten-IDs. Browsergebunden: ein
  echter Vollauf in ein temporäres Verzeichnis (`DS_EXPORT_OUT_DIR`), der jede
  erwartete Datei, jeden `@dsCard`-Marker und die Fonts prüft; ohne Browser wird
  dieser Test mit benanntem Grund übersprungen. Ergänzend weiterhin manuell:
  zweifacher Lauf auf byte-identisches Bundle (Idempotenz) und
  Screenshot-Vergleich Live-Route gegen exportierte Preview-Dateien, beide nicht
  Teil dieser Aufgabe.
- Hochladen nach Claude Design ist **kein Worker-Task** (kein Zugriff auf DesignSync, jeder
  Schreibplan wird von Roman freigegeben): das macht `design-system-h58y4`.

## Claude-Design-Projekt und Re-Sync (design-system-h58y4, 2026-09-11)
Das Bundle liegt in Romans Account im Design-System-Projekt **"BudgetBuddy Design
System"**, Projekt-Id `3a764a23-efa6-4d3a-8a66-e0325666d0c3` (Typ
`PROJECT_TYPE_DESIGN_SYSTEM`). Das Projekt "Smolder Design System" im selben Account hat
mit BudgetBuddy nichts zu tun und wird nie beschrieben.

**Re-Sync nach einer DS-Änderung** (Hauptsession mit Roman, kein Worker):
1. `npm run export:design-system` erzeugt `dist/design-system/` neu.
2. DesignSync `get_project` mit der Projekt-Id oben prüft Typ und Schreibrecht.
3. DesignSync `list_files` gegen `find dist/design-system -type f` vergleichen: neue und
   geänderte Pfade werden geschrieben, Pfade, die es lokal nicht mehr gibt, gelöscht.
4. DesignSync `finalize_plan` mit `dist/design-system` als lokalem Verzeichnis, genau diesen
   Schreib- und Löschpfaden; Roman gibt den Plan frei.
5. DesignSync `write_files` mit dem lokalen Pfad je Datei (Inhalte gehen nicht durch den
   Kontext), danach `delete_files` für entfallene Pfade.
6. `list_files` erneut gegen das lokale Bundle prüfen; Roman sieht sich die Karten in
   claude.ai/design an.

Die Richtung bleibt Repo → Claude Design. Was in Claude Design am System geändert wird,
fließt nicht zurück; Änderungen am Design-System entstehen im Repo und gehen durch das
Styleguide-Gate.

## Styleguide-Sektionen im Export (design-system-y6gkd, 2026-09-11)
Fund aus Romans Sichtprüfung beim Erst-Sync (`design-system-h58y4`): die
Kategorienauswahl fehlte im
Bundle, dazu Romans Entscheidung, alle Sektionen der Route zu exportieren statt nur
sechs. Beides erledigt.

- **Kategorienauswahl** (`/styleguide` Sektion 19, `CategoryPickerDemo`): zeigt den
  echten Picker mit erfundenen Beispieldaten (fünf Kategorien in zwei Gruppen,
  Available positiv/negativ/null; Vorschläge + Zuletzt verwendet). Eine Karte
  (`components-categorypicker`) mit beiden Zuständen gleichzeitig (Chips oben,
  Gruppenliste mit Suchfeld darunter), da der echte Picker sie so gleichzeitig zeigt.
  Begründung/Alternativen: ADR 0027.
- **Vollständiger Sektions-Export.** Neu als eigene `data-ds-card`-Karte, aus der DOM
  gerendert (kein von Hand nachgebautes Markup): Kategorienauswahl, Button, Stats,
  Icons, PageHeader, Primitives, Swipe, Loading, ErrorDisplay, Input, Form, Toast,
  Modal. Zusammen mit den bereits vorhandenen (Card, Money, Badge, Table, Navigation,
  BottomSheet) sind das 19 Komponenten-Karten, gruppiert als "Components" (Card,
  Money, Badge, Table, Navigation, Button, Stats, Icons, PageHeader, Primitives,
  Swipe, BottomSheet, Kategorienauswahl, Modal), "Feedback" (Loading, ErrorDisplay,
  Toast) und "Forms" (Input, Form).
- **Bewusst ausgelassen** (keine eigene DOM-Karte, mit Begründung): Farbsemantik- und
  Typografie-Sektion, weil sie bereits über die generierten "Colors"-/"Type"-Karten
  abgedeckt sind (aus denselben Tokens, kein zweites, drift-anfälliges Set); die
  Voice-Sektion, weil sie reiner Fließtext ist und im Bundle-README/SKILL steht statt
  in einer Karte.
- **Portal-Komponenten** (BottomSheet, Kategorienauswahl, Modal) öffnen im Export
  nacheinander, nicht parallel: jede wird über ihren Trigger geöffnet, eingesammelt und
  wieder geschlossen, bevor die nächste öffnet (neue Helferfunktion
  `extractPortalCard` in `scripts/export-design-system.mjs`). Grund und Alternativen:
  ADR 0027.
- Verifikation wie beim Erst-Export: zweifacher Lauf byte-identisch, jede
  `preview/*.html` beginnt in Zeile 1 mit dem `@dsCard`-Marker, headless
  Screenshot-Stichprobe der neuen Karten (Kategorienauswahl, Modal, Toast, Button)
  bestätigt korrektes Rendering. Details und Testzahlen: Diary der Task-Datei.
- **Karten-Marker und Thumbnail (design-system-an22r).** Zeile 1 jeder `preview/*.html` ist `<!-- @dsCard group="…" name="…" subtitle="…" viewport="880x<Höhe>" -->`, formatiert von `buildDsCardMarker`. `name`/`subtitle` stehen als `data-ds-card-name`/`data-ds-card-subtitle` direkt am `data-ds-card`-Element (Portal-Karten: am `data-ds-card-trigger`) in `View.fs`; die vier Token-/Brand-Karten bekommen sie als Literale am `writePreview`-Aufruf. Die Höhe misst `measureAndPatchViewports` je Karte bei 880 px Breite (bei fixed-positioniertem Inhalt über die Vereinigung der Nachfahren-Rechtecke). An der Bundle-Wurzel liegt `thumbnail.html` (Wortmarke auf `--bg-app`, Streifen Grün/Teal/Orange/Violett). Der Self-Check von Claude Design läuft nicht nach einem DesignSync-Upload, sondern erst nach einer Anfrage im Projekt-Chat (z. B. "Bitte den Karten-Index aus den @dsCard-Markern in preview/ neu aufbauen"). Die `@kind`-Annotation und das Ersetzen von Custom Properties in Selektoren sind bewusst nicht umgesetzt. Der Export bricht ab, wenn eine Karte kein `data-ds-card-name` oder `data-ds-card-subtitle` trägt (Fehlermeldung nennt die Karten-Id).

## Mockups gehören ins Repo, und Frontend-Arbeit hat ein visuelles Gate (2026-09-12)

**Fund aus `ledger-b1xwe`.** Die erste Kassenbuch-Scheibe erfüllte alle neun
Akzeptanzkriterien, bestand die Verifikation und sah trotzdem nichts wie das Zielbild aus:
englisches Zahlenformat, weiße statt rot-grüner Beträge, ungekürzter Bank-Rohtext in der
Memo-Spalte, verschmolzene Spalten, ein Tabellenkopf hinter dem Seitenkopf. Roman sah es
als Erster, nach dem Commit.

Zwei Ursachen, beide im Ablauf, nicht beim Worker:

1. **Das Mockup lag nur in Claude Design.** Der Worker hat es nie gesehen, er hat den
   Fließtext des UX-Konzepts gelesen. Aus "am PC eine Tabelle mit Sticky-Kopf" folgt kein
   Spaltenlayout, aus "Money-Komponente" kein deutsches Zahlenformat. Text ist für
   Gestaltung ein verlustbehafteter Kanal.
2. **Kein Schritt im Ablauf hat das Bild angesehen.** Akzeptanzkriterien, die sich sauber
   in Zusicherungen übersetzen lassen, beschreiben Verhalten, nicht Aussehen. Der Verifier
   prüft Diff und Tests. Niemand prüft das Ergebnis.

**Daraus zwei verbindliche Regeln für jede Frontend-Arbeit:**

- **Das Zielbild liegt im Repo**, unter `docs/ux/<bereich>/mockups/`, als PNG mit
  sprechendem Namen. Ein Screen, den nur Claude Design kennt, existiert für die Umsetzung
  nicht. Der Task verweist im Abschnitt `## What` auf den Pfad; der Conductor gibt ihn dem
  Worker im Spawn-Prompt mit. Worker können Bilder lesen und vergleichen.
- **Vor dem Integrieren wird die gebaute Seite aufgenommen und neben das Mockup gelegt.**
  Headless, in beiden Viewports (390 × 844 und 1440 × 900). Weicht das Bild sichtbar vom
  Mockup ab, ist das ein Verifikations-Fehlschlag wie jeder andere, auch wenn alle
  Akzeptanzkriterien erfüllt sind. Werkzeug dafür: `scripts/screenshot-route.mjs`
  (`design-system-wa6wz`), Aufruf `node scripts/screenshot-route.mjs '#/ledger' --out
  docs/ux/kassenbuch/screenshots/` bzw. `npm run screenshot:route -- '#/ledger' --out ...`.
  Ohne `--out` gilt die dokumentierte Vorgabe `docs/ux/screenshots/` (kein
  bereichsspezifischer Pfad, weil das Skript für beliebige Routen der App gilt, nicht nur
  fürs Kassenbuch); für den Abgleich mit einem abgelegten Mockup ist explizit `--out
  docs/ux/kassenbuch/screenshots/` (oder der passende Bereichs-Pfad) anzugeben. Für
  datenbedürftige Routen startet das Skript Server und Frontend selbst, gegen eine Kopie der
  Entwicklungsdatenbank in einem Temp-Verzeichnis, niemals gegen das Original (ADR 0030);
  eine rein präsentationale Route (aktuell nur `/styleguide`, `ROUTES_WITHOUT_BACKEND` im
  Skript, `design-system-m4kp7`) bekommt dagegen weder ein Backend noch eine Datenbankkopie
  — eine Route ohne Kennzeichen in dieser Liste gilt sicherheitshalber als datenbedürftig.
  Das Skript wartet auf das App-eigene Bereitschaftssignal (`data-app-ready`, gesetzt aus
  `State.isPageReady`, `design-system-yxrxb`: eine Route ohne eigenen Ladezustand wie
  `/styleguide` ist sofort bereit, eine Route mit Ladezustand erst, wenn keiner ihrer
  Datenstränge mehr lädt; kein `setTimeout` als Warte-Ersatz und keine Heuristik über
  CSS-Klassen mehr) und räumt Kindprozesse samt Temp-Verzeichnis auch bei Abbruch (`SIGINT`)
  zuverlässig auf (Prozessgruppen-Kill, SIGKILL-Eskalation, Port-Prüfung danach).

Die Richtung bleibt unverändert Repo → Claude Design. Ein Mockup-Bild im Repo ist kein
Rückfluss von Gestaltung in das Design-System, sondern die Übergabe eines Entwurfs an die
Umsetzung. Was am Design-System selbst geändert wird, entsteht weiterhin im Code und geht
durch das Styleguide-Gate.

**Warum Claude nicht selbst in das Mockup-Projekt schaut:** DesignSync liest und schreibt
zwar in beide Richtungen, sieht aber ausschließlich Projekte vom Typ
`PROJECT_TYPE_DESIGN_SYSTEM`. Mockup-Projekte tauchen in `list_projects` nicht auf. Deshalb
der Umweg über das Bild im Repo, der ohnehin robuster ist: er überlebt Chats, Sessions und
Werkzeugwechsel.

## Szenarien und Tests

- **Bug-Tasks:** mindestens ein „kaputt“- und ein „intakt“-Szenario als Akzeptanzkriterium (GIVEN/WHEN/THEN). Der Regressionstest zum kaputt-Szenario ist vor dem Fix rot.
- **Fachliches Verhalten** (Zustandswechsel, Grenzen, Berechtigungen, was an den Client geht) steht in den ACs als Szenario; jedes Szenario hat einen Test. Einfache Fakten-ACs (Datei existiert, Zahl im Outcome) brauchen keins.
- **Maßstab für Tests:** `.claude/rules/test-doctrine.md` (Heimat-Ebene, Pflichtliste, kein Test für Tautologien).

## Test command

`./verify.sh` im Repo-Wurzelverzeichnis. Läuft dotnet build, Expecto über die Tests.dll, npm run build, guard:classes, guard:tokens und test:scripts; grün nur bei der Schlusszeile `VERIFY: PASS` und Exit 0. Bei `VERIFY: FAIL` stehen die roten Schritte und die Namen der roten Tests am Ende der Ausgabe.

## Open questions
- Braucht der Styleguide eine *lebende* Komponenten-Galerie (Storybook-artig) oder reicht
  das Markdown-Dokument + CLAUDE.md-Referenz? (offen, erst bei Bedarf)
