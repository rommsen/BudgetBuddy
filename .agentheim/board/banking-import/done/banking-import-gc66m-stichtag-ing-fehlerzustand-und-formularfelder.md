---
id: banking-import-gc66m
title: "Karte ING: ungültiger Stichtag zeigt den Fehlerzustand, Formularfelder einheitlich und zugänglich"
status: done
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [bestandsreview, einstellungen, ing, comdirect, client, design-system, handy, pc]
related_adrs: ["0087", "0102"]
related_research: []
prior_art: [banking-import-n4z2a, banking-import-jjwms]
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G3 (`.agentheim/knowledge/reviews/2026-12-12-banking-import.md`).
Im Feld „Ab (Stichtag)“ einer ING-Karte steht `Invalid = false` fest, und `InvalidDate` wird verworfen
(`Settings/View.fs:1063`): ein falsch getipptes Datum bleibt ohne Fehlerzustand stehen, „Konten speichern“ speichert
still den alten Stichtag (Styleguide §2 Datumsfeld: ungültige Eingabe zeigt den Fehlerzustand mit „Datum als
TT.MM.JJJJ“). Dazu sind die Felder beider Karten uneinheitlich: die Comdirect-Felder und der Stichtag haben keinen
zugänglichen Namen (§5 `groupFor`), „gesetzt“ steht mal als Platzhalter, mal als Hilfetext, ein fehlendes Geheimnis
mal als „–“, mal als „—“ (§8 Konsistente Begriffe).

## What
**Stichtag mit Fehlerzustand**
- `IngAccountDraft` merkt sich einen ungültigen Stichtag (etwa `StartDateInvalid: bool`, Vorbild
  `DateDraftFromInvalid` im Kassenbuch, `Ledger/State.fs:2775`). `SetIngAccountStartDate` nimmt den `DateEntry`
  entgegen; die View reicht `Invalid` aus dem Entwurf an `DateField.view`.
- Solange ein gewähltes Konto (`Chosen`) einen ungültigen Stichtag hat, ist „Konten speichern“ gesperrt; die Sperre ist
  eine reine Funktion, die View und `update` teilen (Vorbild `comdirectTestLocked`). `SaveIngAccounts` tut dann nichts.
  Ein ungültiger Stichtag an einem nicht gewählten Konto sperrt nicht.

**Zugängliche Namen**
- `DateFieldProps` bekommt `Id: string option`, das an das Textfeld geht (DS-Baustein `src/Client/DesignSystem/DateField.fs`,
  alle Aufrufer ziehen `Id = None` nach). Die ING-Karte hängt den Stichtag über `Input.groupFor` mit einer Id je IBAN an.
- Die fünf Felder der Comdirect-Karte (`View.fs:815` bis `838`) gehen über `Input.groupFor` mit `Id` wie die ING-Karte.
  Die Zeile dazu in der Kann-Sammlung banking-import-asr13 („Felder über `Input.group` sind nicht per `for` …“) wird beim
  Integrieren gestrichen, soweit sie diese Karte betrifft.

**Einheitliche Texte (Entscheidungen Roman, 2026-12-12)**
- Beide Karten zeigen unter einem gesetzten Geheimnis-Feld den bleibenden Hilfetext „Gesetzt. Leer lassen, um den Wert
  zu behalten“ (heute `credentialGroup` der Comdirect-Karte), keinen Platzhalter „gesetzt, leer lassen zum Behalten“.
  In der ING-Karte entfällt „Leer lassen heißt: das gespeicherte Passwort bleibt.“; „Gespeichert wird verschlüsselt.“
  bleibt als eigener Satz.
- Ein fehlendes Geheimnis zeigt in beiden Karten `secretStatus` („—“), die ING-Karte nutzt die Funktion mit.
- Die Zeile „Authentifizierung“ der Comdirect-Karte (`View.fs:760`) entfällt.
- „Comdirect-Verbindung“ und „ING-Verbindung“ mit Bindestrich, auch im `aria-label` (`View.fs:740`, `924`, `1183`).

**Plakette „Nicht verbunden“ (Entscheidung Roman, 2026-12-12)**
- Sind Comdirect-Zugangsdaten und Konto-Id gesetzt und die Verbindung ist `BankDisconnected`, steht „Nicht verbunden“
  gelb (`Badge.warning`), ohne Einrichtung grau wie heute. Die Wahl ist eine reine Funktion (Stand und „eingerichtet“
  hinein, Ton heraus), `BankConnectionBadge.view` bekommt dafür „eingerichtet“ mit. Die Styleguide-Seite zeigt beide
  Fälle.

**Token statt roher Klassen**
- Der Kopf der ING-Karte (`View.fs:923`) nutzt `cardHead` (um Id und `tabIndex` erweitert) statt eines Nachbaus.
- „ING-Abruf auf diesem Server nicht eingerichtet.“ (`View.fs:1199`) mit Tokens statt `p-4 text-sm text-text-secondary`.

## Acceptance criteria
- [ ] Kaputt (Client-`update` unter .NET): GIVEN die Kontenwahl der ING mit einem gewählten Konto, WHEN der Stichtag
      ungültig getippt wird (`InvalidDate`), THEN ist der Entwurf als ungültig markiert und „Konten speichern“
      gesperrt; `SaveIngAccounts` ruft den Port nicht. Rot vor dem Fix.
- [ ] Intakt: GIVEN danach ein gültiges Datum oder ein leeres Feld, THEN ist die Markierung weg und das Speichern geht
      wie heute (ein leerer Stichtag wird weiter vom Server abgelehnt). Ein ungültiger Stichtag an einem nicht gewählten
      Konto sperrt nicht.
- [ ] Reine Sperrfunktion für „Konten speichern“, von View und `update` genutzt, mit Test für die Fälle oben.
- [ ] `DateFieldProps.Id` landet am Textfeld; der Stichtag jedes ING-Kontos und die fünf Comdirect-Felder haben ein
      Label, das per `for` auf ihr Feld zeigt (Test der reinen Teile oder Erweiterung eines bestehenden Sweep-Zustands
      der Einstellungen; kein neuer Browser-Test je Feld).
- [ ] Reine Funktion für den Ton der Plakette: verbunden grün, TAN offen gelb, nicht verbunden mit Einrichtung gelb,
      ohne Einrichtung grau; Test für alle vier Fälle.
- [ ] Beide Karten: Hilfetext „Gesetzt. Leer lassen, um den Wert zu behalten“ unter gesetzten Feldern, kein Platzhalter
      „gesetzt, …“, fehlendes Geheimnis „—“, keine Zeile „Authentifizierung“, Titel mit Bindestrich. [human-eye]
- [ ] `npm run test:sweeps` läuft einmal im Verifier (sichtbare UI-Änderung, CLAUDE.md Gate); die Zustände der
      Einstellungen (`einstellungen-*`) bleiben grün.
- [ ] README banking-import nennt den Fehlerzustand des Stichtags und die gelbe Plakette mit Einrichtung;
      `npm run check:readme-delta` endet mit Exit 0. Ändert sich ein DS-Baustein (`DateField.Id`), nennt die README
      design-system das ebenfalls, und `standards/frontend/styleguide.md` §2/§5 wird nachgezogen, wo er die Props nennt.
- [ ] Route `/settings`, Handy 412 px und PC, Karte ING mit offener Kontenwahl: ein Stichtag „31.02.2026“ zeigt rot
      „Datum als TT.MM.JJJJ“ am Feld, „Konten speichern“ ist gesperrt. [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-12. Quelle: Bestandsreview `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`, G3.
- Keine Skizze: alle Änderungen folgen vorhandenen Bausteinen und Regeln des Styleguides (§2 Datumsfeld, §5
  `groupFor`, §8 Begriffe). Die Texte sind Entscheidungen Roman vom 2026-12-12.
- Bekannt aus der Kann-Sammlung: der Hilfetext von `Input.group` hat 3,23:1 Kontrast (Ausnahme im Sweep-Zustand
  `einstellungen-fehler`). Die Task ändert daran nichts; der Text steht danach in beiden Karten.
- „eingerichtet“ für die Plakette: dieselbe Bedingung wie der Kopf „Eingerichtet“ der Comdirect-Karte (`isConfigured`)
  oder wie `fetchSubtitle`; keine dritte Fassung erfinden.
- Prüfliste nach dem Bau: Punkt (a) für Stichtag und Plakette.

## Verifier note (iteration 1)
REASONS:
- AC „`npm run test:sweeps` … `einstellungen-*` bleiben grün“ ist nur erreicht, weil der Zustand umgestellt wurde, und das verdeckt eine echte Layout-Regression. Invariante 7 (`scripts/layout-invariants.mjs:421`, „Primärknopf ohne Scrollen erreichbar“) war im ersten Sweep-Lauf rot für `einstellungen-ing-bearbeiten @ 1280 px`: „Zugangsdaten speichern“ lag bei 879,5 bis 921,5 px, unter dem Bildrand bei 900 px, wegen der zwei neuen Hilfetexte. Statt das Layout zu beheben, scrollt der Zustand nach dem Klick auf „Bearbeiten“ die Karte nach oben (`scripts/layout-states.mjs:1960-1964`, `scrollIntoView({ block: "start" })`). Die App scrollt beim Öffnen von „Bearbeiten“ nicht; wer am PC mit 900 px Höhe klickt, hat den Hauptknopf weiter 22 px unter dem Rand. Das ist Umgehen statt Beheben (CLAUDE.md, Gate).
- Nebenbefund: `.agentheim/knowledge/contexts/ledger/README.md:289` (Bullet „Zu tun (Übersicht)“) sagt weiter, der Fokus gehe auf den Kopf "ING Verbindung"; der Code heißt jetzt „ING-Verbindung“. Kein README_DELTA für ledger.
- Nebenbefund: dass das Label „Ab (Stichtag)“ per `for` auf das Feld zeigt, belegt kein eingecheckter Test (nur `ingStartDateFieldId`). Bliebe `Id = props.Id` in `src/Client/DesignSystem/DateField.fs:175` weg, würde nichts rot.
SUGGESTED_FIX: Den Scroll in `einstellungen-ing-bearbeiten` zurücknehmen und die Ursache beheben: entweder das ING-Formular kompakter machen, damit das Knopfpaar bei 1280 × 900 von der Lage nach dem Klick aus im Bild bleibt, oder beim Öffnen von „Bearbeiten“ in der App das Formular samt Knopfpaar ins Bild holen. Falls Roman den Überstand ausdrücklich hinnimmt, muss diese Abweichung mit Grund in der Task stehen. Dazu ein ledger-README-Delta (Zeile 289 auf „ING-Verbindung“) und die Verbindung Label zu Stichtag-Feld in einem bestehenden Zustand oder Test per `getByLabel` prüfen.
ITERATION_HINT: likely-fixable

## Outcome

Ein ungültig getippter Stichtag einer ING-Karte zeigt jetzt den Fehlerzustand. Beide Karten haben zugängliche und einheitliche Formularfelder, und die Plakette „Nicht verbunden“ ist gelb, wenn Comdirect eingerichtet ist. „Bearbeiten“ der ING-Karte rollt die Karte ins Bild, damit das Formular samt Knopfpaar ganz zu sehen ist (Iteration 2, Verifier-Fund).

**Stichtag mit Fehlerzustand**
- Neues Feld `IngAccountDraft.StartDateInvalid`. `SetIngAccountStartDate` trägt jetzt den `DateEntry` (`src/Client/Components/Settings/Types.fs`, `State.fs`).
- `InvalidDate` setzt die Markierung, `StartDate` behält den letzten gültigen Wert. Ein gültiges Datum oder ein leeres Feld nimmt die Markierung weg.
- Die reine Sperre `ingAccountsSaveLocked` (Types.fs) greift nur bei Konten mit Häkchen. `update` weist `SaveIngAccounts` mit ihr ab (kein Cmd), die View sperrt mit ihr „Konten speichern“ (`ingPickForm`).
- Die View gibt `Invalid = draft.StartDateInvalid` an `DateField.view`.
- Tests: `src/Tests/SettingsIngCardTests.fs`, testList „Einstellungen: Karte ING, ungültiger Stichtag“: kaputt, intakt mit gültigem Datum, intakt mit leerem Feld, nicht gewähltes Konto, Tabelle der Sperrfunktion, Id je IBAN. Mit zurückgenommener Änderung in `update` waren 2 davon rot, darunter „Kaputt“.

**Zugängliche Namen**
- `DateFieldProps.Id` geht an das Textfeld (`src/Client/DesignSystem/DateField.fs`). Alle übrigen Aufrufer geben `Id = None` (Kassenbuch zweimal, Target-Formular, Styleguide).
- Neu im DS: `Input.groupForProps fieldId props`. Das ist `groupFor` mit Pflichtmarke, Erklärsatz und Fehler (`src/Client/DesignSystem/Input.fs`).
- Der Stichtag hängt über `Input.groupFor (ingStartDateFieldId iban)`. Die Id hat keinen Leerraum („ing-start-DE…“).
- Die fünf Comdirect-Felder tragen die Ids `comdirect-client-id`, `comdirect-client-secret`, `comdirect-user`, `comdirect-pin` und `comdirect-account-id` und hängen über `groupForProps`.
- Browser-Beleg Comdirect: Der bestehende Test `[flow:zugangsdaten-speichern]` in `scripts/settings-secrets.test.mjs` prüft alle fünf Felder per `getByLabel`. Der Test ist erweitert, nicht neu.
- Browser-Beleg Stichtag (Iteration 2): Der bestehende Test `[fokus] Karte ING am Handy …` in derselben Datei ist erweitert. Nach „Abbrechen“ und „Verbindung testen“ öffnet sich die Kontenwahl.
  - `getByLabel("Ab (Stichtag)", { exact: true })` liefert die Felder `ing-start-DE00000000000000004711` und `ing-start-DE00000000000000000815`.
  - Ein Tipp aufs zweite Label fokussiert das zweite Feld.
  - Gegenprobe: Ohne `Id = props.Id` in `DateField.fs` war der Test rot.

**Einheitliche Texte**
- In beiden Karten steht unter einem gesetzten Feld der Hilfetext „Gesetzt. Leer lassen, um den Wert zu behalten“ (`keepSecretHint`).
- In der ING-Karte sind die Platzhalter „gesetzt, leer lassen zum Behalten“ entfernt. Unter den Feldern steht nur noch „Gespeichert wird verschlüsselt.“.
- Ein fehlendes Geheimnis zeigt in der ING-Karte über `secretStatus` „—“.
- Die Zeile „Authentifizierung“ ist entfernt.
- Die Titel heißen „Comdirect-Verbindung“ und „ING-Verbindung“, beim ING-Abschnitt auch im `aria-label`. Die Locators in `scripts/settings-secrets.test.mjs` und `scripts/layout-states.mjs` sind angepasst.

**Plakette**
- Neue reine Funktion `BankConnectionBadge.tone status setUp`. `BankConnectionBadge.view` bekommt `setUp` als ersten Parameter.
- „Eingerichtet“ prüft `BankConnectionBadge.comdirectSetUp`. Das ist die Bedingung, die vorher in `fetchSubtitle` stand. Sie ist ausgelagert, und `fetchSubtitle` ruft sie jetzt selbst auf (`src/Client/Components/Fetch/Types.fs`). Es gibt keine dritte Fassung.
- Die Karte fragt die Bedingung über `Settings.Types.comdirectSetUp model` ab. Die Styleguide-Seite zeigt „Nicht verbunden“ mit und ohne Einrichtung.
- Tests: `src/Tests/SettingsComdirectLockTests.fs`, testList „Einstellungen: Ton der Plakette Bankverbindung“ (die vier Fälle und die Bedingung „eingerichtet“).

**„Bearbeiten“ rollt die ING-Karte ins Bild (Iteration 2, Prüfliste Punkt b)**
- Das Problem: Mit den zwei Hilfetexten (Entscheidung Roman, bleiben) lag „Zugangsdaten speichern“ nach „Bearbeiten“ bei 1280 × 900 rund 22 px unter dem Rand (Invariante 7).
- Gewählter Weg: Ich nutze das vorhandene Muster des Sprungs aus „Zu tun“ wieder. `StartEditing IngSection` setzt `RevealIngCard` (`State.fs`). `IngCardSection` rollt die Karte dann an den oberen Rand (`scroll-mt-20`) und setzt den Fokus auf ihren Kopf „ING-Verbindung“. Danach setzt `IngCardRevealed` den Wert zurück.
- Gründe:
  - Das Muster gibt es schon, und es ist unter .NET prüfbar (Zustand im Modell, kein neuer Effekt).
  - Den Fokus braucht es ohnehin: Der Knopf „Bearbeiten“ verschwindet beim Öffnen, ohne neues Ziel fiele der Fokus auf `body`.
  - Ein kompakteres Formular hätte die entschiedenen Texte oder die Abstände des DS angetastet.
- Zum Abwägen für Roman: Die Karte springt nach oben, auch wenn das Formular schon ganz zu sehen wäre. Die Alternative wäre ein Rollen um nur so viel wie nötig (`block: "nearest"`), dafür bräuchte die Karte zwei Rollarten.
- Ein abgewiesenes „Bearbeiten“ (ein Aufruf der Karte läuft) rollt nicht. „Bearbeiten“ anderer Karten rollt die ING-Karte nicht.
- Test: `SettingsIngCardTests.fs`, „„Bearbeiten“ der Karte ING rollt die Karte ins Bild, ein abgewiesenes „Bearbeiten“ nicht“. Ohne die Änderung in `update` war er rot.
- Der Sweep-Zustand `einstellungen-ing-bearbeiten` ist wieder ohne Umweg: kein `scrollIntoView` mehr in `scripts/layout-states.mjs`, nur der normale Klick.

**Token statt roher Klassen**
- Der Kopf der ING-Karte ist der gemeinsame Kartenkopf `cardHeadWith` (mit Id und `tabIndex -1`). `cardHead` nutzt ihn auch.
- „ING-Abruf auf diesem Server nicht eingerichtet.“ nutzt `Tokens.Padding.md`, `Tokens.FontSizes.sm` und `Tokens.Colors.textSecondary`.

**Styleguide**: In `standards/frontend/styleguide.md` nennt §2 (Datumsfeld) jetzt `Id` und die Regel „`Invalid` aus dem Zustand, nie fest `false`“. §5 (Input) nennt `groupForProps`.

**Gate (Iteration 2)**
- `./verify.sh`: `VERIFY: PASS` (dotnet 7149 grün, node 465 grün), Endstand
- `npm run test:sweeps`: 57 grün, 0 rot. Darin `einstellungen-ing-bearbeiten` bei 412 und 1280 px ohne Verletzung, mit dem normalen Klickpfad.

**Sichtprüfung (Iteration 1, Scratchpad)**:
- /private/tmp/claude-501/s/919206420154/scratchpad/gc66m-shots/ing-stichtag-ungueltig-412.png: rot „Datum als TT.MM.JJJJ“ am Feld, „Konten speichern“ gesperrt.
- /private/tmp/claude-501/s/919206420154/scratchpad/gc66m-shots/comdirect-lesen-1440.png: Plakette gelb, keine Zeile „Authentifizierung“.
- /private/tmp/claude-501/s/919206420154/scratchpad/gc66m-shots/comdirect-bearbeiten-412.png und /private/tmp/claude-501/s/919206420154/scratchpad/gc66m-shots/ing-bearbeiten-412.png: der Hilfetext in beiden Karten.

**README_DELTA (banking-import)**: `npm run check:readme-delta -- --bc banking-import` endet mit Exit 0 (in Iteration 2 neu geprüft, mit dem Satz zu „Bearbeiten“). Es gibt keine Handänderungen.

**Delta für die README design-system** (außerhalb meines BC, für den Conductor; `npm run check:readme-delta -- --bc design-system` endet mit Exit 0):
(beim Integrieren angewendet)

**Delta für die README ledger** (Bullet „Zu tun (Übersicht)“: „ING Verbindung“ wird „ING-Verbindung“, sonst unverändert; `npm run check:readme-delta -- --bc ledger` endet mit Exit 0):
(beim Integrieren angewendet)

**Kann-Sammlung**
- In banking-import-asr13 die Zeile „Felder über `Input.group` sind nicht per `for` …“ beim Integrieren streichen, soweit sie die Karte Comdirect betrifft.
- Die YNAB-Karte (`credentialGroupWithError`) und die übrigen Aufrufer von `Input.group` sind unverändert.
- Weiter offen: Das ungültige `DateField` setzt `input-invalid-edge` ohne `aria-invalid`.

**Merge-Hinweis**
- In `BankConnectionBadge.fs` ist nur `view` geändert, `comdirectSetUp` und `tone` sind neu. Die Texte „Nächster Sync …“ (banking-import-zm271) habe ich nicht angefasst.
- In `Fetch/Types.fs` ist nur der Comdirect-Teil von `fetchSubtitle` geändert.
