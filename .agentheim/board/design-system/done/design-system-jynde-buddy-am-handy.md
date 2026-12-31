---
id: design-system-jynde
title: "Buddy am Handy mit allen Funktionen: Kopf statt Haus in der Leiste unten, Gesicht nach Budgetstatus, Wechsel, Runde beim Halten, Flug nach einem Deploy"
status: done
type: feature
context: design-system
created: 2026-12-31
completed:
depends_on: [design-system-001, design-system-de2yr]
blocks: []
tags: [design-system, marke, motion, budget, handy, navigation]
related_adrs: [0087, 0107, 0120]
related_research: []
prior_art: [design-system-de2yr, design-system-bf7ry, design-system-x1abn, design-system-k6kfw]
---

## Why
Roman, 2026-12-31: „der roboter soll auch auf dem handy sein mit allen funktionen“. Bisher gibt es Buddy nur ab 1024 px
(design-system-bf7ry, design-system-de2yr), weil nur die Seitenleiste eine Kachel hat. Am Handy sieht man damit weder den
Budgetstatus noch den Flug.

## What
**Platz (Roman, 2026-12-31):** Buddys Kopf ersetzt am Handy das Haus-Symbol über „Übersicht“ in der Leiste unten. Er ist auf
jeder Seite mit Leiste zu sehen, ein Tipp führt zur Übersicht. Ob die Übersicht aktiv ist, zeigt nur noch die Beschriftung im
Akzent. Blendet BB die Leiste aus (etwa beim Durchgehen), fehlt auch Buddy.

**Funktionen wie am PC:**

| Funktion | Am PC | Am Handy |
|---|---|---|
| Gesicht nach Budgetstatus | Kachel der Seitenleiste | Kopf in der Leiste |
| Animation beim Wechsel (1,5 s) | Kopf wächst nach unten aus der Kachel | Kopf wächst nach oben aus der Leiste |
| „Runde“ | Mauszeiger ruht 1 Sekunde | Finger hält 1 Sekunde |
| „Nah vorbei“ nach einem Deploy | einmal beim ersten Laden | ebenso, je Gerät |

**768 bis 1023 px:** In der Rail ersetzt der Kopf ebenfalls das Haus, sonst verschwindet Buddy, wenn das Handy quer liegt.

**Vorlage** ist die Skizze `design/skizzen/design-system-jynde/handy.html`, freigegeben von Roman am 2026-12-31. Das Feld
`skizze-regler` gehört nur zur Skizze, ebenso die Varianten „30 px“ und „Als Kachel“: gebaut wird der Kopf mit 36 px ohne Grund.

## Acceptance criteria
- [ ] Unter 768 px steht in der Leiste unten Buddys Kopf statt des Haus-Symbols, von 768 bis 1023 px in der Rail: 36 px,
      freigestellt ohne Kachel. „Übersicht“ steht auf derselben Höhe wie die anderen Beschriftungen. `aria-current` und der Zähler
      der Rail bleiben. Ein kurzer Tipp führt zur Übersicht.
- [ ] `npm run brand:icons` erzeugt die drei freigestellten Köpfe aus den Mastern (Vorlage `kopf-frei.mjs`). Die Köpfe der
      Seitenleiste, Favicon und App-Symbol bleiben bytegleich.
- [ ] Der Kopf zeigt unter 1024 px das Gesicht des Budgetstatus nach denselben Regeln wie am PC (Lesen beim Start, nach Änderungen,
      im Vordergrund nach mehr als zwei Minuten, neuer Monat; gemerkt je Gerät). Die Statusregel ändert sich nicht.
- [ ] Ändert sich der Status, läuft der Wechsel aus dem sichtbaren Kopf. Der große Kopf (120 px) bleibt bei 320 und 412 px ganz im
      Bild, samt der Reaktion (rot sinkt).
- [ ] Hält der Finger 1 Sekunde auf dem Ort „Übersicht“ (ganzes Feld), startet die „Runde“. Vorher zittert der Kopf und hebt sich
      wie in der Skizze über den Finger. Loslassen, mehr als 10 px Wegziehen oder Scrollen vorher bricht ab. Das Loslassen nach dem
      Start führt nicht zur Übersicht. Beim Halten öffnet der Browser kein Menü und markiert keinen Text. Für einen zweiten Flug muss
      der Finger neu aufsetzen. Mit der Maus am PC bleibt alles, wie es ist.
- [ ] Nach einem Deploy fliegt Buddy am Handy einmal „Nah vorbei“, mit denselben Regeln wie am PC (Version nach der Landung gemerkt,
      kein Flug vor dem Neuladen durch einen neuen Service Worker).
- [ ] Startet Buddy aus der Leiste unten, fliegt er die Bahnen `runde-hoch` und `nah-hoch` der Skizze. Bei 320 und 412 px liegen Abflug
      und Landung im Bild, und er landet genau im Kopf der Leiste, auch über der Safe-Area. Rail und Seitenleiste behalten die
      heutigen Bahnen.
- [ ] Ist kein Kopf sichtbar (Leiste ausgeblendet, Seite „Wer bist du?“), gibt es weder Flug noch Wechsel und keinen Fehler. Die Version
      bleibt ungemerkt. Erscheint die Leiste wieder, trägt der Kopf das aktuelle Gesicht.
- [ ] Wechselt die Breite zwischen Leiste, Rail und Seitenleiste, zeigt der dann sichtbare Kopf das aktuelle Gesicht, und Flug und
      Wechsel starten von ihm.
- [ ] BB bleibt während des Flugs bedienbar (Tippen und Scrollen gehen durch die Bühne). Mit `prefers-reduced-motion: reduce` wechselt nur
      das Bild, ohne WebGL 2 gibt es keinen Flug und keinen Fehler.
- [ ] Zeichner und Bilder des Flugs lädt das Handy erst beim Halten oder vor dem Flug nach einem Deploy.
- [ ] Der Flug ist bei 412 px mit dreifacher Pixeldichte unter gedrosselter CPU gemessen, Werte im OUTCOME.
- [ ] Die Tests, die heute „unter 1024 px kein Kopf, kein Lesen, kein Flug“ belegen (`BuddyFlightTests.fs`, `BuddyFaceTests.fs`,
      `scripts/buddy-flug.test.mjs`), sind auf das neue Verhalten umgestellt. Dazu kommt ein Browser-Test mit Touch für Halten,
      Abbruch und Tipp.
- [ ] Nachgezogen sind Styleguide §2, §6 und §7.4, `standards/frontend/brand/README.md`, ein Nachtrag zu ADR 0087, die READMEs von
      design-system und ledger (Vordergrund) und `/styleguide` (Leiste und Rail mit Kopf).
- [ ] `npm run skizze:vergleich -- design-system-jynde`: für `buddy-*` keine Unterschiede. Abweichungen nur `skizze-*` und die Seite
      Reports dahinter.
- [ ] Die drei Gesichter sind in der Leiste am Handy auf einen Blick zu unterscheiden. [human-eye]
- [ ] Wechsel und beide Flüge sehen auf Romans Handy weich aus. [human-eye]

## Notes
**Freigegeben (Roman, 2026-12-31):** die Skizze samt Wechsel und beiden Flügen, Kopf 36 px ohne Grund, Kopf auch in der Rail. Mit
freigegeben: der Kopf hebt sich beim Halten über den Finger, gehalten wird auf dem ganzen Ort „Übersicht“. Zum Ansehen:
https://claude.ai/artifact/E6AFU13RLRHYHTjqpgyMcQ. Der freigestellte Kopf in Ruhe ist eine neue Ausnahme in den Markenregeln
(`standards/frontend/brand/README.md`), der Nachtrag zu ADR 0087 nennt sie.

**Was heute an 1024 px hängt**
- `BuddyFlight.allowedNow` und `animatedNow` und `BudgetFace.livePorts.HeadShown` fragen `Viewport.isInspectorPanelViewport`. Sie
  brauchen stattdessen „ist ein Kopf sichtbar“.
- `App.budgetFaceSubscription` hört nur auf die Grenze bei 1024 px (`onInspectorPanelChange`).
- `BuddyFlight.holdStarts` lässt nur `mouse` zu. Der Auslöser hängt an `onPointerEnter` und `onPointerLeave` (`Navigation.FlyingBrand`).
- `BuddyFlight.find tileTestId` nimmt die erste Kachel im Dokument. Leiste, Rail und Seitenleiste stehen gleichzeitig im DOM und werden per
  CSS ausgeblendet: gesucht ist die sichtbare, und `paint` muss alle treffen.

**Was mit einem Kopf unten links nicht passt**
- `buddy-wechsel.mjs`: Der große Kopf wächst 44 px unter die Kachel (`y1 = y0 + 44`), aus der Leiste ragt er aus dem Bild.
- `buddy-flug.mjs`: Abflug und Landung liegen 9 % und 5 % der Fensterhöhe unter der Kachel (`beside`), also außerhalb. Die Routen
  (`ROUTES`) sind für Querformat und einen Start oben links gebaut. „Nah vorbei“ ist bei 412 px mit 1,4 × 330 px breiter als das Bild:
  in der Skizze ansehen.
- Eigene Wegpunkte fürs Hochformat, die Routen am PC bleiben unverändert.

**Folge:** Das Handy liest beim Start und nach Änderungen den laufenden Monat zusätzlich. design-system-de2yr hatte das zum Sparen
ausgelassen.

## Outcome

Buddys Kopf sitzt jetzt auf jeder Breite in der Navigation: 36 px und freigestellt am Ort „Übersicht“ in Leiste und Rail, ab 1024 px unverändert als Kachel der Seitenleiste. Gesicht, Wechsel, „Runde“ und „Nah vorbei“ laufen überall.

- `src/Client/DesignSystem/Navigation.fs`: `freeHead`, `BottomHeadItem` und `RailHeadItem` mit den Auslösern aus `useHead` (Maus ruht auf dem Kopf, Finger hält den ganzen Ort). Die Vorschauen für `/styleguide` zeigen den ruhenden Kopf ohne `data-testid`.
- `src/Client/DesignSystem/BuddyFlight.fs`: Flug und Wechsel nehmen den sichtbaren der drei Köpfe (`shownTile`), `paint` tauscht das Bild in allen. Regeln fürs Halten rein in `holdStarts` und `pulledAway`.
- `src/Client/DesignSystem/buddy/buddy-flug.mjs`: Bahnen `runde-hoch` und `nah-hoch` mit den Werten der Skizze. `buddy-wechsel.mjs`: aus der Leiste wächst der Kopf nach oben.
- `src/Client/BudgetFace.fs`: liest auf jeder Breite. Der Port `HeadShown` und das Horchen auf 1024 px in `App.fs` sind weg.
- `scripts/brand-icons.mjs`: schreibt `src/Client/public/brand/buddy-kopf-frei-{gruen,gelb,rot}.webp`. `vite.config.js` nimmt sie in den Precache.
- Doku: Styleguide §2, Inventar, §6, §7.4, `standards/frontend/brand/README.md`, `src/Client/public/icons/README.md`, Hinweise auf `/styleguide`.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-jynde.gate.log`, `VERIFY: PASS`, danach keine Datei geändert. Es war der dritte volle Lauf, die zwei roten davor liegen daneben als `design-system-jynde.gate-1-rot.log` und `design-system-jynde.gate-2-rot.log` (Grund unter „Tests“). Keine Sweeps. 21 Zustände des Layout-Sweeps einzeln gelaufen, alle grün: `budget`, `budget-historie`, `reports`, `reports-vermoegen`, `steckbriefe`, `targets-pruefen`, `kategorien`, `kassenbuch`, `kassenbuch-handy-gescrollt`, `kassenbuch-auswahl-handy`, `einstellungen`, `einstellungen-fehler`, `regeln`, `uebersicht`, `uebersicht-zu-tun-minus`, `durchgehen-karte`, `uebersicht-erfassen`, `uebersicht-meldung`, `uebersicht-monat-fehler`, `abrufen-tan`, `styleguide-rueckmeldung`. Der Monat ist dort über `mockApp` gemockt.

**Bilder bytegleich:** SHA-1 aller 24 vorhandenen Dateien (`public/brand/*.png`, `public/icons/*`, `favicon.svg`, `DesignSystem/buddy/*.webp`) vor und nach `npm run brand:icons` verglichen (`shasum -c`), keine Abweichung. Neu sind nur die drei Köpfe (je rund 5,6 KB). Sie sind nicht bytegleich zu denen der Skizze, weil deren `kopf-leer.webp` aus einem älteren Stand der Schichten stammt; der rote Kopf sieht im direkten Vergleich gleich aus.

**Skizzenvergleich:** `npm run skizze:vergleich -- design-system-jynde` endet mit Exit 1 und 155 Zeilen, davon 0 für `buddy-*`. Gemeldet sind:
- `skizze-seite`, `skizze-regler`, `skizze-runde`, `skizze-nah`: nur in der Skizze.
- Die Seite Reports dahinter: `reports-page` (Klasse `md:gap-[18px]`, Höhe), `report-unveraendert`, `report-table`, `report-row`, `report-period`, `report-note`, `report-later`, `report-earlier`, `report-groups-toggle`, `report-fold`, `report-categories`.
- `nav-user` und ab 1024 px `sidebar-account-group`: die Seitenleiste hinter der Skizze. Die Task nennt sie nicht ausdrücklich. Diese Task ändert sie nicht, dieselben Zeilen stehen im Outcome von design-system-de2yr.

**Messung** (gebaute App, Chromium ohne Fenster mit Metal, M1 Pro, 412 × 915, dreifache Pixeldichte; die CPU-Drossel bremst die Grafikkarte nicht):

| CPU | Flug | Abstand der Bilder, ohne Begrenzung der Bildrate | 
|---|---|---|
| ungedrosselt | Runde | 95 % unter 3,1 ms, längster 13,2 ms |
| ungedrosselt | Nah vorbei | 95 % unter 3,1 ms, längster 5,7 ms |
| 4-fach gedrosselt | Runde | 95 % unter 3,3 ms, längster 7,6 ms |
| 4-fach gedrosselt | Nah vorbei | 95 % unter 3,3 ms, längster 5,8 ms |
| 6-fach gedrosselt | Runde | 95 % unter 3,6 ms, längster 8,1 ms |
| 6-fach gedrosselt | Nah vorbei | 95 % unter 3,5 ms, längster 10,7 ms |

Je ein Lauf, kein Abstand über 16,7 ms. Mit Begrenzung lief der Browser hier fest mit 30 Bildern je Sekunde, auch auf der leeren Seite; in zwei Läufen je Flug und Drossel kam kein Bild zu spät, längster Abstand 35,4 ms. Romans Handy ersetzt das nicht, das bleibt das offene [human-eye]-Kriterium.

**Tests**
- Umgestellt: `BuddyFlightTests.fs`, `scripts/targets-apply.test.mjs` und `scripts/budget-page.test.mjs` (zählen nur noch das Lesen der Seite, am Handy liest das Gesicht den laufenden Monat dazu; daran waren zwei volle Gates rot, das dritte ist grün), `scripts/navigation.test.mjs` (prüft beide Anfragen), `BuddyFaceTests.fs` (der Fall „Ohne Kopf liest er nichts“ entfällt, die Aufzählung der Reihenfolgen hat statt der Fensterbreite den Vordergrund), `scripts/buddy-flug.test.mjs`.
- Neu: `[flow:buddy-handy]` (echte Touch-Ereignisse: Tipp, zu früh los, weggezogen, vom Scrollen übernommen, Halten, Loslassen nach dem Start, kein zweiter Flug, Leiste verschwindet im Flug, Gesicht danach), `[layout]` (großer Kopf im Bild, Abflug und Landung genau am Kopf bei 320, 412 mit nachgestellter Safe-Area und 900 px) und ein .NET-Fall zum Wegziehen. Ein Flug nach einem Deploy am Handy und der Wechsel der Breite stehen in den bestehenden Flows.
- Gegenprobe mit 9 Mutanten, alle rot: PC-Bahn aus der Leiste, Kopf wächst nach unten, Loslassen navigiert, Wegziehen ohne Wirkung, `pointercancel` ohne Wirkung, Flug läuft ohne Kopf weiter, Tipp lädt den Zeichner, nur der erste Kopf bemalt, letzter statt sichtbarer Kopf. „Wegziehen“ überlebte zuerst, weil Chromium kleine Bewegungen erst ab rund 15 px meldet; der Test schickt jetzt ein Ereignis mit 11 px.
- `[flow:buddy-deploy]` war in etwa jedem zehnten Lauf rot, am PC wie am Handy: Die gestellte Uhr von Playwright springt nach `pauseAt` selten zurück an den Start (der im Protokoll genannte offene Fall). `holdClock` prüft das je Bild und stellt sie erneut. Danach 9 von 9 Läufen grün, mindestens zwei davon mit einem solchen Sprung. Die Ursache in Playwright ist offen.

**Entscheidungen, wo Skizze und Task nichts sagen**

| Vorher (Skizze, Notes oder BB) | Jetzt | Grund |
|---|---|---|
| Notes: `HeadShown` soll „ist ein Kopf sichtbar“ heißen, ohne Kopf kein Lesen | BB liest immer, auch bei ausgeblendeter Leiste | Der Kopf trägt so sofort das aktuelle Gesicht, wenn die Leiste zurückkommt. Beim Durchgehen am Handy kostet das je Entscheidung ein Lesen, wie am PC |
| Skizze lädt den Zeichner beim Aufsetzen des Fingers | erst nach 200 ms | Sonst lüde jeder Tipp auf „Übersicht“ rund 230 KB und übersetzte Shader. Das Kriterium sagt „erst beim Halten“ |
| Kopf verschwindet im Flug oder Wechsel (Durchgehen geöffnet, Handy gedreht): offen | Flug oder Wechsel endet sofort, die Version bleibt ungemerkt, Buddy fliegt beim nächsten Laden | Er hätte keinen Landeplatz, oder es stünden zwei Köpfe da |
| Kopf verschiebt sich im Flug (Adressleiste klappt ein): offen | Buddy landet am neuen Ort | „landet genau im Kopf“. Ohne Verschiebung bleiben alle Bahnen gleich |
| Skizze: der Finger löst auch in der Seitenleiste aus | dort nur die Maus | Die Task beschreibt den Finger für Leiste und Rail, am PC bleibt alles |
| Maus unter 1024 px: offen in der Task | Ruhen auf dem Kopf löst aus, wie in der Skizze | Schmales Fenster am PC |
| Halten ohne Flug (weniger Bewegung, kein WebGL 2, laufender Wechsel): offen | Loslassen führt zur Übersicht | Ohne Flug ist es ein langer Tipp |
| Zähler der Rail 6 px von der Ecke | 4 px | Zwei Ziffern berührten den breiteren Kopf |
| Skizze unterdrückt das Kontextmenü immer | nur nach einem Finger, dazu `-webkit-touch-callout: none` | Der Rechtsklick am PC bleibt, iOS zeigt kein Bildmenü |
| Köpfe als WebP nicht im Precache | `brand/*.webp` im Precache | Sie stehen auf jeder Seite am Handy, wie die PNGs der Kachel |

**Offen für Roman [human-eye]:** ob die drei Gesichter in der Leiste auf einen Blick zu unterscheiden sind und ob Wechsel und Flüge auf seinem Handy weich aussehen. Bilder unter `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-jynde-shots/`:
- `leiste-412-gruen.png`, `leiste-412-gelb.png`, `leiste-412-rot.png`, `seite-412.png`, `rail-800.png`
- `wechsel-320.png`, `wechsel-412.png` (großer Kopf in Rot, tiefste Lage), `halten-320.png`, `halten-412.png`
- `runde-<320|412>-1-abflug.png`, `-2-winken`, `-3-muenze`, `-4-rueckflug`, `-5-heimweg`
- `nah-<320|412>-1-abflug.png`, `-2-nah`, `-3-rueckflug`

Nicht geprüft: Kontextmenü, Textauswahl und Haptik auf einem echten Android- oder iOS-Gerät. Im Test belegt sind das unterdrückte Ereignis und `user-select: none`.

**README anderer BCs** (alle Deltas durch `check:readme-delta`, Exit 0, „ganz nachlesen“ ohne Einträge):
- ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-jynde.delta-ledger.iter-1.json` (Vordergrund)
- budgeting: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-jynde.delta-budgeting.iter-1.json` (Budgetstatus nannte nur die Seitenleiste ab 1024 px)
- infrastructure, Handänderung (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/design-system-jynde.hand-infrastructure.md`, geprüft mit leerem Delta), weil jetzt WebP unter `brand/` im Precache liegt. Das Paar steht nur in dieser Datei.

Der Nachtrag zu ADR 0087 steht dort unter „Nachtrag 2026-12-31: Buddy am Handy und in der Rail“.
