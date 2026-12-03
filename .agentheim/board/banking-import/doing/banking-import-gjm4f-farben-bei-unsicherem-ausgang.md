---
id: banking-import-gjm4f
title: "Farben bei unsicherem Ausgang: „Der Abruf läuft noch“ blau, „Antwort fehlt“ gelb, fremder Abbruch öffnet das Sheet nicht"
status: doing
type: bug
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [settings, fetch-sheet, review]
related_adrs: [0071]
related_research: []
prior_art: [banking-import-bf3v9, banking-import-kqj13]
---

## Why
Rückfragen aus dem Review-Lauf nach Welle 1 am 2026-12-03 (review-design, review-frontend zu banking-import-bf3v9). Roman hat
alle drei entschieden (2026-12-03). Styleguide §2: Rot heißt Fehler, Gelb heißt „braucht dich“, Blau heißt Hinweis. Drei
Zustände zeigen heute die falsche Rolle.

## What
- Sheet „Abrufen“, Zustand `FetchStillRunning`: „Der Abruf läuft noch. …“ ist ein Hinweis (blau), kein Aufruf zum Handeln.
- Karten Comdirect und Sync-Einstellungen, und „Bank trennen“: Fehlt die Antwort des Servers
  (`SaveFailure.AnswerMissing`, `ComdirectTanAnswerLost`, verlorene Antwort beim Trennen), ist der Ausgang unsicher. Diese
  Sätze stehen gelb statt rot. Eine Ablehnung des Servers (`Refused`) bleibt rot.
- Sheet „Abrufen“, Nachlesen einer laufenden Sitzung (`RecoveryCause.RunningSession`): verschwindet die Sitzung, weil sie
  auf einem anderen Gerät abgebrochen wurde, und ist das Sheet zu, springt es nicht auf. Der Satz „Der Abruf ist nicht mehr
  offen. Bitte neu abrufen.“ steht beim nächsten Öffnen. Ist das Sheet offen, zeigt es den Satz wie heute.

## Acceptance criteria
- [ ] „Der Abruf läuft noch.“ (`StillRunningScreen`, `src/Client/Components/Fetch/View.fs`) nutzt den blauen DS-Hinweis
      (`ErrorDisplay` mit Ton Info, vorhandener Baustein oder neue Variante mit Zeile in `/styleguide`), Text unverändert.
- [ ] Die Sätze für „Antwort fehlt“ in den Karten Comdirect und Sync-Einstellungen („Antwort auf das Speichern fehlt. …“,
      „Antwort auf „Ich habe bestätigt“ fehlt. …“, „Antwort auf das Speichern fehlt. BB liest den gespeicherten Stand neu.“)
      und die verlorene Antwort bei „Bank trennen“ stehen gelb (DS-Ton Attention, kein rohes Tailwind). Ablehnungen des
      Servers bleiben rot. Die Unterscheidung kommt aus einer reinen Funktion (Doktrin Punkt 1), Test im Client-`update` oder
      auf die Funktion unter .NET: je Fall rot bzw. gelb.
- [ ] Nachlesen einer laufenden Sitzung mit geschlossenem Sheet: endet sie mit „Sitzung verschwunden“, bleibt `IsOpen`
      falsch, und beim nächsten Öffnen steht der Satz. Mit offenem Sheet unverändert. Regressionstest in
      `src/Tests/FetchSheetTests.fs`, vor dem Fix rot (kaputt: Sheet zu, fremder Abbruch → Sheet geht auf; intakt: Sheet
      offen → Fehler sichtbar; intakt: eigene verlorene Antwort `LostAnswer` springt weiter auf).
- [ ] README banking-import: Sätze zu „Der Abruf läuft noch.“ (gelb → blau) und **Invariante verlorene Antwort** nachziehen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Entscheidungen Roman 2026-12-03 (AskUserQuestion im work-Lauf): „läuft noch“ blau, „Antwort fehlt“ gelb (gilt auch für
„Bank trennen“), fremder Abbruch: nicht aufspringen. Eine eigene verlorene Antwort (`RecoveryCause.LostAnswer`) öffnet das
Sheet weiter, weil Roman den Abruf dort selbst gestartet hat.

Fundstellen heute: `src/Client/Components/Fetch/View.fs` (`StillRunningScreen`, `ErrorDisplay.noticeWithLead`),
`src/Client/Components/Fetch/State.fs` (`sessionGoneMessage`, `failed` über `surfaced`),
`src/Client/Components/Settings/View.fs` (`ErrorDisplay.inline'` an mehreren Stellen), `Settings/Types.fs`
(`saveAnswerMissingText`, `tanAnswerLostText`, `autoFetchAnswerMissingText`).
