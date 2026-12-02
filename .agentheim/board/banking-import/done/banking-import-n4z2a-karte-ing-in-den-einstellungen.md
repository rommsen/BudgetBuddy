---
id: banking-import-n4z2a
title: "Karte ING in den Einstellungen: Zugangsdaten, Verbindungstest, zwei Konten mit YNAB-Ziel und Stichtag, Sperrhinweis; „Automatisch abrufen“ gilt für beide Banken"
status: done
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-jjwms, banking-import-t7adz]
blocks: []
tags: [fints, ing, settings, client, ui, skizze]
related_adrs: [0102, 0098, 0087]
related_research: []
prior_art: [banking-import-vwhfm, banking-import-t4raw]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). Roman (2026-11-22): Einrichtung über eine Karte ING wie die Karte Comdirect:
Benutzer und Passwort verschlüsselt gespeichert, Verbindungstest, danach aus den Konten der ING zwei auswählen, je mit
YNAB-Zielkonto und Stichtag. Die Server-Endpunkte kommen aus banking-import-jjwms.

## What
Vorlage ist die Karte Comdirect (`src/Client/Components/Settings/View.fs`, `comdirectSettingsCard`), Rückmeldung wie
banking-import-vwhfm (ADR 0098, Styleguide §7.13): kein Toast, höchstens eine Rückmeldung, Fehler rot am Feld.
- Kopf „ING Verbindung“ mit „Eingerichtet“, wenn Kennung und PIN gesetzt sind.
- Lesen: Zeilen „Benutzer“ und „Passwort“ mit gesetzt/nicht gesetzt (nie der Wert), „Bearbeiten“ und „Verbindung testen“.
- Bearbeiten: Kennung (`Input.textSimple`) und Passwort (`Input.password`), „Zugangsdaten speichern“. Fehler des Servers
  (PIN 5 bis 64, leere Kennung) am Feld (`Input.groupWithError`), das Feld nennt der Server.
- Verbindungstest: Erfolg zeigt die Kontenliste (nur Konten mit HKCAZ), Fehler rot im Block der Karte
  (`ErrorDisplay.inline'`), mit der Meldung aus banking-import-jjwms.
- Konten: höchstens zwei, je Konto Auswahl aus der Kontenliste (Produkt und „…<letzte vier der IBAN>“), YNAB-Zielkonto
  (`Input.searchableSelect` mit Saldo, §7.5) und Stichtag (`DateField`), „Konten speichern“; Fehler am Feld.
- Sperrhinweis nach Ablehnung: `ErrorDisplay.notice` mit der Meldung der Sperre (Zustand der Seite, keine Meldung, §7.13).
- Ohne Sidecar auf dem Server: Hinweis „ING-Abruf auf diesem Server nicht eingerichtet“, keine Eingaben.
- „Automatisch abrufen“ (Schalter und „Alle“) gilt für beide Banken und steht nicht mehr in der Karte Comdirect. Wohin er
  wandert, legt die Skizze fest.

## Skizze (freigegeben)
Freigegeben von Roman am 2026-12-02. Artifact (nur für den Conductor): https://claude.ai/artifact/2puWp4wrpZxDQ1oGMFQPZ2.
Dateien im Repo: `docs/ux/banking-import/skizze-ing/` (je Board die `.dc.html` und ein PNG, `canvas.json` mit den Annahmen
und dem Abgleich als Zetteln, `bb/` mit Screenshots von BB heute). Board 1 (`Main.dc.html`) ist bedienbar und hat drei
Zustände (Lesen, Bearbeiten, Konten wählen); das PNG zeigt nur „Lesen nach dem Speichern“, die anderen stehen im HTML.
Jede Abweichung von der Skizze steht im Outcome mit Grund; ein Baustein aus dem DS ersetzt ein Element nur, wenn er gleich
aussieht, sonst wird er eine DS-Variante.

Festgelegt durch die Skizze (Annahmen 1 bis 6):
- Eigene Karte „ING Verbindung“ unter der Karte Comdirect. Kopf mit Status: „Eingerichtet“ (grün) mit Kennung und PIN,
  „Nicht eingerichtet“ (rot) ohne, „Gesperrt“ (Gelb, `attention`) bei einer Sperre.
- Lesen: Zeilen „Benutzername“ (Unterzeile „ING-Zugangsnummer“) und „Passwort“ (Unterzeile „Passwort fürs
  Online-Banking“) mit „gesetzt“ oder „–“; Block „Konten“ mit je gewähltem Konto „Girokonto …4711“ und darunter „nach
  <YNAB-Konto> · ab <Stichtag>“, ohne gewähltes Konto der Satz „Noch keine. Nach „Verbindung testen“ wählst du hier, welche
  Konten BB abruft.“; Rückmeldung als Zeile „✓ …“ über den Knöpfen; Knöpfe „Bearbeiten“ und „Verbindung testen“
  (gesperrt ohne Kennung und PIN).
- Bearbeiten: Felder „Benutzername (Zugangsnummer)“ und „Passwort“ (leer lassen behält das gespeicherte, Hinweis darunter),
  „Abbrechen“ und „Zugangsdaten speichern“; Fehler des Servers rot am Feld (Board 2).
- Verbindung testen gelingt: „✓ Verbunden. Die ING liefert <n> Konten mit Umsätzen.“, darunter „Konten für den Import“: je
  Konto der ING ein Block mit Häkchen „importieren“; ein Häkchen klappt „YNAB-Konto“ (Auswahl mit Saldo) und „Ab (Stichtag)“
  auf; Hinweis „Buchungen vor dem Stichtag holt BB nicht. Bis dahin kommen sie über YNAB.“; „Abbrechen“ und „Konten
  speichern“. Scheitert der Test, die Meldung rot im Block der Karte wie bisher geplant.
- Sperre (Board 2): gelber Hinweis mit dem Satz aus `ingLoginRejectedText`, darunter bei Passwort falsch nur „Bearbeiten“,
  bei der anderen Ablehnung zusätzlich „Verbindung testen“. Ein unlesbarer Sperr-Wert bekommt einen eigenen Satz ohne Code
  und Datum (Notes unten).
- Ohne FinTS-Dienst: die Karte zeigt nur „ING-Abruf auf diesem Server nicht eingerichtet.“
- „Automatisch abrufen“ und „Alle“ wandern aus der Karte Comdirect an den Anfang der Karte „Sync-Einstellungen“ (Board 3 und
  7), Satz „BB ruft ING und Comdirect im Hintergrund ab und bucht neue Umsätze als zu prüfen. Eine Push-TAN fragt es nie an.“
  Die Unterzeile von „Transaktionszeitraum“ wird „Wie weit Comdirect zurückliegende Umsätze holt“ (die ING hat feste
  Fenster).
- Die Karte hat am Element des Anschlusses einen festen Anker (`id` oder `data-testid`), den banking-import-kxjj1 aus
  „Zu tun“ anspringt.

## Acceptance criteria
- [ ] 1. Seite neben der Skizze verglichen, Abweichungen nur die genannten; Screenshot je Zustand (Lesen, Bearbeiten, nach
      Verbindungstest mit Kontenliste, Sperre, ohne Sidecar) bei 412 px und 1280 px im Outcome.
- [ ] 2. Client-`update` unter .NET: Zugangsdaten speichern, Verbindungstest, Konten speichern, je Erfolg und Ablehnung; die
      Rückmeldung steht am Platz des Elements, das gespeichert hat (`Feedback`-Modell wie banking-import-vwhfm), Aufzählung aller
      Reihenfolgen für die Sperren während eines Aufrufs (Test-Doktrin Punkt 20).
- [ ] 3. GIVEN der Server meldet `PIN zu kurz` WHEN gespeichert THEN steht die Meldung rot am Feld Passwort, kein Toast, das
      Formular bleibt offen (reine Funktion für den Fehlerplatz).
- [ ] 4. Kein Secret im Client: das Passwort-Feld wird nach dem Speichern geleert, das Modell hält keinen gespeicherten Wert
      (der Server liefert ihn nie, banking-import-jjwms Kriterium 2).
- [ ] 5. Touch bei 412 px: der Wechsel zwischen Kennung und Passwort schließt die Tastatur nicht (`[fokus]`-Test nur, wenn unter
      .NET nicht prüfbar).
- [ ] 6. Layout-Sweep: die Zustände der Karte stehen in `scripts/layout-states.mjs`, Fixtures mit `AppSettingsView.Ing` und
      Kontenliste (Test-IBANs).
- [ ] 7. Styleguide: nur DS-Bausteine aus `src/Client/DesignSystem/`, `guard:classes` und `guard:tokens` grün; ein neues
      Element der Skizze ohne passenden Baustein wird eine DS-Variante mit Eintrag in `/styleguide`.
- [ ] 8. [human-eye] Karte ING und der neue Platz von „Automatisch abrufen“ sehen aus wie die Skizze.
- [ ] 9. README `banking-import`: **Rückmeldung der Einstellungen** und **Automatisch abrufen** nennen die Karte ING und den
      neuen Platz des Schalters; geprüft mit `npm run check:readme-delta`.
- [ ] 10. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Skizze freigegeben (2026-12-02), siehe Abschnitt „Skizze“.
- Abgleich mit der Karte Comdirect und der Übersicht von heute: Zettel „Abgleich“ in `canvas.json`, nichts fehlt.
- Hinweise aus dem Review-Lauf zu banking-import-jjwms (2026-12-02):
  - `SettingsError.IngSettingsInvalid` über `formFault` ergäbe „Nicht gespeichert: Konto 1: das YNAB-Konto …“ (zwei
    Doppelpunkte, kleiner Satzanfang, mehrere Gründe in einer Zeile). Die Karte zeigt die Gründe untereinander am Feld
    bzw. Konto, oder dieser Fall bekommt einen eigenen Text ohne `notSavedText`.
  - `EncryptionFailed encryptionKeyMissingText` steht heute mit „Verschlüsselung gescheitert:“ davor; gescheitert ist
    nichts, der Schlüssel fehlt. Satz ohne Vorsatz prüfen.
  - Ein zweiter Verbindungstest, solange einer läuft, meldet „Ein Verbindungstest zur ING läuft schon.“; die Karte
    sperrt den Knopf ohnehin während des Laufs.
  - Ein unlesbarer Sperr-Wert erscheint als Sperre `IngWrongPassword` mit Codes `[]` und `RejectedAt` `0001-01-01`;
    `ingLoginRejectedText` nennt dann „Code 9942“, obwohl der Code unbekannt ist. Die Karte zeigt für diesen Fall einen
    eigenen Satz ohne Code und ohne Datum.

## Outcome

Die Karte „ING Verbindung“ steht in den Einstellungen unter der Karte Comdirect, gebaut nach der Skizze (Boards 1, 2, 3 und 7). „Automatisch abrufen“ mit „Alle“ ist aus der Karte Comdirect an den Anfang der Karte Sync-Einstellungen gewandert und gilt für beide Banken. `./verify.sh`: `VERIFY: PASS` (dotnet 5998 grün, node 385 grün). Dev-Server liefen nicht, `dev:restart --stop` war nicht nötig.

**Anker für banking-import-kxjj1:** `id="ing-verbindung"` am `section` der Karte (Konstante `ingCardAnchor` in `src/Client/Components/Settings/View.fs`), dazu `data-testid="settings-ing-card"`. Die Karte trägt `scroll-mt-20`.

**Client** (`src/Client/Components/Settings/`)
- `Types.fs`: `SettingsSection.IngSection`; `FeedbackPlace.IngLine` (Zeile „✓ …“ über den Knöpfen) und `IngTestBlock` (gescheiterter Test rot in der Karte); `IngCall` (ein Aufruf zur Zeit), `IngFaultPlace` (`IngUserIdField`, `IngPinField`, `IngCredentialsForm`, `IngAccountChoice iban`, `IngAccountsForm`), `IngAccountDraft`. Modell: `IngUserIdInput`, `IngPinInput`, `IngCall`, `IngPick`, `IngFaults`, `IngYnabAccounts`. Reine Funktionen: `ingStatus`/`ingStatusText`, `isUnreadableIngBlock`/`ingBlockText` (eigener Satz für den unlesbaren Sperr-Wert, ohne Code und Datum), `ingTestOffered` (bei Passwort falsch nur „Bearbeiten“), `ingTestLocked`, `ingFaultsAt`, `ingAccountLabel` („Girokonto …4711“), `ingDraftsOf` (nur Konten mit `StatementsAllowed`; gespeicherte mit Ziel und Stichtag, sonst die ersten zwei mit Häkchen und heutigem Stichtag), `ingChoicesOf`, `ingImportAccountsOf`, `ingTargetName`, Texte `ingVerifiedText`, `ingAccountsSavedText`, `ingCredentialsSavedText`.
- `State.fs`: `ingStep` mit allen ING-Nachrichten, Remoting-Aufrufe hinter Lambdas. `ingCredentialFaultPlace` (rein, Kriterium 3) und `ingCredentialFaults`/`ingAccountFaults` stellen jeden Satz des Servers an sein Feld bzw. an das Konto, das „Konto <n>: …“ nennt (als eigener Satz mit großem Anfang). Fehler ohne „Nicht gespeichert:“ und der fehlende Schlüssel ohne „Verschlüsselung gescheitert:“ (Notes der Task). Nach „Zugangsdaten speichern“ sind Kennung und Passwort im Modell leer (Kriterium 4), die Sicht zeigt gesetzt, eine eingegebene PIN hebt die Sperre lokal auf, danach liest `IngSettingsReloaded` die ING-Sicht neu (keine Aktion, die Rückmeldung bleibt). Ein gelungener Test öffnet „Konten für den Import“ und lädt die YNAB-Konten (`getBudgetAccounts`); eine Anmeldeablehnung setzt nur `LoginBlock` (Zustand der Karte, keine Meldung). Während eines Aufrufs starten die anderen nicht, und `StartEditing IngSection` wirkt nicht. Jede Aktion (`isNextAction`) nimmt `Feedback` und `IngFaults` weg. Beim Laden mit gespeicherten Importkonten werden die YNAB-Konten für die Zeile „nach …“ geladen.
- `View.fs`: `ingSettingsCard` mit Lesen (Zeilen wie die Karte Comdirect, Block „Konten“, am PC drei Spalten), Bearbeiten (`Input.text` mit Ids `ing-user`/`ing-pin`, Fehler über `Input.groupWithError`), Konten wählen und Sperre (`ErrorDisplay.notice`). Status im Kopf grün/rot/gelb (`.status-dot.attention` neu in `styles.css`). Karte Sync-Einstellungen: `autoFetchBlock` oben, neuer Satz „BB ruft ING und Comdirect im Hintergrund ab …“, Unterzeile „Wie weit Comdirect zurückliegende Umsätze holt“. Karte Comdirect ohne „Automatisch abrufen“.

**Shared/Server**: `Shared.Domain.ingAccountKindOf` (aus `Server.Validation` nach Shared gezogen, Server ruft es), `IngUserIdMissingText`, `IngPinErrorPrefix`, `ingAccountErrorPrefix`; `Server.Validation` nutzt sie, die Sätze des Servers sind unverändert.

**DS** (Einträge auf `/styleguide` und in `standards/frontend/styleguide.md` §5)
- `Feedback.savedLine`: grünes ✓, Text 13 px in `text-primary`, `role=status`, Platz 40 px auch ohne Text (Skizze: Zeile über den Knöpfen).
- `Input.searchableSelectWithTrailing` (neue Felder `Trailing`, `TestId` in `SearchableSelectProps`): Saldo rechts in Mono, gedämpft, gekürzter Name mit `title`.
- Fix `Input.text`: bei `State = Error` zusätzlich `input-invalid-edge`. `.input-field` steht ohne Layer und schlug `border-error`, kein `Input.text` der App hatte im Fehlerzustand einen roten Rand. Regressionsprobe im Sweep-Zustand `einstellungen-ing-fehler` (Rand hat die Farbe des Fehlertexts). Gegenprobe auf dem Bundle vor dem Fix: bei 412 und 1280 rot mit „Rand des abgelehnten Felds rgb(106, 108, 134), Fehlerfarbe rgb(253, 79, 117)“.

**Tests**
- `src/Tests/SettingsIngCardTests.fs` (21 Tests, Client-`update` unter .NET): Zugangsdaten gespeichert/abgelehnt (PIN zu kurz rot am Feld Passwort, Formular offen, kein Toast), Platz nach den Sätzen der echten `Server.Validation.validateIngCredentials` und `validateIngImportAccounts`, Schlüssel fehlt, nächste Aktion, Abbrechen; Verbindungstest gelungen/abgelehnt/gescheitert, gesperrt ohne Zugangsdaten, unlesbarer Sperr-Wert; Konten speichern gelungen/abgelehnt; Laden der YNAB-Konten. Dazu die Aufzählung aller Reihenfolgen bis Tiefe 6 (Doktrin Punkt 20) mit eigenem Orakel: nie zwei Aufrufe, Aufruf startet genau dann, wenn das Orakel es sagt, Formular und Liste nie zugleich, „Verbindung testen“ gesperrt während eines Aufrufs.
- Gegenprobe mit drei Mutanten in `State.fs` (Sperre bei `SaveIngCredentials` entfernt, `IngPinInput` nach dem Speichern nicht geleert, PIN-Fehler über den Knopf statt ans Feld): 4 Tests rot, danach wiederhergestellt.
- `scripts/settings-secrets.test.mjs`: `[fokus] Karte ING am Handy: der Tipp von Benutzername auf Passwort gibt den Fokus direkt weiter` (412 px, Touch; `focusout.relatedTarget` ist das Passwort-Feld, Kriterium 5). Ohne Gegenprobe.
- `scripts/layout-states.mjs`: neue Zustände `einstellungen-ing`, `einstellungen-ing-konten`, `einstellungen-ing-bearbeiten` (mit `keyboard`), `einstellungen-ing-fehler`, `einstellungen-ing-sperre`, `einstellungen-ing-ohne-dienst`, je bei 412 und 1280, Fixtures mit `AppSettingsView.Ing`, Kontenliste mit erfundenen Test-IBANs (`DE000…4711`, `…0815`, Depot ohne HKCAZ), alle Invarianten grün, keine Ausnahme. `einstellungen-ing-konten` hat kein `primary` (der Knopf liegt am PC unter dem Bildrand der langen Seite, der erste Gate-Lauf meldete Invariante 5 und 7).

**Vergleich mit der Skizze (Kriterium 1)**, Bilder in `docs/ux/banking-import/skizze-ing/ist/` (je Zustand bei 412 und 1280), jedes Paar mit den Skizzen-PNGs angesehen:
- `einstellungen-ing-412.png`/`-1280.png` neben `Main.png`/`Pc.png`: Kopf „ING Verbindung · ● Eingerichtet“, „Benutzername/ING-Zugangsnummer · gesetzt“, „Passwort/Passwort fürs Online-Banking · gesetzt“, „Konten“ mit „Girokonto …4711 / nach … · ab 01.12.2026“ (am PC drei Spalten), „✓ 2 Konten gespeichert“, „Bearbeiten“, „Verbindung testen“. Passt.
- `einstellungen-ing-konten-*`: „✓ Verbunden. Die ING liefert 2 Konten mit Umsätzen.“, „Konten für den Import“, je Konto Block mit Häkchen „importieren“, „YNAB-Konto“ mit Saldo rechts, „Ab (Stichtag)“, Hinweis, „Abbrechen“/„Konten speichern“. Passt (Board 1, HTML-Zustand „Konten wählen“).
- `einstellungen-ing-bearbeiten-*`, `einstellungen-ing-fehler-*` neben Board 2: Felder, Hinweis „Leer lassen heißt …“, „Abbrechen“/„Zugangsdaten speichern“, „Die PIN hat mindestens 5 Zeichen.“ rot mit rotem Rand. Passt.
- `einstellungen-ing-sperre-*`: gelber Hinweis mit dem Satz aus `ingLoginRejectedText`, Kopf „Gesperrt“ gelb, nur „Bearbeiten“. Passt.
- `einstellungen-ing-ohne-dienst-*`: nur „ING-Abruf auf diesem Server nicht eingerichtet.“ Passt.
- `einstellungen-412.png`/`-1440.png` neben `Automatisch.png`: Karte Comdirect endet mit den Knöpfen, Sync-Einstellungen beginnt mit „Automatisch abrufen“, Satz und „Alle“, darunter „Transaktionszeitraum / Wie weit Comdirect zurückliegende Umsätze holt“.

Abweichungen von der Skizze, je mit Grund:
1. Bearbeiten: das Feld Benutzername ist leer mit Platzhalter „gesetzt, leer lassen zum Behalten“, die Skizze zeigt die Kennung. Der Server gibt die Kennung nie an den Client (`IngSettingsView` hat nur `HasUser`).
2. Saldo im Feld YNAB-Konto mit „€“ („97,84 €“), die Skizze ohne. Format aus `Money.formatAmountText` wie jede Kontowahl in BB.
3. Stichtag ist `DateField` aus dem DS (Text TT.MM.JJJJ und Kalender-Knopf) statt eines nativen Datumsfelds; die Task nennt `DateField`.
4. Zeilen, Kopf und Knöpfe nutzen die Bausteine der Karte Comdirect (`setting-row`, Kopf wie `sectionHeader`), Schriftgrößen also wie dort (Skizze: „wie die Karte Comdirect“).
5. Am PC behält die Karte Sync-Einstellungen das Auswahlfeld „Alle“ und die Zeile „Transaktionszeitraum“ wie Board 3, statt der Kurzzeile „Alle: 6 Stunden · Transaktionszeitraum: 30 Tage“ aus Board 7: das Feld speichert sofort, BB kann es heute, Board 7 kürzt die Karte ab.
6. Bei einer Sperre ersetzt der Hinweis die Zeilen und den Block „Konten“ (wie Board 2); die Rückmeldezeile steht dort nur, wenn sie Text hat, sonst ein schmaler Abstand zu „Bearbeiten“.

[human-eye] Kriterium 8 bleibt für Roman.

README `banking-import`: **Automatisch abrufen** und **Rückmeldung der Einstellungen** ersetzt, **Karte ING** neu; `npm run check:readme-delta -- --bc banking-import` Exit 0, „Ganz nachlesen: keine Einträge“, kein `--keep`.

Kann-Sammlung banking-import:
- Die Häkchen „importieren“ sind native Checkboxen in der Browserfarbe (blau), nicht im Akzent.
- Der `[fokus]`-Test hat keine Gegenprobe (eine Mutante, die den Fokus über die Seite leitet, gibt es im Code nicht).
- Ein gespeichertes Importkonto, das in der neuen Kontenliste fehlt, fällt in „Konten für den Import“ weg und geht beim nächsten „Konten speichern“ verloren (der Server lehnt es ohnehin ab, weil es nicht in der Liste steht).