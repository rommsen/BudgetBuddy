---
id: infrastructure-wva2t
title: Skizzen als HTML mit BBs gebautem CSS im Repo, damit der Worker sie nur noch nach Feliz überträgt und der Abgleich per Skript läuft
status: done
type: feature
context: infrastructure
created: 2026-12-16
completed:
depends_on: []
blocks: [infrastructure-xwkss]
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

Diese Task legt die Grundlage: Ort, CSS-Build, Wächter, Export als Artifact, Doku. Den Vergleich Skizze gegen BB per
Skript baut infrastructure-xwkss.

## What
**Ort und Aufbau.** Eine Skizze liegt unter `design/skizzen/<task-id>/`, eine HTML-Datei je Ansicht
(`<ansicht>.html`, etwa `liste.html`, `panel-offen.html`). Jede Ansicht ist responsiv mit denselben Klassen wie BB
(`md:`, `lg:` usw.), es gibt keine eigene Handy- und PC-Datei. Die Datei bindet `../skizze.css` ein (gebaut, siehe
unten) und enthält kein eigenes CSS außer dem Block für neue Tokens. Kleines JS für Umschalter ist erlaubt. Daten in
Skizzen sind erfunden (das Repo ist öffentlich).

**DS-Bausteine im Markup.** Jedes Element mit `data-testid` trägt `data-ds="<Modul>.<Baustein>"` (etwa
`data-ds="Button.overspentAction"`), `data-ds="neu: <Modul>.<Baustein>"` für eine neue DS-Variante oder
`data-ds="frei"` für Markup ohne Baustein. Ob ein Baustein reicht, entscheidet Roman bei der Freigabe.

**Neue Tokens (Romans Entscheidung, markierte Ausnahme).** Braucht die Skizze einen Wert, den es als Token nicht gibt,
definiert sie ihn in genau einem Block `<style data-neu-token>@theme { --color-…: …; }</style>`. Nur dort sind Literale
erlaubt. Roman sieht den Wert bei der Freigabe; der Worker übernimmt ihn unverändert nach `src/Client/styles.css`.

**CSS-Build.** Ein Skript (`npm run skizze:css`) baut `design/skizzen/skizze.css` aus `src/Client/styles.css` mit den
Quellen `src/Client/**` und `design/skizzen/**` samt den `data-neu-token`-Blöcken, über Tailwinds eigenen Compiler.
Das Produktions-CSS schließt `design/` aus (`@source not` in `styles.css`), damit Klassen aus Skizzen nicht im
Produktions-CSS landen. `skizze.css` ist gitignored. Die Schriften aus `src/Client/public/fonts/` werden relativ
eingebunden.

**Wächter.** `guard:classes` und `guard:tokens` prüfen auch `design/skizzen/**/*.html`: `class="…"`-Attribute,
`style`-Attribute und `<style>`-Blöcke. Verboten ist dasselbe wie im Feature-Code (Hex- und Farbliterale,
Standard-Paletten, Arbitrary-Werte mit Farbe oder Schriftgröße, unbekannte Klassen, Inline-Farben und -Schriftgrößen),
erlaubt sind Literale nur im `data-neu-token`-Block. Ein dritter Wächter prüft, dass jedes Element mit `data-testid`
ein gültiges `data-ds` trägt und dass ein `data-ds="Modul.Baustein"` einen Baustein nennt, den es in
`src/Client/DesignSystem/` gibt.

**Export als Artifact.** `npm run skizze:artifact -- <task-id> <ansicht>` schreibt eine einzelne HTML-Datei mit
eingebettetem CSS und Schriften (als data-URI) in den Scratchpad oder einen angegebenen Pfad. Diese Datei veröffentlicht
der Conductor zur Freigabe. Änderungen aus der Abnahme macht er in der Repo-Datei und exportiert neu.

**Nach dem Bau (Romans Entscheidung).** Die Skizze bleibt im Repo als Beleg. Der Vergleich läuft nur während der
Task, nicht im Gate; spätere Änderungen an der Seite brauchen keine neue Skizze.

**Doku.** CLAUDE.md, Abschnitt „Ablauf“: Skizzen entstehen als HTML unter `design/skizzen/<task-id>/` mit BBs CSS,
Freigabe über den Export als Artifact, der Worker überträgt das Markup 1:1 nach Feliz (gleiche Klassen, Struktur,
`data-testid`, DS-Bausteine laut `data-ds`). Der Absatz, nach dem der Conductor die Skizze für Worker und Verifier in
den Scratchpad legt, gilt nur noch für ältere Skizzen als Artifact. `.claude/rules/skizze-abgleich.md` bekommt einen
Abschnitt für Skizzen im Repo; die Messregeln für ältere Skizzen bleiben.

Bestehende Skizzen als claude.ai-Artifact bleiben gültig, bis eine Seite neu skizziert wird.

## Acceptance criteria
- [ ] `design/skizzen/beispiel/` enthält eine Ansicht mit mindestens einem vorhandenen DS-Baustein, einer markierten
      neuen Variante und einem neuen Token; `npm run skizze:css` baut dafür `design/skizzen/skizze.css`, die Seite
      rendert mit BBs Tokens und Schriften (Screenshot im Outcome).
- [ ] Das Produktions-CSS (`npm run build`) enthält keine Klasse, die nur in `design/skizzen/**` vorkommt; ein Test
      belegt das mit einer Klasse, die nur in der Beispiel-Skizze steht.
- [ ] `guard:tokens` meldet in einer Skizze einen Hex-Wert, eine Standard-Palette und eine Inline-Farbe außerhalb des
      `data-neu-token`-Blocks als Treffer und lässt dasselbe Literal im Block durch (je ein Test).
- [ ] `guard:classes` meldet in einer Skizze eine unbekannte Klasse und kennt Klassen aus einem `data-neu-token`-Block
      (je ein Test).
- [ ] Der `data-ds`-Wächter meldet ein Element mit `data-testid` ohne `data-ds` und einen Baustein, den es im DS nicht
      gibt (je ein Test); er läuft in `npm run test:scripts`.
- [ ] `npm run skizze:artifact -- beispiel <ansicht>` schreibt eine Datei ohne externe Verweise (kein `href`/`src` auf
      eine lokale Datei), die offline gleich aussieht wie die Repo-Skizze (Test prüft die fehlenden Verweise).
- [ ] CLAUDE.md und `.claude/rules/skizze-abgleich.md` beschreiben den Weg wie unter „Doku“.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Ersetzt zusammen mit infrastructure-xwkss das verworfene infrastructure-wqkpe (Messwerkzeug mit berechneten Stilen).

Erprobt wird der Weg an der nächsten Skizze, etwa für factsheets-zpdet (Verzahnung der Steckbriefe mit dem Budget).
Das ist kein Kriterium dieser Task, sondern der erste Einsatz danach.

Hinweise für den Worker:
- Die Wächter lesen heute nur F# (`prop.className`); für HTML genügt ein eigener Leser für `class`, `style` und
  `<style>`. Die Prüflogik (Muster, Tailwinds Design-System über `@tailwindcss/node`) wird wiederverwendet, nicht
  kopiert.
- Tailwind 4 erkennt Quellen heute automatisch (kein `@source` in `styles.css`); deshalb ist der Ausschluss von
  `design/` nötig.
- Die Ausnahmelisten der Wächter gelten für Skizzen nicht.

## Outcome

Skizzen liegen jetzt im Repo als HTML mit BBs eigenem CSS. Es gibt den CSS-Build, die Wächter, den Export als Artifact und die Doku. Der Vergleich Skizze gegen BB per Skript folgt mit infrastructure-xwkss.

- **Ort und Beispiel:** `design/skizzen/beispiel/liste.html` ist eine responsive Ansicht mit erfundenen Daten. Sie enthält den vorhandenen Baustein `Button.primary` (Klassen wie in `Button.view`), `Card.view`, die neue Variante `neu: Badge.hinweisNeu`, das neue Token `--color-beispiel-neu: #5fc9b0` im Block `<style data-neu-token>`, zweimal `frei` und kleines JS für einen Umschalter.
- **CSS-Build:** `scripts/skizze.mjs` (`npm run skizze:css`) kompiliert `src/Client/styles.css` mit allen `data-neu-token`-Blöcken über `@tailwindcss/node` (`compile`, danach `optimize`). Die Kandidaten liefert der Scanner aus `@tailwindcss/oxide` für `src/Client/**` und `design/skizzen/**/*.html`. Geschrieben wird `design/skizzen/skizze.css` (in `.gitignore`), die Schriften sind relativ eingebunden (`../../src/Client/public/fonts/…`).
- **Ausschluss aus der Produktion:** `src/Client/styles.css` hat `@source not "../../design";`. Beim Prüfen hat sich gezeigt: Vite hat `root: ./src/Client`, Tailwind erreicht `design/` also heute ohnehin nicht. Der Ausschluss sichert den Fall ab, dass sich das ändert. `scripts/skizze.test.mjs` belegt beides: Das Bundle aus `BB_GUARD_DIST` enthält weder `grid-cols-[7rem_1fr_auto]` (nur in der Beispiel-Skizze) noch `beispiel-neu`, mit Gegenbeweis; die Quellensuche ab der Repo-Wurzel schließt die Skizze mit den `@source`-Angaben aus `styles.css` aus, ohne die Zeile ein.
- **Token-Wächter:** `findSkizzeViolations` in `scripts/token-guard.mjs` läuft in `checkTree` über `design/skizzen/**/*.html`, ohne Ausnahmeliste. In `class` gelten die Feature-Muster (hex/rgb-arbitrary, Palette, Arbitrary-Schriftgröße, entfallene Farbe, Flag-Farbe), in `style` Farbliterale (`css-farbliteral`) und Inline-Farben und -Schriftgrößen (`inline-style`). Jeder `<style>` ohne `data-neu-token` ist `eigenes-css`. Der Block darf nur `@theme { --…: …; }` enthalten (`neu-token-form`) und höchstens einmal vorkommen (`neu-token-mehrfach`). Der HTML-Leser steht in `scripts/skizze-html.mjs`.
- **Klassen-Wächter:** `checkSkizzen` in `scripts/tailwind-class-guard.mjs` prüft jede Klasse gegen Tailwinds Design-System und die Selektoren aus `styles.css`; der `data-neu-token`-Block einer Skizze kommt für diese Skizze dazu (`extraCss`). Ohne Ausnahmeliste, eigene Ausgabe „Undefinierte Klassen in Skizzen“.
- **data-ds-Wächter:** `scripts/skizze-ds-guard.mjs` (`npm run guard:skizze-ds`) baut den Baustein-Katalog aus den öffentlichen `let`-Bindungen in `src/Client/DesignSystem/*.fs`, auch aus verschachtelten Modulen, und meldet ein `data-testid` ohne `data-ds`, eine falsche Form und einen unbekannten Baustein. Im Gate über den Live-Test in `scripts/skizze-ds-guard.test.mjs`.
- **Export:** `npm run skizze:artifact -- beispiel liste --out <pfad>` schreibt `skizze-beispiel-liste.html` mit CSS als `<style>`, den drei Schriften als `data:font/woff2;base64`, eingebetteten lokalen Skripten und Bildern; lokale Links stehen auf `#`, eine externe Adresse bricht ab.
- **Screenshots:** Repo-Skizze bei 1280 und 412 px, Export bei 1280 px (Scratchpad der Sitzung, `skizze-repo-1280.png`, `skizze-repo-412.png`, `skizze-artifact-1280.png`). Hintergrund `rgb(8, 8, 26)` (bg-app), Titel in Space Grotesk, Badge-Text aus dem neuen Token. Repo-Skizze und Export bei 1280 px sind byte-gleich.
- **Doku:** CLAUDE.md, Abschnitt „Ablauf“: neuer Absatz zu Skizzen im Repo; der Scratchpad-Absatz gilt nur noch für ältere Artifact-Skizzen. `.claude/rules/skizze-abgleich.md`: Abschnitt „Skizzen im Repo“, `design/skizzen/**` in `paths`; die Messregeln gelten bis infrastructure-xwkss auch für Skizzen im Repo.
- **Tests:** 28 neu, keiner braucht einen Browser. `./verify.sh`: `VERIFY: PASS` (dotnet 7623, node 503), vom Verifier bestätigt.
- **Offen für den ersten Einsatz:** Die Typografie-Skala in `Tokens.fs` (`FontSizes`, `ListRoles`) nutzt Arbitrary-Schriftgrößen wie `text-[15px]`, im Feature-Code nur über die Ausnahmeliste erlaubt, die für Skizzen nicht gilt. Siehe infrastructure-k7t3q.
