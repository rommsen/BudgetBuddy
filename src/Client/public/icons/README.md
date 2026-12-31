# App-Symbol und Favicons

Alle Dateien hier, dazu `../favicon.svg`, `../brand/buddy-kopf-*.png` und `../brand/buddy-kopf-frei-*.webp`, erzeugt `npm run brand:icons`
(`scripts/brand-icons.mjs`, design-system-x1abn) aus den Gemini-Mastern in `standards/frontend/brand/master/`.
Nichts davon wird von Hand bearbeitet: Wer etwas ändern will, ändert den Master und erzeugt neu.

Das Skript prüft, dass jeder Master quadratisch ist und mindestens 2048 px hat, die Köpfe in Gelb und Rot mindestens 1024 px. Dann setzt es den Grund (nah an
`#08081a` und mit dem Bildrand verbunden) auf genau `#08081a`, schneidet eng auf das Motiv zu und skaliert per
Flächenmittel. Es schärft nicht nach und färbt nicht um. Alle Dateien außer `buddy-kopf-frei-*.webp` sind deckend auf `#08081a`.

| Datei | Größe | Master | Motiv | Manifest `purpose` |
|---|---|---|---|---|
| `icon-192.png` | 192 × 192 | `buddy-figur-2048.jpeg` | ganze Figur, 84 % der Kante | `any` |
| `icon-512.png` | 512 × 512 | `buddy-figur-2048.jpeg` | ganze Figur, 84 % der Kante | `any` |
| `apple-touch-icon.png` | 180 × 180 | `buddy-figur-2048.jpeg` | ganze Figur, 84 % der Kante | Apple-Touch-Icon |
| `maskable-512.png` | 512 × 512 | `buddy-figur-2048.jpeg` | ganze Figur, 76 % (sichere Zone) | `maskable` |
| `favicon-32.png` | 32 × 32 | `buddy-kopf-2048.jpeg` | Kopf eng, 94 % | Favicon |
| `favicon-16.png` | 16 × 16 | `buddy-kopf-micro-2048.jpeg` | flacher Kopf eng, 94 % | Favicon |
| `favicon.ico` | 16 und 32 | wie die beiden PNGs | | klassisches Favicon |
| `../favicon.svg` | 64 × 64 | `buddy-kopf-2048.jpeg` | Kopf als eingebettetes PNG | Favicon (SVG) |
| `../brand/buddy-kopf-64.png`, `-128.png` | 64, 128 | `buddy-kopf-2048.jpeg` | Kopf eng | Zeichen in der Seitenleiste |
| `../brand/buddy-kopf-gelb-*.png`, `../brand/buddy-kopf-rot-*.png` | 64, 128 | `buddy-kopf-gelb-1024.jpeg`, `buddy-kopf-rot-1024.jpeg` | Zuschnitt wie der Kopf in Grün | Zeichen in der Seitenleiste je Budgetstatus |
| `../brand/buddy-kopf-frei-*.webp` | 128 | `buddy-kopf-2048.jpeg`, `buddy-kopf-gelb-1024.jpeg`, `buddy-kopf-rot-1024.jpeg` | derselbe Zuschnitt, freigestellt aus den Schichten des Wechsels | Kopf in Leiste und Rail je Budgetstatus |

`theme_color` und `background_color` im Manifest (`vite.config.js`) bleiben `#08081a` (`--bg-app`).
