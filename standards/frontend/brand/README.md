# Buddy: Maskottchen und Zeichen

Buddy ist BBs Marke in der Navigation und das Symbol der PWA (design-system-x1abn). Die Figur stammt aus einem
Gemini-Entwurf, den Roman freigegeben hat. BB zeichnet sie nicht nach: Alle Größen entstehen per Skript aus
Raster-Mastern, nur durch Zuschneiden und Skalieren.

## Vorlage und Master

`master/` enthält JPEGs mit 2048 × 2048 px auf dem Grund `#08081a` (gemessenes Rauschen bis etwa `#0a0b1d`).

| Datei | Inhalt | Quelle für |
|---|---|---|
| `vorlage-tech-buddy.jpeg` | Entwurfsblatt „Der warmherzige Tech-Buddy“ | nur Referenz, nicht ausliefern |
| `buddy-figur-2048.jpeg` | ganze Figur mit €-Münze und Düse, glänzend | App-Symbol, maskable |
| `buddy-kopf-2048.jpeg` | nur der Kopf, glänzend | Seitenleiste, Favicon 32 px, `favicon.svg` |
| `buddy-kopf-micro-2048.jpeg` | derselbe Kopf flach, ohne Glanz | Favicon 16 px |

`npm run brand:icons` (`scripts/brand-icons.mjs`) erzeugt daraus alle Dateien unter `src/Client/public/`. Welche
das sind, steht in `src/Client/public/icons/README.md`. Ein neuer Master muss quadratisch sein und mindestens
2048 px haben, sonst bricht das Skript mit einer Meldung ab.

## Regeln

- In der App erscheint nur der Kopf, als Kachel auf `#08081a` mit Akzentrand (`Navigation.brandMark`). Unter 64 px
  nie die ganze Figur.
- Die ganze Figur steht nur im App-Symbol (PWA-Icon, Apple-Touch-Icon, maskable).
- Der Schriftzug folgt der App: „Budget“ in `text-primary`, „Buddy“ im Akzent. Grün und Gold aus dem Schriftzug der
  Vorlage kommen nicht in die App.
- Die Figur wird nie umgefärbt, nachgezeichnet oder nachgeschärft. Sie behält Farben, Glanz und Verläufe des
  Masters, auch die orangen Ohren, Gelenke und die Düse.
- Ihre Farben sind keine UI-Farben (ADR 0087, eine Farbe, eine Bedeutung): Grün heißt in BB „gelungen“ und „Geld
  da“, Orange gibt es nur als Flag-Farbe. Kein Token aus der Figur, keine UI-Fläche in ihrem Grün oder Orange.
