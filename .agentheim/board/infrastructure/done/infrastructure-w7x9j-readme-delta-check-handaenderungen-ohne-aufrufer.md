---
id: infrastructure-w7x9j
title: "check:readme-delta prüft Handänderungen und meldet Sätze zu einer noch nicht angeschlossenen Fähigkeit ohne Hinweis „ohne Aufrufer“"
status: done
type: feature
context: infrastructure
created: 2026-12-09
completed: 2026-12-09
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

## Outcome

`scripts/readme-delta-check.mjs` hat drei neue Optionen und Prüfung 8.

- `--hand <datei>` liest aus OUTCOME oder ganzem RESULT-Block jedes Paar aus einer Zeile `- ALT: <text>` und der direkt folgenden Zeile `NEU: <text>` (führende Leerzeichen egal, `parseHandPairs`). Ein ALT ohne folgendes NEU ist Exit 2. Jedes ALT muss nach dem Delta genau einmal in der README stehen (Leerraum zwischen den Wörtern beliebig, `countFlexible`), sonst Exit 1 mit ALT, Anzahl und Zeile der Hand-Datei. Die Paare gehen auf eine Kopie (`applyHandPairs`), Prüfung 7 und 8 laufen auf diesem Endstand, jedes NEU zählt wie ein `body`.
- Prüfung 8 (nicht angeschlossen, `findUnwiredSentences`): trägt ein body oder NEU „ohne Aufrufer in der Produktion“ oder steht `--unwired <task-id>`, muss jeder Satz aus Bodies und NEU-Texten, der eine betroffene Task-Id nennt, „ohne Aufrufer“ tragen (Groß- und Kleinschreibung egal). Betroffen sind die Ids aus `--unwired`, sonst jede Id in einem Satz mit dem Hinweis. Task-Ids erkennt `taskIdRegex` als BC-Name (Verzeichnisse unter `.agentheim/knowledge/contexts/`) plus fünf Zeichen. Satzgrenze (`splitSentences`): „. “, „; “ oder Textende; in runden Klammern und in „…“ wird nicht getrennt. Die Meldung nennt den Satz und bei einem NEU das ALT (gekürzt), bei einem body Op, Anker und Abschnitt. `--keep-sentence "<anfang>"` nimmt einen Satz aus und wird ausgegeben, ohne Treffer Exit 2 (wie `--keep`).
- Ohne `--hand`, ohne Hinweis und ohne `--unwired` bleibt das Urteil wie vorher; Prüfung 7 und 8 melden jetzt beide, bevor Exit 1 kommt.
- `CLAUDE.md`, Abschnitt README-Deltas: Aufruf mit `--hand` Pflicht für den Worker vor dem RESULT und für Verifier und Conductor vor dem Integrieren; nach der Prüffrage beschreibt ein Absatz Prüfung 8. Wächter T8 (Skriptpfad und Aufruf in CLAUDE.md) bleibt grün.

Gegenprobe (Kriterium 1), gegen die echte ledger-README vor ledger-s2f8v (`git show 5a636263:…/ledger/README.md`), das Delta von ledger-s2f8v Iteration 2 und alle 17 Handänderungen aus dem Outcome von ledger-s2f8v: Iteration 2 Exit 0 („Handänderungen: 17 Paare angewendet“, Prüfung 8 für ledger-s2f8v, ledger-w4r8t, ledger-n2c7d). Iteration 1 (Iteration 2 mit dem alten NEU von **Übertrag (Paar)**) Exit 1, gemeldet nur der Satz „die Gegenbuchung einer Split-Zeile gehört nicht dazu, sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v).“ mit seinem ALT. Hinweis: Mit dem echten Delta von Iteration 1 (Kopf des append ohne „; ohne Aufrufer …“) meldet Prüfung 8 zusätzlich den ersten Satz des append, das deckt sich mit dem damaligen Verifier-FAIL. Als Test im Repo liegt die Gegenprobe gekürzt unter `scripts/fixtures/readme-delta-unwired/` (README-Auszug, Delta mit gekürztem append, drei Paare je Iteration; keine echten Buchungen), Tests H1.

Entscheidung beim Bau: Die ALT-Texte sind keine eigene Quelle für Prüfung 7, nur die `expected` des Deltas. Mit ALT als Quelle meldete die echte Iteration 2 `amountTransferUnlinkedReason` (gilt weiter für ganze Überträge, Zeilen 287 und 446), Kriterium 1 verlangt dort Exit 0.

Tests in `scripts/readme-delta-check.test.mjs` (19 neu, Datei 54 grün): H1 bis H6 über die Kommandozeile mit Exit-Code (Gegenprobe beide Iterationen, ALT null- und zweimal, Prüfung 8 aus ohne Hinweis und an mit `--unwired`, ALT ohne NEU Exit 2, NEU zählt in Prüfung 7, Prüfung 7 auf dem Endstand, `--keep-sentence` genutzt und tot, Aufruf ohne `--hand`), dazu reine Tests für `parseHandPairs`, `applyHandPairs`, `splitSentences`, `findUnwiredSentences`, `taskIdRegex`. Die CLI-Tests waren vor dem Anschluss in `main` rot (9 rot). `./verify.sh`: VERIFY: PASS (dotnet 6785, node 454).

README_DELTA geprüft mit `npm run check:readme-delta -- --bc infrastructure --delta …`: Exit 0, Prüfung 8 ohne Task-Id (der Satz mit „ohne Aufrufer in der Produktion“ nennt bewusst keine Id), ganz nachlesen: keine Einträge.

Kann-Zeilen für die Kann-Sammlung infrastructure:
- Prüfung 8 erkennt eine Task-Id nur mit Präfix eines heutigen BC-Verzeichnisses; Ids umbenannter BCs fallen durch.
- Abkürzungen wie „z. B. “ trennen in Prüfung 8 einen Satz; heute ohne Fall, bei Bedarf eine Ausnahmeliste.
