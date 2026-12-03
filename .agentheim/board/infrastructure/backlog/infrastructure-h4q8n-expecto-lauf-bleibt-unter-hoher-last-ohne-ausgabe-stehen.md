---
id: infrastructure-h4q8n
title: "Expecto-Lauf bleibt unter hoher Last ohne Ausgabe stehen"
status: backlog
type: bug
context: infrastructure
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [tests, gate]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Beim work-Lauf mit drei parallelen Workern (banking-import-j1jy8, 2026-12-03) blieb der Expecto-Schritt von `./verify.sh` zweimal hängen: Tests.dll bei 1 bis 3 % CPU, minutenlang keine Ausgabe, kein Ende. Ein Lauf mit HEAD ohne Änderungen des Workers hing genauso, es liegt also nicht an der Task. Bei niedriger Last lief derselbe Stand in einem Zug durch (6050 grün). Ein hängendes Gate blockiert jede Welle, bis jemand den Prozess beendet.

## What
Beobachtet mit `dotnet Tests.dll --debug`: unter den gestarteten, nie beendeten Fällen standen auch reine Fälle ohne DB und ohne Netz (zum Beispiel „Lena fragen: Ereignisse.Rundreise des Codecs, Namen und Schema-Version 1 für alle drei Typen“, Enumerationen in Client-`update`), daneben DB-Fälle der Gruppe `TestGroups.InMemoryDb` und Fake-Handler-Fälle von `YnabClient`. Load 20 bis 27. Vermutung: eine Typ- oder Modulinitialisierung oder ein Lock, auf den viele Threads warten; Thread-Pool-Engpass nicht ausgeschlossen.

## Acceptance criteria
- [ ] Ursache des Hängers benannt (etwa per Stackdump des hängenden Tests.dll-Prozesses).
- [ ] Fix oder, falls nicht behebbar, eine Zeitgrenze im Gate, die einen hängenden Expecto-Lauf mit klarer Meldung rot beendet statt ewig zu warten.
- [ ] Regressionstest oder reproduzierbarer Nachweis unter künstlicher Last.

## Notes
Gefunden in banking-import-j1jy8; Logs lagen im Scratchpad der Sitzung (nicht dauerhaft).

Zweiter Fall am 2026-12-03 gegen 08:03: Im Review-Lauf nach Welle 1 hing `./verify.sh` im Worktree `rv-fetch` über 30 Minuten im Expecto-Schritt ohne Ausgabe, parallel liefen zwei weitere Gates in anderen Worktrees. Der unveränderte zweite Lauf ging grün durch. Ein Stackdump scheiterte, weil `dotnet-stack` fehlt und macOS kein `timeout` hat.
