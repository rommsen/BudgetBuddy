---
paths:
  - "src/Client/**"
  - "standards/frontend/styleguide.md"
---

# Abgleich mit der Skizze und Einträge im Styleguide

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
