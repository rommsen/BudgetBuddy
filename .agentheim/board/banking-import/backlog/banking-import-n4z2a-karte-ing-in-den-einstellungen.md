---
id: banking-import-n4z2a
title: "Karte ING in den Einstellungen: Zugangsdaten, Verbindungstest, zwei Konten mit YNAB-Ziel und Stichtag, Sperrhinweis; „Automatisch abrufen“ gilt für beide Banken"
status: backlog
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
