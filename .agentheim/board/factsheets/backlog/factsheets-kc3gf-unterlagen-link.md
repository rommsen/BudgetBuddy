---
id: factsheets-kc3gf
title: "Unterlagen-Link am Steckbrief: eigenes Feld für den Weg zu den Dokumenten (Paperless), neben Portal-Link und Kündigungslink"
status: backlog
type: feature
context: factsheets
created: 2026-12-16
completed:
depends_on: []
blocks: []
tags: [factsheets, steckbrief, link]
related_adrs: [0116]
related_research: []
prior_art: [factsheets-bzan0, factsheets-rxszj]
---

## Why
Roman legt die Unterlagen zu seinen Verträgen in Paperless ab, je Anbieter als Korrespondent. Beim Nachschlagen
(Versicherungsschein, Beitragsrechnung, Kündigungsbestätigung) will er vom Steckbrief direkt dorthin springen. Heute
gibt es nur Portal-Link und Kündigungslink. Der erste mit Claude befüllte Steckbrief (2026-12-16, über `saveFactsheet`)
trägt den Paperless-Link deshalb in der Notiz, wo er nicht als Knopf erscheint und beim Befüllen weiterer Steckbriefe
jedes Mal von Hand in den Text muss.

## What
Ein drittes Link-Feld am Steckbrief, gespeichert, geprüft und angezeigt wie Portal-Link und Kündigungslink: in
`Factsheet` und `FactsheetSave` (`src/Shared/Factsheets.fs`), Spalte in `factsheets` (`src/Server/Factsheets/Persistence.fs`),
Prüfung in `validateFactsheet` (absolute `http`/`https`-Adresse, Längengrenze wie die anderen Links), Feld im Formular
und Link-Knopf im Detail der Seite Steckbriefe.

Beispiel für den Inhalt (erfunden): `https://paperless.example/documents?correspondent__id__in=16`, also die
Dokumentliste eines Korrespondenten.

## Acceptance criteria (Entwurf, beim Verfeinern schärfen)
- [ ] `saveFactsheet` speichert das neue Feld, `getFactsheetOverview` liefert es zurück; leer ist erlaubt.
- [ ] Ungültige Adresse oder zu lang: eigener Satz in `Shared.Factsheets`, am Feld im Formular gezeigt.
- [ ] Bestehende Steckbriefe bleiben lesbar (Spalte per Migration, Wert leer).
- [ ] Detail des Steckbriefs zeigt einen Link-Knopf, wenn das Feld gefüllt ist, sonst nichts.
- [ ] Fixtures in `scripts/*.test.mjs` und `scripts/factsheet-fixture.mjs` tragen das neue Pflichtfeld (Fable.Remoting,
      CLAUDE.md „Laufzeitfallen“).

## Notes
Offen beim Verfeinern:
- **Name des Felds:** allgemein „Unterlagen“ (passt auch für einen Ordner in einer Cloud) oder ausdrücklich „Paperless“?
  Der Vorschlag hier ist der allgemeine Name, der Knopf könnte trotzdem „Paperless“ heißen, wenn die Adresse dorthin zeigt.
- **Freie Adresse oder abgeleitet:** Alternative wäre eine Paperless-Basisadresse in den Einstellungen plus
  Korrespondenten-Id je Steckbrief. Weniger Tippen, aber ein Begriff aus Paperless im Kontext. Die freie Adresse ist
  einfacher und deckt auch andere Ablagen.
- **Skizze:** Neues Feld im Formular und neuer Knopf im Detail sind sichtbar. Ob eine Skizze nötig ist oder die beiden
  vorhandenen Link-Felder als Vorlage reichen, entscheidet Roman beim Verfeinern.
- **Nach dem Bau:** den Link im Domcura-Steckbrief aus der Notiz ins neue Feld umziehen (über `saveFactsheet`, Daten
  stehen nicht im Repo).
- Security-Hinweis der README gilt: echte Adressen aus Paperless gehören nicht in Code, Tests oder Doku.
