---
id: banking-import-t76d4
title: "Daten aus der Bank und Zugangsdaten schützen: Kartennummer aus dem öffentlichen Repo, Comdirect-Kennung verschlüsselt"
status: done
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

## Outcome

**Testdaten.** Die beiden Memos in `src/Tests/ComdirectDecoderTests.fs` (Fälle „extractCardMerchant: extracts merchant from …“) tragen jetzt erfundene Händler („Beispiel Buchladen GmbH“, „Muster Café“), keine Telefonnummer, eine maskierte Kartennummer aus Nullen und frei gewählte Tage. Geprüft wird weiter der Händler vor dem ersten Komma. Die Git-Historie bleibt unverändert (Entscheidung Roman).

**Wächter.** `src/Tests/StructureGuardTests.fs`, Liste „Struktur-Wächter: keine Kartennummern im öffentlichen Repo“: liest über `git ls-files -z -- src scripts standards .agentheim` alle versionierten Dateien, überspringt Binärdateien (NUL-Byte) und meldet je Treffer nur `Pfad:Zeile` (`findCardNumberLines`, `formatCardNumberHits`). Gesucht werden eine maskierte Kartennummer (4 Ziffern, 2 Ziffern, `XX`, `XXXX`, 4 Ziffern, mit oder ohne Leerzeichen, `x` groß oder klein) und eine Luhn-gültige 16-stellige Nummer in Vierergruppen mit Leerzeichen oder Bindestrich; lauter Nullen sind kein Treffer, Buchstaben oder Bindestrich am Rand schließen Guid-Teile aus. Gegenproben über feste Texte (die Nummern werden zur Laufzeit zusammengesetzt, damit die Testdatei selbst keinen Treffer trägt): maskiert mit und ohne Leerzeichen und mit kleinem x, Luhn-gültig mit Leerzeichen und Bindestrich, Nullen, Luhn-ungültig, Guid, Meldung ohne Ziffern. Wächter gegen den Wächter: mehr als 100 Dateien gefunden.
Einzige Ausnahme (`cardNumberAllowList`): die Task-Datei von banking-import-t76d4 selbst in jeder Spalte des Boards, weil ihr Akzeptanzkriterium die Beispielform zitiert, gegen die der Wächter rot werden muss. Ohne die Ausnahme wäre der Wächter auf `main` nach dem Verschieben nach `done/` rot.
Gegenprobe: mit dem alten Memo in `ComdirectDecoderTests.fs` wurde der Wächter rot und nannte nur `src/Tests/ComdirectDecoderTests.fs:197`.

**Comdirect-Kennung verschlüsselt.** `saveComdirectCredentialsWith` (`src/Server/Api.fs`) schreibt `comdirect_client_id` und `comdirect_username` mit `encrypted = true`. Die Leser sind unverändert. Regressionstest in `src/Tests/SettingsSecretsTests.fs` („Neue Comdirect-Zugangsdaten liegen alle vier verschlüsselt und lesen sich als Klartext“); die `SettingsProbe` schreibt dafür die Spalte `encrypted` mit (`IsEncrypted`). Mit `false` beim Benutzernamen war er rot.

**Bestand beim Serverstart.** `Persistence.Settings.encryptPlainSettingsWith` (`src/Server/Persistence.fs`) mit Ports `PlainSettingEncryptionPorts` (ReadPlain, WriteEncrypted, Encrypt, Log) für `comdirectIdentityKeys`. Scheitert das Verschlüsseln eines Werts, wird nichts geschrieben und genau eine Logzeile ohne Wert ausgegeben; jede Ausnahme wird gefangen, ebenfalls mit einer Logzeile ohne Wert. `WriteEncrypted` ersetzt per `UPDATE … WHERE encrypted = 0 AND value = @plain` nur den gelesenen Klartext. `livePlainSettingEncryptionPorts readEnvironment` verschlüsselt nur mit gesetztem `BUDGETBUDDY_ENCRYPTION_KEY` (der Maschinen-Fallback von `Encryption` zählt hier als kein Schlüssel). `encryptStoredComdirectIdentity ()` ist in `src/Server/Program.fs` direkt nach `Persistence.initializeDatabase()` angeschlossen.
Tests: sechs Fälle über die Ports in `SettingsSecretsTests.fs` (beide verschlüsselt mit gleichem Klartext, zweiter Lauf schreibt nichts, schon verschlüsselter Wert unberührt, ohne Schlüssel bleiben beide samt einer Logzeile ohne Wert, Lesefehler wirft nicht, ohne Bestand nichts), zwei Fälle für die Live-Ports auf der In-Memory-DB mit eigenem Schlüssel je Fall (mit Schlüssel verschlüsselt und gleicher Klartext über `readEncryptedSetting`, zweiter Lauf gleich; ohne Schlüssel bleibt der Klartext). Anschluss in `Program.fs`: Wächter `isComdirectIdentityEncryptionWired` in `StructureGuardTests.fs` mit Gegenbeweis (fehlt, vor `initializeDatabase`, nach `app.Run`, nur im Kommentar). Mit gelöschtem Aufruf in `Program.fs` war der Wächter rot.
Live-Anschlüsse (Doktrin Punkt 3): `livePlainSettingEncryptionPorts` per Verhaltenstest auf der In-Memory-DB; `encryptStoredComdirectIdentity` ruft sie mit `Environment.GetEnvironmentVariable` (Einzeiler, nicht eigens belegt); `Program.fs` per Strukturwächter.

**Integrationstest.** Der Fall „handles invalid credentials gracefully“ in `src/Tests/ComdirectIntegrationTests.fs` ist gelöscht; das Urteil über 400 und 401 prüft `ComdirectHttpTests.fs` gegen die Fake-Bank. Beim Integrieren bitte die Zeile „Integrationstest mit echten Schlüsseln und falschem Passwort entfernen“ in der Kann-Sammlung banking-import-asr13 streichen.

**Gate.** `./verify.sh`: `VERIFY: PASS` (dotnet 7156 grün, 17 opt-in-Integrationstests übersprungen, node 394 grün). `npm run check:readme-delta -- --bc banking-import --delta <datei>` endet mit Exit 0, „Ganz nachlesen: keine Einträge“. Keine Handänderungen, keine sichtbare UI-Änderung, kein Prüflisten-Punkt.
