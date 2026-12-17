---
id: factsheets-n5b2z
title: "Steckbrief-Formular und Termin zeigen Falsches oder verstecken Fehler"
status: backlog
type: bug
context: factsheets
created: 2026-12-17
completed:
depends_on: [design-system-001, factsheets-grmc9]
blocks: []
tags: [bestandsreview, formular, terminregel]
related_adrs: [0098, 0116]
related_research: []
prior_art: [factsheets-rxszj, factsheets-bzan0, design-system-m7z9q]
---

## Why
G2 aus dem Bestandsreview factsheets vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-factsheets.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Stört im Alltag beim Befüllen der Steckbriefe.

## What
- src/Client/Components/Factsheets/View.fs:706 (Value 701-704) | standards/frontend/styleguide.md §2 „Datumsfeld“ | hoch | `Invalid` aus `form.RunsUntil = InvalidDate _` ableiten wie in den Einstellungen.
  Ein gelöschtes Zeichen in einem gültigen „läuft bis“ leert das ganze Feld, im Formular bleibt die ungültige Eingabe. „Speichern“ meldet dann ein falsches Datum an einem leeren Feld. Mit Fehler steht der Hinweis doppelt.
- src/Client/Components/Factsheets/View.fs:638-641 (Text 857) | README factsheets „Kosten und Rhythmus“ | hoch | Das Target auch für Kategorien ohne Steckbrief liefern (`CategoryWithoutFactsheet`) oder den Satz weglassen.
  Beim ersten Steckbrief einer Kategorie steht dort immer „Kategorie ohne Target“, auch wenn sie eines hat.
- src/Client/Components/Factsheets/State.fs:201 (dazu 207-208, 224; Anzeige View.fs:860) | standards/frontend/styleguide.md §7.13 Platz 2, §5 `Viewport.focusAndReveal` | hoch | Nach einer Ablehnung das erste Feld mit Fehler ins Bild holen, allgemeine Meldungen beim Speichern-Knopf zeigen.
  Am Handy steht „Speichern“ fest im Kopf, Fehler stehen am Feld oder ganz unten. Liegt die Stelle außerhalb des Bilds, passiert nach dem Tippen sichtbar nichts. Am Gerät ungeprüft.
- src/Client/Components/Factsheets/Types.fs:168-170 | README factsheets „Frühester Kündigungstermin“ | mittel | „sonst verlängert bis“ mit `Shared.Factsheets.periodEnd` vom gespeicherten Datum aus rechnen.
  Läuft bis 31.01., Verlängerung ein Monat: Für die Periode bis 28.02. steht „sonst verlängert bis 28.03.“, die Terminregel nennt den 31.03. Betroffen sind nur Enden am 29. bis 31.
- src/Server/Validation.fs:1158 | README factsheets, Aggregat Steckbrief | niedrig | Zwischen unbekannter und nicht anheftbarer Kategorie trennen wie `validateNoFactsheetNeeded`.

## Acceptance criteria

Feld „läuft bis“:

- [ ] Wird in einem gültigen Datum ein Zeichen gelöscht, bleibt der getippte Text stehen, und das Feld zeigt den Hinweis „Datum als TT.MM.JJJJ“ genau einmal, auch nach „Speichern“. Ein Datum außerhalb 1900 bis 2999 zeigt nur seinen eigenen Satz.
- [ ] Der getippte, noch ungültige Text steht auch dann noch im Feld, wenn das Formular neu gezeichnet wird (Kategorie-Auswahl am Handy öffnen und schließen, Seite verlassen und wieder betreten).
- [ ] Regressionstest ohne Browser, vor dem Fix rot: Aus `31.12.2026` wird `31.12.202`; was das Formular dem Datumsfeld übergibt, führt über `DateField.syncedText` zum Text `31.12.202` statt zum leeren Feld.

Target der Kategorie:

- [ ] Der Satz „Betrag und Rhythmus kommen aus dem Target der Kategorie“ nennt Betrag und Rhythmus auch bei einer Kategorie ohne Steckbrief und bei „Keiner nötig“. „Kategorie ohne Target“ steht nur, wenn sie im laufenden Monat keines hat. Ohne gewählte Kategorie fehlt der Satz.
- [ ] Das Lesemodell liefert das Target dafür an `CategoryWithoutFactsheet`. Regressionstest, vor dem Fix rot: Kategorie im Eingangskorb mit Target 120 € im Jahr, „+ Steckbrief“, der Satz nennt 120,00 € im Jahr.

Fehler nach dem Speichern:

- [ ] Lehnt der Client oder der Server das Speichern ab, bekommt das erste Feld mit Fehler in der Folge des Formulars den Fokus, und seine Meldung steht im Bild (`Viewport.focusAndReveal`). Das gilt am Handy und im Panel.
- [ ] Meldungen ohne Feld (keine Antwort, gescheitertes Löschen) stehen beim Speichern-Knopf: am Handy als erste Zeile unter dem Kopf des Sheets, am PC über der Knopfleiste, jeweils außerhalb des rollenden Inhalts und damit immer sichtbar. Ablehnung rot, fehlende Antwort gelb wie heute. Gibt es beides, bleibt der Fokus beim Feld.
- [ ] Regressionstests: unter .NET, welches Feld nach einer Ablehnung angesteuert wird (Anbieter fehlt; Kategorie und Portal-Link fehlerhaft ergibt Kategorie; nur allgemeine Meldung ergibt kein Feld). Dazu ein Browser-Test `[fokus]` bei 412 px: nach unten rollen, „Speichern“ ohne Anbieter, danach liegt der Fokus im Feld Anbieter und die Meldung im Bild.

Termin:

- [ ] „sonst verlängert bis“ nennt das Ende der nächsten Periode nach der Terminregel, gerechnet vom gespeicherten „läuft bis“ (`Shared.Factsheets.periodEnd`). Regressionstest, vor dem Fix rot: läuft bis 31.01.2027, Verlängerung ein Monat, Periode bis 28.02.2027 ergibt 31.03.2027 statt 28.03.2027.

Server:

- [ ] `validateFactsheet` meldet bei einer Kategorie aus BBs Liste, an die kein Steckbrief darf, `FactsheetCategoryNotAnchorableText`, und nur bei einer unbekannten `FactsheetCategoryUnknownText`, wie `validateNoFactsheetNeeded`. Test für beide Fälle, beide Sätze stehen am Feld Kategorie.
- [ ] Am Handy (412 px) den ersten Steckbrief einer Kategorie ohne Anbieter speichern: Es ist sofort zu sehen, was fehlt. [human-eye]
- [ ] `npm run test:sweeps` ist grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Refinement 2026-12-17: Alle fünf Befunde am Code nachgelesen, sie gelten.

- `DateField` schreibt den Hinweis bei `Invalid = true` selbst unter das Feld. Die Gruppe darf ihn deshalb nicht noch einmal zeigen (Vorbild: Stichtag der ING in `Settings/View.fs:1090`), und `Invalid` hängt an `InvalidDate _`, nicht an jeder Meldung des Felds.
- Beim neuen Zeichnen beginnt `DateField` mit dem Text aus `Value`, bei `InvalidDate` also leer. `InvalidDate` trägt den getippten Text; der Baustein braucht einen Weg, ihn anzunehmen. Andere Nutzer des Bausteins dürfen sich nicht ändern.
- `CategoryWithoutFactsheet` bekommt ein neues Feld: Fixtures in `scripts/` mitziehen. `categoryChoices` baut denselben Typ aus vorhandenen Steckbriefen und hat deren Target schon.
- Platz der allgemeinen Meldung: Styleguide §7.13 Platz 2 sagt „über dem Hauptknopf“. Am Handy steht der Hauptknopf in diesem Sheet im Kopf, deshalb direkt darunter.
- Der Fokus-Effekt liegt hinter einem Port, damit `update` unter .NET prüfbar bleibt.
- Hängt an factsheets-grmc9 (Eingaben gehen verloren), weil beide Tasks Formular, `State.fs` und den Vertrag ändern.
- Keine Skizze nötig, vorhandene Bausteine.
- README beim Integrieren nachziehen: **Steckbrief**, **Kosten und Rhythmus**, **Lesemodell der Steckbriefe**, **Kategorien ohne Steckbrief**.
