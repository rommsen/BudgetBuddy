---
id: banking-import-t76d4
title: "Daten aus der Bank und Zugangsdaten schützen: Kartennummer aus dem öffentlichen Repo, Comdirect-Kennung verschlüsselt"
status: backlog
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [bestandsreview, security, server, tests]
related_adrs: ["0071"]
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G1 (`.agentheim/knowledge/reviews/2026-12-12-banking-import.md`).
Das Repo ist öffentlich. `src/Tests/ComdirectDecoderTests.fs` trägt seit `78549e5a` (19.05.2026) zwei Memos aus echten
Comdirect-Kartenzahlungen: ein maskiertes Kartennummer-Fragment (erste sechs und letzte vier Ziffern), eine
Händler-Telefonnummer, echte Händler und Tage (CLAUDE.md, Security-Fallen). Ein Wächter, der so etwas findet, fehlt.
Dazu speichert `saveComdirectCredentialsWith` (`src/Server/Api.fs:218` und `:220`) Benutzername und Client-ID der
Comdirect im Klartext, die Kennung der ING dagegen verschlüsselt (standards/backend/overview.md, Konventionen:
„Geheimnisse (YNAB-Token, Comdirect-Zugangsdaten) liegen verschlüsselt“). Und ein Integrationstest meldet sich mit
echten Schlüsseln und falschem Passwort bei der Comdirect an (test-doctrine.md Punkt 12).

## What
**Testdaten**
- Die Memos in `ComdirectDecoderTests.fs:197` und `:201` durch erfundene Werte derselben Form ersetzen: erfundener
  Händler, keine Telefonnummer, maskierte Kartennummer aus Nullen oder einer erkennbar erfundenen Folge, die der
  Wächter nicht trifft (etwa `Karte Nr. 0000 00XX XXXX 0000` ist für den Wächter erlaubt, siehe unten), Tage frei
  gewählt. Was der Test prüft (Händler vor dem ersten Komma), bleibt.
- Die Git-Historie bleibt, wie sie ist (Entscheidung Roman, 2026-12-12, siehe Notes).

**Wächter (Entscheidung Roman, 2026-12-12: ja, im Gate)**
- Ein Struktur-Wächter in `src/Tests/StructureGuardTests.fs` durchsucht die versionierten Textdateien unter `src/`,
  `scripts/`, `standards/` und `.agentheim/` (über `git ls-files`, keine `node_modules`, keine Binärdateien) nach
  - einer maskierten Kartennummer: vier Ziffern, zwei Ziffern, `XX`, `XXXX`, vier Ziffern, mit oder ohne Leerzeichen,
    `X` groß oder klein, ausgenommen die Folge aus lauter Nullen,
  - einer 16-stelligen Ziffernfolge in Vierergruppen mit Leerzeichen oder Bindestrich, die die Luhn-Prüfung besteht.
- Ein Treffer macht den Test rot und nennt Datei und Zeile, nicht den Treffer selbst (die Ausgabe landet im
  JUnit-Bericht).

**Comdirect-Kennung verschlüsselt**
- `saveComdirectCredentialsWith` speichert `comdirect_client_id` und `comdirect_username` mit `encrypted = true`, wie
  Secret und Passwort. Die Leser (`loadAppSettingsFrom`, `mergeStoredComdirectCredentials`,
  `testComdirectConnectionWith`, `BankConnectionStore.loadApiKeysFrom`) gehen über `getSetting`, das nach der Spalte
  `encrypted` entschlüsselt; sie ändern sich nicht. Der Vergleich „Zugangsdaten geändert“ (Api.fs:208 bis 213)
  vergleicht weiter die entschlüsselten Werte.
- **Bestand beim Serverstart (Entscheidung Roman, 2026-12-12):** Beim Start (nach `Persistence.initializeDatabase`
  in `src/Server/Program.fs`) werden unverschlüsselte Werte dieser zwei Schlüssel einmal verschlüsselt neu
  geschrieben. Ohne `BUDGETBUDDY_ENCRYPTION_KEY` (oder wenn das Verschlüsseln scheitert) bleibt der Wert, wie er ist,
  und eine Logzeile ohne Wert sagt es; der Start geht weiter. Ein schon verschlüsselter Wert bleibt unberührt, ein
  zweiter Start ändert nichts. Die Logik ist eine Funktion mit Ports (lesen, schreiben, verschlüsseln, loggen), damit
  sie ohne echte Datenbank testbar ist.

**Integrationstest**
- Den Fall „handles invalid credentials gracefully“ in `src/Tests/ComdirectIntegrationTests.fs` löschen. Das Urteil
  über abgelehnte Anmeldungen (400, 401) prüft `ComdirectHttpTests.fs` schon gegen die Fake-Bank. Die Zeile dazu in
  der Kann-Sammlung banking-import-asr13 („Integrationstest mit echten Schlüsseln und falschem Passwort entfernen“)
  wird beim Integrieren gestrichen.

## Acceptance criteria
- [ ] GIVEN `src/`, `scripts/`, `standards/` und `.agentheim/` auf `main` nach der Task, WHEN der Wächter läuft, THEN
      ist er grün, und `ComdirectDecoderTests.fs` enthält kein Memo mit Telefonnummer oder echter Kartennummer mehr.
- [ ] GIVEN eine Datei mit einer maskierten Kartennummer der Form `1234 56XX XXXX 7890` (auch ohne Leerzeichen, auch
      mit kleinem `x`), WHEN der Wächter darüber läuft, THEN ist er rot und nennt Datei und Zeile, ohne die Ziffern
      auszugeben. Dasselbe für eine Luhn-gültige 16-stellige Nummer in Vierergruppen. Eine Folge aus Nullen, eine
      Luhn-ungültige Nummer und eine Guid machen ihn nicht rot. (Gegenprobe über die Suchfunktion mit festen Texten,
      nicht über echte Dateien.)
- [ ] GIVEN neue Comdirect-Zugangsdaten, WHEN `saveComdirectCredentialsWith` speichert, THEN liegen Client-ID,
      Secret, Benutzername und Passwort mit `encrypted = true`, und das Lesen über die bestehenden Wege liefert die
      Klartexte (Test über die Settings-Probe in `SettingsSecretsTests.fs`, dort die Spalte mitschreiben).
- [ ] GIVEN `comdirect_username` und `comdirect_client_id` unverschlüsselt und ein gesetzter Schlüssel, WHEN die
      Start-Funktion läuft, THEN sind beide verschlüsselt mit unverändertem Klartext; ein zweiter Lauf schreibt nichts.
- [ ] GIVEN kein Schlüssel (Verschlüsseln scheitert), WHEN die Start-Funktion läuft, THEN bleiben beide Werte, es gibt
      genau eine Logzeile ohne Wert, und die Funktion wirft nicht.
- [ ] Die Start-Funktion ist in `Program.fs` nach `Persistence.initializeDatabase` angeschlossen (Strukturwächter
      oder Aufruf-Test nach dem Muster der bestehenden Startschritte).
- [ ] `ComdirectIntegrationTests.fs` hat keinen Testfall mehr, der sich mit echten Schlüsseln und falschem Passwort
      anmeldet.
- [ ] README banking-import nennt, dass alle vier Comdirect-Zugangsdaten verschlüsselt liegen und der Bestand beim
      Start verschlüsselt wird; `npm run check:readme-delta` endet mit Exit 0.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-12. Quelle: Bestandsreview `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`, G1.
- **Entscheidung Roman, 2026-12-12: Die Git-Historie wird nicht umgeschrieben.** Das Fragment kam mit `78549e5a`
  (19.05.2026) ins Repo, das seit damals öffentlich ist. Ein Umschreiben würde rund 2400 Commit-Hashes ändern, die
  Hash-Verweise in Board, Protokoll und CLAUDE.md brechen und den Deploy-Remote betreffen; die PR-Refs auf GitHub und
  schon gezogene Kopien erreicht es nicht. Bereinigt wird nur der heutige Stand.
- Keine sichtbare UI-Änderung, keine Skizze nötig, kein Prüflisten-Punkt.
- Ohne Schlüssel scheitert das Speichern der Comdirect-Zugangsdaten schon heute (das Passwort wird verschlüsselt);
  die Task fügt keine neue Abhängigkeit hinzu.
- `getSetting` macht aus einem nicht entschlüsselbaren Wert `None`. Nach der Task gilt das auch für Benutzername und
  Client-ID; bei einem gewechselten Schlüssel zeigt die Karte sie dann als nicht gesetzt, wie heute schon Secret und
  Passwort.
