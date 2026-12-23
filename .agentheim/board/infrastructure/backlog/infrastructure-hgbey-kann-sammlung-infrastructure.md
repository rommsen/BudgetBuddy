---
id: infrastructure-hgbey
title: "Kann-Sammlung infrastructure"
status: backlog
type: chore
context: infrastructure
created: 2026-11-06
completed:
depends_on: []
blocks: []
tags: [review, einstellungen, secrets, harness, client, feliz, react, kontrast, styleguide]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.
Am 2026-12-23 am Code durchgesehen und neu geschrieben. Die früheren Einträge stehen im Git-Verlauf dieser Datei.

## Kann

**Bauen und Typen**
1. FS0025 (unvollständiger Match) ist nur im Server ein Fehler. In Client, Shared und Tests in `WarningsAsErrors` aufnehmen, vorher die heutigen Warnungen zählen.

**Tests**

2. `changeRule` lehnt ein nicht übersetzbares Muster ab, aber kein Test belegt es. Vorbild beim Anlegen in `RuleCommandHandlerTests.fs`.
3. `TestSequencingGuardTests` erkennt keine Testliste, die die geteilte In-Memory-DB nutzt und nicht in `testSequencedGroup TestGroups.InMemoryDb` steht. Das Gate war deshalb einmal grundlos rot (budgeting-j0n8b).
4. 21 Quelltext-Tests auf View-Verdrahtung oder Styleguide-Texte (AuswahlTests 12, CategoryPickerTests 7, RuhigeListenTests 1, TargetsApplyClientTests 1) verstoßen gegen Doktrin Punkt 7. Beim nächsten Anfassen löschen, wenn ein anderer Test das Verhalten deckt. Rest der verworfenen Task infrastructure-phadg.
5. `CorsTests` sucht Text statt Verhalten. Bei einem Umbau von `Program.fs` ein Preflight durch die echte Middleware-Kette schicken.
6. `npm run test:sweeps` mit `--test-name-pattern` hing zweimal trotz `--test-timeout`, Ursache offen.
7. Der Layout-Sweep meldet nicht, wenn ein Text unter ein Bedienelement läuft. Für Targets prüfen steht die Prüfung im Zustand `targets-pruefen`, eine allgemeine Invariante mit Gegenbeweis fände denselben Fehler auf anderen Seiten (Review budgeting-wnkgj).

**Regeln und Werkzeuge**

8. `.claude/rules/fable-pitfalls.md` und `css-animation-safety.md`: Die Aussagen zu `style.lineHeight 1.5` und `sprintf "%.2f"` waren in infrastructure-v8f6m nicht nachstellbar. Streichen oder neu belegen.
9. `scripts/worktree-teardown.sh --delete-branch` löscht nur `aw/<name>`. 19 alte `rv/*`-Branches liegen noch da.
10. Drei Einmal-Löschungen beim Serverstart (`removeStoredYnabSecrets`, `removeStoredWithoutYnabSince`, `removeStoredLenaFlagColor`) sind seit dem 2026-12-23 erledigt. Später entfernen, beim Einspielen einer älteren Sicherung würden sie noch gebraucht.

## Fragen an Roman
- Das Verbot von Formatangaben in `$"…"` ist seit Fable 5.21 überholt. Wächter samt Test (276 Zeilen) und Regel streichen?
