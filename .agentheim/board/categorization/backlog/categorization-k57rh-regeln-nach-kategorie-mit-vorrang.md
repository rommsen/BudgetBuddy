---
id: categorization-k57rh
title: "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung"
status: backlog
type: feature
context: categorization
created: 2027-01-02
completed:
depends_on: [design-system-001]
blocks: [categorization-xy7vk]
tags: [frontend, regeln, skizze, betrag]
related_adrs: [0082, 0087, 0094]
related_research: []
prior_art: [categorization-n3sxw, categorization-eap1c, categorization-enp54, categorization-t6j00, categorization-m47g8]
---

## Why
Niemand sieht, welche Regeln es gibt, welche noch wirken und was auf einer Kategorie landet. Die Reihenfolge mit Pfeilen sagt bei rund 100
Regeln nichts, echte Konflikte sind selten (Vision „Regeln · Sehen, was sie tun“, Punkte 2 und 3).

## What
Die Seite „Regeln“ zeigt eine Zeile je Kategorie. Die Prioritätenliste entfällt, an ihre Stelle tritt der Vorrang für genau ein Paar. Eine
Regel kann zusätzlich einen genauen Betrag verlangen. „Regeln prüfen“ ist eine eigene Task danach (`categorization-xy7vk`).

## Skizze
`design/skizzen/categorization-k57rh/`. Übersicht, Vorrang und Konflikt hat Roman am 2027-01-02 freigegeben („Gefällt mir gut“). Die
Freigabe für den Betrag (zweite Fassung) ist offen. Alle Daten erfunden.

| Ansicht | Zeigt |
|---|---|
| `uebersicht` | alle Kategorien zu |
| `uebersicht-offen` | eine Kategorie offen: Regeln, letzter Treffer, Anzahl, letzte Buchungen |
| `uebersicht-suche` | Suche nach „markt“ |
| `regel` | Formular im Panel oder Sheet mit Vorrang und letzten Treffern |
| `regel-betrag` | Regel mit Betrag, Vorrang „wegen Betrag“ ohne „Umkehren“ |
| `regel-aus-buchung` | Formular aus einer Buchung, „Nur bei 8,99 €“ übernimmt ihren Betrag |
| `vorrang` | Frage beim Anlegen |
| `durchgehen-konflikt` | zwei Regeln passen auf eine neue Buchung |
| `durchgehen-preis` | neuer Preis: BB bietet an, den Betrag der Regel zu ändern |

## Entschieden (Roman, 2027-01-01 und 2027-01-02)
- Hauptansicht ist die Kategorie, den Händler findet die Suche.
- Die Pfeile entfallen. Bei einem Konflikt fragt BB beim Anlegen und merkt sich die Antwort für dieses Paar. Fällt er erst bei einer neuen
  Buchung auf, rät BB nicht, das Durchgehen zeigt beide.
- Treffer und Korrekturen kommen aus den Ereignissen des Kassenbuchs, BB zählt nichts extra mit. Die Übersicht zählt ab dem 20.10.2026
  (seitdem gibt es `EntryCategorizedByRule` in der Produktion) und sagt das in einem Satz über der Liste.
- Der Betrag gehört in diese Task. Er ist optional und immer genau. Eine Regel mit Betrag schlägt dasselbe Muster ohne Betrag, ohne
  Rückfrage. Ändert sich der Preis, bietet BB an, die Regel anzupassen.

## Vom Conductor vorgeschlagen, mit der zweiten Fassung zur Freigabe
- Das Feld hat kein Vorzeichen (Zifferntastatur am Handy), und BB vergleicht ohne Vorzeichen: eine Erstattung über denselben Betrag bekommt
  dieselbe Kategorie.
- Das Angebot zum neuen Preis steht nur, wenn genau eine Regel mit anderem Betrag auf Muster und gewählte Kategorie passt. Im Detail des
  Kassenbuchs steht es an der Stelle von „Regel für … anlegen?“ (`Detail.offerRow`).

## Abgleich mit der heutigen Seite
- Bleibt: Name, Wenn, Suchen in, Muster, Kategorie, „Regel aktiv“, „Muster testen“, Löschen mit „Rückgängig“, Fehler an der Regel,
  „Regeln nicht neu geladen“, leerer Zustand, Platzhalter beim Laden, ↑ ↓ und Esc am PC, „Neue Regel“ unten am Handy. Die Zustände ohne
  eigene Ansicht in der Skizze bleiben, wie sie sind.
- Entfällt: Nummer, Pfeile und der Satz zur Reihenfolge (mit der Prioritätenliste).
- Anders: „inaktiv“ und eine Art, die von „Enthält“ in „Payee & Memo“ abweicht, stehen hinter dem Muster statt in eigenen Spalten.

## Acceptance criteria
- [ ] Wird nach der Freigabe der Skizze verfeinert, mit jedem sichtbaren Element der Skizze als Kriterium.
- [ ] `npm run skizze:vergleich -- categorization-k57rh` endet mit Exit 0, Abweichungen nur die genannten.

## Offen
1. **Stille Regel:** ab wann eine Regel mit früheren Treffern gedämpft steht. Die Skizze dämpft nur Regeln ohne Treffer und inaktive.

## Notes
- Regeln speichern den Kategorienamen. Die Übersicht nimmt den Namen aus der Kategorienliste über die Id, sonst steht nach einer
  Umbenennung der alte da.
- Ob zwei Regeln kollidieren, sagt nur ein Abgleich an Buchungen. Trifft heute keine Buchung beide, fragt BB beim Anlegen nicht.
- Für bestehende Regeln gibt es noch keinen Vorrang. Beim Umbau braucht es eine Antwort für Paare, die heute schon dieselben Buchungen
  treffen (die heutige Reihenfolge übernehmen).
- Die Sperre „Erst Kategorie wählen“ im Durchgehen gilt auch bei einem Konflikt.
- Rückt eine Regel in eine andere Kategorie oder bekommt ein neues Muster, stellt sich dieselbe Frage wie beim Anlegen.
- „Greift auf diese Buchung“ prüft mit Betrag auch den Betrag. „Muster testen“ prüft weiter nur den Text.
- Zwei Regeln mit verschiedenen Beträgen kollidieren nie. Zwei mit gleichem Betrag und verschiedener Kategorie sind ein Konflikt wie jeder
  andere.
- Ein leeres Betragsfeld heißt jeder Betrag, 0 und Text sind ungültig (Fehler am Feld).
- Der Betrag steht im Modell als `Money`, in SQLite in Milliunits. `Rule` bekommt damit neue Felder: Fixtures in `scripts/*.test.mjs`
  mitziehen.
