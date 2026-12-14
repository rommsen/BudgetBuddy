---
id: 0075
title: Farbrollen. Gelb als neuer Token für "offen, kein Fehler", neutrale Standard-Knöpfe, Teal für Ausgewähltes und Navigation
scope: global
status: accepted
date: 2026-11-02
supersedes: []
superseded_by: []
related_tasks: [budgeting-v4ht9, budgeting-g8s3w, budgeting-c4ve4, budgeting-c9z7h]
related_adrs: [0049]
related_research: []
---

# ADR 0075: Farbrollen

## Context
Auf der Budget-Seite ist nicht zu erkennen, was klickbar ist. `fehlt` und "Passt das Target
noch?" sind offene Fälle und keine Fehler. Der
Styleguide kennt dafür keine Farbe: Rot heißt Fehler, Pink "attention needed", Orange die
Hauptaktion. Teal ist zugleich `Button.secondary`, aktiver Zustand und Navigation.

ADR 0049 erlaubt je Zeile höchstens einen farbigen Akzent. Eine Budget-Zeile kann aber zugleich
im Minus stehen und `fehlt` tragen.

Commit eaccedd hat `text-secondary` und `text-muted` angehoben, sie erreichen auf den Flächen
mindestens 4,5:1. Das ist der Stand, auf dem diese Farbrollen festgelegt wurden.

## Decision
Dieses ADR ergänzt ADR 0049.

1. **Gelb ist ein neuer Token und heißt "offen, kein Fehler".** Auf der Budget-Seite sind das
   `fehlt` und "Passt das Target noch?". Gelb ist dezent, der Prototyp nutzt `#cdb27a`. Den
   endgültigen Wert legt budgeting-g8s3w im Token-Layer fest.
2. **Standard-Knöpfe sind neutral mit grauem Rand.** Das weicht vom Teal-`Button.secondary` ab.
3. **Teal steht für Ausgewähltes und Navigation.** Orange bleibt die eine Hauptaktion, Rot
   markiert in der Budget-Seite nur Beträge im Minus.
4. **Rot und Gelb dürfen in einer Budget-Zeile zusammenstehen.** Das ist eine Ausnahme von "ein
   Akzent pro Zeile" (ADR 0049 Punkt 1) und gilt nur für die Budget-Seite.
5. **Auf der Budget-Seite gibt es kein Pink.** Das Kassenbuch behält Pink für "zu prüfen"
   (ADR 0049 Punkt 7).

   Nachtrag 2026-11-05 (ADR 0082, Entscheidung des Owners): "Passt das Target noch?" steht nicht
   mehr an der Kategorie, sondern auf der eigenen Seite Targets prüfen. Gelb heißt auf der
   Budget-Seite damit nur noch `fehlt`.


## Nachtrag 2026-11-06: Ausnahme Seite Targets prüfen (Entscheidung des Owners)
Roman hat für die Seite Targets prüfen (ADR 0082) die Farben der freigegebenen Skizze gewählt, auch
wo sie den Farbrollen oben und ADR 0049 widersprechen (budgeting-c4ve4):
- Die Gruppenköpfe tragen eine Farbe: "Gibst du mehr aus?" Orange, "Gibst du weniger aus?" ein ruhiges
  Blau (neues Token, die Skizze nutzt `#7ab8ff`), "Gibst du nie aus?" Violett, "Kein Target" die
  Textfarbe, "Passt" Teal. Das Violett ist das helle der Skizze (`#c9a7ff`, eigenes Token), weil
  `neonPurple` auf der Hover-Fläche unter 4,5:1 fällt (Review budgeting-c4ve4).
- In den Monatsbalken der Seite sind die Monate über dem Target orange.
- Der Zusatz einer Zeile unter "Passt" ("neu gesetzt am …", "entfernt am …") steht in Teal wie in der
  Skizze, auch neben orangen Balken in derselben Zeile.
- Die Knöpfe "übernehmen" und "Anpassen …" bleiben neutral (Punkt 3 oben gilt weiter).
Die Ausnahme gilt nur für diese Seite. Die Budget-Liste und alle anderen Listen folgen weiter
ADR 0049 und den Farbrollen oben.

## Nachtrag 2026-11-08: ersetzt durch ADR 0087 (design-system-dak16)
Die Farbrollen dieses ADR und der Nachtrag „Ausnahme Seite Targets prüfen“ vom 2026-11-06 sind durch ADR 0087 (Palette 2) ersetzt. Es gibt keine Seitenausnahmen mehr: Gelb (`attention`) heißt auf jeder Seite „braucht dich, kein Fehler“, der Akzent (`accent`, `#28d6df`) steht für Hauptaktion und Auswahl/Navigation, Orange und Pink entfallen. Auf Targets prüfen ist „Gibst du mehr aus?“ Gelb, „weniger“ Blau, „nie“ und „Kein Target“ neutral, „Passt“ Grün, Monate über dem Target Gelb. Punkt 2 (Standard-Knöpfe neutral) gilt weiter, ihr Rand ist jetzt `border-strong`. Punkt 4 gilt allgemein: trägt eine Zeile zwei Zustände (Minus und `fehlt`), zeigen beide ihre Farbe. Token-Namen: `calm-yellow` heißt `attention`, `calm-blue` heißt `info`.

## Consequences
### Positive
- Klickbares und Ausgewähltes sind unterscheidbar.
- Rot behält auf der Budget-Seite eine Bedeutung, ein offener Fehlbetrag wirkt nicht wie ein
  Fehler.

### Negative
- Der Styleguide trägt eine weitere Farbe und eine Ausnahme, die nur für eine Seite gilt.
- Solange andere Seiten Teal-Knöpfe zeigen, ist die Oberfläche uneinheitlich.

### Neutral
- budgeting-g8s3w setzt Token, Knopf-Regel, Styleguide und `/styleguide` um. Dort fällt auch die
  Entscheidung, ob `Button.secondary` sich ändert oder eine neue Variante entsteht, und wann
  bestehende Seiten mitziehen.
- Alle übrigen Punkte von ADR 0049 gelten unverändert, auch für die Budget-Liste.

## Alternatives considered
- **Pink für offene Fälle auf der Budget-Seite.** Verworfen: Pink heißt im Kassenbuch "zu prüfen",
  das Konzept nimmt es von der Budget-Seite.
- **Orange für `fehlt`.** Verworfen: Orange ist die eine Hauptaktion.
- **Nur eine Farbe je Budget-Zeile.** Verworfen: Einer der beiden Zustände wäre unsichtbar.

## References
- ADR 0049, ADR 0082 (Nachtrag zu Punkt 1)
- docs/ux/budget/konzept.md, Abschnitt Farben
- standards/frontend/styleguide.md, Abschnitt 2
- Commit eaccedd (Text-Tokens)

## Nachtrag 2026-12-14: In der Budget-Liste überzogen statt fehlt (budgeting-c9z7h)
Punkt 4 gilt in der Budget-Liste nicht mehr: eine überzogene Kategorie trägt „überzogen“ in Rot neben der roten Pille
Verfügbar und kein gelbes „fehlt“, auch wenn ihr Geld zum Target fehlt. „fehlt“ in Gelb steht nur an Kategorien ohne
Minus. Der Filter Fehlt zählt damit keine überzogenen mehr, eine Kategorie steht in höchstens einem der Filter Fehlt und
Überzogen (Roman 2026-12-14, Skizze „Auge führen“). Für andere Listen gilt Punkt 4 in der Fassung des Nachtrags vom
2026-11-08 weiter.
