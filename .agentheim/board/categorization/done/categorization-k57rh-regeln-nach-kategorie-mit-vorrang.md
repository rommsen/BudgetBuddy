---
id: categorization-k57rh
title: "Regeln nach Kategorie: eine Zeile je Kategorie mit Mustern, letztem Treffer und Anzahl, Suche nach Händler, Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen, genauer Betrag als Zusatzbedingung"
status: done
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

## Verifier note (iteration 1)
VERDICT: FAIL, `likely-fixable`. Vom Conductor behoben:
- Löschen am PC, während die Suche die Regel nicht zeigt: Zeile „gelöscht“ und „Rückgängig“ fehlten, die nächste Aktion nahm sie ganz weg.
- Gescheitertes „Rückgängig“ in einer zugeklappten Kategorie: die rote Zeile mit „Erneut“ blieb verborgen.
- Styleguide: `disclosureTableRow` stand vor `disclosureLead`, dessen „dasselbe“ dadurch falsch bezog.
Anmerkungen, mit behoben: inaktive Gegenregeln standen als „nach „X““ da, und „Umkehren“ wurde auch gespeichert, wenn die Zeile danach
verschwand oder der Betrag entschied.

## Outcome

Die Seite „Regeln“ steht nach der Skizze: eine Zeile je Kategorie, Suche, Formular mit Betrag, Vorrang und letzten Treffern, Frage beim Speichern. Der Sweep-Lauf (`npm run test:sweeps`) steht noch aus, den macht der Conductor.

**Was wo liegt**
- Liste: `src/Client/Components/Rules/ByCategory.fs` (neu, rein) rechnet Gruppen, Kategorien, Zahlen, Abweichungen, letzte Buchungen und Suche einmal vor dem Rendern.
- Formular: `src/Client/Components/Rules/State.fs` hält Betrag, „Umkehren“, Fragen und Antworten. Frühere Antworten gehen beim nächsten Speichern wieder mit, auch nach einer verlorenen Antwort. Solange es speichert, ändert sich am Entwurf nichts, nur „Muster testen“ bleibt frei.
- „Alle in <Kategorie> im Kassenbuch“: `src/Client/State.fs`. Von „Regeln“ lud das Kassenbuch eine schon geladene Liste nicht neu, hier lädt sie mit dem neuen Filter.
- Engine und Formular teilen sich in `src/Shared/Domain.fs`, wann der Betrag entscheidet (`ruleWinsByAmount`), und die Grenzen des Betrags (`ruleAmountProblem`). Dort liegt auch die deutsche Sortierung (`germanSortKey`).
- Neue DS-Varianten, alle in Styleguide-Text und Route `/styleguide`: `Button.disclosureTableRow`, `Button.RowAccent`, `Form.conflictQuestion` mit `conflictOption`, `Detail.precedenceRow`, `Detail.ruleHits`, `Detail.bookingLine`. `Form.submitButtonBlock` hat jetzt Kennung und Sperre.

**Server erweitert:** `RuleHitSummary.LatestPerCategory`, je Regel und heutiger Kategorie die letzten drei Treffer. Mit den letzten fünf allein fehlten Zeilen in „Letzte Buchungen“, wenn davon viele geändert sind. Das Feld hängt nicht an der Kategorie der Regel und stimmt deshalb auch, wenn sie sich ändert.

**Skizze**
- `npm run skizze:vergleich -- categorization-k57rh <ansicht>` endet für alle sieben Ansichten mit Exit 0. Ohne Ansicht meldet es die zwei aus categorization-gkrpn als fehlend.
- In `regel` und `regel-betrag` lässt die Skizze „Letzte Buchungen“ unter der offenen Kategorie weg. Die Fixture liefert dort keine, damit der Vergleich aufgeht. In BB steht der Block auch dort, wie das Kriterium es verlangt.
- Zwei Regeln ohne Treffer stehen nach Name („Fischhaus“ vor „Musterkauf City“), die Skizze hat sie umgekehrt. „Markt“ nennt beide Gegenregeln, die Skizze nur eine. Beides folgt den Kriterien.
- Bilder (erfundene Daten, nach der letzten Änderung), je bei 412 und 1440 px: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/k57rh-<ansicht>-<breite>.png` mit `uebersicht`, `uebersicht-offen`, `uebersicht-suche`, `regel`, `regel-betrag`, `regel-aus-buchung`, `vorrang`.

**Selbst entschieden**
- Gewinnt eine Regel allein durch den Betrag, steht bei ihr kein „vor „X““, nur „nur 8,99 €“ (so in der Skizze). Die andere trägt „nach „X““.
- Der Abschnitt „Vorrang“ steht nur bei bestehenden Regeln. Eine neue hat noch keinen gespeicherten; offene Paare fragt BB beim Speichern.
- Auch „Regel aktiv“ ausschalten nimmt die Fragen weg, eine inaktive Regel greift nirgends.
- Meldet der Server ein schon beantwortetes Paar noch einmal, ist die Antwort wieder leer.
- Ein ungültiger Betrag steht erst beim Speichern als Fehler am Feld, sonst flackerte er beim Tippen von „0,99“. Ein getipptes Vorzeichen nimmt das Feld nicht an.
- Die Suche zeigt keine „Letzten Buchungen“ (so in der Skizze). Ein Tipp klappt auch dort eine Kategorie zu.
- Zeigt die Suche eine gerade gespeicherte Regel nicht, leert sie sich, solange das Formular noch offen war.
- Ein Fehler an einer Regel, die gerade nicht zu sehen ist (zugeklappt oder nicht in der Suche), steht über der Liste.
- Ein Zeichen ohne Feldfokus geht in die Suche, und ↑ ↓ wirken auch aus dem Suchfeld (Styleguide §7.8 gilt für jede Liste mit Suche und Panel).
- In der Frage wählen die Pfeiltasten die andere Antwort. Sonst öffnete die Taste eine andere Regel und der Entwurf wäre weg.
- Scheitert das Lesen des Vorrangs, gilt das Laden der Regeln als gescheitert. Ohne ihn zeigte das Formular keine Gegenregel, obwohl es welche gibt.
- Bis die Kategorien da sind, bleibt der Platzhalter stehen, sonst stünden kurz alle Regeln unter „Ohne Gruppe“.
- Texte, die weder Skizze noch Task nennen: „Noch kein Treffer.“, „1 Treffer, am 12.12. Geändert.“, „3 davon geändert.“, „geändert, aufgeteilt“, „geändert, ohne Kategorie“, „Treffer werden gelesen…“, „Treffer nicht gelesen“, „Kein Treffer / Keine Regel passt zur Suche.“
- Ein Eingang in den Trefferlisten steht grün mit „+“ wie im Kassenbuch.

**Tests**
- Liste, Betrag, Vorrang und Frage entstanden vor der Logik, gegen leere Funktionen: 54 von 156 rot (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-k57rh.red.log`). Der Servertest und der Sprung ins Kassenbuch waren ebenfalls zuerst rot. Die Browser-Tests und der Fall „Seite bereit“ kamen nach dem Code.
- Neu: `src/Tests/RulesByCategoryTests.fs` (28), `src/Tests/RulesPrecedenceClientTests.fs` (23, darunter eine Aufzählung aller Reihenfolgen bis Tiefe 6 mit mehreren Konflikten, teilweisen und verlorenen Antworten), drei in `RulesListTests.fs`, je einer in `RuleQueryHandlerTests.fs` und `AppReadinessTests.fs`, drei in `scripts/regeln-tab.test.mjs`, einer in `scripts/remoting-roundtrip.test.mjs` (`createRule`, `updateRule`, `PrecedenceUndecided`, `getRuleHits` im Fable-Kompilat gegen den echten Server).
- Gegenprobe mit 16 Mutanten, alle rot: „Umkehren“ geht nicht mit, frühere Antworten fallen weg, Entwurf beim Speichern frei, Betrag löscht die Frage nicht, Vorrang der gelöschten Regel geht verloren, Suche leert sich nicht, überholte Treffer zählen, Kategorie geht nicht auf, offene Frage sperrt nicht, Vorrang vor Betrag, Buchung doppelt, Sortierung nach Zeichencode, Kategorien ohne Ende erwartet, Seite zu früh bereit, Kassenbuch lädt nicht neu, nur zwei je Kategorie.
- Gelöscht, weil das Verhalten weg ist: „Art am PC und Bedingung am Handy“, „Die Liste steht nach Name …“. Ersetzt: „Die Zeile „gelöscht“ steht an der Stelle der Regel“ (jetzt in `RulesByCategoryTests.fs`) und der Konflikt als Satz (jetzt als Frage in `RulesPrecedenceClientTests.fs`). Die übrigen sind umgeschrieben.
- Sweep-Zustände: `regeln*` zeigen die neue Liste mit offenen Kategorien, keiner kam dazu. `regeln-panel` und `regeln-sheet-picker` messen unterwegs auch das Formular mit Treffern, Vorrang und zwei Fragen. Einzeln grün gelaufen: alle `regeln*`, `durchgehen-regel`, `durchgehen-details-payee`, der Tasten-Sweep für „Regeln“ und die davon berührten Gegenbeweise.
- Gate: `VERIFY: PASS` (8385 .NET-Tests, 614 Node-Tests), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-k57rh.verify.log`. Danach ist keine Datei geändert.

**READMEs**
- `categorization` im Block README_DELTA (gleich `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-k57rh.delta-categorization.iter-1.json`).
- `ledger`: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-k57rh.delta-ledger.iter-1.json`
- `design-system`: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/categorization-k57rh.delta-design-system.iter-1.json`
- `npm run check:readme-delta -- --bc <bc> --delta <datei>` mit den beiden anderen als `--also` endet für alle drei mit Exit 0. Handänderungen gibt es keine, „Ganz nachlesen“ nennt keine Einträge.

**Kann-Sammlung**
- Tag und Monat ohne Jahr (wie in der Skizze) werden in der Trefferspalte mehrdeutig, sobald die Zählung älter als ein Jahr ist.
- „Regel aktiv“ nimmt während des Speicherns keinen Tipp an, sieht aber nicht gesperrt aus (`Input.toggle` kennt keine Sperre).

**Nachbesserung nach dem Verifier (Iteration 2, Conductor)**
- Die Zeile „gelöscht“ mit „Rückgängig“ steht immer da, auch wenn die Suche die Regel nicht trifft. Vorher fehlte sie dann, und die nächste
  Aktion nahm sie ganz weg. Steht sonst nichts da, heißt der Satz „Keine Regel passt zur Suche.“.
- Scheitert „Rückgängig“, geht die Kategorie auf, auch in der Suche.
- Inaktive Gegenregeln stehen nicht mehr da. „Umkehren“ geht beim Speichern nur mit, solange seine Zeile im Formular steht.
- Vier Tests, alle vor dem Fix rot, danach 8389 .NET-Tests grün. `disclosureTableRow` steht im Styleguide hinter `disclosureLead`.
