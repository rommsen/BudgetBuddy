---
id: infrastructure-wva2t
title: Skizzen als HTML mit BBs gebautem CSS im Repo, damit der Worker sie nur noch nach Feliz überträgt und der Abgleich per Skript läuft
status: backlog
type: feature
context: infrastructure
created: 2026-12-16
completed:
depends_on: []
blocks: []
tags: [skizze, werkzeug, design-system, ablauf]
related_adrs: []
related_research: []
prior_art: []
---

## Why
budgeting-hv4t8 brauchte vier, factsheets-rxszj fünf Runden am Verifier, fast nur wegen Abweichungen von der Skizze
(früher schon design-system-hcexn, factsheets-pqk6h, ledger-dxxj7). Die Skizze im Artifact hat eigenes CSS mit Hex-
und px-Werten und eigenen Klassen. Der Worker übersetzt jeden Wert auf Token und DS-Bausteine und entscheidet dabei
nachts, ob ein DS-Baustein reicht oder eine neue Variante nötig ist. Der Verifier misst nach, findet 2 px oder 12 statt
14 px, die nächste Runde beginnt. Das kostet viel Zeit und Tokens.

In Souls wurden die HTML-Prototypen vor der Spec in den Style Guide überführt, mit denselben Tokens und Klassen wie die
App. Der Worker setzt dort um, statt zu übersetzen. Roman hat am 2026-12-16 zugestimmt, das für BB so zu machen.

## What
1. **Skizze als HTML mit BBs CSS.** Eine Skizze liegt im Repo unter `design/skizzen/<task-id>/` und lädt das gebaute
   CSS von BB (Tailwind 4 mit den Tokens aus `src/Client/styles.css`). Jede Klasse darin ist eine BB-Klasse. Hex- und
   px-Werte gibt es dort nicht; `guard:tokens` und `guard:classes` laufen auch über `design/skizzen/**`.
2. **DS-Bausteine im Markup benannt.** Jeder Teil trägt `data-ds="<Modul>.<Baustein>"` (etwa
   `data-ds="Button.overspentAction"`) oder `data-ds="neu: <Modul>.<Baustein>"` für eine neue Variante. Ob ein
   Baustein reicht, entscheidet Roman bei der Freigabe der Skizze.
3. **Freigabe als Artifact.** Für die Abnahme am Handy wird dieselbe Datei mit eingebettetem CSS als claude.ai-Artifact
   veröffentlicht (Kommentare und Tweaks bleiben möglich). Die Datei im Repo ist die Vorlage, das Artifact nur die
   Ansicht. Änderungen aus der Abnahme fließen in die Repo-Datei zurück.
4. **Worker überträgt 1:1** nach Feliz: gleiche Klassen, gleiche Struktur, gleiche `data-testid`. Die Task sagt dann
   „Markup der Skizze nach Feliz, Abweichungen nur die genannten“.
5. **Vergleich per Skript.** Ein Skript rendert Skizze und BB-Zustand im Browser und vergleicht je `data-testid` die
   Klassen und die berechneten Stile (Schrift, Größe, Gewicht, Farbe, Höhe, Innenabstand, Rand, Radius, erste nicht
   transparente Fläche dahinter) an den Breiten aus `.claude/rules/skizze-abgleich.md`. Worker und Verifier lassen es
   laufen, statt selbst zu messen.
6. **Doku nachziehen.** CLAUDE.md (Abschnitt „Ablauf“, Absätze zu Skizzen und zum Conductor, der Skizzen für Worker
   und Verifier in den Scratchpad legt) und `.claude/rules/skizze-abgleich.md` beschreiben den neuen Weg.

## Acceptance criteria
- [ ] `design/skizzen/<task-id>/index.html` lädt das gebaute BB-CSS; ein Beispiel liegt im Repo und rendert mit BBs
      Tokens (Screenshot im Outcome).
- [ ] `guard:tokens` und `guard:classes` prüfen `design/skizzen/**`; ein Test belegt, dass ein Hex-Wert und eine
      unbekannte Klasse in einer Skizze rot werden.
- [ ] Ein Skript erzeugt aus der Repo-Skizze eine einzelne HTML-Datei mit eingebettetem CSS zum Veröffentlichen als
      Artifact.
- [ ] Ein Wächter prüft, dass jedes sichtbare Element mit `data-testid` in einer Skizze ein `data-ds` trägt oder
      ausdrücklich als freies Markup gekennzeichnet ist.
- [ ] Das Vergleichsskript meldet je `data-testid` und Breite die Unterschiede in Klassen und berechneten Stilen und
      endet bei Unterschieden mit Exit ungleich 0; ein Test mit absichtlich abweichendem Paar ist rot.
- [ ] CLAUDE.md und `.claude/rules/skizze-abgleich.md` beschreiben den Weg: Skizze im Repo, Freigabe als Artifact,
      Übertragung 1:1, Vergleich per Skript.
- [ ] Erprobt an der nächsten Skizze (etwa für factsheets-zpdet, Verzahnung der Steckbriefe mit dem Budget). [human-eye]

## Notes
Ersetzt infrastructure-wqkpe (Messwerkzeug mit berechneten Stilen): das Vergleichsskript hier ist dieselbe Messung,
nur einfacher, weil Skizze und BB dasselbe CSS nutzen. wqkpe wird verworfen, sobald Roman zustimmt.

Offen für die Verfeinerung:
- **Klassen, die nur in der Skizze stehen.** Tailwind 4 erzeugt nur Klassen, die es in seinen Quellen findet. Soll
  `design/skizzen/**` eine `@source` in `styles.css` werden (dann landen Skizzen-Klassen im Produktions-CSS), oder
  baut die Skizze ein eigenes CSS aus denselben Tokens? Folge für `guard:classes` klären.
- **Zustände.** Wie bildet eine Skizze mehrere Ansichten ab (Handy, PC, Panel offen, leere Liste)? Eine Datei je
  Ansicht oder ein Umschalter in der Seite; wie findet das Vergleichsskript den passenden BB-Zustand
  (`scripts/layout-states.mjs`)?
- **Verhältnis zu `/styleguide`.** Neue DS-Varianten (`data-ds="neu: …"`) entstehen erst beim Bau. Kommt die Variante
  zuerst in `src/Client/DesignSystem/` und dann in die Skizze, oder umgekehrt?
- **Bestehende Skizzen** (claude.ai-Artifacts) bleiben gültig, bis eine Seite neu skizziert wird; nur neue Skizzen
  gehen den neuen Weg.
- Werkzeug-Tests gehören laut CLAUDE.md zu den Sweeps oder ins Gate, je nachdem, ob sie einen Browser brauchen; Kennung
  festlegen.
