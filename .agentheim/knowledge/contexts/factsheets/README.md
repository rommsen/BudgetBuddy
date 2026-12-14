# factsheets

## Purpose
Die **Steckbriefe**: an einem Ort sehen, welche Verträge und Finanzdinge es gibt, mit Anbieter, Vertragsnummer,
Laufzeit, Kündigungsfrist und dem Weg ins Portal. Der Kontext besitzt nur den Steckbrief. Kategorie und Target liest
er aus `budgeting`, Buchungen aus `ledger` (ADR 0116).

Stand 2026-12-14: Kontext angelegt, nichts gebaut, vier Tasks im Backlog.

## Classification
supporting

Die Steckbriefe hängen am Budget und am Kassenbuch und kommen ohne sie nicht aus. Sie führen kein Geld.

## Actors
- **Roman**: legt Steckbriefe an, pflegt sie, schlägt Kündigungstermine und Portale nach.
- **Lena**: viele Policen laufen auf sie. Sie nutzt BB heute nicht (Stand 2026-12-14), der Zugang ist der erste
  Schritt (Vision, Non-goals, „Nutzer“).
- Später: ein Agent, der Steckbriefe vorschlägt (Roman bestätigt), und Bob mit Abfragen.

## Ubiquitous language
- **Steckbrief**: die Beschreibung eines Vertrags oder Finanzdings an einer Kategorie. Felder der ersten Version:
  Art, Anbieter, Kunden- oder Vertragsnummer, Laufzeit, Kündigungsfrist, Portal-Link, Kündigungslink, Notiz,
  „läuft auf“.
- **Person**: jemand, auf den ein Vertrag läuft (Roman, Lena, ein Kind), gewählt im Feld „läuft auf“ aus einer
  kleinen Liste in den Einstellungen. Nicht dasselbe wie ein Nutzer: Die Kinder sind Personen, öffnen BB aber nie.
  Kommen später Nutzer dazu, wird eine Person zusätzlich Nutzer. Wem die Liste der Personen gehört (diesem Kontext
  oder den Einstellungen), klärt das Modeling.
- **Art**: Versicherung, Abo, sonstiger Vertrag oder frei. Die vertragsartigen tragen das Ganze. Der freie Steckbrief
  ist Beiwerk, im Grenzfall nur eine Notiz, warum es den Topf gibt.
- **Zustand**: läuft, gekündigt oder beendet. Jeder Steckbrief hat seinen eigenen. Ein beendeter bleibt erhalten
  (Anbieterwechsel: die Kategorie „Strom“ bleibt, der Vertrag dahinter wechselt).
- **Anker**: die Kategorie, an der ein Steckbrief hängt. Eine Kategorie kann mehrere tragen (Sammeltopf „AI“ mit
  mehreren Abos), der Normalfall ist einer.
- **Frühester Kündigungstermin**: berechnet aus Laufzeit und Kündigungsfrist, nicht eingegeben.
- **Kosten und Rhythmus**: kommen aus dem Target der Kategorie. Der Steckbrief pflegt sie nicht.
- **Übersicht der Steckbriefe**: Karten mit Logo, Betrag und Rhythmus, nach Art filterbar. Ein Klick zeigt die
  Details. Vorbild für das Bild im Kopf ist Wallos.
- **Kategorien ohne Steckbrief**: der Eingangskorb. Eine Erkennung wiederkehrender Abbuchungen gibt es nicht.
- **Vertrag**: immer die Fachseite (der Handyvertrag). Für Absprachen zwischen Diensten heißt es „Schnittstelle“. Im
  Code ist „Vertrag“ für JSON-Verträge belegt.

## Aggregates
- **Steckbrief**: gehört zu genau einer Kategorie und hat genau eine Art und einen Zustand. Zustand und kein Ereignis
  (ADR 0083). Die innere Form klärt das Modeling.

## Key events
Keine. Ein Steckbrief bewegt kein Geld (ADR 0083).

## Key commands
Noch keine. Erste Version: Steckbrief anlegen und bearbeiten.

## Relationships with other contexts
- **Liest `budgeting`**: Kategorienliste und Target (Betrag, Rhythmus). Schreibt dort nichts.
- **Liest `ledger`**: Sprung von der Kategorie zu den Buchungen. Schreibt dort nichts.
- **`design-system`**: Jede UI-Task hängt am Styleguide-Gate (`design-system-001`). Die Karte mit Logo gibt es im
  Design System noch nicht.
- Details in `context-map.md`.

## Nicht-Ziele
- Kein Vergleichsportal, keine Tarifempfehlung.
- Keine automatische Kündigung.
- Keine zweite Pflege von Kosten und Rhythmus neben dem Target.

## Danach, in dieser Reihenfolge gedacht
1. Erinnerung vor Fristende per ntfy (Check24 leistet das heute).
2. Schreibweg für Agenten: ein Agent schlägt Steckbriefe vor, Roman bestätigt.
3. Abfrage durch Bob („Welche Autoversicherung habe ich?“). Das wäre der erste Leseweg unter `/bot/` und braucht eine
   eigene Entscheidung neben ADR 0068.
4. Dokumente aus Paperless-ngx am Steckbrief (Dokumenttyp „Vertrag“, Korrespondenten).
5. Daten aus Screenshots und Dokumenten auslesen lassen.
6. Dinge ohne Kategorie: Depots, Hauskredit. Dafür muss der Anker auch fehlen dürfen.

## Security-Hinweis
Das Repo ist öffentlich. Kunden- und Vertragsnummern, Anbieter und Portal-Links aus echten Steckbriefen gehören weder
in Code noch in Tests, Fixtures, Doku oder Commits.

## Open questions
- Wie kommen die Angaben am Anfang hinein: von Hand, zusammengesucht oder mit agentischer Hilfe? Klärt sich beim
  Benutzen. (open since 2026-12-14)
- Unterscheiden sich die Arten in ihren Feldern, oder dienen sie am Anfang nur zum Filtern? Vermutung: Versicherung
  und Abo teilen fast alle Felder. (open since 2026-12-14)
- Tote Kategorien (0,00 € ohne Target, etwa abgelaufene Streaming-Abos): als beendete Steckbriefe übernehmen oder
  ignorieren? (open since 2026-12-14)
- Gebündelte Leistungen (ein Streaming-Dienst läuft über das Paket eines anderen Anbieters): Was Roman nutzt, mit wem
  er den Vertrag hat und was abgebucht wird, sind drei Dinge. Reicht eine Notiz am Steckbrief? (open since 2026-12-14)
- Sammeltopf mit mehreren Steckbriefen: Das Target kennt nur einen Betrag für die Kategorie. Die erste Version zeigt
  ihn als gemeinsamen Betrag. Braucht der einzelne Steckbrief einen eigenen Betrag (weicht das Nicht-Ziel auf), oder
  teilt man dann die Kategorie? (open since 2026-12-14)
- Nutzt Lena die Übersicht mit? Befund 2026-12-14: Sie nutzt BB heute gar nicht. (open since 2026-12-14)
- Was passiert mit den Steckbriefen einer deaktivierten Kategorie? (open since 2026-12-14)
