---
id: categorization-k57rh
title: "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen"
status: backlog
type: feature
context: categorization
created: 2027-01-02
completed:
depends_on: [design-system-001]
blocks: []
tags: [frontend, regeln, skizze]
related_adrs: [0082, 0087, 0094]
related_research: []
prior_art: [categorization-n3sxw, categorization-eap1c, categorization-enp54, categorization-t6j00, categorization-m47g8]
---

## Why
Niemand sieht, welche Regeln es gibt, welche noch wirken und was auf einer Kategorie landet. Die Reihenfolge mit Pfeilen sagt bei rund 100
Regeln nichts, echte Konflikte sind selten (Vision „Regeln · Sehen, was sie tun“, Punkte 2 und 3).

## What
Die Seite „Regeln“ zeigt eine Zeile je Kategorie. Die Prioritätenliste entfällt, an ihre Stelle tritt der Vorrang für genau ein Paar.
Betragsbedingung und „Regeln prüfen“ sind eigene Tasks danach.

## Skizze
`design/skizzen/categorization-k57rh/`, Freigabe durch Roman offen. Alle Daten erfunden.

| Ansicht | Zeigt | Gehört zu |
|---|---|---|
| `uebersicht` | alle Kategorien zu | diese Task |
| `uebersicht-offen` | eine Kategorie offen: Regeln, letzter Treffer, Anzahl, letzte Buchungen | diese Task |
| `uebersicht-suche` | Suche nach „markt“ | diese Task |
| `regel` | Formular im Panel oder Sheet mit Vorrang und letzten Treffern | diese Task |
| `vorrang` | Frage beim Anlegen | diese Task |
| `durchgehen-konflikt` | zwei Regeln passen auf eine neue Buchung | diese Task |
| `pruefen-zeile`, `pruefen-seite` | „Regeln prüfen“ Variante A: Zeile über der Liste und eigene Seite | spätere Task |
| `pruefen-oben` | „Regeln prüfen“ Variante B: Bereich oben auf der Seite | spätere Task |

## Entschieden (Roman, 2027-01-01 und 2027-01-02)
- Hauptansicht ist die Kategorie, den Händler findet die Suche.
- Die Pfeile entfallen. Bei einem Konflikt fragt BB beim Anlegen und merkt sich die Antwort für dieses Paar. Fällt er erst bei einer neuen
  Buchung auf, rät BB nicht, das Durchgehen zeigt beide.
- Treffer und Korrekturen kommen aus den Ereignissen des Kassenbuchs, BB zählt nichts extra mit.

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
1. **Regeln prüfen, Ort:** Variante A (Zeile und eigene Seite) oder B (oben auf der Seite). Empfehlung A: die Liste bleibt oben, die Zahl
   der Vorschläge steht trotzdem da.
2. **Regeln prüfen, Gedächtnis:** Die Skizze zeigt „Lassen“. Ein gelassener Vorschlag bleibt weg, bis sich an seinem Grund etwas ändert.
3. **Treffer vor dem 20.10.2026:** `EntryCategorizedByRule` gibt es in der Produktion erst seit diesem Tag. Die Skizze sagt es in einem Satz
   über der Liste. „Seit mehr als 13 Monaten nicht gegriffen“ lässt sich aus den Ereignissen allein erst ab dem 20.11.2027 sagen, vorher
   nur durch Nachrechnen der Muster an alten Buchungen (mit Zeilennummern der Bank im Memo, siehe README, „Prüftext einer Regel“).
4. **Stille Regel:** ab wann eine Regel mit früheren Treffern gedämpft steht. Die Skizze dämpft nur Regeln ohne Treffer und inaktive.

## Notes
- Regeln speichern den Kategorienamen. Die Übersicht nimmt den Namen aus der Kategorienliste über die Id, sonst steht nach einer
  Umbenennung der alte da.
- Ob zwei Regeln kollidieren, sagt nur ein Abgleich an Buchungen. Trifft heute keine Buchung beide, fragt BB beim Anlegen nicht.
- Für bestehende Regeln gibt es noch keinen Vorrang. Beim Umbau braucht es eine Antwort für Paare, die heute schon dieselben Buchungen
  treffen (die heutige Reihenfolge übernehmen).
- Die Sperre „Erst Kategorie wählen“ im Durchgehen gilt auch bei einem Konflikt.
- Rückt eine Regel in eine andere Kategorie oder bekommt ein neues Muster, stellt sich dieselbe Frage wie beim Anlegen.
