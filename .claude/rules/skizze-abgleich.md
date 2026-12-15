---
paths:
  - "src/Client/**"
  - "standards/frontend/styleguide.md"
---

# Abgleich mit der Skizze und Einträge im Styleguide

Die Werte im CSS einer Skizze sind Einzelwerte, keine Vorgabe: gebaut wird mit dem nächsten Token, nie mit dem Hex-
oder px-Wert der Skizze. Das CSS wird gelesen, um zu sehen, was das Bild nicht zeigt:
- Zustände: `:hover`, `:active`, `:focus`, `:disabled`. Steht einer in der Quelle, hat der Baustein ihn auch.
- Art statt Wert: Fläche oder keine (`background: none` ist ein Rahmenknopf, `Outline`, nicht `Secondary`),
  Rand oder keiner, normal oder halbfett.
- Verhältnisse: was gleich groß, kleiner oder gedämpfter ist als sein Nachbar (ein Label so klein wie der Satz darüber).

Ein Satz wie „die Skizze zeigt X nicht“ steht im OUTCOME nur, wenn die Quelle danach durchsucht ist
(design-system-hcexn, factsheets-pqk6h, ledger-dxxj7, je Verifier-FAIL).

Im Komponenten-Inventar des Styleguides steht je Baustein eine Tabellenzeile, ihre Einträge trennt `;`. Ein neuer
Eintrag kommt hinter einen abgeschlossenen Eintrag, nie mitten in dessen Beschreibung. Danach mit
`git diff --word-diff -- standards/frontend/styleguide.md` prüfen, dass hinter keiner Einfügung der Anwendungsfall
eines anderen Eintrags steht (factsheets-pqk6h, Verifier-FAIL in Iteration 2).
