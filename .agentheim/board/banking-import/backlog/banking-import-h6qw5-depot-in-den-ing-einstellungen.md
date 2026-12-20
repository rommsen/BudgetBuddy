---
id: banking-import-h6qw5
title: "Depot in der Karte ING der Einstellungen wählen: Block „Depots“ unter „Konten für den Import“, je Depot Häkchen und Feld „Name im Kassenbuch“, „Konten speichern“ richtet das Depot im Kassenbuch ein, Depotnummer nur maskiert am Client"
status: backlog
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

**Client** (Skizze `design/skizzen/banking-import-h6qw5/`, Ansichten `waehlen` und `lesen`, freigegeben von Roman)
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
https://claude.ai/artifact/7zDiXGrrzK4m763p1nAvRy. Bleibt in `backlog/`, bis Roman die Skizze freigibt; Änderungen aus
der Abnahme in die Repo-Datei und in „Client“ oben, dann promoten.

Abgleich mit der heutigen Karte ING (Screenshot aus dem Zustand `einstellungen-ing-bearbeiten` nach „Verbindung
testen“): keine Funktion fällt weg. Konten-Blöcke, Stichtag, Knöpfe und Rückmeldung bleiben, die Rückmeldung nennt
zusätzlich die Depots. Das Depot, das der Verbindungstest heute schon liefert, aber im Formular ausblendet (kein
HKCAZ), erscheint jetzt im Block „Depots“.
