# Buddy: Maskottchen und Zeichen

Buddy ist BBs Marke in der Navigation und das Symbol der PWA (design-system-x1abn). Die Figur stammt aus einem
Gemini-Entwurf, den Roman freigegeben hat. BB zeichnet sie nicht nach: Alle Größen entstehen per Skript aus
Raster-Mastern, nur durch Zuschneiden und Skalieren. Einzige Ausnahme ist die 3D-Figur für den Flug, siehe unten.

## Vorlage und Master

`master/` enthält JPEGs mit 2048 × 2048 px auf dem Grund `#08081a` (gemessenes Rauschen bis etwa `#0a0b1d`).

| Datei | Inhalt | Quelle für |
|---|---|---|
| `vorlage-tech-buddy.jpeg` | Entwurfsblatt „Der warmherzige Tech-Buddy“ | nur Referenz, nicht ausliefern |
| `buddy-figur-2048.jpeg` | ganze Figur mit €-Münze und Düse, glänzend | App-Symbol, maskable, Farben der 3D-Figur im Flug |
| `buddy-kopf-2048.jpeg` | nur der Kopf, glänzend | Seitenleiste, Favicon 32 px, `favicon.svg` |
| `buddy-kopf-micro-2048.jpeg` | derselbe Kopf flach, ohne Glanz | Favicon 16 px |

`npm run brand:icons` (`scripts/brand-icons.mjs`) erzeugt daraus alle Dateien unter `src/Client/public/`. Welche
das sind, steht in `src/Client/public/icons/README.md`. Ein neuer Master muss quadratisch sein und mindestens
2048 px haben, sonst bricht das Skript mit einer Meldung ab.

## Regeln

- In der App erscheint nur der Kopf, als Kachel auf `#08081a` ohne Rand (`Navigation.brandMark`). Unter 64 px
  nie die ganze Figur.
- Die ganze Figur steht nur im App-Symbol (PWA-Icon, Apple-Touch-Icon, maskable) und im Flug.
- Der Schriftzug folgt der App: „Budget“ in `text-primary`, „Buddy“ im Akzent. Grün und Gold aus dem Schriftzug der
  Vorlage kommen nicht in die App.
- Die Figur wird nie umgefärbt, nachgezeichnet oder nachgeschärft. Sie behält Farben, Glanz und Verläufe des
  Masters, auch die orangen Ohren, Gelenke und die Düse.
- Ihre Farben sind keine UI-Farben (ADR 0087, eine Farbe, eine Bedeutung): Grün heißt in BB „gelungen“ und „Geld
  da“, Orange gibt es nur als Flag-Farbe. Kein Token aus der Figur, keine UI-Fläche in ihrem Grün oder Orange.

## Ausnahme: der Flug

Roman hat am 2026-12-22 für Buddys Flug (`Navigation.buddyFlight`, design-system-bf7ry, Styleguide §6) eine Ausnahme von
diesen Regeln freigegeben. Sie gilt nur dort:

- Die ganze Figur erscheint in der App, freigestellt über der Seite, auch kleiner als 64 px beim Abflug und bei der
  Landung.
- Sie ist eine 3D-Form: Jedes Teil ist ein aufgeblasener Umriss aus dem Master, mit einer dunklen Kontur und einer
  Schattierung, die der Drehung folgt. Von vorn sind die Farben die des Masters.
- Die Rückseiten von Kopf (Lüftungsschlitze) und Rumpf (Klappe mit Leuchte) sind neu gestaltet, kein Entwurf zeigt sie.
- Er bewegt sich: Er blinzelt, zwinkert, winkt und wirft die Münze. Beim Halten zittert die Kachel mit dem Kopf, nach der
  Landung federt sie nach.

`npm run brand:teile` (`scripts/teile.mjs`) zerlegt `buddy-figur-2048.jpeg` und schreibt `buddy-teile.webp` (Farben je
Teil) und `buddy-teile.json` (Umriss, Tiefe und Lage je Teil) nach `src/Client/DesignSystem/buddy/`. Beide Dateien gehören
zusammen, nichts davon wird von Hand bearbeitet. `buddy-flamme.webp` daneben ist einmalig freigestellt und hat kein
Skript. Vorlage ist die Skizze unter `design/skizzen/design-system-bf7ry/`.
