---
id: banking-import-ckk0h
title: "Karten ING und Consors: gelb statt „Eingerichtet“, solange nichts zum Abrufen gewählt ist"
status: done
type: feature
context: banking-import
created: 2027-01-01
completed:
depends_on: []
blocks: []
tags: [ing, consors, einstellungen, frontend]
related_adrs: [0126]
related_research: []
prior_art: [banking-import-nqgt0, banking-import-n4z2a, banking-import-kqj13]
---

## Why
Die Köpfe der Karten ING und Consors sagen grün „Eingerichtet“, sobald Kennung und Passwort gesetzt sind. Ohne gewähltes Konto oder Depot ruft BB
nichts ab, und das Sheet „Abrufen“ zeigt „übersprungen, nicht eingerichtet“. Entscheidung Roman (Prüfliste `w31-nqgt0-status`, 2027-01-01): beide
Karten gelb, bis etwas gewählt ist.

## What
Ein weiterer Fall in `IngStatus` und `ConsorsStatus` (`src/Client/Components/Settings/Types.fs`) zwischen „Nicht eingerichtet“ und „Eingerichtet“, in
beiden Karten mit demselben Wort „Nichts gewählt“ (Roman, 2027-01-01).

## Acceptance criteria
- [x] ING mit Kennung und Passwort, ohne Importkonto und ohne Depot: gelb (Wort und Punkt) „Nichts gewählt“. Ein Importkonto oder ein Depot reicht
      für „Eingerichtet“.
- [x] Consors mit Kennung und Passwort, ohne Depot: gelb mit demselben Wort. Mit Depot „Eingerichtet“.
- [x] „Gesperrt“ und bei Consors „TAN nötig“ gehen weiter vor, ohne Kennung oder Passwort bleibt „Nicht eingerichtet“.
- [x] Nach „Depot speichern“ und „Konten speichern“ wechselt der Kopf ohne Neuladen, auch zurück zu Gelb beim Abwählen.
- [x] „Zu tun“ bekommt keinen neuen Eintrag (`consorsTodo` in `src/Client/Components/Overview/Types.fs`).
- [x] Die Bedingung ist dieselbe wie beim Untertitel des Sheets „Abrufen“ (`src/Client/Components/Fetch/Types.fs`), nicht ein zweites Mal
      formuliert, wenn es ohne Umweg geht.
- [x] README banking-import (Karte ING, Karte Consors, **Stand der Bankverbindung**) nachgezogen.
- [ ] [human-eye] Ein Punkt in der Prüfliste mit Bild beider Karten bei 412 px und am PC.

## Notes
- Abweichung von den Skizzen banking-import-nqgt0 und banking-import-h6qw5: Zeigt eine Ansicht „Eingerichtet“ ohne Auswahl, gilt diese Task. Keine neue
  Skizze, die Farbe und der Baustein (`statusPill`) gibt es schon.
- `scripts/consors-tan.test.mjs` wartet auf „Eingerichtet“, prüfen, ob dort schon ein Depot gewählt ist.

## Outcome

Die Köpfe der Karten ING und Consors zeigen mit Kennung und Passwort, aber ohne Auswahl gelb „Nichts gewählt“. „Eingerichtet“ steht bei der ING erst mit einem Importkonto oder Depot da, bei Consors erst mit Depot. Nur Wort und Farbe im Kopf ändern sich: Inhalt der Karte, „Verbindung testen“ und „Zu tun“ bleiben.

**Umsetzung**
- `src/Client/Components/Settings/Types.fs`: neue Fälle `IngNothingChosen` und `ConsorsNothingChosen`, gemeinsames Wort `nothingChosenText`. Reihenfolge: Gesperrt, bei Consors „TAN nötig“, Eingerichtet, Nichts gewählt, Nicht eingerichtet.
- `src/Client/Components/BankConnectionBadge.fs`: `ingSetUp` und `consorsSetUp` neben `comdirectSetUp`. Kopf und Untertitel des Sheets „Abrufen“ (`fetchSubtitle`) rufen dieselben Funktionen, die zwei lokalen in `Fetch/Types.fs` sind weg. Den FinTS-Dienst prüft `fetchSubtitle` selbst dazu, die Karten zeigen ohne ihn gar keinen Status.
- `src/Client/Components/Overview/Types.fs`: `consorsTodo` gibt für den neuen Fall keinen Eintrag.
- `src/Client/Components/Settings/View.fs`: nur ein Kommentar. Die Pille war schon für alles außer „Eingerichtet“ gelb.
- `scripts/consors-tan.test.mjs`: der Test `[scroll]` hatte kein Depot in den Daten und wartet jetzt auf „Nichts gewählt“.

**Tests (rot vor dem Code)**
- Mit den neuen Fällen im Typ, aber ohne Bedingung: 3 Tests der Karte ING und 6 der Karte Consors rot, alle an der Aussage (`IngReady` bzw. `ConsorsReady` statt `…NothingChosen`). Danach grün.
- Neu: Statustabelle der Karte ING (gab es noch nicht) und „Der Kopf wechselt nach „Konten speichern“ ohne Neuladen“ (Konto, nur Depot, Konto abgewählt mit Depot, alles abgewählt). Erweitert: Statustabelle Consors, „Depot speichern“ samt Abwählen, „Zu tun“ ohne Depot, Untertitel bei gesperrter ING.
- Gegenprobe mit drei Mutanten, alle rot: `||` statt `&&` in `ingSetUp`, `consorsSetUp` ohne Depot, ein Eintrag in „Zu tun“ für `ConsorsNothingChosen` (einzeln gebaut, zusammen mit dem zweiten Mutanten blieb er verdeckt).
- Die Farbe prüft kein Test. Gemessen im Browser bei 412 und 1440 px, in einem Seitenaufruf ohne Neuladen: Wort und Punkt `rgb(205, 178, 122)` ohne Auswahl, `rgb(91, 228, 121)` nach „Depot speichern“ und „Konten speichern“ (nur ein Depot), wieder gelb nach dem Abwählen.

**Gate:** `VERIFY: PASS` (dotnet 8178, node 607), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-ckk0h.gate.log`. Danach keine Datei im Worktree geändert. Sweeps nicht gelaufen, `scripts/layout-states.mjs` ist unverändert.

**Skizzen-Vergleich, vorher und nachher gemessen**
- `banking-import-nqgt0`: vorher 8 Meldungen („Fläche dahinter“ ab 1024 px), nachher dieselben 8 und 18 neue.
- `banking-import-h6qw5`: vorher ohne Unterschied (Exit 0), nachher 18 neue, also Exit 1.
- Alle neuen Meldungen stehen in der Ansicht `waehlen` am Status im Kopf, je Breite zwei (Klasse `text-success` gegen `text-attention`, Farbe grün gegen gelb). Die Skizzen zeigen dort „Eingerichtet“ ohne Auswahl, das ist die in der Task genannte Abweichung. Beide Skizzen sind unverändert.

**README:** Delta für banking-import (Stand der Bankverbindung, Karte ING, Karte Consors, Karten Comdirect und Sync-Einstellungen), `check:readme-delta` mit Exit 0, „Ganz nachlesen: keine Einträge“. **Abrufen** stimmt weiter und bleibt. In ledger nennen drei Einträge die eingerichtete ING im Zusammenhang mit ING-Buchungen, sie passen. design-system hat keinen Satz dazu.

**Für die Prüfliste [human-eye]:** Einstellungen, Karten ING und Consors, Handy 412 px und PC. Sichtbar nur mit gesetzter Kennung und Passwort und ohne gewähltes Konto oder Depot. Zu sehen: gelber Punkt und „Nichts gewählt“ rechts im Kopf. Bilder mit erfundenen Daten:
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ckk0h-ing-412.png`
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ckk0h-ing-1440.png`
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ckk0h-consors-412.png`
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ckk0h-consors-1440.png`

Keine Follow-ups, nichts für die Kann-Sammlung.

## Nach dem Review

- **Verlorene Antwort bei der ING:** Ging die Antwort auf „Konten speichern“ oder „Zugangsdaten speichern“ verloren, las die Karte nicht nach und konnte weiter
  „Nichts gewählt“ sagen, obwohl gespeichert war. Jetzt liest sie ihre Sicht nach wie Consors, Formular und Eingaben bleiben (Test rot vor dem Fix).
- Offen für Roman: Bei offener Wahl mit vorbelegten Häkchen steht im Kopf „Nichts gewählt“, bis gespeichert ist (Prüfliste).
- Zwei Punkte in der Kann-Sammlung (20 und 21).
