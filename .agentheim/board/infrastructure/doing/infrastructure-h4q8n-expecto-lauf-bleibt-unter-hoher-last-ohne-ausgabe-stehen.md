---
id: infrastructure-h4q8n
title: "Expecto-Lauf bleibt unter hoher Last ohne Ausgabe stehen"
status: doing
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
- [ ] Unabhängig vom Fix: `verify.sh` beendet den Expecto-Schritt nach einer Zeitgrenze (Standard 15 min,
      überschreibbar mit `BB_EXPECTO_TIMEOUT`) und meldet `Expecto: nach 15 min ohne Ende abgebrochen
      (Hänger, infrastructure-h4q8n)`; das Gate endet rot statt zu warten. macOS hat kein `timeout`,
      also eine Lösung in bash oder perl. Gegenprobe: ein künstlich hängender Befehl mit Zeitgrenze 5 s wird rot.
- [ ] Fix der Ursache, falls sie sich finden lässt.
- [ ] Regressionstest oder reproduzierbarer Nachweis unter künstlicher Last.

## Notes
Refinement 2026-12-03 (learn-Skill nach Romans Korrektur): Die Zeitgrenze im Gate ist die mechanische Absicherung, unabhängig davon, ob die Ursache gefunden wird. Bis sie gebaut ist, gilt die Regel in CLAUDE.md, Abschnitt Gate (Wächter mit 20 Minuten für jeden Hintergrundlauf).

Gefunden in banking-import-j1jy8; Logs lagen im Scratchpad der Sitzung (nicht dauerhaft).

Zweiter Fall am 2026-12-03 gegen 08:03: Im Review-Lauf nach Welle 1 hing `./verify.sh` im Worktree `rv-fetch` über 30 Minuten im Expecto-Schritt ohne Ausgabe, parallel liefen zwei weitere Gates in anderen Worktrees. Der unveränderte zweite Lauf ging grün durch. Ein Stackdump scheiterte, weil `dotnet-stack` fehlt und macOS kein `timeout` hat.

Vierter Fall am 2026-12-03 gegen 11:55: Gate auf `main` (Review-Lauf Welle 2), kein paralleles Gate, Last um 7. Tests.dll hing 3 h 51 min bei 1,5 % CPU ohne Ausgabe in Schritt [2/6], bis Roman nachfragte; der Hänger tritt also auch ohne Last auf und blockiert ohne Zeitgrenze beliebig lange. Prozess beendet, Gate neu gestartet.
