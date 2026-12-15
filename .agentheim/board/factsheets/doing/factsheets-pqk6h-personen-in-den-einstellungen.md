---
id: factsheets-pqk6h
title: "Personen in den Einstellungen: Liste für „läuft auf“ mit Anzahl der Steckbriefe, anlegen, umbenennen, löschen mit Sperre, nach der freigegebenen Skizze"
status: doing
type: feature
context: factsheets
created: 2026-12-15
completed:
depends_on: [design-system-001-styleguide, factsheets-bzan0]
blocks: []
tags: [steckbrief, personen, einstellungen, frontend]
related_adrs: [0116]
related_research: []
prior_art: [factsheets-bzan0]
---

## Why
Das Feld „läuft auf“ eines Steckbriefs wählt eine Person aus einer kleinen Liste. Die Liste gehört dem Kontext
`factsheets`, gepflegt wird sie in den Einstellungen (Skizze factsheets-mww7f, Artboard „Personen in den
Einstellungen“, freigegeben von Roman am 2026-12-15). Der Server dafür steht seit factsheets-bzan0.

## What
Vorlage: Skizze https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW, Datei
`/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/project/Personen.dc.html`, Screenshot
`/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/screenshots/Personen.png`.

Elemente der Skizze, jedes ein Kriterium:
- Abschnitt „Personen“ in den Einstellungen mit dem Satz „Für „läuft auf“ im Steckbrief. Hat mit der Anmeldung nichts
  zu tun.“
- Je Person eine Zeile, 56 px hoch: Name, rechts „N Steckbriefe“ (Einzahl „1 Steckbrief“, ohne „keiner“), Knopf
  Umbenennen (Stift) und Knopf Löschen (✕), beide 48 px mit `aria-label` „<Name> umbenennen/löschen“.
- Löschen einer Person mit Steckbriefen ist gesperrt (gedämpft, `aria-disabled`). Ein Tipp darauf zeigt den Hinweis in
  `warning`-Tönung: „<Name> steht an N Steckbriefen. Erst dort eine andere Person wählen, dann löschen.“
- Feld „Neue Person“ (48 px, Schrift 16 px, Platzhalter „Name“) mit Knopf „Hinzufügen“ daneben.
- Umbenennen inline in der Zeile, Speichern mit Enter oder Knopf, Abbrechen mit Esc.
- Meldungen der Validierung (leer, zu lang, Name schon vergeben) stehen am Feld, nicht als Toast
  (`.claude/rules/task-ui-vorgaben.md`).

Abweichung von der Skizze: keine.

## Acceptance criteria
- [ ] Neben der Skizze verglichen (Screenshot der Einstellungen bei 412 px und am PC neben `Personen.png`), Abweichungen
      nur die genannten.
- [ ] Anlegen, Umbenennen und Löschen laufen über `FactsheetApi` und zeigen danach den neuen Stand ohne Neuladen.
- [ ] Löschen einer Person mit Steckbriefen ist gesperrt und nennt die Zahl, Löschen ohne Steckbriefe geht.
- [ ] Fehler der Validierung stehen am Feld, die Eingabe bleibt erhalten.
- [ ] Logik (Sperre, Zahl, Texte) in reinen Funktionen mit Tests unter .NET (Test-Doktrin Punkt 1), kein Browser-Test
      dafür.
- [ ] Fixtures in `scripts/*.test.mjs` nur mit ausgedachten Namen. Neue Pflichtfelder im selben Schritt nachziehen.
- [ ] `npm run test:sweeps` grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgespalten aus factsheets-rxszj beim Verfeinern nach der Freigabe der Skizze (2026-12-15), damit die Seite nicht zu
  groß wird.
- Nach dem Bau ein Punkt in der Prüfliste (Einstellungen, Handy und PC).
