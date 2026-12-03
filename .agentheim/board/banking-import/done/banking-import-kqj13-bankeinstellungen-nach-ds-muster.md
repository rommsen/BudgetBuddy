---
id: banking-import-kqj13
title: "Bankeinstellungen und Sheet nicht nach DS-Muster: Sync-Karte zeigt immer „Verbunden“"
status: done
type: bug
context: banking-import
created: 2026-12-03
completed:
depends_on: [banking-import-bf3v9]
blocks: []
tags: [bestandsreview, settings, design-system]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-03, Gruppe G2, von Roman als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`:

### G2 Bankeinstellungen und Sheet nicht nach DS-Muster: Sync-Karte zeigt immer „Verbunden“ (hoch, 21 Befunde, banking-import)

Die Karten Comdirect und Sync und das Sheet folgen noch nicht dem Muster der Karte ING (Outline neben der Hauptaktion, zugängliche Felder, eine Farbe je Bedeutung, gleiche Begriffe).

- src/Client/Components/Settings/View.fs:991 | standards/frontend/styleguide.md §2 (Grün = gelungen) | hoch | `sectionHeader "Sync-Einstellungen" true` zeigt immer grün „Verbunden“, auch ohne Bank; Statusanzeige weglassen oder echten Zustand zeigen.
- src/Client/Components/Settings/View.fs:28 | styleguide.md §2 (eine Farbe, eine Bedeutung) | mittel | Ungespeichert: Wort gelb, Punkt rot (Zeile 31); beide dieselbe Rolle.
- src/Client/Components/Fetch/View.fs:23 | styleguide.md §2 und §5 Button | mittel | „Abbrechen“ (TAN) und „Später“ (Ergebnis) als `Button.Secondary` mit Fläche; `Button.Outline`.
- src/Client/Components/Settings/View.fs:632 | styleguide.md §2 und §5 Button | mittel | Bearbeiten Comdirect: „Abbrechen“ als `ghost` getrennt unter Info-Kasten; Paar Outline plus Hauptaktion wie `ingFormButtons`.
- src/Client/Components/Settings/View.fs:1081 | styleguide.md §2 und §5 Button | mittel | Sync-Einstellungen: „Abbrechen“ als `ghost` in eigener Zeile; Paar wie in der Karte ING.
- src/Client/Components/Settings/View.fs:1036 | styleguide.md §7.15 und §4 Touch-Targets | mittel | Schieberegler „Transaktionszeitraum“ am Handy nur 16 bis 20 px hoch; 48 px oder Auswahlfeld mit Stufen.
- src/Client/Components/Settings/View.fs:1026 | styleguide.md §5 Input (`groupFor`) | mittel | Label „Transaktionszeitraum“ ohne `htmlFor`, Regler ohne Id und `aria-label`; verbinden.
- src/Client/Components/Fetch/View.fs:21 | styleguide.md §5 Button / Form | niedrig | Ein einzelner Knopf („Schließen“) steht in der linken Hälfte des Rasters; volle Breite.
- src/Client/Components/Settings/View.fs:1031 | styleguide.md §4 | niedrig | Tageswert mit rohem `text-xl md:text-2xl` ohne `tabular-nums`; `Presets.monoNumber`.
- src/Client/Components/Settings/View.fs:587 | styleguide.md §5 Drift und §3 | niedrig | Blauer Hinweis „Comdirect API“ inline gebaut; DS-Baustein.
- src/Client/Components/Settings/View.fs:597 | styleguide.md §7.15 | niedrig | Link „Comdirect API“ ohne Mindesthöhe am Handy; `min-h-[48px] md:min-h-0` wie Zeile 257.
- src/Client/Components/Settings/View.fs:385 | styleguide.md §8 | niedrig | TAN-Text der Karte weicht vom Sheet ab; denselben Text über `ErrorDisplay.noticeWithLead`.
- src/Client/Components/Settings/View.fs:388 | styleguide.md §8 | niedrig | „TAN bestätigt“ (Karte) gegen „Ich habe bestätigt“ (Sheet); eine Beschriftung.
- src/Client/Components/Settings/View.fs:33 | styleguide.md §8 | niedrig | „Nicht konfiguriert“ neben „Eingerichtet“ und „Nicht eingerichtet“ (ING); einheitlich (hängt an der offenen Frage f03-nicht-eingerichtet).
- src/Client/Components/Settings/View.fs:414 | styleguide.md §8 | niedrig | „Wiederholen“ gegen „Erneut laden“ (Zeile 870); ein Wort.
- src/Client/Components/Settings/View.fs:527 | styleguide.md §2 und §5 `confirmDanger` | niedrig | „Bank trennen“ mit eigenem Rückfrage-Paar; DS-Baustein oder Variante in /styleguide.
- src/Client/Components/Settings/View.fs:659 | styleguide.md §2 (Fokusring) | niedrig | Kopf „ING Verbindung“ unterdrückt mit `focus:outline-none` jede Fokusanzeige; nur `focus:not(:focus-visible)`.
- src/Client/Components/Settings/View.fs:860 | styleguide.md §5 PageHeader „Wann nicht“ | niedrig | „Konten für den Import“ als `span` mit rohem `text-base`; Abschnittstitel über Preset (auch Zeile 805).
- src/Client/Components/Settings/View.fs:799 | styleguide.md §3 | niedrig | `min-h-[48px]` roh; `TouchTargets.minHeight`.
- src/Client/Components/Overview/Types.fs:437 | styleguide.md §8 | niedrig | Hauptknopf bei „ING-Abruf gesperrt“ heißt nur „Öffnen“; Ziel nennen.
- src/Client/Components/Styleguide/View.fs:583 | styleguide.md §5 Drift | niedrig | Galerie zeigt „Rufe ab…“ mit `sheetMessage` ohne Spinner; `sheetMessageBusy`.

## Acceptance criteria

Vorlage ist die Karte ING (banking-import-n4z2a) mit ihren Bausteinen `ingFormButtons`, `ButtonSize.Pair`, `Input.groupFor`. Entscheidungen Roman 2026-12-03 sind eingearbeitet (siehe Notes).

Statusanzeige der Karten:

- [ ] Die Karte „Sync-Einstellungen“ zeigt im Kopf keinen Verbindungsstatus mehr, nur den Titel. Nach dem Speichern steht weiter „Gespeichert“ (`Feedback.saved`).
- [ ] Die Karten Comdirect und ING zeigen ohne Einrichtung beide gelb „Nicht eingerichtet“ (Text und Punkt in derselben Farbe, `attention`). „Nicht konfiguriert“ kommt im Client nicht mehr vor.
- [ ] Ungespeichert: Wort und Punkt tragen dieselbe Farbe (heute Wort gelb, Punkt rot, View.fs:28/31).

Knöpfe:

- [ ] Bearbeiten Comdirect und Bearbeiten Sync-Einstellungen enden mit dem Paar „Abbrechen“ (Outline) neben der Hauptaktion wie `ingFormButtons`: am PC gleich breit, am Handy (412 px) in einer Zeile, Breite nach Text (wie heute in der Karte ING). Kein „Abbrechen“ als `ghost` in eigener Zeile mehr.
- [ ] Im Sheet „Abrufen“ sind „Abbrechen“ (TAN) und „Später“ (Ergebnis) `Button.Outline`. Ein einzelner Knopf („Schließen“) nimmt die volle Breite ein.
- [ ] „Bank trennen“ mit Rückfrage nutzt den DS-Baustein `confirmDanger` oder eine neue Variante davon, die in `/styleguide` steht.

Feld „Transaktionszeitraum“:

- [ ] Der Schieberegler ist durch ein Auswahlfeld ersetzt (`Input.selectField` bzw. das passende DS-Auswahlfeld, §7.5: fünf Optionen, kein `Segmented`) mit den Stufen 7, 14, 30, 60, 90 Tage, 48 px hoch am Handy, Label über `Input.groupFor` mit dem Feld verbunden.
- [ ] Ist ein Wert gespeichert, der keine Stufe ist (etwa 45), steht er als zusätzliche Option „45 Tage“ im Feld, bis eine Stufe gewählt wird. Die Server-Validierung (1 bis 90) bleibt unverändert. Test im Client-`update` oder in einer reinen Funktion für die Optionen.
- [ ] Der Tageswert in der Lesesicht nutzt `Presets.monoNumber` (tabellarische Ziffern), kein rohes `text-xl md:text-2xl`.

Begriffe und Texte (Styleguide §8):

- [ ] Karte und Sheet nutzen für die TAN denselben Text über `ErrorDisplay.noticeWithLead` und dieselbe Beschriftung des Knopfs: „Ich habe bestätigt“.
- [ ] „Wiederholen“ (View.fs:414) und „Erneut laden“ (View.fs:870) heißen auf der Seite Einstellungen beide „Erneut versuchen“.
- [ ] Der Hauptknopf bei „ING-Abruf gesperrt“ in „Zu tun“ (Overview/Types.fs:437) nennt das Ziel, etwa „Karte ING öffnen“; Wortlaut im Outcome.

Kleinere DS-Treue:

- [ ] Der blaue Hinweis „Comdirect API“ ist ein DS-Baustein (vorhandener oder neue Variante in `/styleguide`), sein Link hat am Handy 48 px Mindesthöhe (`min-h-[48px] md:min-h-0` über `TouchTargets`).
- [ ] Der Kopf „ING Verbindung“ zeigt einen Fokusring bei Tastatur (`focus:not(:focus-visible)` statt `focus:outline-none`).
- [ ] „Konten für den Import“ und der Titel bei View.fs:805 nutzen ein Preset für Abschnittstitel statt `span` mit rohem `text-base`. `min-h-[48px]` (View.fs:799) kommt aus `TouchTargets.minHeight`.
- [ ] Die Galerie in `/styleguide` zeigt „Rufe ab…“ mit `sheetMessageBusy` (Spinner).

Prüfung:

- [ ] Karten Comdirect und Sync bei 412 px und am PC neben der Karte ING verglichen (Screenshots im Outcome), Abweichungen nur die genannten. [human-eye]
- [ ] Der Layout-Sweep (`scripts/layout-states.mjs`) hat Zustände für Bearbeiten Comdirect und Bearbeiten Sync-Einstellungen am Handy, falls sie fehlen; Trefferflächen 48 px und `oneRow` für das Knopfpaar sind darüber geprüft.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-03. Entscheidungen Roman:

- Sync-Karte: kein Status im Kopf.
- Transaktionszeitraum: Auswahl mit Stufen statt Regler.
- „Nicht eingerichtet“ gelb für Comdirect und ING (Prüfliste f03-nicht-eingerichtet). **Begründete Abweichung von der freigegebenen Skizze ING** (`docs/ux/banking-import/skizze-ing/Main.dc.html` zeigt rot): Styleguide §2, Gelb heißt fehlt, Rot heißt Fehler.
- Knopfpaar am Handy ungleich breit in einer Zeile lassen (Prüfliste f03-knoepfe-breite).

Vom Conductor gesetzt, ohne Rückfrage: TAN-Knopf „Ich habe bestätigt“ (Text des Sheets, des häufigeren Wegs), Wiederholen-Knopf „Erneut versuchen“ (Wortlaut im Styleguide).

Hängt an banking-import-bf3v9 (laufende Aufrufe binden): beide ändern dieselben Knöpfe in `Settings/View.fs` und `Settings/State.fs`. bf3v9 setzt Sperren und Laufzustände, diese Task Anordnung, Varianten und Texte.

Offen in der Prüfliste Gruppe 30 und nicht Teil dieser Task: Kontowahl am Handy (Dropdown oder Sheet), ING-Sperre im Sheet rot oder gelb, Größe des Ergebnis-Kopfs, PC-Toast nach 5 s.

Die README banking-import nennt Texte der Karten an mehreren Stellen; Begriffe „Nicht konfiguriert“ und „TAN bestätigt“ im README_DELTA mitziehen.

## Outcome

Karten Comdirect und Sync-Einstellungen nach dem Muster der Karte ING, Sheet „Abrufen“ und kleinere DS-Treue. Code in `src/Client/Components/Settings/View.fs`, reine Funktionen in `src/Client/Components/Settings/Types.fs`.

Kriterien:
- Kopf Sync-Einstellungen nur mit Titel (`cardHead … None`), nach dem Speichern weiter „✓ Gespeichert“.
- Ohne Einrichtung steht in Comdirect, ING (und YNAB, Lena fragen, gleicher Kopf) gelb „Nicht eingerichtet“, Wort und Punkt `attention` (`notSetUpText`, `status-dot attention`). „Nicht konfiguriert“ kommt im Client nicht mehr vor. Der rote Punkt neben gelbem Wort ist damit weg.
- Neuer Helfer `formButtonPair` (aus `ingFormButtons` gezogen, `ButtonSize.Pair`, `flex-auto md:flex-1`, Markierung `data-form-pair`): Bearbeiten Comdirect endet mit „Abbrechen“ + „Zugangsdaten speichern“ (Zustand über `Form.submitState`, gelber Pflichtfeld-Hinweis über neues `Form.missingFieldsHint`, `IsBusy` und Sperren aus banking-import-bf3v9 unverändert), Bearbeiten Sync mit „Abbrechen“ + „Einstellungen speichern“ (`syncDaysSaving`, `syncSaveLocked` unverändert). Die erste Einrichtung Comdirect behält `Form.submitButtonBusy` allein (nichts abzubrechen). Kein `ghost`-„Abbrechen“ mehr in diesen Karten.
- Sheet „Abrufen“ (`src/Client/Components/Fetch/View.fs`): „Abbrechen“ (TAN) und „Später“ sind `Button.Outline`; ein einzelnes „Schließen“ steht in `grid-cols-1` über die volle Breite und bleibt `Secondary` (Styleguide §5: `secondary` bleibt außer neben der Hauptaktion).
- „Bank trennen“: Rückfrage als DS-Block `BottomSheet.confirmDanger` („Bank trennen?“, Satz „BB löscht die gespeicherte Bankverbindung. Der nächste Abruf fragt wieder eine Push-TAN an.“, „Abbrechen“ / „Trennen“, `ReturnFocus` auf „Bank trennen“). Die Notiz in `/styleguide` nennt den Einsatz in der Karte. Knopftext von „Wirklich trennen“ auf „Trennen“ gekürzt, weil er bei 412 px im Block zweizeilig umbrach; der Titel trägt das „Bank“.
- „Transaktionszeitraum“: `Input.select` mit Id `sync-days` über `Input.groupFor` (neues Feld `Id` in `Input.SelectProps`), Optionen aus `syncDaysOptions` (7, 14, 30, 60, 90; ein gespeicherter Wert wie 45 steht als „45 Tage“ dazwischen, bis eine Stufe gewählt ist). Server-Validierung unverändert. Fehler des Speicherns steht am Feld. Test: `ClientCommandTests.fs` „Transaktionszeitraum: Stufen 7 bis 90 Tage, …“ (über `SettingsLoaded`, `StartEditing`, `UpdateSyncDaysInput` im echten `update`).
- Lesesicht: Tageswert in `Tokens.Presets.monoNumber` (`settingElementRow`).
- TAN in Karte und Sheet mit `ErrorDisplay.noticeWithLead` und demselben Text, Knopf „Ich habe bestätigt“; die Texte liegen einmal in `src/Client/Components/BankConnectionBadge.fs` (`tanLead`, `tanText`, `tanConfirmText`). `tanAnswerLostText` sagt jetzt „Antwort auf „Ich habe bestätigt“ fehlt. …“.
- „Wiederholen“ (Stand nicht lesbar) und „Erneut laden“ (YNAB-Konten der Karte ING) heißen „Erneut versuchen“.
- „Zu tun“: Knopf bei „ING-Abruf gesperrt“ heißt „Karte ING öffnen“ (`todoActionLabel`, Test in `OverviewTodoTests.fs` „Marken und Knöpfe“ erweitert).
- Blauer Hinweis „Comdirect API“ ist neuer DS-Baustein `ErrorDisplay.hintWithLink` (in `/styleguide` Abschnitt ErrorDisplay, Zeile im Styleguide §5), Link mit `TouchTargets.minHeight` plus `-my-4 md:my-0`, damit die 48 px Trefferfläche die Zeilenhöhe des Satzes nicht aufbläht.
- Kopf „ING Verbindung“: `[&:focus:not(:focus-visible)]:outline-none` statt `focus:outline-none`.
- „Konten für den Import“ (jetzt `h3`) und der Kontoname im Entwurf nutzen neues `Tokens.Presets.blockTitle` (16 px `text-primary`, Skizze ING `.lab`); die Zeile mit Häkchen nutzt `Tokens.TouchTargets.minHeight`.
- Galerie `/styleguide`: „Rufe ab…“ mit `Card.sheetMessageBusy`.
- Layout-Sweep: neue Zustände `einstellungen-comdirect-bearbeiten` und `einstellungen-sync-bearbeiten` (412 und 1440 px), beide mit `oneRow` auf das Knopfpaar; `einstellungen-ing-bearbeiten` hat jetzt auch `oneRow`. `einstellungen-comdirect-bearbeiten` trägt dieselbe Ausnahme Invariante 10 für die Hilfezeile „Gesetzt. Leer lassen …“ wie `einstellungen-fehler` (DS-Befund, steht schon in der Kann-Sammlung banking-import); ohne sie meldet der Sweep genau diese Zeile, sonst nichts. Alle Zustände `einstellungen*` und `abrufen*` liefen einzeln ohne Verletzung.
- `scripts/settings-secrets.test.mjs` `[flow:bank-trennen]`: sucht „Abbrechen“ im `alertdialog` „Bank trennen?“ und klickt „Trennen“; ohne weiches Scrollen (`scroll-behavior: auto` per Style-Tag), weil die Rückfrage unter den Knöpfen steht und nach 3 s von selbst schließt.

Screenshots (gemockte API, vorher und nachher, je Handy 412 px und PC 1440 px), Verzeichnis /private/tmp/claude-501/-Users-romansachse-src-BudgetBuddy/11a907b0-b0cb-4ba7-9144-3c8f8cecbd7c/scratchpad/shots-kqj13/:
- vorher: before-412-{comdirect,ing,sync}-lesen.png, before-412-comdirect-bearbeiten.png, before-412-comdirect-trennen.png, before-412-ing-bearbeiten.png, before-412-sync-bearbeiten.png, dasselbe mit before-pc-…
- nachher: after-412-{comdirect,ing,sync}-lesen.png, after-412-comdirect-bearbeiten.png, after-412-comdirect-trennen.png, after-412-ing-bearbeiten.png, after-412-sync-bearbeiten.png, after-412-comdirect-nicht-eingerichtet.png, after-412-ing-nicht-eingerichtet.png, dasselbe mit after-pc-…
Vergleich (für Roman, Kriterium [human-eye] bleibt offen): Das Knopfpaar in Comdirect und Sync sieht aus wie in der Karte ING (am PC gleich breit, bei 412 px eine Zeile, Breite nach Text). Abweichungen: In Bearbeiten Comdirect steht „Verbindung testen“ (Secondary) über dem Paar; die erste Einrichtung hat nur „Zugangsdaten speichern“ mit Häkchen-Symbol; „Nicht eingerichtet“ gelb statt rot wie in der Skizze ING (Entscheidung Roman).

Nebenbefund (Kann-Sammlung banking-import, kein eigenes Ticket): Der 3-s-Zeitgeber einer früheren Rückfrage „Bank trennen“ (`Debounce.delayed bankDisconnectConfirmMs AbortBankDisconnect`) schließt auch eine neuere Rückfrage, die innerhalb der 3 s geöffnet wurde.

README_DELTA: geprüft mit `node scripts/readme-delta-check.mjs --bc banking-import` (Exit 0, Prüfung 7 ohne Treffer, „Ganz nachlesen: keine Einträge“). Ersetzt: „Karte ING“ (gelb, „Erneut versuchen“, Knopfpaar), „Karte Comdirect: Laufzustände“ und „Invariante verlorene Antwort:“ (Abschnitt Aggregates, Satz zu „Ich habe bestätigt“); neu: „Karten Comdirect und Sync-Einstellungen“.

Gate: `./verify.sh` im Worktree: VERIFY: PASS (dotnet 6074 grün, node 393 grün, dotnet build, npm run build, guard:classes, guard:tokens grün).