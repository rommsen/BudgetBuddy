---
id: banking-import-gc66m
title: "Karte ING: ungültiger Stichtag zeigt den Fehlerzustand, Formularfelder einheitlich und zugänglich"
status: backlog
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
