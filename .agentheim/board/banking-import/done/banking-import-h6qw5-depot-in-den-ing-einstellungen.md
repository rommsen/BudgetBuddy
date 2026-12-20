---
id: banking-import-h6qw5
title: "Depot in der Karte ING der Einstellungen wählen: Block „Depots“ unter „Konten für den Import“, je Depot Häkchen und Feld „Name im Kassenbuch“, „Konten speichern“ richtet das Depot im Kassenbuch ein, Depotnummer nur maskiert am Client"
status: done
type: feature
context: banking-import
created: 2026-12-18
completed:
depends_on: [design-system-001-styleguide, ledger-zjh7n]
blocks: [banking-import-rrvwj]
tags: [einstellungen, ing, depot, frontend, skizze]
related_adrs: [0117, 0016, 0102]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Roman wählt sein Direkt-Depot, nicht die Junior-Depots (ADR 0117 Punkt 3). Erst die Wahl legt Depot und Auffangkonto
im Kassenbuch an (`Ledger.CommandHandlers.setUpDepot` aus ledger-zjh7n, heute ohne Aufrufer) und sagt dem Depotabruf
(banking-import-rrvwj), welche Depots er fragt.

## What
Befund aus der Sonde vom 2026-12-18 (lokal, nicht im Repo): Die Kontenliste der ING (UPD) hat drei Depots, alle mit dem
Produktnamen „Direkt-Depot“, jedes mit IBAN und HKWPD als erlaubtem Geschäftsvorfall, ohne HKCAZ. Unterscheidbar sind
sie nur an der Depotnummer (`accountNumber` in der Antwort von `/v1/accounts`, heute vom F#-Decoder ignoriert).

**Server**
- Der Decoder der Kontenliste (`FintsSidecarClient.sidecarAccountDecoder`) liest zusätzlich `accountNumber` und setzt
  „Depot“ für jedes Konto mit `HKWPD` in `operations`. Die Depotnummer lebt nur in einem Server-Typ, nie in einem Typ aus
  `src/Shared/`. Die gespeicherte Kontenliste (`ing_known_accounts`) trägt beides mit; eine vor dieser Task gespeicherte
  Liste ohne die Felder bleibt lesbar (ohne Depots).
- `testIngConnection` liefert dem Client die Konten wie heute, die Depots getrennt davon als Sicht ohne Depotnummer und
  ohne IBAN (die IBAN enthält die Depotnummer): Produktname, die letzten vier Ziffern als „…1234“ (Schreibweise wie die
  Konten, `ingAccountLabel`), ein Schlüssel zum Speichern und, falls das Depot schon ein Konto im Kassenbuch hat, dessen
  Name. Depots stehen nicht mehr in der Kontenliste an den Client.
- Schlüssel eines Depots: die letzten vier Ziffern der Depotnummer. Der Server löst ihn gegen die zuletzt gelieferte
  Kontenliste auf; passt kein Depot oder mehr als eines, lehnt er mit konkretem Satz ab.
- „Konten speichern“ schickt Konten und Depots in einem Aufruf (heute `saveIngImportAccounts`, Eingabe erweitert). Die
  Validierung an der Grenze sammelt alle Fehler: Schlüssel unbekannt oder mehrdeutig, mehr als drei Depots, bei einem
  Depot ohne Konto Name leer oder unter allen Konten des Kassenbuchs vergeben (Regel und Satz aus `Ledger.Depot`).
  Erst wenn alles gültig ist, wird geschrieben.
- Je gewähltem Depot: Gibt es im Kassenbuch schon ein Depot der ING mit dieser Depotnummer, wird es übernommen; sonst
  ruft der Server „Depot einrichten“ (`setUpDepot`, Bank ING, Depotnummer, Name aus dem Feld). Die gewählten Depots
  stehen im Settings-Schlüssel `ing_depots` als Liste der Kassenbuch-Depot-Ids (Muster `ing_import_accounts`; die
  frühere Notiz „Tabelle `ing_depots`“ ist damit ersetzt, die Depotnummer steht schon in `ledger_depots`). Scheitert
  das Schreiben nach einem eingerichteten Depot, übernimmt das nächste Speichern das vorhandene Depot.
- Abwählen nimmt das Depot nur aus `ing_depots`. Depot, Konto und Zuordnungen im Kassenbuch bleiben (Entscheidung Roman
  2026-12-20); ein neues Häkchen übernimmt dasselbe Depot wieder.
- `IngSettingsView` (an den Client) bekommt die gewählten Depots: Label (Produktname aus der Kontenliste, ohne Eintrag
  dort „Depot“) mit „…1234“ und Name des Kontos im Kassenbuch. Keine Depotnummer.
- `ingIsSetUpWith` bleibt unverändert (Importkonto nötig); ein Lauf nur mit Depot kommt mit banking-import-rrvwj.
- Bis banking-import-rrvwj ruft niemand den Bestand ab: die Wahl richtet nur das Depot ein und merkt es sich.

**Client** (Skizze `design/skizzen/banking-import-h6qw5/`, Ansichten `waehlen` und `lesen`, freigegeben von Roman am 2026-12-20)
Ansicht `waehlen` (Formular nach „Verbindung testen“, `settings-ing-pick`):
- Rückmeldezeile: „Verbunden. Die ING liefert 2 Konten mit Umsätzen und 3 Depots.“ (`Feedback.savedLine`). Ohne Depot
  bleibt der heutige Satz; ein Depot heißt „und 1 Depot“.
- Unter „Konten für den Import“ und dem Satz „Buchungen vor dem Stichtag holt BB nicht.“ die Überschrift „Depots“
  (`h3 text-base text-text-primary pt-2`). Ohne Depot in der Kontenliste fehlen Überschrift, Blöcke und Hinweis.
- Je Depot ein Block `settings-ing-depot-draft` im Aufbau eines Konto-Blocks (`rounded-2xl border border-border-default
  px-3.5 py-3`): Häkchen mit Label „Direkt-Depot …1234“ (`text-base`) und Unterzeile „Bestand abrufen“ (`text-[13px]
  text-text-secondary`). Vorbelegt ohne Häkchen.
- Mit Häkchen bei einem Depot ohne Konto im Kassenbuch: Feld „Name im Kassenbuch“ (`settings-ing-depot-name`,
  `Input.text`, vorbelegt mit dem Produktnamen, `enterkeyhint="done"`), darunter „Neues Konto außerhalb des Budgets“
  (`text-xs text-text-secondary`). Fehler des Servers rot am Feld (wie Benutzername).
- Mit Häkchen bei einem Depot, das schon ein Konto hat: kein Feld, Unterzeile „Bestand abrufen · Konto „<Name>““.
- Unter den Blöcken der Hinweis `settings-ing-depot-note`: „BB holt beim Abrufen den Bestand des Depots. Ohne Häkchen
  endet nur der Abruf, das Konto bleibt im Kassenbuch.“ (`text-[13px] text-text-secondary`).
- Knopfpaar „Abbrechen“ und „Konten speichern“ wie heute, ein Knopf für Konten und Depots.

Ansicht `lesen` (Karte im Lesen):
- Unter dem Block „Konten“ der Block `settings-ing-depots` (gleicher Aufbau: `flex flex-col gap-2.5 py-3 border-b
  border-border-subtle`, Titel „Depots“ als `setting-label text-text-primary`).
- Je gewähltem Depot eine Zeile `settings-ing-depot` im Aufbau einer gespeicherten Kontozeile (Board 7, am PC drei
  Spalten): „Direkt-Depot …1234“, „Konto „<Name>““, „außerhalb des Budgets“.
- Ohne gewähltes Depot fehlt der Block ganz (anders als „Konten“ mit „Noch keine.“, weil ein Depot freiwillig ist).

Abweichungen von der Skizze: keine. Die Maske „…1234“ statt „····1234“ aus der Review-Notiz unten folgt der
Schreibweise der Konten.

## Acceptance criteria
- [ ] Skizze je Ansicht unter `design/skizzen/banking-import-h6qw5/` (`waehlen.html`, `lesen.html`, responsiv), von
      Roman freigegeben. [human-eye]
- [ ] Jedes Element aus „Client“ oben ist gebaut; `npm run skizze:vergleich -- banking-import-h6qw5` endet mit Exit 0,
      Abweichungen nur die genannten (`vergleich.mjs` legt der Worker an).
- [ ] Decoder: `accountNumber` und HKWPD gelesen, Konto ohne `accountNumber` bleibt lesbar; gespeicherte Kontenliste im
      alten Format bleibt lesbar (je ein Test).
- [ ] Die volle Depotnummer und die IBAN eines Depots erreichen den Client nicht: Test über `testIngConnection`,
      `getSettings` und die Antwort auf das Speichern mit einer erfundenen Depotnummer, die in keinem JSON stehen darf
      (Vorbild `src/Tests/SettingsSecretsTests.fs`).
- [ ] Speichern: neues Depot ruft „Depot einrichten“ mit Name aus dem Feld (Depot und Auffangkonto außerhalb des Budgets
      danach im Kassenbuch); ein Depot, das es im Kassenbuch schon gibt, wird übernommen, kein zweites; Abwählen nimmt es
      nur aus `ing_depots`, Depot und Konto bleiben; erneutes Häkchen übernimmt dasselbe Depot (je ein Handler-Test mit
      Ports).
- [ ] Ablehnung je Regel mit eigenem Fall und gesammelt: Schlüssel unbekannt, Schlüssel mehrdeutig, mehr als drei
      Depots, Name leer, Name vergeben; nach einer Ablehnung ist nichts geschrieben (weder Kassenbuch noch Settings).
- [ ] Client-`update` unter .NET: Häkchen setzt und nimmt die Wahl, Name vorbelegt, Feld nur bei Depot ohne Konto,
      Speichern baut die Eingabe aus Konten und Depots (reine Funktion nach dem Vorbild `buildQuickAddRequest`).
- [ ] `src/Tests/RemotingEndpointNegativeTests.fs`: die geänderten Endpoints haben ihre Zeilen (ungültige Eingabe,
      unbekannter Schlüssel, fehlende Einrichtung).
- [ ] Fixtures in `scripts/*.test.mjs` und `scripts/layout-states.mjs` (`mockSettingsIng`, neue Form von
      `testIngConnection`) im selben Schritt mitgezogen; der Sweep zeigt das Formular mit Depots (bestehenden Zustand
      erweitert oder neuer mit Begründung nach Test-Doktrin Punkt 5).
- [ ] Eingaben mit Touch bei 412 px geprüft: Häkchen und Namensfeld, Wechsel zum Namensfeld schließt die Tastatur
      nicht. [human-eye]
- [ ] README_DELTA für banking-import, ledger („Depot einrichten“ hat jetzt einen Aufrufer) und budgeting („erstes
      Konto außerhalb erst mit banking-import-h6qw5“), je `npm run check:readme-delta` mit Exit 0; der Bestandsabruf
      bleibt mit `--unwired banking-import-rrvwj` markiert.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten) mit Nachträgen, Spike `ledger-d3p7v`, ledger-zjh7n (Depot einrichten).
Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Review-Lauf 2026-12-20 (ledger-zjh7n, review-backend): `Ledger.CommandHandlers.setUpDepot` gibt den Server-Typ `Ledger.Depot.Depot` mit ungekürzter Depotnummer zurück. Über Remoting geht nur eine View mit maskierter Nummer („····<letzte vier>“), nie der Server-Typ; der Endpoint bringt einen Test mit, dass die volle Depotnummer den Client nicht erreicht (Security-Falle, Repo öffentlich), und eine Zeile in der Endpoint-Negativtabelle.

Verfeinert 2026-12-20 abends gegen `main` (e5f81bfd). Entscheidungen Roman: Feld „Name im Kassenbuch“ vorbelegt statt
festem Namen; Depots im selben Formular wie die Konten, ein Knopf; Abwählen beendet nur den Abruf. Skizze als Artifact
zur Freigabe: Wählen https://claude.ai/artifact/C7ezLfAhpeAmi45XS83XCX, Lesen
https://claude.ai/artifact/7zDiXGrrzK4m763p1nAvRy. Von Roman am 2026-12-20 ohne Änderung freigegeben („Passt“).

Abgleich mit der heutigen Karte ING (Screenshot aus dem Zustand `einstellungen-ing-bearbeiten` nach „Verbindung
testen“): keine Funktion fällt weg. Konten-Blöcke, Stichtag, Knöpfe und Rückmeldung bleiben, die Rückmeldung nennt
zusätzlich die Depots. Das Depot, das der Verbindungstest heute schon liefert, aber im Formular ausblendet (kein
HKCAZ), erscheint jetzt im Block „Depots“.

## Verifier note (iteration 1)

**REASONS**
- Check 5 (README-Delta ledger): In `.worktrees/.results/banking-import-h6qw5.delta-ledger.iter-1.json`, replace-Op auf **Depot**, steht der Satz „„Depot einrichten“ ruft „Konten speichern“ in der Karte ING für ein gewähltes Depot ohne Konto auf (banking-import-h6qw5, Name aus dem Feld „Name im Kassenbuch“)“. In normaler Lesart (Subjekt vorn) ruft „Depot einrichten“ „Konten speichern“ auf. Der Code macht es umgekehrt: `IngSettings.saveIngImportAccountsWith` ruft `Ledger.CommandHandlers.setUpDepot` über den Port `SetUpDepot`. `check:readme-delta` findet das nicht (Exit 0).
- Klein, gleiche Datei, replace-Op auf **Konto**: „…als Auffangkonto des Depots; aufgerufen wird er von „Konten speichern“…“. Das Bezugswort „der Befehl“ fehlt jetzt, „er“ bezieht sich auf nichts Maskulines mehr.
- Sonst alles grün: `./verify.sh` VERIFY: PASS (dotnet 6593, node 539), `skizze:vergleich` Exit 0, `test:sweeps` 63/63, alle drei `check:readme-delta` Exit 0. Sicherheit, Skizzenänderung (4 px), Platzhalter-Kontrast und Vorbelegung eines gewählten Depots sind in Ordnung.

**SUGGESTED_FIX**
Den Satz in **Depot** mit klarer Richtung schreiben, etwa „„Konten speichern“ in der Karte ING ruft „Depot einrichten“ für ein gewähltes Depot ohne Konto auf (…)“. In **Konto** „aufgerufen wird er“ durch ein ausdrückliches Subjekt ersetzen, etwa „aufgerufen wird „Depot einrichten“ von „Konten speichern“ …“. `check:readme-delta --bc ledger --hand …` erneut laufen lassen. Ändern sich nur RESULT- und Delta-Dateien, gilt nach CLAUDE.md das VERIFY: PASS dieser Iteration weiter.

**ITERATION_HINT:** likely-fixable

## Outcome

Depot in der Karte ING wählen gebaut, Server und Client, nach der Skizze `design/skizzen/banking-import-h6qw5/`.

- Server, Kontenliste: `FintsSidecarClient.sidecarAccountDecoder` liest `accountNumber` (fehlt sie, bleibt der Eintrag lesbar) und setzt „Depot“ bei HKWPD; Server-Typ `IngListedAccount` (`Account` aus Shared, `AccountNumber`, `IsDepot`), `judgeAccounts` und `fetchAccountsWith` liefern ihn. `ing_known_accounts` trägt `accountNumber` und `depot` mit; eine Liste von davor bleibt lesbar, ohne Depots (`decodeKnownAccounts`).
- Server, Verbindungstest: `testIngConnection` liefert `IngConnectionTest` (Shared): `BankAccounts` ohne Depots und `OfferedDepots` als `IngDepotOffer` (Schlüssel = letzte vier Ziffern, `Validation.ingDepotKeyOf`; Produktname; Name des Kassenbuch-Kontos, falls eingerichtet). Ohne Depotnummer und ohne IBAN. Das Kassenbuch fragt er nur, wenn die Liste ein Depot nennt (`connectionTestOf`, rein).
- Server, Speichern: `saveIngImportAccounts` nimmt `IngImportSelection` (Konten und Depots, ein Aufruf). Prüfung `Validation.validateIngDepots` (rein), Fehler gesammelt mit denen der Konten, je Depot „Depot …1234: “ (`ingDepotErrorPrefix` in Shared): Schlüssel unbekannt, mehrdeutig, doppelt gewählt, mehr als drei Depots, Name leer, Name vergeben (Regel und Satz aus `Ledger.Depot.nameTaken`, jetzt öffentlich; auch gegen ein anderes neues Depot derselben Wahl). Erst bei gültiger Wahl: vorhandenes Depot (ING, gleiche Depotnummer) übernehmen, sonst `Ledger.CommandHandlers.setUpDepot` über den neuen Port `IngSettingsPorts.SetUpDepot`; danach `ing_import_accounts` und `ing_depots` (Liste der Kassenbuch-Depot-Ids). Abwählen nimmt nur aus `ing_depots`. Neue Ports `LoadDepots`, `LoadLedgerAccounts`, `SetUpDepot`; `livePorts` schließt `Ledger.Persistence.loadDepots`, `Ledger.Persistence.loadAccounts` und `Ledger.CommandHandlers.setUpDepot` an (Strukturwächter `ingWiringGuardTests` mit je einem Gegenbeweis für die drei neuen Ports). `ingIsSetUpWith` unverändert.
- Server, Sicht: `IngSettingsView.Depots` (`IngChosenDepot`: Label aus der Kontenliste, ohne Eintrag „Depot“; Schlüssel; Kontoname). `Api.readSettingsForClient` liest sie über `IngSettings.readChosenDepotsWith` mit `Ledger.Persistence.loadDepots`/`loadAccounts` (ohne gewähltes Depot keine Abfrage); belegt durch den Secret-Test, der `readSettingsForClient` gegen die In-Memory-DB ruft. `toSettingsView` und `toIngSettingsView` bekommen die Depots als Parameter.
- Client (`src/Client/Components/Settings/`): `IngDepotDraft`, `IngDepotPick`, Nachrichten `ToggleIngDepot`, `SetIngDepotName`, Fehlerplatz `IngDepotChoice`; reine Funktionen `ingDepotDraftsOf`, `ingDepotNameShown`, `ingSelectionOf` (Vorbild `buildQuickAddRequest`), `ingChosenDepotsOf`, `ingVerifiedText` mit Depotzahl. View: Überschrift „Depots“, Blöcke `settings-ing-depot-draft`, Feld `settings-ing-depot-name` (`Input.groupForProps` mit Hilfetext „Neues Konto außerhalb des Budgets“, Fehler rot am Feld, `enterkeyhint="done"`), Hinweis `settings-ing-depot-note`, im Lesen Block `settings-ing-depots` mit Zeilen `settings-ing-depot`. `Input.text` hat dafür das optionale Feld `TestId` (Vorgabe `None`).
- Eigene Festlegung (Task offen): ein schon gewähltes Depot kommt nach „Verbindung testen“ mit Häkchen, sonst wählte „Konten speichern“ es ab. Die Skizze zeigt nur den Erstfall ohne Häkchen.
- Fund beim Sweep, behoben: der Platzhalter von `Input.searchableSelect`/`searchableSelectWithTrailing` („Konto wählen“) stand in `text-muted/70` mit 3,16:1 (Invariante 10). Jetzt `text-text-muted` wie `.input-field::placeholder`. Sichtbar an jeder Kontowahl ohne Wert, etwas heller als vorher. Regressionstest ist der erweiterte Sweep-Zustand `einstellungen-ing-fehler` (rot vor dem Fix bei 412 und 1280 px, danach 0 Verletzungen, `einstellungen-ing-bearbeiten` ebenso grün).
- Skizze: `npm run skizze:vergleich -- banking-import-h6qw5` endet mit Exit 0 (beide Ansichten, alle neun Breiten). `design/skizzen/banking-import-h6qw5/vergleich.mjs` angelegt (Wurzel `settings-ing-card`; Lesen mit kurzen Kontonamen wie die Skizze). Korrektur an der Skizze Wählen, nur im aus BB übernommenen Konto-Block: im Feld „Ab (Stichtag)“ fehlte das versteckte native Datumsfeld, das `DateField` rendert; dadurch fehlten der Skizze je Konto 4 px (Tailwind 4 setzt bei `space-y-1` den Abstand unter jedes Kind außer dem letzten). Sichtbar ändert sich an der Skizze nichts außer diesen 4 px; der Depot-Teil ist unverändert. Abweichungen von der Skizze: keine.
- Fixtures im selben Schritt: `scripts/layout-states.mjs` (`ingView` und `mockSettings` mit `Depots: []`, `testIngConnection` in neuer Form mit drei Depots `ING_DEPOT_OFFERS`; `mockSettingsIng`, `ingCard`, `openIngCard` exportiert für `vergleich.mjs`), `scripts/settings-secrets.test.mjs`, `scripts/nach-ohne-ynab.test.mjs`. Sweep: bestehender Zustand `einstellungen-ing-fehler` erweitert statt eines neuen (`MAX_LAYOUT_STATES` 66 von 66): Kontenwahl mit drei Depots, erstes mit Häkchen, der Server lehnt den leeren Namen ab, rot am Feld „Name im Kassenbuch“; die Regression banking-import-n4z2a (roter Rand bei `Input.text` mit `State = Error`) prüft er weiter, jetzt an diesem Feld. Das Formular der Zugangsdaten zeigt weiter `einstellungen-ing-bearbeiten`, der Fehler am Feld Passwort ist unter .NET geprüft.
- Tests (23 neu): `src/Tests/IngDepotSettingsTests.fs` (neu, In-Memory-DB): Verbindungstest mit Depots; neues Depot ruft „Depot einrichten“ mit Name aus dem Feld, Auffangkonto außerhalb des Budgets als Wertpapierkonto; vorhandenes Depot übernommen, kein zweites; Abwählen nur aus `ing_depots`, erneutes Häkchen übernimmt dasselbe; Ablehnung je Regel (unbekannt, mehrdeutig, mehr als drei, Name leer, Name vergeben, Name doppelt in der Wahl) und alle zugleich, je ohne Schreiben in Kassenbuch oder Settings; volle Depotnummer und IBAN in keinem JSON (Fable.Remoting-Serializer) von `testIngConnection`, abgelehntem und gelungenem Speichern und `getSettings`; alte Kontenliste lesbar, neue Form hin und zurück, Label „Depot“ und unbekannte Id. `FintsSidecarContractTests.fs`: HKWPD mit `accountNumber`, Konto ohne `accountNumber`. `SettingsIngCardTests.fs` (Liste „Depots wählen“, 6): Vorbelegung, gewähltes Depot mit Häkchen, Häkchen setzt und nimmt, Feld nur ohne Konto, `ingSelectionOf`, Erfolg im Lesen, Fehler am Depot. `RemotingEndpointNegativeTests.fs`: die Zeile von `saveIngImportAccounts` prüft jetzt Konten und Depots zusammen (unbekannter Schlüssel, Höchstzahl, Stichtag; die Tabelle erlaubt je Endpoint eine Zeile); `testIngConnection` (fehlende Einrichtung) und `getSettings` haben ihre Zeilen schon. Bestehende Tests auf die neuen Typen umgestellt.
- `./verify.sh`: VERIFY: PASS (dotnet 6593 grün, node 539 grün) aus Iteration 1. Iteration 2 ändert nur den RESULT-Block und die Delta-Dateien, kein Pfad im Worktree (`git status --short` leer); das VERIFY: PASS aus Iteration 1 gilt weiter (CLAUDE.md, Ausnahme für eine Wiederholung nach Verifier-FAIL).
- Iteration 2 (Verifier-Note Iteration 1): im ledger-Delta die Aufrufrichtung klar geschrieben. **Depot**: „„Konten speichern“ in der Karte ING ruft „Depot einrichten“ für ein gewähltes Depot ohne Konto auf (…)“. **Konto**: ausdrückliches Subjekt „„Depot einrichten“ wird von „Konten speichern“ in der Karte ING der Einstellungen aufgerufen, …“. Beim Durchsehen aller Deltas auf dieselbe Art nachgezogen: **Saldo der Konten im Budget zum Monatsende** („das erste entsteht, wenn „Konten speichern“ in der Karte ING „Depot einrichten“ aufruft“), **Budget-Grenze** (ledger) und **Übertrag über die Budget-Grenze** (budgeting) je „Ein Konto außerhalb legt nur „Depot einrichten“ an; „Konten speichern“ in der Karte ING ruft es für ein gewähltes Depot auf (banking-import-h6qw5); …“. README_DELTA (banking-import) und Handänderung unverändert, dort ist die Richtung eindeutig.
- README_DELTA (banking-import): `npm run check:readme-delta -- --bc banking-import --delta <Block> --unwired banking-import-rrvwj` endet mit Exit 0; ersetzt **ING-Einstellungen** und **Verbindungstest ING**, neu **Depot wählen**. Prüfung 7 ohne Treffer, ganz nachlesen: keine Einträge.
- Weitere Deltas: `.worktrees/.results/banking-import-h6qw5.delta-ledger.iter-2.json` (BC ledger: „Depot einrichten“ hat einen Aufrufer; Sätze in **Konto** (zwei), **Unkategorisiertes je Monat**, **Saldo der Konten im Budget zum Monatsende**, **Budget-Grenze**, **Depot**) und `.worktrees/.results/banking-import-h6qw5.delta-budgeting.iter-2.json` (BC budgeting: **Übertrag über die Budget-Grenze**, „erstes Konto außerhalb erst mit banking-import-h6qw5“ nachgezogen). `npm run check:readme-delta -- --bc ledger --delta .worktrees/.results/banking-import-h6qw5.delta-ledger.iter-2.json --hand .worktrees/.results/banking-import-h6qw5.hand-ledger.iter-2.md` endet mit Exit 0, ganz nachlesen: `## Key commands` DepotEinrichten nachgezogen (Handänderung unten); `--bc budgeting` mit Exit 0, ganz nachlesen: keine Einträge. Suche nach „h6qw5“ in allen READMEs und der Context-Map: Treffer nur in ledger und budgeting, beide im Delta.
- Handänderung in der ledger-README (`## Key commands`, Eintrag *DepotEinrichten*, ohne fetten Kopf; gilt nur für `--bc ledger`, auch als Datei `.worktrees/.results/banking-import-h6qw5.hand-ledger.iter-2.md`):
- ALT: Ohne Aufrufer in der Produktion bis banking-import-h6qw5.
  NEU: Aufrufer: „Konten speichern“ in der Karte ING (`Server.Ing.IngSettings.saveIngImportAccountsWith`, banking-import-h6qw5) für jedes gewählte Depot, das das Kassenbuch noch nicht kennt.
- Offen für Roman ([human-eye]): Freigabe der Skizze (erledigt laut Task) und die Prüfung mit Touch bei 412 px (Häkchen und Namensfeld, der Wechsel ins Namensfeld schließt die Tastatur nicht). Sichtprüfung: der Platzhalter „Konto wählen“ ist an jeder Kontowahl etwas heller.
- Kann-Kandidat (kein Ticket): `DateField` hat unter jedem Datumsfeld 4 px Abstand, weil das versteckte native Feld als letztes Kind in `space-y-1` steht; überall gleich, stört nicht.