---
id: ADR-0121
title: Nutzer ohne Anmeldung, der Urheber jeder Entscheidung steht als feste Id im Ereignis
scope: global
status: accepted
date: 2026-12-22
supersedes: []
superseded_by: []
related_tasks: [infrastructure-dt2ta, infrastructure-hndrc]
related_adrs: [0013, 0066, 0083, 0084, 0119]
related_research: []
---

# ADR-0121: Nutzer ohne Anmeldung, der Urheber jeder Entscheidung steht als feste Id im Ereignis

## Context

BB kannte einen Nutzer. Jede Entscheidung trug den Actor `UserInBb` ohne weitere Angabe, die Anzeige nannte „Roman in BB“.
Künftig bucht und budgetiert auch Lena in BB, und Rückfragen gehen von einem zum anderen. `events` ist append-only
(ADR 0083): ein falscher Urheber lässt sich nicht korrigieren. Er muss deshalb stimmen, bevor ein zweiter Nutzer schreibt.
BB hat keine eigene Anmeldung, der Schutz liegt bei Tailscale. Roman hat am 2026-12-22 entschieden: Nutzer ohne Login,
Rechte und Passwort.

## Decision

1. **Nutzer sind Zustand.** Tabelle `users (user_id, name, position)` im Kontext `infrastructure`, Id `UserId` in
   `src/Shared/Domain.fs`, Schema und Saat in `src/Server/Users.fs`. Kein Nutzer wird gelöscht oder deaktiviert.
2. **Zwei feste Ids im Code.** `romanUserId` und `lenaUserId` ändern sich nie. Jeder Start sät beide mit
   `ON CONFLICT(user_id) DO NOTHING`. Den Zustand „kein Nutzer“ gibt es nicht, eine Umbenennung übersteht den Neustart.
3. **Der Urheber steht in `actor_ref`.** Der Actor ist `UserInBb of UserId`. Geschrieben wird immer mit Id (Guid im
   Format `D`). Beim Lesen ist `UserInBb` ohne Referenz Roman, eine gültige Guid dieser Nutzer, alles andere ein
   Lesefehler. Bestehende Zeilen bleiben unverändert. Import, Regel, Order-ID-Abgleich, Bob, Depot und Spiegel schreiben
   wie vorher, `QuickAdd` bleibt eine eigene Art.
4. **Der Urheber ist ein Parameter.** Jeder Befehl in Kassenbuch und Budget, der eine Entscheidung als Ereignis festhält,
   bekommt `Decision = { At; User }` statt des Zeitpunkts allein. `UserInBb` verlangt die Id, der Compiler meldet jede
   Stelle ohne. Befehle, die nur Zustand schreiben (Leiste Monatserster, Kategorien), bekommen weiter nur den Zeitpunkt.
5. **Ohne Nutzer wird nicht geschrieben** (Umsetzung mit infrastructure-hndrc). Der Client schickt die Id im Header
   `X-BB-User`. Fehlt sie oder kennt BB sie nicht, antwortet jeder Schreibbefehl in Kassenbuch und Budget mit `Error` bei
   Status 200: „Nicht gespeichert: BudgetBuddy weiß nicht, wer du bist. Bitte die Seite neu laden.“ Lesen geht immer.
   Bis dahin setzt `src/Server/Api.fs` fest Roman.

Das ist eine Zuordnung und keine Zugriffskontrolle: Wer BB im Tailnet erreicht, kann als jeder Nutzer schreiben.

## Consequences

### Positive
- Die Historie bleibt ab jetzt je Nutzer auswertbar, ohne Migration und ohne geänderte Zeile.
- Ein neuer Schreibbefehl kann den Urheber nicht vergessen, er kompiliert sonst nicht.

### Negative
- Mit infrastructure-hndrc muss jedes offene Gerät nach dem Deploy einmal neu laden. Das weicht von der bisherigen Linie
  ab, dass alte Clients weiter buchen: Ein offener Tab von Lena schriebe sonst unkorrigierbar als Roman.
- Was Lena bis dahin in BB entscheidet, steht unter Romans Id.
- Ein älteres Image liest die neuen Ereignisse, verliert dabei aber den Nutzer.

### Neutral
- Die Remoting-Typen und die Oberfläche ändern sich mit diesem Schritt nicht.

## Alternatives considered

- **`AsyncLocal` am Append-Engpass:** kleinerer Diff. Verworfen, weil ein Hintergrundlauf aus einer Anfrage den Nutzer
  still erbte und die Regel „Werte als Parameter“ (`domain-purity.md`) das ausschließt.
- **Einstellung „Standardnutzer“ für alte Ereignisse:** verworfen. Wer sie ändert, verschiebt die Urheber der Historie.
- **Fehlender Nutzer ist Roman:** verworfen, siehe Folgen.
- **401 bei fehlendem Nutzer:** verworfen. Beim Client kommt nur „Http error (401)“ an, der Satz ginge verloren.
- **Personenliste der Steckbriefe mitbenutzen:** verworfen. Roman hat zwei Listen entschieden; Personen lassen sich
  löschen, Nutzer nicht.

## Nachtrag

**Nachtrag 2026-12-23 (infrastructure-hndrc):** Punkt 5 ist umgesetzt, `src/Server/Api.fs` setzt nicht mehr fest Roman. Die Ablehnung gilt für jeden schreibenden Endpoint von `LedgerApi`, `BudgetApi` und `CategoryApi`, auch für die, die nur Zustand schreiben. Einstellungen, Regeln, Abruf, Steckbriefe, `UsersApi` und `/bot/` brauchen keinen Header. Eine ungültige Referenz ist auch beim Lesen des Budgets ein Fehler. Schema und Saat der Nutzer liegen in `src/Server/UserStore.fs`, die festen Ids weiter in `src/Server/Users.fs`.
