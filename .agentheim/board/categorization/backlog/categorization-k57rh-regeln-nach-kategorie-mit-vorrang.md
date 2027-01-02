---
id: categorization-k57rh
title: "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung"
status: backlog
type: feature
context: categorization
created: 2027-01-02
completed:
depends_on: [design-system-001, categorization-a008q]
blocks: [categorization-gkrpn, categorization-xy7vk]
tags: [frontend, regeln, skizze, betrag]
related_adrs: [0087, 0094, 0098, 0128]
related_research: []
prior_art: [categorization-n3sxw, categorization-eap1c, categorization-enp54, categorization-t6j00, categorization-m47g8]
---

## Why
Niemand sieht, welche Regeln es gibt, welche noch wirken und was auf einer Kategorie landet. Die Reihenfolge mit Pfeilen sagt bei rund 100
Regeln nichts, echte Konflikte sind selten (Vision „Regeln · Sehen, was sie tun“, Punkte 2 und 3).

## What
Die Seite „Regeln“ nach der Skizze: eine Zeile je Kategorie, Suche, Formular mit Betrag, Vorrang und letzten Treffern, Frage beim Speichern.
Der Server dafür ist `categorization-a008q`. Durchgehen und Kassenbuch-Detail folgen mit `categorization-gkrpn`, „Regeln prüfen“ mit `categorization-xy7vk`.

## Skizze
`design/skizzen/categorization-k57rh/`, freigegeben von Roman am 2027-01-02, samt Betrag. Alle Daten erfunden.

| Ansicht | Zeigt |
|---|---|
| `uebersicht` | alle Kategorien zu |
| `uebersicht-offen` | eine Kategorie offen: Regeln, letzter Treffer, Anzahl, letzte Buchungen |
| `uebersicht-suche` | Suche nach „markt“ |
| `regel` | Formular im Panel oder Sheet mit Vorrang und letzten Treffern |
| `regel-betrag` | Regel mit Betrag, Vorrang „wegen Betrag“ ohne „Umkehren“ |
| `regel-aus-buchung` | Formular aus einer Buchung, „Nur bei 8,99 €“ übernimmt ihren Betrag |
| `vorrang` | Frage beim Anlegen |
| `durchgehen-konflikt` | zwei Regeln passen auf eine neue Buchung (`categorization-gkrpn`) |
| `durchgehen-preis` | neuer Preis: BB bietet an, den Betrag der Regel zu ändern (`categorization-gkrpn`) |

## Entschieden (Roman, 2027-01-01 und 2027-01-02)
- Hauptansicht ist die Kategorie, den Händler findet die Suche.
- Die Pfeile entfallen. Bei einem Konflikt fragt BB beim Anlegen und merkt sich die Antwort für dieses Paar. Fällt er erst bei einer neuen
  Buchung auf, rät BB nicht, das Durchgehen zeigt beide.
- Treffer und Korrekturen kommen aus den Ereignissen des Kassenbuchs, BB zählt nichts extra mit. Die Übersicht zählt ab dem 20.10.2026
  (seitdem gibt es `EntryCategorizedByRule` in der Produktion) und sagt das in einem Satz über der Liste.
- Der Betrag gehört in diese Task. Er ist optional und immer genau. Eine Regel mit Betrag schlägt dasselbe Muster ohne Betrag, ohne
  Rückfrage. Ändert sich der Preis, bietet BB an, die Regel anzupassen.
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
Liste (`uebersicht`, `uebersicht-offen`)
- [ ] Eine Zeile je Kategorie mit Regeln, in Gruppen und Reihenfolge des Budgets: Name, Muster mit Komma getrennt (mit Betrag dahinter, falls
      die Regel einen hat), letzter Treffer, Summe der Treffer, Pfeil. Unter 560 px Liste zweizeilig. Kategorien ohne Regel fehlen.
- [ ] Der Name kommt über die Id aus der Kategorienliste. Fehlt die Kategorie dort, steht der Name aus der Regel unter der Gruppe „Ohne Gruppe“
      am Ende.
- [ ] Beim Betreten sind alle zu, mehrere können offen sein.
- [ ] Offen: je Regel Name, Muster, letzter Treffer, Anzahl, nach letztem Treffer absteigend, dann Name. Hinter dem Muster stehen nur
      Abweichungen: „nur 8,99 €“, „nur Payee“, „nur Memo“, „Exakt“, „Regex“, „vor „X““, „nach „X““, „inaktiv“.
- [ ] Ohne Treffer steht „keiner“ und 0. Gedämpft sind Regeln ohne Treffer und inaktive.
- [ ] Darunter die letzten drei Buchungen über diese Regeln, die noch diese Kategorie tragen, und „Alle in <Kategorie> im Kassenbuch“ mit
      gesetztem Filter. Ohne solche Buchung fehlt der Block.
- [ ] Der Satz „Treffer zählen ab dem <Datum>.“ nimmt das Datum vom Server. Ohne ein einziges Ereignis fehlt er.
- [ ] Scheitert nur das Lesen der Treffer, steht die Liste trotzdem, ohne Zahlen und mit dem Grund darüber.

Suche (`uebersicht-suche`)
- [ ] Sie findet Name und Muster der Regel und Name der Kategorie, ohne Groß- und Kleinschreibung. Treffer stehen offen, darüber „3 Regeln in 3
      Kategorien“. Passt der Name der Kategorie, zeigt sie alle ihre Regeln.
- [ ] Ohne Treffer der leere Zustand nach Styleguide §7.12 mit „Suche leeren“.

Formular (`regel`, `regel-betrag`, `regel-aus-buchung`)
- [ ] Felder und Reihenfolge wie in der Skizze, ab 1024 px Muster und Betrag nebeneinander.
- [ ] Betrag: leer heißt jeder, Zifferntastatur, kein Vorzeichen. Ein ungültiger Wert steht als Fehler am Feld.
- [ ] Aus einer Buchung setzt „Nur bei <Betrag>“ den Betrag ein und verschwindet, solange etwas im Feld steht. „Greift auf diese Buchung“ prüft
      den Betrag mit und rechnet bei jeder Änderung neu.
- [ ] Vorrang: je Gegenregel eine Zeile „Gewinnt gegen“ oder „Verliert gegen“ mit Name und Kategorie. „Umkehren“ ändert den Entwurf,
      gespeichert wird mit „Speichern“. Entscheidet der Betrag, steht „wegen Betrag“ ohne „Umkehren“. Ohne Gegenregel fehlt der Abschnitt.
- [ ] Oben „4 Treffer, zuletzt am 12.12. Einer davon geändert.“, unten die letzten fünf Treffer mit „geändert auf <Kategorie>“.

Frage beim Speichern (`vorrang`)
- [ ] GIVEN der Server meldet einen offenen Konflikt WHEN „Regel anlegen“ getippt wird THEN steht die Frage im Formular und im Bild, keine
      Antwort ist vorgewählt, und der Hauptknopf ist gesperrt, bis jede Frage beantwortet ist. Das gilt auch für „Speichern“ und aus einer Buchung.
- [ ] Bei mehreren Gegenregeln steht je Paar eine Frage untereinander.
- [ ] Ändert sich danach Muster, Art, Suchen in, Betrag oder Kategorie, verschwinden Fragen und Antworten.

Was bleibt
- [ ] „gelöscht“ mit „Rückgängig“, Fehler an der Regel, „Regeln nicht neu geladen“, Platzhalter, leerer Zustand, „Regel wählen oder eine neue
      anlegen.“ verhalten sich wie heute. Zeile und Fehler stehen in der Kategorie der Regel, ist sie zu, geht sie dafür auf.
- [ ] Eine angelegte, gespeicherte oder wiederhergestellte Regel leuchtet in ihrer offenen Kategorie und rollt ins Bild.
- [ ] ↑ ↓ gehen durch die Regeln der offenen Kategorien, Esc schließt das Panel. Sind alle zu, tun die Pfeile nichts.

Rahmen
- [ ] `npm run skizze:vergleich -- categorization-k57rh <ansicht>` endet für `uebersicht`, `uebersicht-offen`, `uebersicht-suche`, `regel`, `regel-betrag`,
      `regel-aus-buchung` und `vorrang` mit Exit 0, Abweichungen nur die genannten.
- [ ] Neue DS-Varianten aus der Skizze (`data-ds="neu: …"`) stehen im Styleguide.
- [ ] Die Zustände `regeln*` im Layout-Sweep sind auf die neue Liste umgestellt, kein zusätzlicher Zustand. `npm run test:sweeps` ist grün.
- [ ] README von `categorization` nachgezogen, `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] `scripts/remoting-roundtrip.test.mjs` ruft im Fable-Kompilat `createRule` und `updateRule` mit `Precedence` und `RuleAmountChange` auf und liest
      `PrecedenceUndecided` und `getRuleHits` zurück (Listen von Records mit Option und Datum, Review von categorization-a008q).

## Notes
- „Muster testen“ prüft weiter nur den Text.
- Zahlen und Listen je Kategorie einmal vor dem Rendern rechnen (CLAUDE.md, große Listen).
- Der Zustand `regeln` misst das Leuchten an `rule-row`. In der neuen Liste muss dafür eine Kategorie offen sein (Bug design-system-ytgnc).
- Aus dem Review von categorization-a008q: `listKey` vergleicht nach Zeichencode, „Ärzte“ steht hinter „Zoo“. Innerhalb einer Kategorie deutsch
  sortieren. `createRule` und `updateRule` nennen nur die noch offenen Paare, die schon gegebenen Antworten müssen beim nächsten Speichern wieder mit.
