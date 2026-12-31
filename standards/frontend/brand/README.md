# Buddy: Maskottchen und Zeichen

Buddy ist BBs Marke in der Navigation und das Symbol der PWA (design-system-x1abn). Die Figur stammt aus einem
Gemini-Entwurf, den Roman freigegeben hat. BB zeichnet sie nicht nach: Alle Größen entstehen per Skript aus
Raster-Mastern, nur durch Zuschneiden und Skalieren. Ausnahmen sind der freigestellte Kopf in Leiste und Rail, die 3D-Figur
für den Flug und der Wechsel des Gesichts, siehe unten.

## Vorlage und Master

`master/` enthält JPEGs auf dem Grund `#08081a` (gemessenes Rauschen bis etwa `#0a0b1d`), in Grün mit 2048 × 2048 px, in
Gelb und Rot mit 1024 × 1024 px.

| Datei | Inhalt | Quelle für |
|---|---|---|
| `vorlage-tech-buddy.jpeg` | Entwurfsblatt „Der warmherzige Tech-Buddy“ | nur Referenz, nicht ausliefern |
| `buddy-figur-2048.jpeg` | ganze Figur mit €-Münze und Düse, glänzend | App-Symbol, maskable, Farben der 3D-Figur im Flug |
| `buddy-kopf-2048.jpeg` | nur der Kopf, glänzend | Seitenleiste, Leiste und Rail, Favicon 32 px, `favicon.svg` |
| `buddy-kopf-micro-2048.jpeg` | derselbe Kopf flach, ohne Glanz | Favicon 16 px |
| `buddy-kopf-gelb-1024.jpeg`, `buddy-kopf-rot-1024.jpeg` | der Kopf mit gelbem, neutralem und mit rotem, traurigem Gesicht, deckungsgleich zu `buddy-kopf-2048.jpeg` | Seitenleiste, Leiste und Rail, Wechsel des Gesichts |
| `buddy-figur-gelb-1024.jpeg`, `buddy-figur-rot-1024.jpeg` | die Figur mit denselben Gesichtern, deckungsgleich zu `buddy-figur-2048.jpeg` | Augen und Mund im Flug |

`npm run brand:icons` (`scripts/brand-icons.mjs`) erzeugt daraus alle Dateien unter `src/Client/public/` und die Schichten für
den Wechsel des Gesichts (`src/Client/DesignSystem/buddy/wechsel-*.webp`), aus diesen Schichten die freigestellten Köpfe für
Leiste und Rail (`src/Client/public/brand/buddy-kopf-frei-*.webp`, 128 px). Was unter `public/` liegt, steht in
`src/Client/public/icons/README.md`. Ein neuer Master muss quadratisch sein und mindestens 2048 px haben, die Köpfe in Gelb und
Rot mindestens 1024 px, sonst bricht das Skript mit einer Meldung ab.

## Regeln

- In der App erscheint nur der Kopf, als Kachel auf `#08081a` ohne Rand (`Navigation.brandMark`), in Leiste und Rail
  freigestellt (Ausnahme unten). Unter 64 px nie die ganze Figur.
- Buddy hat drei Gesichter: Grün lächelt, Gelb schaut neutral, Rot ist traurig (Roman, 2026-12-31, design-system-de2yr). In der
  Navigation und im Flug zeigen sie den Budgetstatus des laufenden Monats (Styleguide §2). Favicon und App-Symbol bleiben
  grün. Ein weiteres Gesicht braucht einen eigenen Master.
- Die ganze Figur steht nur im App-Symbol (PWA-Icon, Apple-Touch-Icon, maskable) und im Flug.
- Der Schriftzug folgt der App: „Budget“ in `text-primary`, „Buddy“ im Akzent. Grün und Gold aus dem Schriftzug der
  Vorlage kommen nicht in die App.
- Die Figur wird nie umgefärbt, nachgezeichnet oder nachgeschärft. Sie behält Farben, Glanz und Verläufe des
  Masters, auch die orangen Ohren, Gelenke und die Düse.
- Ihre Farben sind keine UI-Farben (ADR 0087, eine Farbe, eine Bedeutung): Grün heißt in BB „gelungen“ und „Geld
  da“, Orange gibt es nur als Flag-Farbe. Kein Token aus der Figur, keine UI-Fläche in ihrem Grün oder Orange.

## Ausnahme: der freigestellte Kopf in Leiste und Rail

In der Leiste unten am Handy und in der Rail (768 bis 1023 px) steht der Kopf an der Übersicht statt eines Symbols, 36 px groß
und ohne Kachel, auch in Ruhe (Roman, 2026-12-31, design-system-jynde, Styleguide §7.4). Größe und Gesicht folgen dem Zuschnitt
der Kachel, Farben und Form bleiben die der Master. Hält ihn der Finger, zittert er und weicht aus: in der Leiste nach oben, in der Rail nach rechts. Vorlage ist die Skizze
unter `design/skizzen/design-system-jynde/`. Die Kachel bleibt überall sonst.

## Ausnahme: der Wechsel des Gesichts

Ändert sich der Budgetstatus, kommt der Kopf kurz groß aus seinem Platz in der Navigation und tauscht das Gesicht (Roman, 2026-12-31,
design-system-de2yr, Styleguide §6). Dort gilt: Der Kopf steht freigestellt über der Seite, 120 px groß, er bewegt sich und
blinzelt. Augen und Mund sind dafür vom Visier gelöst (`scripts/gesicht-loesen.mjs`), Farben und Form bleiben die der Master.
Vorlage ist die Skizze unter `design/skizzen/design-system-de2yr/`.

## Ausnahme: der Flug

Roman hat am 2026-12-22 für Buddys Flug (`Navigation.buddyFlight`, design-system-bf7ry, Styleguide §6) eine Ausnahme von
diesen Regeln freigegeben. Sie gilt nur dort:

- Die ganze Figur erscheint in der App, freigestellt über der Seite, auch kleiner als 64 px beim Abflug und bei der
  Landung.
- Sie ist eine 3D-Form: Jedes Teil ist ein aufgeblasener Umriss aus dem Master, mit einer dunklen Kontur und einer
  Schattierung, die der Drehung folgt. Von vorn sind die Farben die des Masters.
- Die Rückseiten von Kopf (Lüftungsschlitze) und Rumpf (Klappe mit Leuchte) sind neu gestaltet, kein Entwurf zeigt sie.
- Er bewegt sich: Er blinzelt, zwinkert, winkt und wirft die Münze. Beim Halten zittert der Kopf in der Navigation, nach der
  Landung federt er nach.

`npm run brand:teile` (`scripts/teile.mjs`) zerlegt `buddy-figur-2048.jpeg` und schreibt `buddy-teile.webp` (Farben je
Teil, dazu Augen und Mund in Gelb und Rot aus den Figuren in diesen Farben) und `buddy-teile.json` (Umriss, Tiefe und Lage je Teil) nach `src/Client/DesignSystem/buddy/`. Beide Dateien gehören
zusammen, nichts davon wird von Hand bearbeitet. `buddy-flamme.webp` daneben ist einmalig freigestellt und hat kein
Skript. Vorlage ist die Skizze unter `design/skizzen/design-system-bf7ry/`.
