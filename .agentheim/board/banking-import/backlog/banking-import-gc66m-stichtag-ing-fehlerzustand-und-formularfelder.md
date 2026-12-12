---
id: banking-import-gc66m
title: "Karte ING: ungültiger Stichtag zeigt den Fehlerzustand, Formularfelder einheitlich und zugänglich"
status: backlog
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [captured, bestandsreview]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G3 (Karte ING, Stichtag und Formularfelder: falsches Datum wird still verworfen (hoch, 10 Befunde, banking-import)). Das Feld „Ab (Stichtag)“ zeigt keinen Fehlerzustand, und die Felder beider Karten sind uneinheitlich beschriftet.

## What
Alle Befunde der Gruppe G3 aus `.agentheim/knowledge/reviews/2026-12-12-banking-import.md` beheben. Befunde mit „(asr13)“ stehen auch in der Kann-Sammlung banking-import-asr13 und werden dort mit dieser Task gestrichen.

- src/Client/Components/Settings/View.fs:1064 | standards/frontend/styleguide.md §2 Datumsfeld (Fehlerzustand mit „Datum als TT.MM.JJJJ“) | hoch | `Invalid = false` steht fest und `InvalidDate` wird verworfen (Zeile 1063), gespeichert wird still der alte Stichtag; ungültigen Text im Entwurf halten, `Invalid` setzen und „Konten speichern“ sperren.
- src/Client/Components/Settings/View.fs:1056 | standards/frontend/styleguide.md §5 Input (`groupFor` mit `htmlFor`) | mittel | „Ab (Stichtag)“ hat keinen zugänglichen Namen; `Id` und `groupFor` durchreichen oder `aria-label` am Textfeld.
- src/Client/Components/Settings/View.fs:815 | standards/frontend/styleguide.md §5 Input (`groupFor`) | mittel | Die fünf Felder der Comdirect-Karte (815 bis 838) haben kein `htmlFor`; auf `Input.groupFor` mit `Id` umstellen wie in der ING-Karte (asr13).
- src/Client/Components/Settings/View.fs:991 | standards/frontend/styleguide.md §8 (Konsistente Begriffe, Knapp) | mittel | ING sagt „gesetzt“ nur im Platzhalter (auch 1005, 1012), Comdirect als bleibenden Hilfetext (Zeile 88); beide Karten auf den Hilfetext mit einem Wortlaut bringen.
- src/Client/Components/Settings/View.fs:1125 | standards/frontend/styleguide.md §8 (Konsistente Begriffe) | niedrig | ING zeigt ein fehlendes Geheimnis als „–“, Comdirect als „—“ (`secretStatus`, Zeile 80); `secretStatus` in beiden Karten nutzen.
- src/Client/Components/Settings/View.fs:760 | standards/frontend/styleguide.md §8 (Direkt & ehrlich) | niedrig | Die Zeile „Authentifizierung“ zeigt „—“ wie „nicht gesetzt“; „OAuth2 + Push-TAN“ als Wert zeigen oder die Zeile streichen.
- src/Client/Components/Settings/View.fs:740 | standards/frontend/styleguide.md §8 (Deutsch) | niedrig | „Comdirect Verbindung“ und „ING Verbindung“ (auch 924, 1183, `aria-label`) mit Bindestrich schreiben.
- src/Client/Components/Settings/View.fs:923 | standards/frontend/styleguide.md §3 Reihenfolge der Wahl | niedrig | Der Kopf der ING-Karte baut `cardHead` (29 bis 43) mit rohen Klassen nach; `cardHead` erweitern und wiederverwenden.
- src/Client/Components/Settings/View.fs:1199 | standards/frontend/styleguide.md §3 Reihenfolge der Wahl | niedrig | „ING-Abruf auf diesem Server nicht eingerichtet.“ mit rohen Klassen; Tokens nehmen.
- src/Client/Components/BankConnectionBadge.fs:59 | standards/frontend/styleguide.md §2 (Gelb: braucht dich, mit Wort), ADR 0087 Punkt 3 | niedrig | „Nicht verbunden“ steht grau, obwohl der automatische Abruf Comdirect dann still überspringt; `Badge.warning` erwägen oder im Styleguide begründen.

## Acceptance criteria
- [ ] Im Refinement festzulegen.

## Notes
Angelegt per `quick-capture` am 2026-12-12 aus `/architecture-review banking-import`, roh und unverfeinert. Bewusst groß; kleiner geschnitten wird im Refinement (`agentheim:modeling`), wenn Roman das will. Bericht: `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`.
