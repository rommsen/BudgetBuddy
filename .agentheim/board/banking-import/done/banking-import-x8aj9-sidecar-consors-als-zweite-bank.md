---
id: banking-import-x8aj9
title: "FinTS-Sidecar: Consors als zweite Bank mit TAN, dazu der Egress"
status: done
type: feature
context: banking-import
created: 2026-12-31
completed:
depends_on: []
blocks: [banking-import-khyrs]
tags: [consors, fints, sidecar, tan, egress, backend]
related_adrs: [0126, 0102, 0117]
related_research: [consors-depot-und-kursquellen-2026-12-18]
prior_art: [banking-import-krjey, banking-import-vypb5]
---

## Why
Erster Teil von banking-import-nqgt0 (Consors-Depot in BB abrufen): der Sidecar kennt nur die ING.

## What
`/v1/accounts` und `/v1/holdings` bekommen `bank` (Pflicht), für Consors dazu optional `tan`. Umsetzung nach ADR 0126 Punkte 1 bis 3, 8 und 9.
Der Server schickt in dieser Task überall `bank: "ing"`, sonst ändert sich an ihm nichts.

## Acceptance criteria
- [x] Unbekannte oder fehlende `bank` ergibt 400, eine URL oder BLZ in der Anfrage bleibt ohne Wirkung.
- [x] Consors synchronisiert je Aufruf wie die ING. Die Kundensystem-ID verlässt den Sidecar nicht.
- [x] 0030 ohne `tan`: Dialog beendet, Antwort `tanRequired`, kein HKWPD gesendet. 0030 mit `tan`: TAN gesendet, Konten oder Bestand im selben Dialog.
      3076: Konten oder Bestand ohne TAN. Die 0030 zählt an HKIDN und an HKTAN.
- [x] Eine abgelehnte TAN (9941) ist in der Antwort von einer abgelehnten PIN (9942) unterscheidbar. Je Aufruf höchstens eine TAN.
- [x] HNSHK und HNVSK tragen bei Consors PIN:2. Die gesendeten Nachrichten für die ING sind unverändert (Test vergleicht den Aufbau vorher und nachher).
- [x] HKWPD 6 geht bei Consors ohne HKTAN raus, das Depot kommt aus der UPD (HKWPD erlaubt), auch ohne IBAN und ohne SEPA-Kennzeichen.
- [x] Kennung, PIN, TAN, Kundensystem-ID und Depotnummer stehen in keinem Log und keinem Fehlerrumpf (Tests wie in `tests/test_logging.py`).
- [x] Vertrag als Beispiel-JSON unter `fints-sidecar/contract/`, gelesen von `src/Tests/FintsSidecarContractTests.fs`.
- [x] Filter von `fints-egress` mit genau zwei Hosts, `scripts/fints-egress-probe.sh` prüft beide und einen fremden.
- [x] READMEs von `fints-sidecar` und `banking-import` nachgezogen.

## Notes
Kein Test ruft die Bank an. Die Antworten der Bank stehen im README-Abschnitt „Live-Befund Consorsbank per FinTS“.
ADR 0126 ist freigegeben (Roman, 2026-12-31). Ob eine vor dem Login erzeugte TAN gilt, ist offen (ADR 0126 Punkt 2) und blockiert nicht.

## Verifier note (iteration 1)
FAIL, likely-fixable. Behoben vom Conductor im Worktree (wip iter 2).
- `src/Tests/IngSettingsTests.fs`: Der Test gegen Rumpftext im Fehler ersetzte in `error-502.json` und `error-502-timeout.json` Sätze, die der Diff
  umbenannt hat („Die ING …“ in „Die Bank …“). Zwei von fünf Fällen prüften nichts. Jetzt stimmen die Sätze, und der Test verlangt den Marker im Rumpf.
- `fints-sidecar/consors.py`: Eine 9xxx auf das Ende der Synchronisierung zählte als abgelehnter Login. Folge war eine leere Kontenliste oder ein unbekanntes
  Depot, das BB als Erfolg läse. Jetzt zählen nur Codes der Anmeldung. Tests für 3076, 0030 ohne TAN und 0030 mit TAN, rot vor dem Fix.
- Beim Beheben dazu gefunden, gleiche Ursache: `fetch_holdings` in `bank.py` (auch ING) verwarf die gesammelten Teile, und ein Abbruch durch python-fints
  nach einer solchen 9xxx gab eine leere Antwort statt `bank-dialog-failed`. Je ein Test, rot vor dem Fix.
- Anmerkungen des Verifiers: Satz zu 9010 in `fints-sidecar/README.md` und im Kommentar berichtigt. Antwortet die Bank auf HKWPD mit 0030, kommt ein leeres
  Depot mit `depotFound` `true` (bei der ING ebenso), das betrifft banking-import-khyrs. Die TAN nimmt der Sidecar mit 4 bis 9 Ziffern an, das ist eine Annahme.

## Outcome

Der Sidecar nimmt bei `/v1/accounts` und `/v1/holdings` das Pflichtfeld `bank` (`ing` oder `consors`), bei Consors dazu optional `tan`. `/v1/statements` trägt kein `bank`: ADR 0126 Punkt 1 nennt nur die zwei anderen Endpunkte und lässt Umsätze bei der ING, dort ist `bank` wie `url` ein unbekanntes Feld (400). BB fragt Consors noch nicht an, das kommt mit banking-import-khyrs.

**Vertrag für banking-import-khyrs** (beschrieben in `fints-sidecar/README.md`, „TAN bei Consors“):
- TAN nötig: HTTP 200, `tanRequired: true`, keine 9xxx bei der neuen Stufe `tan`.
- TAN abgelehnt: `tanRequired: true` und eine 9xxx bei `tan` (9941 nur aus der Literatur, nicht gemessen).
- PIN abgelehnt: kein `tanRequired`, 9942 bei `sync`, `init` oder `tan`.
- Erfolg: kein `tanRequired`, Daten in den Feldern des Endpunkts.
- Eine Antwort mit `tanRequired` hat keine Datenfelder. BBs heutige Leser nehmen sie als unlesbar, nie als leere Kontenliste (Test in `src/Tests/FintsSidecarContractTests.fs`).
- `iban` ist beim Consors-Depot `null`. `FintsSidecarClient.judgeAccounts` verlangt heute eine IBAN, khyrs braucht dafür einen eigenen Leser.
- `loginRejectionCodes` im Server kennt die Stufe `tan` noch nicht, khyrs muss sie für Consors dazunehmen.

**Entscheidungen**
- 3955 (Freigabe in der App, nie beobachtet): ohne `tan` `tanRequired`, damit BB nach ADR 0126 Punkt 4 nicht bei jedem Lauf eine neue Freigabe auslöst. Mit `tan` `bank-dialog-failed` mit 3955 unter den Codes, die TAN geht nicht raus. Der Sidecar wartet in keinem Fall.
- Vor jedem Consors-Aufruf holt der Sidecar die Bankparameter in einem anonymen Dialog ohne Kennung und PIN. So lief es in der Sonde, und ohne sie kennt python-fints das Verfahren 901 nicht. Ob die Bank sie auch mit der Synchronisierung schickt, ist nicht gemessen. Der Dialog ist kein Anmeldeversuch: ein Fehler dort ist `bank-unreachable` oder `bank-dialog-failed`, nie eine abgelehnte Anmeldung und nie `bank-timeout`.
- PIN:2 steht im Dialog mit Verfahren 901 in HNSHK und HNVSK. Die Synchronisierung läuft wie in der Sonde im Einschritt-Verfahren 999 mit PIN:1.
- Steht fest, dass eine TAN fehlt, bleibt die Antwort `tanRequired`, auch wenn danach das Dialogende scheitert.
- Die festen Sätze zu 502 heißen jetzt „Die Bank …“ statt „Die ING …“ (drei Vertragsdateien). BB liest `message` nicht.
- Nebenbei behoben: `operations` enthielt für jedes Konto den Eintrag `"None"`, weil python-fints die Liste mit leeren Einträgen auffüllt. Betraf auch die ING, ohne Folge in BB.

**ING unverändert:** `fints-sidecar/tests/fixtures/ing-nachrichten.txt` ist mit dem unveränderten `bank.py` (Commit 27fad881) aufgezeichnet, Uhr und Zufall der Signatur fest. `tests/test_ing_wire.py` vergleicht alle 18 Nachrichten der drei Endpunkte damit.

**Egress:** Filter mit genau zwei Mustern, der Wächter lehnt jedes dritte Ziel ab. Die Probe prüft beide Banken und `example.org`. Lokal lief sie gegen die gebauten Images in abgeschotteten Docker-Netzen, in denen ein eigener Container die Namen der Banken trug: (a) und (b) gesperrt, (c) und (d) erreicht, Exit 0. Kein Kontakt zu einer Bank. Ob das echte Zertifikat der Consorsbank im Container geprüft werden kann, zeigt erst die Probe nach dem Deploy (sonst Warnung, kein Abbruch).

**Belege**
- Gate: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-x8aj9.gate.log`, `VERIFY: PASS` (dotnet 8007 grün, node 604 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)
- Sidecar-Tests in Docker (`npm run test:fints-sidecar`, Python 3.15): 112 Tests grün, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-x8aj9.sidecar.log`.
- Gegenprobe mit 26 Mutanten in `consors.py`, `bank.py`, `app.py` und `contract.py`: 22 im ersten Lauf rot, vier überlebten (Prüfung auf Verfahren 901, zweite Forderung nach der TAN, BLZ der Consorsbank, Bankwahl in `make_bank`). Nach schärferen Tests sind auch diese vier rot.
- Kein Test ruft eine Bank an, der Netzwächter kennt jetzt auch den Host der Consorsbank.

**Offen:** Kein Aufruf dieses Codes lief gegen die echte Consorsbank. Ob eine vor dem Login erzeugte TAN gilt, bleibt offen (ADR 0126 Punkt 2).

**README-Deltas:** banking-import im Block, infrastructure als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-x8aj9.delta-infrastructure.iter-1.json`. Beide durch `check:readme-delta` mit `--unwired banking-import-khyrs`, je Exit 0, ohne Ausnahmen, „ganz nachlesen“ leer. Dazu eine Handänderung im banking-import-README, Abschnitt „Live-Befund Consorsbank per FinTS“ (auch als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-x8aj9.hand-banking-import.md`):

- ALT: In BB ist davon nichts gebaut, der Sidecar kennt nur die ING.
  NEU: Der FinTS-Sidecar baut darauf auf (**TAN der Consorsbank im FinTS-Sidecar**), bis banking-import-khyrs ohne Aufrufer in der Produktion.

**Nachbesserung (Iteration 2, Conductor):** Eine 9xxx auf das Ende der Synchronisierung zählt nicht mehr als abgelehnter Login (`consors.py`) und verwirft beim Depotabruf
keine vollständig gesammelten Teile mehr (`fetch_holdings` in `bank.py`, gilt auch für die ING, gesendete Nachrichten unverändert). Fehlen die Daten nach einer solchen 9xxx,
antwortet der Sidecar bei Consors mit `bank-dialog-failed` statt mit einer leeren Liste. Der Test in `IngSettingsTests.fs` gegen Rumpftext im Fehler prüft wieder alle fünf Fälle.
Sidecar-Tests in Docker danach: 115 grün (`.worktrees/.results/banking-import-x8aj9.sidecar.iter-1b.log`). Verifier: PASS in Iteration 2.

**Annahme:** Der Sidecar nimmt als TAN 4 bis 9 Ziffern an, gemessen ist die Länge nicht.
