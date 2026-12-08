---
id: infrastructure-s4w7k
title: "Zustandsliste des Layout-Sweeps auf rund ein Drittel zusammenstreichen: je Lage ein Zustand, Varianten fallen weg"
status: done
type: chore
context: infrastructure
created: 2026-12-08
completed:
depends_on: [infrastructure-mshaf]
blocks: []
tags: [gate, sweep, layout, playwright, laufzeit]
related_adrs: []
related_research: []
prior_art: [infrastructure-nx14s, infrastructure-mshaf]
---

## Why
`scripts/layout-states.mjs` hat rund 165 Zustände (4220 Zeilen, am 2026-11-10 waren es 1100 Zeilen), der Sweep rund 300
Browser-Läufe und 167 s. Allein das Kassenbuch hat 62 Zustände. Roman (2026-12-08): zusammenstreichen auf rund ein
Drittel. Der Sweep läuft seit infrastructure-mshaf nur noch auf Aufruf und vor dem Deploy, soll dort aber kurz bleiben.

## What
- Es bleiben Zustände, die eine eigene Lage zeigen: je Seite der Grundzustand, je Art von Ebene (Sheet, Dialog,
  Popover, Panel) ein offener je Seite, dazu Zustände, die laut Kommentar oder Task-Id einen Fehler gefunden haben, den
  kein bleibender Zustand zeigt. Varianten derselben Lage (anderer Inhalt, gleiche Geometrie) fallen weg.
- Ziel: höchstens 60 Zustände. Wird das Ziel verfehlt, steht je Zustand über 60 der Grund im Outcome.
- Jeder Gegenbeweis und jeder Test, der einen gestrichenen Zustand über `stateNamed` nutzt, zieht auf einen bleibenden
  um; Zustände, die der Tasten-Sweep (`key-invariants.mjs`) braucht, bleiben.
- Die Obergrenze aus infrastructure-mshaf sinkt auf die erreichte Zahl.

## Acceptance criteria
- [ ] Die Zustandsliste hat höchstens 60 Zustände, die Konstante der Obergrenze steht auf der erreichten Zahl.
- [ ] Im Outcome steht eine Tabelle: gestrichener Zustand, bleibender Zustand mit derselben Lage, und ob der
      gestrichene eine Task-Id oder einen Bug im Kommentar trug (dann mit einem Satz, warum der bleibende ihn zeigt).
- [ ] Für jede der 15 Invarianten gibt es weiter mindestens einen Zustand, in dem sie greift, und ihr Gegenbeweis ist
      grün. Invarianten 13 und 15 behalten jeden Zustand mit `oneRow` bzw. `stays`, oder der Grund fürs Streichen steht
      im Outcome.
- [ ] `npm run test:sweeps` ist grün, Dauer vorher und nachher im Outcome.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Für die Prüfliste: die fünf gestrichenen Zustände mit dem größten Risiko, je mit einem Satz.

## Notes
- Verfeinert am 2026-12-08 mit Roman. Der Preis ist hingenommen: Mit einem Drittel der Zustände findet der Sweep weniger.
- Am Ergebnis von infrastructure-mshaf nachgesehen (2026-12-08): Der Sweep läuft über `npm run test:sweeps` (300 s,
  48 Tests in `scripts/layout-invariants.test.mjs` und `scripts/key-invariants.test.mjs`), nicht mehr in `./verify.sh`.
  Die Obergrenze ist `MAX_LAYOUT_STATES = 165` in `scripts/gate-scope.mjs`, geprüft in `scripts/gate-scope.test.mjs`
  (läuft im Gate).
- Tests im Gate holen Zustände über `stateNamed` aus `scripts/layout-states.mjs` (`durchgehen`, `navigation`,
  `kategorie-anpinnen`, `regel-aus-buchung`, `regeln-tab`, `sync-start`, `uebersicht`, `minus-ausgleichen`, je
  `.test.mjs`), fest benannt sind `uebersicht`, `kassenbuch`, `kassenbuch-detail`, `uebersicht-zu-tun-minus`,
  `kassenbuch-erfassen-panel`, `kassenbuch-erfassen-panel-feldfehler` und `abrufen-tan`. Diese bleiben oder der Test
  zieht um; `key-invariants.mjs` nennt weitere über `list.state` und `dialog.state`.
- Der Diff berührt `scripts/`, das Gate läuft also mit vollem Umfang. Der Worker lässt `npm run test:sweeps` selbst
  laufen (vorher und nachher), nie gleichzeitig mit `./verify.sh`.

## Outcome

`scripts/layout-states.mjs` hat jetzt 61 Zustände mit 109 Läufen (vorher 165 mit 271), 2293 statt 4223 Zeilen.
`MAX_LAYOUT_STATES` in `scripts/gate-scope.mjs` steht auf 61. Behalten: je Seite der Grundzustand, je Art von Ebene
(Sheet, Dialog, Popover, Panel) ein offener je Seite, die Zustände, die Gegenbeweise, Tasten-Sweep und Tests im Gate
über `stateNamed` brauchen, und Zustände mit Bugbezug, deren Lage kein anderer zeigt. Wo ein gestrichener Zustand eine
Prüfung beim Herstellen trug, trägt sie jetzt ein bleibender (siehe „erweitert“). Hilfsfunktionen, die nur gestrichene
Zustände nutzten, sind mit entfernt (etwa `mockTargetsPause`, `mockFetchBanks`, die Option `failReviewMark` von
`mockReview`). Kein Produktionscode geändert, nur Kommentare, die gestrichene Zustände nannten
(`src/Client/Components/Budget/MonthView.fs`, `src/Client/Components/Ledger/View.fs`, `src/Client/DesignSystem/Input.fs`,
`src/Tests/ButtonSizeTests.fs`, `src/Tests/LedgerSortSheetTests.fs`, sieben Kopfkommentare unter `scripts/`).

### Iteration 2

Der Verifier fand fünf Zustände mit Bugbezug ohne Ersatz gestrichen, einen veralteten Satz im README_DELTA und Zeilen
der Tabelle mit einem bleibenden Zustand auf einer anderen Seite. Geändert:
- `kassenbuch-erfassen-konten-laden` (vf6z5) trägt jetzt `kassenbuch-erfassen-feldfehler`, `kassenbuch-aufteilen-ungueltig`
  (ng110) `durchgehen-aufteilen-editor`, beide hme9k-Wege `durchgehen-details-payee`; je eine Gegenprobe mit
  zurückgedrehtem Fix ist rot, der alte Zustand von 40e32595 ebenso (Punkte 6 bis 8 unten).
- `kassenbuch-filter-betrag` (dn4vy) bleibt als eigener Zustand: 61 Zustände, `MAX_LAYOUT_STATES` = 61 (Grund unten).
- Die Tabelle nennt je gestrichenem Zustand einen bleibenden auf derselben Seite mit derselben Art von Ebene oder sagt,
  dass die Lage dort nicht mehr besucht wird (große Schrift auf /budget und /, Memo-Editor, gelöschte Zeile im
  Kassenbuch).
- Memo-Editor mit Tastatur (x045q): billig mittragen geht nicht (Grund in der Tabelle), er bleibt auf der Prüfliste.
- README_DELTA mit 61 Zuständen und 109 Läufen und einem Satz zum Bugbezug, der zum Ergebnis passt.

### Bleibende Zustände erweitert

- `budget`: wartet auf die Leiste Monatserster im Alarm mit fünfstelligem Betrag (aus `budget-monatserster-minus`).
- `budget-kopf-bb-rechnet`: zusätzlich 1024 px, fünfstelliges Minus mit „Ausgleichen ›“ als `oneRow` (aus `budget-kopf-minus-gross`).
- `budget-historie-tab`: am Handy ist der erste Balken gewählt, am PC der letzte (aus `budget-historie-erster-balken`).
- `kassenbuch-grosse-schrift`: 20 px Grundschrift, Gesamtsicht „Alle Konten“, 30 Konten, eine Buchung gewählt (aus `kassenbuch-alle-konten`, `kassenbuch-viele-konten`, `kassenbuch-viele-konten-auswahl`).
- `kassenbuch-ausgegraut`: zusätzlich 412 px mit der Ausnahme fürs Chip-„×“ (aus `kassenbuch-ausgegraut-handy`).
- `kassenbuch-erfassen-feldfehler`: prüft beim Herstellen Memo unter dem Datum (aus `kassenbuch-erfassen-memo-unter-datum`) und den Fokus bei Einnahme und Ausgabe (aus `kassenbuch-erfassen`).
- `kassenbuch-betrag-feldfehler`: erst Speichern mit leerem Betrag samt Fokus-Prüfungen und Feldfehler, dann die Ablehnung des Servers (aus `kassenbuch-betrag-eingabefehler`).
- `durchgehen-aufteilen-editor`: `keyboard` mit erstem Zeilenbetrag und „Speichern“ (aus `kassenbuch-aufteilen`, derselbe Split-Editor im Detail-Sheet); dazu ein unlesbarer Zeilenbetrag mit Satz und `aria-invalid`, Invariante 14 greift bei 412 und 1440 px (aus `kassenbuch-aufteilen-ungueltig`, Iteration 2).
- `kassenbuch-erfassen-feldfehler` (Iteration 2): die Budget-Konten antworten erst, wenn die Konto-Auswahl „Konten werden geladen“ zeigt; danach stehen die Konten, Esc schließt nur die Auswahl (aus `kassenbuch-erfassen-konten-laden`).
- `durchgehen-details-payee` (Iteration 2): misst beim Herstellen mit Invariante 11 (`measure`, Prüfung 11) am Handy „Regel anlegen“ aus „Details“ und am PC den Payee der Karte neben den Details, bevor es den Payee aus „Details“ öffnet (aus `durchgehen-details-regel` und `durchgehen-details-payee-karte`).

### Tabelle: gestrichen, bleibend mit derselben Lage, Bezug

Bezug „–“ heißt: kein Bug im Kommentar (nur Feature-Task oder ohne Id). „Bug“ heißt: der Kommentar nennt einen Fehler oder eine Regression; dann der Satz, warum der bleibende ihn zeigt oder dass er ihn nicht mehr zeigt.

| gestrichen | bleibend | Bezug |
|---|---|---|
| budget-kopf-minus-gross | budget-kopf-bb-rechnet (jetzt mit 1024) | budgeting-q8m4z, Bug: derselbe Kopf mit fünfstelligem Minus und „Ausgleichen ›“ steht bei 1024 px unter `oneRow`, nur mit dem Hinweis „BB rechnet“ darunter. |
| budget-monatserster-minus | budget (erweitert) | – (budgeting-baw01): `budget` nutzte schon dieselben Daten, wartet jetzt auf den Alarm. |
| budget-ausgleichen-ergebnis | budget-ausgleichen-teilfehler | – (q8m4z): dieselbe Ergebniszeile über „Fertig“ im selben Sheet, dort mit Fehlerzeilen. |
| budget-geld-abgeben | budget-picker | –: derselbe Modus „Abgeben“ im Inspektor; der lange Name im Knopf wird nicht mehr besucht. |
| budget-geld-ergebnis | budget-geld-zuweisen, budget-ausgleichen-teilfehler | – (gtrgk, y1kkr): Sheet mit Tastatur wie `geld-zuweisen`, Zeile mit Aktion über dem Knopf wie `teilfehler`. |
| budget-geld-fehler | budget-ausgleichen-teilfehler | –: rote Zeile mit „Erneut senden“ über dem Knopf. |
| budget-geld-abgelehnt | budget-ausgleichen-teilfehler | – (kyxjj): rote Zeile über dem Knopf. |
| budget-nicht-neu-gelesen | budget-kopf-bb-rechnet | – (gtrgk): Hinweis unter „Zu verteilen“ im Kopf. |
| budget-detail-vortrag-bb | budget-buchungen | – (q2h9k): derselbe Tab im Inspektor, ohne den Hinweis „Vortrag BB“. |
| budget-ynab-stand-alt | budget-kopf-bb-rechnet | – (ffjk9): Hinweis unter „Zu verteilen“. |
| budget-historie-erster-balken | budget-historie-tab (erweitert) | – (v6m3z): am Handy ist jetzt der erste Balken gewählt. |
| budget-grosse-schrift | – | –: bewusst aufgegeben. Große Schrift auf /budget besucht der Sweep nicht mehr, nur noch im Kassenbuch (`kassenbuch-grosse-schrift`); Kommentar in `MonthView.fs` nachgezogen. |
| budget-target-abgelehnt | budget-ausgleichen-teilfehler, budget-target | – (kyxjj): rote Zeile über dem Knopf, Target-Sheet. |
| budget-target-wochentag-auswahl | budget-targets-anwenden (Dialog auf /budget am PC), budget-target (Sheet am Handy) | – (h2brj): Dialog und Sheet derselben Seite; die kurze Auswahl selbst (`PickerParts.ShortChoiceFor`) steht weiter in `kategorien-gruppe-auswahl` und `budget-historie-zeigen`. |
| budget-target-warnung | budget-target | – (xp46a): dasselbe Target-Sheet. |
| budget-targets-pausiert | budget-targets-anwenden | – (z3we7): derselbe Dialog. |
| budget-targets-pause-laeuft | budget-targets-anwenden | –: derselbe Dialog, gedämpfte Zeile nicht mehr besucht. |
| budget-targets-pause-fehler | budget-targets-anwenden | –: derselbe Dialog, langer Grund nicht mehr besucht. |
| budget-targets-alle-pausiert | budget-targets-anwenden | –: derselbe Dialog. |
| budget-targets-stand-geaendert | budget-targets-anwenden | Fix 5850313 (Pink): die Farbregel des Sweeps gibt es nicht mehr (`measurePink` fehlt im Code), Farben verbietet der Token-Wächter; der Zustand prüfte das Pink schon vorher nicht. |
| budget-targets-bericht | budget-targets-anwenden | Fix 5850313: wie oben. |
| targets-pruefen-uebernommen | targets-pruefen | – (sx9v5): dieselbe Liste. |
| targets-pruefen-nicht-neu-gelesen | targets-pruefen | – (sx9v5): Hinweis oben nicht mehr besucht. |
| kategorien-deaktiviert | kategorien | – (sn2sn): dieselbe Seite. |
| kategorien-gruppe-deaktiviert | kategorien | – (nyx75). |
| kategorien-gruppe-bearbeiten | kategorien-bearbeiten | – (nyx75): dasselbe Panel/Sheet. |
| kategorien-nicht-neu-geladen | kategorien | – (sx9v5). |
| kategorien-fehler-reihenfolge | kategorien | – (sx9v5). |
| kassenbuch-alle-konten | kassenbuch-grosse-schrift (erweitert) | Fix 38f2118, Bug: Gesamtsicht mit Konto-Spalte, die große Schrift macht das Fenster schmal. Gegenprobe (siehe unten): der gestrichene Zustand wurde mit zurückgedrehtem Fix nicht rot, der bleibende auch nicht; den Fix belegen `src/Tests/LedgerVisibleColumnsTests.fs`. |
| kassenbuch-filter-zeitraum | kassenbuch-filter-kategorie | –: dasselbe Filter-Sheet. |
| kassenbuch-filter-sheet | kassenbuch-filter-kategorie | – (d9z3n): dasselbe Sheet, dessen Startansicht nicht mehr besucht wird. |
| kassenbuch-filter-gesetzt | kassenbuch-handy-gescrollt | – (d9z3n): Chip-Zeile unter Suche und Filter-Knopf, mit einem statt drei Chips. |
| kassenbuch-ausgegraut-handy | kassenbuch-ausgegraut (erweitert) | Bug ledger-dn4vy: derselbe Zustand jetzt auch bei 412 px; Gegenprobe rot. |
| kassenbuch-detail-memo | – | – (x045q): Lage nicht mehr besucht (Memo-Editor bei 412 und 1440 px). Nächste Verwandte auf /ledger: `kassenbuch-betrag-feldfehler` (Editor ersetzt den Inhalt des Detail-Sheets, mit Tastatur, nur 412) und `kassenbuch-erfassen-panel` (Formular im Panel, 1440). Billig mittragen geht nicht: die bleibenden Detail-Zustände (`kassenbuch-detail`, `kassenbuch-kategorie-rueckgaengig`) messen das Detail selbst, der Editor ersetzte es; `kassenbuch-detail` tragen zudem vier Gegenbeweise. Steht auf der Prüfliste. |
| kassenbuch-aufteilen | kassenbuch-betrag-feldfehler (/ledger, Editor im Detail-Sheet mit Tastatur) | – (j6dnj): derselbe Split-Editor mit Tastaturprüfung steht in `durchgehen-aufteilen-editor` (/review). |
| kassenbuch-aufteilen-ungueltig | durchgehen-aufteilen-editor (erweitert) | Review-Fund ledger-ng110: dieselben Schritte (unlesbarer Zeilenbetrag, `input-invalid`, `aria-invalid`, Satz über `aria-describedby`) laufen beim Herstellen des Editors im Durchgehen, derselbe Baustein im selben Sheet bzw. Panel; Invariante 14 greift dort jetzt bei 412 und 1440 px. Seite ist /review statt /ledger. |
| kassenbuch-aufteilen-speicherfehler | kassenbuch-betrag-feldfehler | – (ng110, bh4kx): rote Zeile über „Speichern“ im Fuß des Sheets. |
| kassenbuch-betrag | kassenbuch-betrag-feldfehler | – (m7mye): dasselbe Sheet. |
| kassenbuch-betrag-eingabefehler | kassenbuch-betrag-feldfehler (erweitert) | Bug ledger-q42pg, design-system-ak97z: dieselben Fokus-Prüfungen laufen jetzt beim Herstellen von `betrag-feldfehler`; Gegenproben rot. Der Feldfehler steht danach nicht mehr, Invariante 14 verliert diesen Zustand. |
| kassenbuch-betrag-dialog | kassenbuch-payee-auswahl-pc | – (m7mye): Dialog über der Liste mit Panel rechts. |
| kassenbuch-aufteilen-panel | kassenbuch-erfassen-panel | – (gy77x): Formular im Panel mit Fuß. |
| kassenbuch-payee-auswahl | kassenbuch-filter-kategorie (Auswahl ersetzt den Inhalt des Sheets auf /ledger am Handy) | – (fxt09): der Payee-Picker selbst steht weiter in `kassenbuch-payee-auswahl-pc` (Dialog am PC). |
| kassenbuch-detail-ohne-payee | kassenbuch-detail | – (pkrwd). |
| kassenbuch-erfassen | kassenbuch-erfassen-feldfehler (erweitert) | Bug design-system-ak97z: die Fokus-Prüfung bei Einnahme und Ausgabe läuft dort; Gegenprobe rot. |
| kassenbuch-erfassen-memo-unter-datum | kassenbuch-erfassen-feldfehler (erweitert) | Bug ledger-yhemh: dieselbe Prüfung der Rechtecke läuft dort; Gegenprobe rot. |
| kassenbuch-erfassen-kategorie | kassenbuch-filter-kategorie, kassenbuch-erfassen-feldfehler | – (ea70s): Auswahl ersetzt den Inhalt des Sheets auf /ledger am Handy; `erfassen-feldfehler` öffnet die Konto-Auswahl derselben Neuen Buchung. |
| kassenbuch-erfassen-konto | kassenbuch-erfassen-feldfehler (erweitert) | – (ea70s): die Konto-Auswahl öffnet dort beim Herstellen. |
| kassenbuch-erfassen-konten-laden | kassenbuch-erfassen-feldfehler (erweitert) | Bug ledger-vf6z5: derselbe Ladetext wird beim Herstellen abgewartet, die Budget-Konten antworten erst danach; Gegenprobe rot wie der alte Zustand. |
| kassenbuch-detail-kategorie | kassenbuch-filter-kategorie | – (ea70s): Auswahl ersetzt den Inhalt des Sheets auf /ledger am Handy. |
| kassenbuch-aufgeteilt-rueckgaengig | kassenbuch-kategorie-rueckgaengig | – (p5y9s): Zeile mit „Rückgängig“ im Detail. |
| kassenbuch-kategorie-fehler-feld | kassenbuch-kategorie-rueckgaengig | – (p5y9s). |
| kassenbuch-memo-rueckgaengig | kassenbuch-kategorie-rueckgaengig | – (enjex). |
| kassenbuch-betrag-rueckgaengig | kassenbuch-kategorie-rueckgaengig | – (enjex). |
| kassenbuch-lena-gewechselt | kassenbuch-kategorie-rueckgaengig | – (enjex). |
| kassenbuch-lena-fremdes-flag | kassenbuch-kategorie-rueckgaengig | – (enjex). |
| kassenbuch-geloescht-zeile | – | – (k68sd): Lage auf /ledger nicht mehr besucht. Nächster Verwandter: `regeln-geloescht` (Zeile „gelöscht · Rückgängig“ am Platz, /ledger/rules). Nicht unter den fünf riskantesten: die Zeile ist ein Baustein, den `regeln-geloescht` bei 412 und 1440 misst. |
| kassenbuch-leiste-3-geprueft | kassenbuch-leiste-geprueft | – (gwr9j). |
| kassenbuch-leiste-spiegel-fehler | kassenbuch-leiste-geprueft | – (gwr9j). |
| kassenbuch-leiste-angelegt | kassenbuch-leiste-geprueft | – (gwr9j). |
| kassenbuch-auswahl-meldung | kassenbuch-auswahl-handy, kassenbuch-leiste-geprueft | – (gwr9j): Auswahl-Leiste und Meldungsleiste je einzeln. |
| kassenbuch-regel-angebot | kassenbuch-kategorie-rueckgaengig | – (hg5m5). |
| kassenbuch-regel-formular | kassenbuch-betrag-feldfehler | – (hg5m5): Formular ersetzt den Inhalt des Detail-Sheets auf /ledger; dasselbe Regel-Formular als Sheet in `durchgehen-regel` (/review). |
| kassenbuch-regel-panel | kassenbuch-erfassen-panel | – (hg5m5): Formular im Panel. |
| kassenbuch-auswahl-pc | kassenbuch-auswahl-popover, kassenbuch-grosse-schrift | – (cnaz3): Auswahl am PC. |
| kassenbuch-sortieren | kassenbuch-filter-kategorie | – (skpcx): dasselbe Sheet (Kommentar in `LedgerSortSheetTests.fs` nachgezogen). |
| kassenbuch-viele-konten | kassenbuch-grosse-schrift (erweitert) | – (qns4j). |
| kassenbuch-viele-konten-auswahl | kassenbuch-grosse-schrift (erweitert) | –: Auswahl-Leiste bei 30 Konten, jetzt mit großer Schrift. |
| kassenbuch-nach-spiegel | kassenbuch-spiegel-laeuft | –. |
| kassenbuch-kontostaende-veraltet | kassenbuch-spiegel-laeuft | – (pfhdq): Hinweis über der Liste nach dem Spiegel. |
| einstellungen-gespeichert | einstellungen | – (vwhfm). |
| einstellungen-ing | einstellungen-ing-bearbeiten | – (n4z2a). |
| einstellungen-ing-konten | einstellungen-ing-bearbeiten | – (n4z2a). |
| einstellungen-comdirect-bearbeiten | einstellungen-ing-bearbeiten, einstellungen-sync-bearbeiten | – (kqj13), `oneRow`: Grund siehe unten. |
| einstellungen-ing-sperre | einstellungen-ing-fehler | – (n4z2a). |
| einstellungen-ing-ohne-dienst | einstellungen | – (n4z2a). |
| regeln-geloescht-fehler | regeln-geloescht | – (t6j00). |
| uebersicht-zu-tun | uebersicht-zu-tun-minus | – (s1weh): „Zu tun“ mit einem Eintrag statt allen Arten. |
| uebersicht-ing-gesperrt | uebersicht-zu-tun-minus | – (kxjj1). |
| durchgehen-karte-lena | durchgehen-karte | – (gy77x). |
| durchgehen-amazon | durchgehen-memo-lang | – (s2cg3): Karte scrollt in sich. |
| durchgehen-amazon-niedrig | durchgehen-memo-lang | – (s2cg3). |
| durchgehen-memo-kurz | durchgehen-memo-lang | – (wg42w). |
| durchgehen-memo-mittel | durchgehen-memo-lang | – (wg42w). |
| durchgehen-aufteilen-gesperrt | durchgehen-karte | – (cyd1t). |
| durchgehen-aufgeteilt | durchgehen-karte | –. |
| durchgehen-duplikat | durchgehen-karte | –. |
| durchgehen-letzte-aktion | durchgehen-karte | – (pz5wv). |
| durchgehen-kategorie-feld | durchgehen-karte | – (mf2bg). |
| durchgehen-fehler | durchgehen-karte | – (pz5wv). |
| durchgehen-ende | durchgehen-karte | –. |
| durchgehen-details-memo | durchgehen-details-payee | – (x045q): dieselben „Details“; Memo-Editor mit Tastatur nicht mehr besucht. |
| durchgehen-details-payee-karte | durchgehen-details-payee (erweitert) | Bug ledger-hme9k: der Weg über den Payee der Karte neben den Details wird bei 1440 px beim Herstellen gemessen (Invariante 11); Gegenprobe rot wie der alte Zustand. |
| durchgehen-details-regel | durchgehen-details-payee (erweitert) | Bug ledger-hme9k Befund 2: „Regel anlegen“ aus „Details“ wird bei 412 px beim Herstellen gemessen; Gegenprobe rot wie der alte Zustand. |
| uebersicht-grosse-schrift | uebersicht (Nachladen ohne Sprung) | –: große Schrift auf / bewusst aufgegeben, nur noch im Kassenbuch. |
| uebersicht-angepinnt | uebersicht | – (w9yt4): Leer-Karte statt drei Pins. |
| uebersicht-angepinnt-fehler | uebersicht | – (p3sk0). |
| uebersicht-angepinnt-sheet | uebersicht-meldung (PC, Dialog „Angepinnt“), uebersicht-erfassen (Handy, Sheet) | – (w9yt4). |
| abrufen-fertig | abrufen-tan | – (d0fey): dasselbe Sheet „Abrufen“. |
| abrufen-fertig-leiste | uebersicht-meldung | – (ns4re): Meldung in der Leiste am Handy, Toast am PC. |
| abrufen-zwei-banken | abrufen-tan | – (kxjj1). |
| abrufen-ing-abgelehnt | abrufen-tan | –. |
| abrufen-nichts-neues-uebersprungen | abrufen-tan | –. |
| abrufen-problem-leiste | uebersicht-meldung | –. |
| kassenbuch-wartend | kassenbuch | – (d0fey): eine Zeile mehr im selben Kassenbuch. |

Über dem Ziel 60 liegt ein Zustand: `kassenbuch-filter-betrag` (ledger-dn4vy) bleibt. Grund: `kassenbuch-filter-kategorie`
endet in der Kategorie-Suche, die die Betragsfelder im selben Sheet ersetzt, und braucht dieses Ende für die
Tastaturprüfung (erster Treffer im Bild); Invariante 14 misst die Betragsfelder nur, wenn sie am Ende stehen.

### Invarianten (Zähler: Zustände, in denen sie greift, vorher / nachher)

Gemessen mit einem Probe-Lauf über jede Breite jedes Zustands (offene Ebene, sichtbare `thead th`, sticky Elemente,
Felder mit `aria-invalid` oder Fehlerklasse, Handy-Breite, `primary`/`reach`/`keyboard`, `deferred`, `oneRow`, `stays`,
`checks`). Im Lauf vorher brach `budget` bei beiden Breiten an einer Zeitgrenze unter Last ab (Load 6,5), dort zählt er
nicht mit; er trägt 1, 2, 3, 4, 5, 6, 10 und 12 je um eins.

| Inv. | vorher | nachher |
|---|---|---|
| 1 | 162 | 59 |
| 2 | 143 | 52 |
| 3 | 143 | 52 |
| 4 | 162 | 59 |
| 5 | 162 | 59 |
| 6 | 115 | 44 |
| 7 | 70 | 21 |
| 8 | 50 | 19 |
| 9 | 5 | 3 |
| 10 | 162 | 59 |
| 11 | 80 | 29 |
| 12 | 145 | 52 |
| 13 | 6 | 4 |
| 14 | 8 | 7 |
| 15 | 3 | 3 |

Invariante 13 (`oneRow`): nachher `budget-kopf-minus`, `budget-kopf-bb-rechnet`, `einstellungen-ing-bearbeiten`,
`einstellungen-sync-bearbeiten`. Gestrichen: `budget-kopf-minus-gross` (dieselbe `budgetHeadRow` bei 1024 px läuft jetzt
in `budget-kopf-bb-rechnet`) und `einstellungen-comdirect-bearbeiten` (Grund: das Knopfpaar ist dieselbe Funktion mit
`data-form-pair` in `src/Client/Components/Settings/View.fs`, ein Aufruf; zwei Karten mit diesem Paar bleiben unter
`oneRow`; verloren geht der Link „Comdirect API“ im blauen Hinweis).
Invariante 15 (`stays`): alle drei Zustände bleiben. Invariante 14 greift in `budget-ausgleichen`,
`kassenbuch-filter-betrag`, `kassenbuch-erfassen-feldfehler`, `kassenbuch-erfassen-panel-feldfehler`,
`einstellungen-fehler`, `einstellungen-ing-fehler` und `durchgehen-aufteilen-editor`; verloren hat sie nur
`kassenbuch-betrag-eingabefehler` (dessen Fokus-Prüfungen `kassenbuch-betrag-feldfehler` mitträgt, der Feldfehler steht
dort am Ende nicht mehr). Invariante 11 misst zusätzlich zwei Wege beim Herstellen von `durchgehen-details-payee`. Alle 15 Gegenbeweise sind grün (`npm run test:sweeps`, 48 Tests).

### Umzug mit Bugbezug: acht Gegenproben (Doktrin Punkt 8)

Fix lokal zurückgedreht, nur der eine Zustand über `runState` gemessen, danach wiederhergestellt (Datei zurückkopiert,
`touch`):

1. ledger-yhemh, `src/Client/Components/Ledger/View.fs` „grid grid-cols-1 gap-3 md:grid-cols-2“ zurück auf
   „grid grid-cols-2 gap-3“: `kassenbuch-erfassen-feldfehler @ 412` rot („Memo steht am Handy neben dem Datum statt
   darunter“).
2. design-system-ak97z, `directionSegments` (View.fs) mit `KeepsFocus = false`: `kassenbuch-erfassen-feldfehler @ 412`
   rot („verlor bei Einnahme den Fokus“) und `kassenbuch-betrag-feldfehler @ 412` rot (dieselbe Meldung im Sheet „Betrag“).
3. ledger-q42pg/ak97z, „Speichern“ im Sheet „Betrag“ mit `KeepsFocus = false`: `kassenbuch-betrag-feldfehler @ 412` rot
   („verlor beim Speichern den Fokus“).
4. ledger-dn4vy (Fix bb74eaf5), `filtered-out-text` zurück auf `opacity-50`: `kassenbuch-ausgegraut @ 412` rot,
   Invariante 10 (Kontrast 2,23:1, 2,77:1, 3,11:1).
5. ledger-qh9qx (Fix 38f2118), `visibleColumnsWith` nimmt immer die erste Stufe: `kassenbuch-grosse-schrift @ 1440`
   grün, aber auch der gestrichene `kassenbuch-alle-konten` (412 und 1440) und `kassenbuch-viele-konten` grün. Der Sweep
   hat diesen Fix also schon vorher nicht belegt; das tun `src/Tests/LedgerVisibleColumnsTests.fs`.

Iteration 2, je mit dem alten Zustand von 40e32595 unter derselben Änderung verglichen:

6. ledger-hme9k (Fix 4c0981a6), Weg über die Karte: in `ReviewPage` (View.fs) steht `reviewEditors` wieder ohne die
   Bedingung `reviewEditorPlace review = ReviewEditorPlace.OverCard`. `durchgehen-details-payee @ 1440` rot beim
   Herstellen („Payee der Karte neben den Details: [data-layer="dialog"] "Payee" und [data-layer="dialog"] "Payee": 2
   Ebenen offen“), `@ 412` rot in Invariante 11. Alt: `durchgehen-details-payee-karte @ 1440` und
   `durchgehen-details-payee @ 1440` mit derselben Meldung rot.
7. ledger-hme9k Befund 2: das Regel-Sheet über der Karte öffnet wieder auch bei offenen „Details“ (`ruleFormSheet (if
   card.IsSome then openRuleForm else None)` statt mit `&& not review.DetailShown`). Der Fix 4c0981a6 selbst baute das
   Sheet um (Formular als Inhalt des Detail-Sheets); zurückgedreht ist die Bedingung, die heute die zweite Ebene
   verhindert. `durchgehen-details-payee @ 412` rot (zwei Regel-Formulare in zwei offenen Sheets), alt
   `durchgehen-details-regel @ 412` ebenso rot.
8. ledger-vf6z5 (Fix 451f3004, unter ledger-smv1s), `yield` vor den drei Zweigen von `match choice` in `captureAccountList` entfernt
   (FS0020, die Zweige fallen weg): `kassenbuch-erfassen-feldfehler @ 412` rot, Zeitgrenze beim Warten auf
   „Konten werden geladen“; alt `kassenbuch-erfassen-konten-laden @ 412` ebenso rot.

Für ledger-dn4vy (`kassenbuch-filter-betrag`) gibt es keinen Umzug, der Zustand bleibt. Für ledger-ng110 greift
Invariante 14 jetzt in `durchgehen-aufteilen-editor` (Probe-Lauf: Feld mit `aria-invalid` sichtbar bei 412 und 1440).

### Dauer

- Vorher: `npm run test:sweeps` 302 s Wanduhr (266 s laut Runner), 48 Tests grün, der Sweep-Test 116 s. `uptime` davor:
  Load 3,11 3,64 4,31.
- Nachher (Iteration 2, Endstand mit 61 Zuständen): 227 s Wanduhr (195 s laut Runner), 48 Tests grün, der Sweep-Test
  45 s. `uptime` davor: Load 4,82 5,08 5,31. (Iteration 1 mit 60 Zuständen: zweimal 225 s, Load 4,83 und 7,14.)
  Den Rest der Dauer tragen Tasten-Sweep und Gegenbeweise, die unverändert sind.
- `./verify.sh` im Worktree (Iteration 2): `VERIFY: PASS (dotnet 6720 grün, node 443 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, ohne Neustart.

### Für die Prüfliste: fünf gestrichene Zustände mit dem größten Risiko

1. `uebersicht-zu-tun` (Route `/`, Handy 412 px und PC): ein abgeschnittener oder überdeckter Eintrag in „Zu tun“ bei
   vielen Arten von Einträgen und langem Payee, auch der Zähler an der Übersicht in Rail und Seitenleiste.
2. `kassenbuch-detail-memo` und `durchgehen-details-memo` (Route `/ledger` und `/review`, Handy 412 px): „Speichern“ im
   Memo-Editor rutscht bei offener Tastatur und langem Memo unter die Tastatur.
3. `abrufen-fertig`, `abrufen-zwei-banken`, `abrufen-ing-abgelehnt` (Route `/`, Handy und PC): im Ergebnis des Abrufs
   mit zwei Banken oder rotem Grund der ING ist eine Zeile abgeschnitten oder „Jetzt durchgehen“ nicht ohne Scrollen
   erreichbar.
4. `kassenbuch-filter-sheet` und `kassenbuch-filter-gesetzt` (Route `/ledger`, Handy): die Startansicht des
   Filter-Sheets mit Beträgen und Umschalter und drei gesetzte Chips, die umbrechen.
5. `budget-targets-pause-fehler` und `budget-targets-bericht` (Route `/budget`, Handy und PC): im Dialog „Targets
   anwenden“ ein langer Grund nach Pausieren oder der Bericht mit „in YNAB geändert“, abgeschnitten oder seitlich
   scrollend.

### Kann-Zeilen

- Kann-Sammlung infrastructure: `scripts/targets-apply.test.mjs` Zeile 7 nennt noch „die Farbregel desselben Sweeps“
  (ADR 0075); die Farbregel gibt es im Sweep nicht mehr (`measurePink` fehlt). Den Kommentar nachziehen.
- Kann-Sammlung infrastructure: die Live-Region des Teilfehler-Blocks (budgeting-q8m4z) prüft nur `open` von
  `budget-ausgleichen-teilfehler`; das gehört als Aussage über das Markup eher in einen .NET-Test der View.

README: der Abschnitt zum Layout-Sweep nennt jetzt 61 statt 165, alle 15 Invarianten statt neun, und streicht zwei
veraltete Sätze (die eine Ausnahme bei 320 px, die Farbregel `measurePink`, die es im Code nicht mehr gibt).
`npm run check:readme-delta -- --bc infrastructure` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.

### Nachtrag Review-Lauf 2026-12-08 (review-tests)

Die Tabelle oben gilt mit diesen Korrekturen:
- `kassenbuch-aufteilen-ungueltig` (ledger-ng110): Die Prüfungen laufen in `durchgehen-aufteilen-editor`, der Zustand nutzt jetzt `REVIEW_QUEUE.plain` statt `REVIEW_QUEUE.open`. Gegenprobe nachgeholt: Fix 7e77acda zurückgedreht (`AmountError = None` in `src/Client/Components/Ledger/View.fs`), `durchgehen-aufteilen-editor @ 412` rot mit „Bug ledger-ng110: unlesbarer Zeilenbetrag ohne aria-invalid“; ohne den Satz im DS-Baustein (`SplitEditor.fs`) rot mit „… fehlt „Betrag nicht lesbar, etwa 12,50““.
- `kassenbuch-aufteilen-speicherfehler` (ledger-ng110, derselbe Fix, oben als „–“ geführt): Bugbezug. Mitgetragen in `durchgehen-aufteilen-editor`: abgelehntes Speichern beim Herstellen, Meldung genau einmal im Editor, kein Toast und keine Leiste, bei 412 und 1440 px. Gegenprobe: `splitSaveFailed` in `State.fs` nur mit Toast, rot mit „abgelehntes Speichern steht nicht im Split-Editor“; mit Toast zusätzlich rot mit „Speicherfehler 2-mal statt einmal“.
- `kassenbuch-betrag-eingabefehler` (ledger-q42pg): Die Fokus-Prüfungen laufen in `kassenbuch-betrag-feldfehler`. Der Teil „Meldung rollt bei offener Tastatur ins Bild“ gilt nur noch im Erfassen-Sheet (`kassenbuch-erfassen-feldfehler`), weil `kassenbuch-betrag-feldfehler` ohne Feldfehler endet. Bewusst aufgegeben für das Sheet „Betrag“.
- `durchgehen-details-payee-karte` und `durchgehen-details-regel` (ledger-hme9k): Beide Wege messen beim Herstellen von `durchgehen-details-payee` nur Invariante 11 (eine Ebene). Die übrigen Invarianten, die die gestrichenen Zustände maßen (Trefferflächen, Abschneiden, Erreichbarkeit von „Regel anlegen“), gelten für diese Lagen nicht mehr.
- Damit hat jeder Umzug mit Bugbezug eine Gegenprobe mit zurückgedrehtem Fix (qh9qx mit dem Befund, dass der Sweep den Fix nie zeigte).
- Wartebedingungen mit Bugbezug werfen jetzt eine eigene Meldung mit Bug-Id (`orFail`), `sweep` hängt bei einer Zeitgrenze die erste „waiting for“-Zeile an (`errorLine` in `scripts/layout-invariants.mjs`, neuer Werkzeug-Test; `npm run test:sweeps` hat damit 49 Tests).
- Tote Reste entfernt: sechs Einträge in `REVIEW_QUEUE`, drei Optionen von `mockLedger` samt Zweigen in `ledgerEntries`.

