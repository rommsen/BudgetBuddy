---
paths:
  - "src/Client/**"
  - "standards/frontend/styleguide.md"
  - "design/skizzen/**"
---

# Abgleich mit der Skizze und Einträge im Styleguide

## Skizzen im Repo (`design/skizzen/<task-id>/`)

Eine Skizze im Repo ist HTML mit BBs Klassen und BBs CSS (`npm run skizze:css`, infrastructure-wva2t). Der Worker
übersetzt nichts, er überträgt:
- Markup 1:1 nach Feliz: gleiche Klassen, gleiche Struktur, gleiche `data-testid`. Responsiv ist die Skizze über
  dieselben Breakpoint-Klassen (`md:`, `lg:`), es gibt keine eigene Handy- und PC-Datei.
- `data-ds="Modul.Baustein"`: dieser DS-Baustein, mit den Klassen aus der Skizze. Weicht der Baustein in einer Klasse
  ab, gilt die Skizze; dann eine Variante oder die Abweichung mit Grund in die Task.
- `data-ds="neu: Modul.Baustein"`: die Task legt diese DS-Variante an, mit den Klassen aus der Skizze, und trägt sie
  im Styleguide ein.
- `data-ds="frei"`: Markup ohne Baustein, Klassen wie in der Skizze.
- Der Block `<style data-neu-token>@theme { … }</style>`: jedes Token unverändert (Name und Wert) nach
  `src/Client/styles.css`. Roman hat den Wert bei der Freigabe gesehen.
Kleines JS in der Skizze (Umschalter) zeigt Zustände; in Feliz wird daraus Elmish-Zustand. Die Wächter
(`guard:classes`, `guard:tokens`, `guard:skizze-ds`) prüfen die Skizze, ihre Ausnahmelisten gelten dort nicht.
Arbitrary-Schriftgrößen sind in der Skizze verboten, außer den Klassen der Typografie-Skala: `guard:tokens` lässt
`text-[15px]` durch, weil genau diese Klasse in einem String-Literal von `src/Client/DesignSystem/Tokens.fs` steht
(`FontSizes.body`), und meldet `text-[14px]`. Ein Kommentar in Tokens.fs zählt nicht. Im Feliz-Code wird daraus der
Token-Name (`FontSizes.body`), nicht die Klasse (infrastructure-k7t3q).

### Vergleich per Skript (`npm run skizze:vergleich`)

Ob BB aussieht wie die Skizze, prüft ein Skript (infrastructure-xwkss), nicht das Auge und nicht der F#-Code:
- Der Worker legt `design/skizzen/<task-id>/vergleich.mjs` an. Der default-Export nennt je Ansicht (Dateiname der
  Skizze ohne `.html`) den BB-Zustand im Format von `scripts/layout-states.mjs` (`route`, `mock(page)`,
  `open(page, { width, mobile })`) mit den vorhandenen Fixtures, am einfachsten `...stateNamed("<zustand>")` mit
  eigenen Feldern darüber. Optional: `wurzel` (CSS-Selektor, unter dem in BB gemessen wird, ohne Angabe `body`; so
  zählen Navigation und Seitenleiste nicht mit) und `ausnahmen` (`{ "<data-testid>": { hoehe: "Grund" } }`, nur für
  eine Höhe, die vom Inhalt abhängt). Die Datei zählt nicht zu `MAX_LAYOUT_STATES` und läuft nicht im Sweep. Vorlage:
  `design/skizzen/beispiel/vergleich.mjs` (dort mit einer Testseite statt eines BB-Zustands).
- `npm run skizze:vergleich -- <task-id> [<ansicht>]` rendert Skizze und BB-Zustand bei 390, 412, 768, 900, 1023,
  1024, 1280, 1439 und 1440 px und vergleicht je `data-testid` die Klassen (als Menge), Schriftfamilie, Größe,
  Gewicht, Farbe, Höhe, Innenabstand, Rand, Radius, Hintergrund, die erste nicht transparente Fläche dahinter und die
  Sichtbarkeit. Mehrfache `data-testid` (Zeilen) vergleicht es paarweise bis zur kleineren Anzahl; Texte und Anzahlen
  nicht. Eine `data-testid` nur auf einer Seite ist ein Unterschied. BB läuft aus dem gebauten Bundle
  (`BB_GUARD_DIST` oder ein eigener `vite build`, rund 40 s), die API ist gemockt wie im Sweep.
- Exit 0: keine Unterschiede. Exit 1: je Ansicht, Breite und `data-testid` eine Zeile mit Tag und beiden Werten.
  Exit 2: das Skript kann nicht urteilen (Skizze, `vergleich.mjs` oder Testseite fehlt, Zustand lässt sich nicht
  herstellen, Frontend startet nicht); die Meldung nennt den Pfad oder den Grund.
- Bei einer Task mit Skizze im Repo endet der Worker erst mit Exit 0 des Vergleichs, oder er nennt jeden gemeldeten
  Unterschied im OUTCOME als Abweichung, die in der Task steht (mit Grund). Der Verifier lässt den Vergleich selbst
  laufen. Die Task trägt das Kriterium „`npm run skizze:vergleich -- <task-id>` endet mit Exit 0, Abweichungen nur die
  genannten“. Im Gate läuft der Vergleich nicht: die Skizze bleibt als Beleg im Repo, der Vergleich gilt nur während
  der Task.
- Was das Skript nicht sieht (Zustände wie `:hover` und `:focus`, Verhalten, Kopf- und Panelaufbau ohne
  `data-testid`), prüft der Worker weiter nach den Messregeln unten.

## Ältere Skizzen als claude.ai-Artifact

Die Werte im CSS einer Skizze werden mit dem nächsten Token gebaut, nie mit dem Hex- oder px-Wert der Skizze. Ein
DS-Baustein mit anderen Maßen (Höhe, Schriftgröße, Gewicht, Radius, Trennlinien) ist kein nächstes Token: dann eine
kompakte DS-Variante oder die Abweichung mit Grund in die Task (CLAUDE.md, Ablauf). Das CSS wird gelesen, um zu sehen,
was das Bild nicht zeigt:
- Zustände: `:hover`, `:active`, `:focus`, `:disabled`. Steht einer in der Quelle, hat der Baustein ihn auch.
- Art statt Wert: Fläche oder keine (`background: none` ist ein Rahmenknopf, `Outline`, nicht `Secondary`),
  Rand oder keiner, normal oder halbfett.
- Verhältnisse: was gleich groß, kleiner oder gedämpfter ist als sein Nachbar (ein Label so klein wie der Satz darüber).

Verglichen wird der gerenderte Stand, nicht der F#-Code (budgeting-hv4t8 und factsheets-rxszj, je FAIL in Iteration 3):
- Mit `getComputedStyle` im Browser messen, je sichtbares Element Schriftfamilie, Größe, Gewicht, Farbe, Höhe,
  Innenabstand, Rand, Radius. Eine Tailwind-Klasse kann wirkungslos sein: ungeschichtete Regeln in
  `src/Client/styles.css` (`.input-field`, `.select-field`) und Inline-Stile aus dem DS gewinnen. Der Selektor muss das
  gemeinte Element treffen (Tag im Messprotokoll ausgeben).
- Eine Fläche immer zusammen mit der ersten nicht transparenten Fläche dahinter messen, an jeder Breite (Panel am PC,
  Sheet am Handy haben verschiedene Flächen).
- „so hoch wie X“ heißt: X messen, nicht annehmen.
- Kopf- und Panelaufbau bei 390, 412, 768, 900, 1023, 1024, 1280, 1439 und 1440 px prüfen, nicht nur an den Breiten
  des Sweeps: kein seitliches Scrollen, genau eine Hülle.
- Nach jedem Fix alle Breiten neu messen, nicht nur die, an der der Fund lag.

Ein Satz wie „die Skizze zeigt X nicht“ steht im OUTCOME nur, wenn die Quelle danach durchsucht ist
(design-system-hcexn, factsheets-pqk6h, ledger-dxxj7, je Verifier-FAIL).

Im Komponenten-Inventar des Styleguides steht je Baustein eine Tabellenzeile, ihre Einträge trennt `;`. Ein neuer
Eintrag kommt hinter einen abgeschlossenen Eintrag, nie mitten in dessen Beschreibung. Danach mit
`git diff --word-diff -- standards/frontend/styleguide.md` prüfen, dass hinter keiner Einfügung der Anwendungsfall
eines anderen Eintrags steht (factsheets-pqk6h, Verifier-FAIL in Iteration 2).
