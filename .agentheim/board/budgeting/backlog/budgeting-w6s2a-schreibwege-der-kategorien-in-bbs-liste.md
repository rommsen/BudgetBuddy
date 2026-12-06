---
id: budgeting-w6s2a
title: "Schreibwege der Seite Kategorien schreiben in BBs Kategorienliste: mit YNAB-Ziel zuerst YNAB und dessen Id, ohne YNAB-Ziel nur BB mit eigener Id"
status: backlog
type: feature
context: budgeting
created: 2026-12-06
completed:
depends_on: [budgeting-c4t7k]
blocks: []
tags: [etappe-4, ohne-ynab, stammdaten, kategorien, schreibweg, server]
related_adrs: ["0111", "0088", "0106", "0101"]
related_research: []
prior_art: [budgeting-nyx75, budgeting-sn2sn, budgeting-wyhhr]
---

## Why
Etappe 4 Punkt 2 (ADR 0111 Punkt 2 und 7). Anlegen, Umbenennen und Verschieben einer Kategorie und das Anlegen und
Umbenennen einer Gruppe gehen heute zuerst zu YNAB, danach zieht der Spiegel nach (`RefreshMirror`, ADR 0088 Punkt 1).
YNAB vergibt die Id. Das Deaktivieren liest das Verfügbare live aus YNAB (`FetchMonth`). Ohne YNAB scheitert alles.
Die Befehle sollen ab jetzt BBs Liste schreiben und ohne YNAB-Ziel allein in BB laufen, damit Etappe 4 Punkt 7 nur
noch den Schalter umlegt.

## What
- Eine Funktion entscheidet, ob ein YNAB-Ziel aktiv ist. In dieser Task: Token und Budget sind in den Einstellungen
  gesetzt. Punkt 7 hängt sie an den Schalter „ohne YNAB“. Kein anderer Ort im Code trifft diese Entscheidung für die
  Kategorie-Befehle.
- Mit YNAB-Ziel: zuerst der Aufruf zu YNAB wie heute. Bei Erfolg schreibt der Befehl die Zeile (neue Kategorie oder
  Gruppe mit YNABs Id, neuer Name, neue Gruppe) in derselben Anfrage in BBs Liste. Bei einem YNAB-Fehler bleibt die
  Liste unverändert und die Meldung ist die heutige.
- Ohne YNAB-Ziel: kein YNAB-Aufruf. Eine neue Kategorie oder Gruppe bekommt eine Guid von BB und steht am Ende ihrer
  Gruppe bzw. am Ende der Gruppen (ADR 0111 Punkt 9).
- BB prüft die Regeln der Liste in beiden Fällen selbst, vor dem YNAB-Aufruf: Name nicht leer, höchstens 50 Zeichen,
  eindeutig je Gruppe ohne Unterschied der Schreibweise (Gruppenname eindeutig unter den Gruppen), Verschieben nie in
  eine deaktivierte Gruppe, interne Kategorien und die interne Gruppe unveränderlich. Die Meldungen stehen wie heute
  am Feld (Styleguide §5); für neue Fälle gilt der Wortlaut unten.
- Deaktivieren einer Kategorie oder Gruppe liest Verfügbar und künftige Zuweisungen aus dem Lesepfad der Budget-Seite
  statt per `FetchMonth`.
- `ledger_categories` bekommt den neuen Namen im selben Schritt, damit Liste, Historie und Detail im Kassenbuch ihn
  sofort zeigen.
- Sichtbar ändert sich nur: die Seite zeigt eine neue oder umbenannte Kategorie ohne das Warten auf den Spiegel.

Neue Meldungen am Feld, falls es sie noch nicht gibt (vorhandene Sätze gelten weiter):
- „Diesen Namen gibt es in der Gruppe schon.“
- „Diese Gruppe gibt es schon.“
- „Der Name hat höchstens 50 Zeichen.“

## Acceptance criteria
- [ ] GIVEN ein YNAB-Ziel und ein Fake-Port, der eine Kategorie mit Id anlegt, WHEN „Kategorie anlegen“ läuft, THEN
      steht die Kategorie mit dieser Id, Gruppe und Position am Ende der Gruppe in BBs Liste, bevor ein Spiegel-Lauf
      stattfand, und `RefreshMirror` wurde dafür nicht gebraucht (Handler-Test).
- [ ] GIVEN ein YNAB-Ziel und ein Port, der scheitert, WHEN angelegt, umbenannt oder verschoben wird, THEN ist BBs
      Liste unverändert und die Meldung ist die heutige.
- [ ] GIVEN kein YNAB-Ziel (Token leer), WHEN eine Kategorie und eine Gruppe angelegt werden, THEN tragen beide eine
      neue Guid, stehen am Ende, und der YNAB-Port wurde nicht gerufen.
- [ ] GIVEN kein YNAB-Ziel, WHEN umbenannt und in eine andere Gruppe verschoben wird, THEN trägt die Liste den neuen
      Stand und `ledger_categories` den neuen Namen.
- [ ] GIVEN eine Gruppe mit „Urlaub“, WHEN in ihr „urlaub“ angelegt oder eine andere Kategorie so umbenannt wird,
      THEN lehnt BB mit „Diesen Namen gibt es in der Gruppe schon.“ ab, ohne YNAB-Aufruf; derselbe Name in einer
      anderen Gruppe ist erlaubt.
- [ ] GIVEN ein leerer Name, ein Name mit 51 Zeichen, ein Verschieben in eine deaktivierte Gruppe und der Versuch, eine
      interne Kategorie umzubenennen, THEN lehnt BB jeden Fall mit einem konkreten Satz ab; alle Fehler einer Anfrage
      werden gesammelt (`Validation.fs`).
- [ ] GIVEN ein YNAB-Port, der bei `FetchMonth` scheitert, und ein Monatsstand in BB, WHEN eine Kategorie mit
      Verfügbar 0 deaktiviert wird, THEN gelingt es; hat sie Verfügbares oder eine künftige Zuweisung, lehnt BB wie
      heute mit Betrag ab.
- [ ] Die Entscheidung „YNAB-Ziel aktiv“ steht an genau einer Stelle; die Kategorie-Befehle fragen nirgends sonst Token
      oder Budget ab (`grep` im Outcome).
- [ ] Der Schattenvergleich aus budgeting-c4t7k meldet nach einem Anlegen, Umbenennen und Verschieben mit YNAB-Ziel und
      anschließendem Spiegel-Lauf keine Abweichung (Handler-Test über beide Schritte).
- [ ] README budgeting beschreibt den Schreibweg in beiden Fällen; ADR 0088 hat den Nachtrag zu Punkt 1.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Der Fall „ohne YNAB-Ziel“ hat in der Produktion bis Punkt 7 keinen Aufrufer, weil dort Token und Budget gesetzt
  sind. Das README sagt das ausdrücklich.
- Eigene Reihenfolge der Gruppen baut BB nicht (ADR 0111 Punkt 9).
- Targets (`WriteGoal`, `FetchCategoryGoals`) gehören zu Punkt 4 und Punkt 1, nicht hierher.
- Fundstellen: `Budgeting/Categories.fs:16-140`, `Budgeting/CommandHandlers.fs`, `Validation.fs`.
- Gemeinsame Dateien mit budgeting-h5n8x (`Budgeting/Categories.fs`, `Api.fs`): nicht in derselben Welle.
