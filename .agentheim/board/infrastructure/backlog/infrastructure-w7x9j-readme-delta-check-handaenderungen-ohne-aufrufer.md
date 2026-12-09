---
id: infrastructure-w7x9j
title: "check:readme-delta prüft Handänderungen und meldet Sätze zu einer noch nicht angeschlossenen Fähigkeit ohne Hinweis „ohne Aufrufer“"
status: backlog
type: feature
context: infrastructure
created: 2026-12-09
completed:
depends_on: []
blocks: []
tags: [gate, readme-delta, verifier]
related_adrs: []
related_research: []
prior_art: [infrastructure-b6kzp]
---

## Why
Viermal Verifier-FAIL in Iteration 1 mit derselben Ursache (protocol.md: ledger-s2f8v 2026-12-09,
banking-import-pf5n2/t7adz zweimal, ledger-jebte): ein README-Satz beschreibt einen gebauten, aber nicht
angeschlossenen Weg als heutiges Verhalten. Die Regel steht nur als Prosa in CLAUDE.md (Abschnitt README-Deltas).
`check:readme-delta` sieht die Handänderungen (ALT/NEU im OUTCOME) gar nicht. Genau dort lag der Fehler bei
ledger-s2f8v.

## What
1. Neue Option `--hand <datei>`: liest ALT/NEU-Paare im Format, das Worker im OUTCOME liefern (`- ALT: …` /
   `  NEU: …`). Prüft, dass jedes ALT nach dem Delta genau einmal in der README steht. Wendet die Paare auf eine
   Kopie an und lässt Prüfung 7 (stehengebliebene Begriffe) auf dem Endstand laufen. Das ersetzt die Simulation, die
   Verifier und Conductor heute von Hand machen.
2. Neue Prüfung „nicht angeschlossen“: trägt irgendein Body oder NEU den Satz „ohne Aufrufer in der Produktion“
   (oder ist `--unwired <task-id>` gesetzt), muss jeder Satz aus Bodies und NEU-Texten, der die Task-Id nennt, den
   Hinweis „ohne Aufrufer“ ebenfalls tragen. Sonst Exit 1 mit dem Satz. `--keep-sentence "<anfang>"` erlaubt eine
   begründete Ausnahme (etwa ein Satz über den Weg mit Ziel).
3. CLAUDE.md, Abschnitt README-Deltas: Aufruf mit `--hand` als Pflicht für Worker (vor dem RESULT), Verifier und
   Conductor (vor dem Integrieren). Der Prosa-Satz „Prüffrage je Satz …“ verweist auf die Prüfung.

## Acceptance criteria
- [ ] Gegenprobe mit dem RESULT von ledger-s2f8v Iteration 1: Exit 1, gemeldet wird die Handänderung
      **Übertrag (Paar)**. Iteration 2: Exit 0.
- [ ] Ein ALT, das null- oder zweimal vorkommt: Exit 1 mit dem ALT.
- [ ] Ohne „ohne Aufrufer“ im Delta und ohne `--unwired` greift die neue Prüfung nicht (Exit 0 wie heute).
- [ ] `--hand` liest eine Datei mit dem OUTCOME oder dem ganzen RESULT-Block und nimmt jedes Paar aus einer Zeile
      `- ALT: <text>` und der folgenden Zeile `NEU: <text>` (führende Leerzeichen egal). Ein ALT ohne folgendes NEU
      ist Exit 2 (Eingabe ungültig). Die NEU-Texte zählen für Prüfung 7 wie Bodies (ein Begriff, der in einem NEU
      steht, gilt nicht als stehengeblieben).
- [ ] Satzgrenze der neuen Prüfung: ein Satz endet an „. “, „; “ oder am Ende des Bodies bzw. NEU-Texts; Klammern
      gehören zum Satz. Die Meldung nennt den Satz und, bei einem NEU, das zugehörige ALT (gekürzt).
- [ ] Ohne `--hand` verhält sich das Skript für bestehende Aufrufe wie heute; die bestehenden Tests bleiben grün.
- [ ] Tests in `scripts/readme-delta-check.test.mjs` (reine Funktionen und je ein Aufruf über die Kommandozeile mit
      Exit-Code). `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] CLAUDE.md, Abschnitt README-Deltas, nennt den Aufruf mit `--hand` für Worker, Verifier und Conductor; die
      Kopplung von Skriptpfad und Text in CLAUDE.md (bestehender Wächter) bleibt grün.

## Notes
Captured via `quick-capture` on 2026-12-09 aus `/learn`, Inhalt vom Owner freigegeben; am selben Tag verfeinert
(Eingabeformat von `--hand`, Satzgrenze, Rückwärtskompatibilität, CLAUDE.md als Kriterium). Für die Gegenprobe die RESULT-Texte von ledger-s2f8v Iteration 1 und 2 aus
dem Outcome der Task und der Verifier-Note rekonstruieren (die Sidecars sind gelöscht). Iteration 1 unterschied sich
nur im NEU von **Übertrag (Paar)**: „…, sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne
YNAB-Ziel**, ledger-s2f8v).“
