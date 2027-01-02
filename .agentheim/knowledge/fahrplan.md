# Fahrplan: 95 % BB, aus einer Hand

Stand 2026-11-07. Grundlage: ADR 0086, `vision.md` Abschnitt „What success looks like“. Etappe 4 seit 2026-12-04
nach ADR 0106.

## Stand
Zuletzt aktualisiert: 2027-01-02 abends (Regeln nach Kategorie, Vorrang und Betrag deployt). Zuletzt deployt am 2027-01-02 18:34 auf Romans Auftrag (Stand d3d41e22,
Code wie d1e2b8af, über `scripts/deploy.sh`, Sweeps 64/64 grün, Sicherung davor `20270102-173205-vor-regel-vorrang.db` auf docker-host und lokal): die drei Tasks zu
den Regeln (ADR 0128) samt Review-Fixes, `categorization-a008q` (Server: Vorrang, Betrag, Treffer), `categorization-k57rh` (Seite „Regeln“ nach Kategorie) und
`categorization-gkrpn` (Konflikt und neuer Preis im Durchgehen), dazu auf Romans Wunsch „gewinnt zurzeit“ an der Regel, die im Durchgehen schon gewinnt. Gate davor
grün (8462 .NET, 617 Node). Der Umstieg hat beim ersten Start 3 Vorränge aus den alten Prioritäten angelegt (Marke `rule-precedence-from-priority`), `getAllRules`
liefert 98 Regeln, `getRulePrecedences` 3 Vorränge. Vorher auf Kopien der Sicherung die alte Engine gegen die neue samt Umstieg verglichen: 14.673 Buchungen, kein
Unterschied, auch kein anderer Payee (verglichen sind Payee und Memo aus dem Kassenbuch, nicht der Rohtext der Bank); ohne die Vorränge gäbe es 36 Konflikte.
Messzeilen gesichert (6 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20270102-1830.log`), alle Container healthy, Egress des Sidecars genau die zwei
Banken, BB über Tailscale erreichbar, `getServerVersion` liefert die Version, nicht nach GitHub gepusht. Nächster Schritt: `categorization-xy7vk` („Regeln prüfen“)
verfeinern. Davor am 2027-01-02 gegen 11:05 auf Romans Auftrag (Stand 0b6ba228, direkt mit
`git push --force-with-lease deploy main`, weil die Git-Historie am selben Tag umgeschrieben wurde). Sweeps vorher 64/64 grün, Sicherung `20270102-105949-vor-regeltext.db` auf docker-host, Messzeilen gesichert (49 Zeilen), keine Schemaänderung:
`categorization-sr0zs` (Regeln prüfen beim Abruf denselben Text, den BB anzeigt) samt Review-Fixes. Alle Container healthy, Egress des Sidecars genau die zwei
Banken, BB über Tailscale erreichbar, `testRule` urteilt nach dem neuen Prüftext, danach nach GitHub gepusht. Die Gegenprobe der 98 Regeln gegen 541 Buchungen seit
Oktober zeigt keine verlorene oder falsche Zuordnung. Die Regeln in der Produktion sind am 2027-01-02 von Hand bereinigt (Sicherung davor
`20270102-091112-vor-regeln-bereinigen.db`). Alte Commit-Ids stehen mit ihren neuen in `~/my_apps/budgetbuddy-backups/commit-map-20270102.txt`.
Davor am 2027-01-01 19:32 auf Romans Auftrag (Stand 3ec4656a, Code wie 27b676cb, über
`scripts/deploy.sh`, Sweeps 64/64 grün, vorher `scripts/backup-db.sh backup vor-erwartete-einnahmen` nach
`/home/roman/budgetbuddy-backups/20270101-192338-vor-erwartete-einnahmen.db`): budgeting-sctz7 und budgeting-wht0m samt Review-Fixes, neue Tabelle
`budget_expected_incomes`. Messzeilen gesichert (17 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20270101-1928.log`), alle Container healthy, Egress des Sidecars genau die zwei
Banken, BB über Tailscale erreichbar, `getExpectedIncomes` liefert eine leere Liste, nicht nach GitHub gepusht. Davor am 2027-01-01 12:26 auf Romans Auftrag (Stand 9328c59e, Code wie db7202fc, über
`scripts/deploy.sh`, Sweeps 64/64 grün, ohne eigene Datenbank-Sicherung, keine Schemaänderung): banking-import-k8j3r und banking-import-ckk0h samt Review-Fixes. Messzeilen gesichert
(19 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20270101-1222.log`), alle Container healthy, Egress des Sidecars genau die zwei Banken, BB über Tailscale erreichbar,
`getServerVersion` liefert die Version, danach auf Romans Auftrag nach GitHub gepusht. Davor am 2027-01-01 11:03 auf Romans Auftrag (Stand c044a5b7, Code wie d8d29f52, über `scripts/deploy.sh`, Sweeps
64/64 grün, ohne eigene Datenbank-Sicherung, keine Schemaänderung): banking-import-x8aj9, banking-import-khyrs und banking-import-nqgt0 samt Review-Fixes. Messzeilen gesichert
(75 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20270101-1059.log`), alle Container healthy, Egress des Sidecars genau fints.ing.de:443 und
brokerage-hbci.consorsbank.de:443 (beide erreicht, example.org abgelehnt), BB über Tailscale erreichbar, `getServerVersion` liefert die Version (von Hand nur mit Content-Type,
sonst 500 aus Fable.Remoting), nicht nach GitHub gepusht. Davor am 2026-12-31 17:24 auf Romans Auftrag (Stand d79608eb, Code wie e5385764, über
`scripts/deploy.sh`, Sweeps 64/64 grün, ohne eigene Datenbank-Sicherung, am Server nichts geändert): design-system-jynde samt Review-Fixes.
Der erste Anlauf brach vor dem Push ab, weil ein Sweep rot war (Kann-Sammlung design-system, Punkt 18). Messzeilen gesichert (6 Zeilen,
`~/my_apps/budgetbuddy-messung/budget-ladezeit-20261231-1722.log`), alle Container healthy, Egress des Sidecars nur fints.ing.de:443, BB
über Tailscale erreichbar, `getServerVersion` liefert die Version, nicht nach GitHub gepusht. Davor am 2026-12-31 13:56 auf Romans Auftrag (Stand 4966bb9d, über `scripts/deploy.sh`, Sweeps
64/64 grün, ohne eigene Datenbank-Sicherung, am Server nichts geändert): design-system-de2yr samt Review-Fixes. Messzeilen gesichert
(16 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261231-1354.log`), alle Container healthy, Egress des Sidecars nur
fints.ing.de:443, BB über Tailscale erreichbar, `getServerVersion` liefert die Version, nicht nach GitHub gepusht. Davor am 2026-12-31 10:05 auf Romans Auftrag (Stand 2d37abd1, über `scripts/deploy.sh`, Sweeps
64/64 grün, ohne eigene Datenbank-Sicherung, am Server nichts geändert): budgeting-xzcnk und ledger-s7chc samt Review-Fixes. Messzeilen
gesichert (48 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261231-1003.log`), alle Container healthy, Egress des Sidecars nur
fints.ing.de:443, BB über Tailscale erreichbar, `getServerVersion` liefert die Version, nicht nach GitHub gepusht. Davor am 2026-12-30 14:40 auf Romans Auftrag (Stand 732163ce, Code wie f684c174, über
`scripts/deploy.sh`, Sweeps 64/64 grün, ohne eigene Datenbank-Sicherung): der Satz „Neu laden verwirft die offene Eingabe.“ im Durchgehen.
Keine Messzeilen im Log, alle Container healthy, Egress des Sidecars nur fints.ing.de:443, BB über Tailscale erreichbar, `getServerVersion`
liefert die Version, nicht nach GitHub gepusht. Davor am 2026-12-30 14:13 auf Romans Auftrag (Stand 87d2a6c3, Code wie 8ec608c4, über
`scripts/deploy.sh`, Sweeps 64/64 grün, ohne eigene Datenbank-Sicherung, `Persistence.fs` unverändert): die fünf Tasks aus „2026-12-30“ samt
Review-Fixes und Variante A. Messzeilen gesichert (49 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261230-1409.log`), alle
Container healthy, Egress des Sidecars nur fints.ing.de:443, BB über Tailscale erreichbar, `getServerVersion` liefert die Version, nicht nach
GitHub gepusht. Davor lief auf docker-host 2f55d9e4 (Container vom 2026-12-29 10:24): die neuen Basis-Images, Python 3.15 im FinTS-Sidecar und
tinyproxy 1.11.3. Davor am 2026-12-28 00:20 auf Romans Auftrag (Stand 8d66bcad, über `scripts/deploy.sh`,
Sweeps 64/64 grün, ohne eigene Datenbank-Sicherung, keine Schemaänderung): budgeting-cjv3s und budgeting-s0shb samt Review-Fixes.
Messzeilen gesichert (12 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261228-0020.log`), alle Container healthy, Egress des
Sidecars nur fints.ing.de:443, BB über Tailscale erreichbar, der neue Report antwortet, nicht nach GitHub gepusht. Davor am 2026-12-25 00:01 auf Romans Auftrag (Stand 87207147, über
`scripts/deploy.sh`, Sweeps 64/64 grün, ohne eigene Datenbank-Sicherung, nur Client geändert): categorization-eap1c samt Review-Fixes.
Messzeilen gesichert (5 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261224-2358.log`), alle Container healthy, Egress des
Sidecars nur fints.ing.de:443, BB über Tailscale erreichbar, nicht nach GitHub gepusht. Davor am 2026-12-24 14:30 auf Romans Auftrag (Stand 2ae7ac73, über
`scripts/deploy.sh`, Sweeps 64/64 grün, ohne eigene Datenbank-Sicherung, keine Schemaänderung): ledger-qbt3r, ledger-w2gaw, ledger-k479r
und ledger-t5qsd samt Review-Fixes. Messzeilen gesichert (33 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261224-1426.log`),
alle Container healthy, Egress des Sidecars nur fints.ing.de:443, BB über Tailscale erreichbar, `getServerVersion` liefert die Version,
nicht nach GitHub gepusht. Der lokale `git push` hing wieder an der geteilten SSH-Verbindung (`ControlMaster`), der Bau lief durch.
Davor am 2026-12-23 23:50 auf Romans Auftrag (Stand cd00dd26, über `scripts/deploy.sh`,
Sweeps 64/64 grün, vorher `scripts/backup-db.sh backup vor-backlog-leer` nach
`/home/roman/budgetbuddy-backups/20261223-234048-vor-backlog-leer.db`): die zehn Tasks aus „2026-12-23 spät abends“ samt Review-Fixes.
Messzeilen gesichert (19 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261223-2346.log`), alle Container healthy, Egress des
Sidecars nur fints.ing.de:443, neue Spalten und Tabelle in der Datenbank geprüft, nicht nach GitHub gepusht. Der lokale `git push` hing nach
dem Erfolg, weil die geteilte SSH-Verbindung (`ControlMaster`) auf dem Mac stand; der Bau auf docker-host lief durch. Davor am 2026-12-23 15:43 auf Romans Auftrag (Stand 070138ca, Code wie bdca6bf1, über
`scripts/deploy.sh`, Sweeps 63/63 grün, vorher `scripts/backup-db.sh backup vor-triage-fixes` nach
`/home/roman/budgetbuddy-backups/20261223-153052-vor-triage-fixes.db`): budgeting-wks7m, budgeting-nnn6y, ledger-k5g7c und ledger-q8a02 samt
Review-Fixes. Keine Messzeilen im Log, alle Container healthy, Egress des Sidecars nur fints.ing.de:443, BB über Tailscale erreichbar, nicht nach
GitHub gepusht. Davor am 2026-12-23 12:50 auf Romans Auftrag (Stand a11ff6e9, über
`scripts/deploy.sh`, Sweeps 63/63 grün, vorher `scripts/backup-db.sh backup vor-multiuser` nach
`/home/roman/budgetbuddy-backups/20261223-124207-vor-multiuser.db`): Multi-User (infrastructure-dt2ta, infrastructure-hndrc,
ledger-p2hd0, ledger-g47hp, ledger-g6jy5), Web-Push (ledger-fkbqw), ledger-xh9mz und ledger-qg85z samt Review-Fixes. Vorher den
Serverstart zweimal auf einer Kopie der Datenbank geprüft: 0 Lena-Flags umzustellen, keine Buchung und kein Ereignis geändert.
Messzeilen gesichert (26 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261223-1247.log`), alle Container healthy, Egress des
Sidecars nur fints.ing.de:443, `getServerVersion` liefert die Version, nicht nach GitHub gepusht. Davor am 2026-12-22 20:42 auf Romans Auftrag (Stand fd8bb3f5, über `scripts/deploy.sh`, Sweeps 63/63 grün, vorher `scripts/backup-db.sh backup` nach `/home/roman/budgetbuddy-backups/20261222-203632.db`): design-system-bf7ry, ledger-agmkp und die sechs ledger-Tasks aus dem Bestandsreview, jeweils samt Review-Fixes; Messzeilen gesichert (`~/my_apps/budgetbuddy-messung/budget-ladezeit-20261222-2041.log`), alle Container healthy, Egress des Sidecars nur fints.ing.de:443, `getServerVersion` liefert die Version, nicht nach GitHub gepusht. Davor am 2026-12-22 13:53 auf Romans Auftrag (Stand 1f279d54, über `scripts/deploy.sh`, Sweeps 63/63 grün, vorher `scripts/backup-db.sh backup` nach `/home/roman/budgetbuddy-backups/20261222-134244.db`): ledger-p2pgd und ledger-xk67j samt Review-Fixes; keine Messzeilen im Log, alle Container healthy, Egress des Sidecars nur fints.ing.de:443, nicht nach GitHub gepusht. Davor am 2026-12-22 11:23 auf Romans Auftrag (Stand c4e98fcb, über `scripts/deploy.sh`, Sweeps 63/63 grün, vorher `scripts/backup-db.sh backup` nach `/home/roman/budgetbuddy-backups/20261222-111428.db`): ledger-hhgab und ledger-k4d2r samt Review-Fixes; in der Sicherung nachgesehen, keine Buchung außerhalb des Budgets trägt eine Kategorie; Messzeilen gesichert (`~/my_apps/budgetbuddy-messung/budget-ladezeit-20261222-1119.log`), alle Container healthy, Egress des Sidecars nur fints.ing.de:443, nicht nach GitHub gepusht. Davor am 2026-12-21 19:19 auf Romans Auftrag (Stand b588315a, über `scripts/deploy.sh`, Sweeps 63/63 grün, vorher `scripts/backup-db.sh backup` nach `/home/roman/budgetbuddy-backups/20261221-191120.db`): ledger-nwd34, ledger-be7st und ledger-qj7tk samt Review-Fixes; Messzeilen gesichert (`~/my_apps/budgetbuddy-messung/budget-ladezeit-20261221-1915.log`), alle Container healthy, Egress des Sidecars nur fints.ing.de:443, nicht nach GitHub gepusht. Davor am 2026-12-21 12:43 auf Romans Auftrag (Stand 3212f970, über
`scripts/deploy.sh`, Sweeps 63/63 grün, vorher `scripts/backup-db.sh backup` nach
`/home/roman/budgetbuddy-backups/20261221-123826.db`): banking-import-h6qw5 und banking-import-rrvwj samt Review-Fixes;
Messzeilen gesichert (24 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261221-1243.log`), alle Container
healthy, Egress des Sidecars nur fints.ing.de:443, nicht nach GitHub gepusht. Davor am 2026-12-18 17:21 auf Romans Auftrag (Stand f50a6894, über
`scripts/deploy.sh`, Sweeps 63/63 grün): design-system-r7e1m, design-system-f7pe3, factsheets-f5rb3 samt Review-Fixes und
das Label „Steckbriefe“ (53ccc393); Messzeilen gesichert (27 Zeilen,
`~/my_apps/budgetbuddy-messung/budget-ladezeit-20261218-1721.log`), alle Container healthy, Egress des Sidecars nur
fints.ing.de:443, nicht nach GitHub gepusht. Davor am 2026-12-18 von Roman (Stand 51d78f9e): die sechs Tasks
aus dem Bestandsreview samt Review-Fixes (Eintrag „2026-12-18 nachts“). Davor am 2026-12-17 15:02 auf Romans Auftrag (Stand 25af4c6c, über
`scripts/deploy.sh`, Sweeps 63/63 grün): design-system-mwbje und design-system-x1abn samt Review-Fixes; Messzeilen
gesichert (6 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261217-1502.log`), alle Container healthy, Egress
des Sidecars nur fints.ing.de:443, nicht nach GitHub gepusht. Davor am 2026-12-17 10:05 (Stand 17a5ba53, über
`scripts/deploy.sh`, Sweeps grün): factsheets-kc3gf samt Review-Fixes; alle Container healthy, Egress des Sidecars nur
fints.ing.de:443, nicht nach GitHub gepusht. Danach den Paperless-Link im ersten Steckbrief ins Feld „Unterlagen-Link“
verschoben. Davor am 2026-12-16 18:55 (Stand f2628d73,
über `scripts/deploy.sh`, Sweeps grün): alles seit dem 15.12. 10:45, also design-system-hcexn, design-system-n7q3d,
budgeting-hv4t8, factsheets-bzan0, factsheets-aa7y2, factsheets-pqk6h, factsheets-rxszj, factsheets-zpdet,
infrastructure-wqkpe, infrastructure-wva2t, infrastructure-xwkss und infrastructure-k7t3q, jeweils samt Review-Fixes. Die Messzeilen `Budget-Ladezeit:` erst nach Romans Nachfrage während
des Baus gesichert (83 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261216-1853.log`; der Container lief
nur seit etwa 4 Uhr, Zeilen davor fehlen). Seitdem sichert `scripts/deploy.sh` sie vor jedem Push selbst (learn).
Alle Container healthy, Egress des Sidecars nur fints.ing.de:443. Nicht nach GitHub gepusht. Davor am 2026-12-15 10:45 (Stand b20974c3,
über `scripts/deploy.sh`, Sweeps grün): budgeting-v7r2k samt Review-Fixes. Vorher die Messzeilen `Budget-Ladezeit:`
gesichert (29 Zeilen, `~/my_apps/budgetbuddy-messung/budget-ladezeit-20261215-1036.log`). Alle Container healthy, Egress
des Sidecars nur fints.ing.de:443. Nicht nach GitHub gepusht. Davor am 2026-12-15 (Stand 7dca49cb,
über `scripts/deploy.sh`, Sweeps 58/58 grün): alles seit dem 14.12. 10:28, also budgeting-px4n7, budgeting-j0n8b (die
Messung `Budget-Ladezeit:` läuft ab jetzt), design-system-y63wj und die ganze Reihe „Auge führen“ (budgeting-c9z7h,
ledger-gssdy, ledger-rd7gb, budgeting-xq9zb, budgeting-me13q, ledger-dxxj7), jeweils samt Review-Fixes. Alle Container
healthy, Egress des Sidecars nur fints.ing.de:443. Nicht nach GitHub gepusht. Davor am 2026-12-14 10:28 (Stand
4662e134): categorization-enp54 samt Review-Fixes. Davor am
13.12. spät (Stand ba04c9a3, über `scripts/deploy.sh`, Sweeps 57/57 grün): ledger-s5ytq samt Review-Fix. Davor am 13.12. abends (Stand 69bd38c1): alles seit dem Deploy vom 11.12., also die Kette „ohne YNAB“ (banking-import-m7b3z, ynab-sync-t62zr,
ynab-sync-f21nv, ledger-k2p9w, ynab-sync-hvgyk), die fünf Tasks aus dem Bestandsreview banking-import (t76d4, zm271,
gc66m, w70sb, fw53m), ledger-xbgv2 und ledger-g4d0b, jeweils samt Review-Fixes. Sweeps grün (fail 0), alle Container
healthy, Egress des Sidecars nur fints.ing.de:443. Nicht nach GitHub gepusht. Den Knopf „Ohne YNAB weiter“ hat Roman am
2026-12-14 gedrückt; seitdem läuft BB ohne YNAB.

- **2027-01-01 abends (Erwartete Einnahmen, deployt um 19:32):** Auftrag Roman nach Brainstorm und freigegebener Skizze, zwei Tasks nacheinander:
  budgeting-sctz7 (erwartete Einnahmen hinterlegen und erkennen, d704cfb2, PASS im ersten Anlauf) und budgeting-wht0m (ein von ihnen gedecktes Minus
  in Zu verteilen gelb statt rot, f10ba577, PASS in Iteration 2, das FAIL davor betraf einen wackeligen Skizzenvergleich und fehlende Tests). Regeln in
  ADR 0127. Nach jeder Task ein Review-Lauf mit fünf Agents, 19 und 17 Funde behoben, nichts Kritisches. Zwei Gate-Läufe auf dem Endstand waren rot:
  einmal durch einen Review-Fix, einmal durch einen echten Fehler (Fokus auf „Abbrechen“ statt auf dem ersten Eingang, auf langsamen Geräten), beide
  behoben. Endstand 27b676cb: VERIFY: PASS (dotnet 8277, node 611), Sweeps 64/64, danach nur Protokoll und Fahrplan. Prüfliste: Gruppe 98 mit
  sieben Punkten, darunter eine Frage (Teildeckung in „Minus ausgleichen“).
  **Nächster Schritt:** Roman hinterlegt das Kindergeld aus einer früheren Buchung und sieht Gruppe 98 durch. Offen bleibt Gruppe 97. Vorgeschlagen: `/architecture-review budgeting`
  (zwölf Tasks seit dem letzten) und `/architecture-review banking-import`.
- **2027-01-01 mittags (ING ohne Dokument, gelbe Karten, deployt um 12:26):** Auftrag Roman nach seinen Antworten aus Gruppe 96, zwei Tasks parallel in einer Welle, beide PASS
  im ersten Anlauf: banking-import-k8j3r (ein ING-Depotabruf ohne Dokument ist ein Fehler, f41b2f05) und banking-import-ckk0h (Karten ING und Consors gelb „Nichts
  gewählt“ ohne Auswahl, 0b425a25). Der Review-Lauf fand zwei echte Fehler, beide mit Test behoben: Ein halb gelieferter Depotbestand galt im Sidecar als ganzer (älter,
  nie beobachtet, ae65bdd4), und die Karte ING las nach einem Speichern ohne Antwort nicht nach (ee2a7873). Endstand db7202fc: VERIFY: PASS, Sweeps 64/64, Sidecar 123 Tests
  im Docker-Image. Prüfliste: Gruppe 97 mit zwei Punkten, darunter eine Frage (Wort im Kopf bei offener Wahl).
  **Consors in der Produktion:** Roman hat die Verbindung am 2027-01-01 um 11:27 eingerichtet, Kontenliste und Bestand kamen ohne TAN (am Tag nach der ersten TAN). Ob eine vor
  dem Login erzeugte TAN gilt, zeigt sich, sobald die Bank wieder eine verlangt.
  **Nächster Schritt:** Romans Antwort zu Gruppe 97. Am 1. Januar der Monatswechsel wie unten. Vorgeschlagen:
  `/architecture-review banking-import` (16 Tasks seit dem letzten).
- **2026-12-31 abends (Consors-Depot in BB, deployt am 2027-01-01 um 11:03):** Auftrag Roman, drei Tasks nacheinander, 17:32 bis 22:10: banking-import-x8aj9 (Sidecar und
  Egress kennen die Consorsbank, 3fc1626f), banking-import-khyrs (Zugang, „TAN nötig“, Bestand im Abruflauf, 4edad0ca) und banking-import-nqgt0 (Karte
  „Consors-Verbindung“ mit TAN-Eingabe, Zeile im Sheet „Abrufen“, „Zu tun“, d5bbce80). khyrs PASS im ersten Anlauf, die anderen in Iteration 2 (bei nqgt0
  nur README-Sätze). Die Review-Läufe fanden echte Fehler, alle mit Test behoben, darunter: Eine Antwort ohne Dokument galt als leeres Depot, BB hätte den
  ganzen Depotwert abbuchen können. Endstand d8d29f52: VERIFY: PASS (dotnet 8176, node 607), Sweeps 64/64, danach nur Protokoll und Fahrplan. Unterwegs ein
  rotes Gate durch einen Browser-Test zu Buddys Gesicht, Ursache im Test behoben (ba3672e3). Prüfliste: Gruppe 96 mit zehn Punkten, darunter drei Fragen.
  **Offen:** Ob eine TAN gilt, die vor dem Login erzeugt wurde, ist nicht belegt; scheitert es, gilt die
  Alternative aus ADR 0126 (Dialog kurz offen halten). Wie lange es ohne TAN geht, zeigt `consors.sh --tan-vorab` um den 7. Januar und Ende Januar.
  **Antworten Romans (Prüfliste, 2027-01-01):** „Abrufen“ hebt eine Consors-Sperre nicht auf (ADR 0126 bestätigt). Ein ING-Depotabruf ohne Dokument wird ein
  Fehler (banking-import-k8j3r), die Karten ING und Consors werden gelb, solange nichts gewählt ist (banking-import-ckk0h). Beide gebaut, Eintrag darüber.
  **Nächster Schritt:** siehe Eintrag darüber. Scheitert später eine TAN, gilt die Alternative aus ADR 0126.
- **2026-12-31 nachmittags (Buddy am Handy, deployt um 17:24):** Auftrag Roman, eine Task: design-system-jynde (Buddys Kopf statt des Hauses in
  der Leiste unten und in der Rail, mit Budgetstatus, Wechsel, „Runde“ beim Halten und Flug nach einem Deploy, 87510679). PASS im ersten
  Anlauf. Der Review-Lauf fand drei echte Fehler (Kopf hob sich in der Rail aus dem Bild, großer Kopf blitzte auf, Flug aus einem nicht
  gehaltenen Kopf), behoben mit Regressionstests. Endstand e5385764: VERIFY: PASS (dotnet 8001, node 604), Sweeps 64/64. Prüfliste:
  Gruppe 95 mit sechs Punkten, darunter eine Frage (Wechsel hinter einem offenen Sheet), von Roman beantwortet: bleibt so. Die README von ledger hat 697 Zeilen, über der
  Schwelle von rund 600.
  **Nächster Schritt:** Roman sieht Gruppe 95 am Handy durch. Am 1. Januar der Monatswechsel wie im Eintrag darunter.
- **2026-12-31 (Buddys Gesicht zeigt den Budgetstatus, deployt um 13:56):** Auftrag Roman, eine Task: design-system-de2yr (Gesicht grün, gelb
  oder rot in der Seitenleiste und im Flug, mit Animation beim Wechsel, ea22e5f8). PASS in Iteration 2, das FAIL davor betraf nur zwei
  README-Sätze. Der Review-Lauf fand einen echten Fehler (überholte Antwort galt bei schmalem Fenster als frisch), behoben mit
  Regressionstest. Endstand 4966bb9d: VERIFY: PASS (dotnet 8000, node 602), Sweeps 64/64. Ein Gate und ein Sweep-Lauf davor waren rot,
  beide Male wegen der Tests (gestellte Uhr im Browser-Test, fehlende Antwort im Sweep). Prüfliste: Gruppe 94 mit vier Punkten.
  **Nächster Schritt:** Roman sieht Gruppe 94 durch. Am 1. Januar von Hand: den ersten Monatswechsel ohne YNAB prüfen (Vortrag und Zu
  verteilen im Dezember und Januar), dabei auch, ob Buddys Gesicht dem Januar folgt. Sonst gilt der nächste Schritt aus dem Eintrag
  darunter weiter, auch `/architecture-review budgeting` als Vorschlag.
- **2026-12-31 (Decken ins Minus und „Regeln“ im Kopf, deployt um 10:05):** Auftrag Roman, zwei Tasks nacheinander, beide PASS im ersten
  Anlauf: budgeting-xzcnk (überzogene Kategorien zusammen decken bei jedem Stand von Zu verteilen, negativer Rest rot, 3d2c57de) und
  ledger-s7chc („Regeln“ im Kopf des Kassenbuchs wie „Abrufen“ daneben, 5c46b085). Nach jeder Task ein Review-Lauf, nichts Kritisches.
  Endstand 2d37abd1: VERIFY: PASS (dotnet 7962, node 600), Sweeps 64/64. Ein Gate-Lauf war rot, weil der Rechner mitten im Lauf in den
  Ruhezustand ging, seitdem lief das Gate mit `caffeinate -ims`. Prüfliste: Gruppe 93 mit drei Punkten.
  Gruppe 93 hat Roman am 31.12. durchgesehen: alles ok, der negative Betrag im Satz der Erklärung bleibt grau (Variante A).
  **Nächster Schritt:** Kein Punkt der Prüfliste wartet auf einen Bau. Vier brauchen echte Daten oder ein Ereignis: Übertrag ins Depot
  zwischen zwei Abrufen, Kopf bei Geldmarkt-ETF, Nachricht bei verlorener Bankverbindung, Historie einer Bewertung (Gruppe 92). Seit dem
  Bestandsreview budgeting vom 22.12. sind dort zehn Tasks erledigt, `/architecture-review budgeting` ist damit fällig (Vorschlag). Im
  Backlog liegen nur die Kann-Sammlungen und banking-import-krjey (Consors-Depot-Sonde, braucht Roman). Am 1. Januar von Hand: den ersten
  Monatswechsel ohne YNAB prüfen (Vortrag und Zu verteilen im Dezember und Januar). Vor dem 2. Februar von Hand: Export und Notizen aus
  YNAB sichern.
- **2026-12-30 (Antworten aus der Prüfliste gebaut, deployt um 14:13):** Auftrag Roman, fünf Tasks in drei Wellen, alles auf `main`:
  budgeting-kr517 (heutige Kategorienamen in der Historie, „überzogen“, Bericht nach Targets anwenden, 67aeaade), design-system-wvcej (Hover
  in den Auswahllisten sichtbar, cc875565), ledger-y73w7 (Kassenbuch: Ablehnung rot, Abbruch gelb und „unklar“ an einer Buchung, a4a717fc),
  ledger-nhaa2 (sechs kleine Änderungen im Kassenbuch, 524ffcaf) und ledger-v8ejy (dasselbe Gelb für Sammelaktionen, „Neue Buchung“ und das
  Durchgehen, fb058c93). ADR 0098 (Rückmeldung am Handy ohne Toast) per Nachtrag geändert. Nach jeder Welle ein Review-Lauf mit Fixes,
  darunter Fehler nur nach einem Abbruch mit zweitem Versuch: alter Wert ohne Hinweis, „Rückgängig“ verschwand oder hing rot fest. Danach
  Variante A auf Romans Entscheidung (8ec608c4): Steht die Buchung schon im Kassenbuch, zeigt „Neue Buchung“ nur den Satz des Servers, ohne
  „Nicht angelegt“; andere Ablehnungen behalten es. Endstand 8ec608c4: VERIFY: PASS (dotnet 7959, node 600), Sweeps 64/64. Prüfliste:
  Gruppe 92 mit zehn Punkten, die drei
  Fragen darin nach Pareto entschieden (Roman: „folge deinen Empfehlungen“): Wisch und „Verwerfen“ bleiben, „Durchgehen nicht neu geladen“
  sagt jetzt „Neu laden verwirft die offene Eingabe.“ (f684c174, VERIFY: PASS, Sweeps 64/64, deployt um 14:40).
  **Nächster Schritt:** Roman sieht die übrigen Punkte der Gruppe 92 durch. Im Backlog liegen nur die Kann-Sammlungen und
  banking-import-krjey (Consors-Depot-Sonde, braucht Roman). Vor dem 2. Februar von Hand: Export und Notizen aus YNAB sichern.
- **2026-12-26 (Report „Ausgabenentwicklung“, deployt am 28.12. um 00:20):** Auftrag Roman. Aus sechs Report-Ideen eine gewählt, skizziert und gebaut:
  budgeting-cjv3s (Lesesicht: Vergleich und Ursachen je Kategorie, 99ccb08f) und budgeting-s0shb (Seite, dritter Tab der Reports,
  79b5ba35), beide PASS im ersten Anlauf. ADR 0115 (Reports in der Navigation) per Nachtrag geändert. Zwei Review-Läufe mit drei
  Fix-Commits (92bbf901, 3b842ad7, e62e997b), darunter „neu“ und „weggefallen“ bei Kategorien mit nur einer Erstattung. Auf Romans Antwort
  trägt die gewählte Zeile die Akzentkante wie in Kassenbuch, Regeln und Budget (a6ab3427), die Linien im Sheet bleiben. Endstand
  a6ab3427: VERIFY: PASS (dotnet 7675, node 595), Sweeps 64/64. Das Gate braucht einen grafisch angemeldeten Mac, sonst scheitern sieben
  Tests in `scripts/nachrichten.test.mjs`. Prüfliste: Gruppe 91 mit fünf Punkten, die zwei Fragen sind beantwortet.
  **Nächster Schritt:** Roman sieht die übrigen drei Punkte in Gruppe 91 mit echten Daten durch.
- **2026-12-24 nachts (Regeln als eigene Seite, deployt am 25.12. um 00:01):** Auftrag Roman. categorization-eap1c (Regeln raus aus den Tabs des
  Kassenbuchs) erfasst und gebaut (64bd025d): „Regeln“ ist ein Knopf im Kopf des Kassenbuchs und öffnet eine Unterseite mit „Zurück“, bei
  einem Wertpapierkonto fehlt er, Tabs gibt es nur noch dort. ADR 0087 Punkt 9 (Orte) per Nachtrag geändert. Review-Lauf mit drei
  Fix-Commits (8c32e0fe, b007105d, a37bfe7a), darunter ein älterer Fehler: Der gemerkte Scrollstand überlebte einen Kontowechsel. Endstand
  a37bfe7a: VERIFY: PASS (dotnet 7570, node 591), Sweeps 64/64. Prüfliste: Gruppe 90 mit zwei Punkten.
  **Nächster Schritt:** Roman sieht Gruppe 89 und 90 der Prüfliste durch. Im Backlog liegen nur die
  Kann-Sammlungen und banking-import-krjey (Consors-Depot-Sonde, braucht Roman). Vor dem 2. Februar von Hand: Export und Notizen aus YNAB
  sichern.
- **2026-12-24 nachmittags (eine Eingabe zur Zeit, deployt um 14:30):** Auftrag Roman. ledger-t5qsd (Betrag, Payee oder Aufteilen
  öffnen verwirft ein offenes Memo) verfeinert und gebaut (57f6e2fd): Solange an einer Buchung eine Eingabe offen ist, öffnet keine
  zweite, die Felder nennen den Grund im Tooltip. Review-Lauf mit drei Fix-Commits (9ea86305, 91ee5f68, 2f3e5a10), darunter ein vierter
  Weg, auf dem das Memo verloren ging („Rückgängig“ unter dem wieder geöffneten Feld). Endstand 2f3e5a10: VERIFY: PASS (dotnet 7569,
  node 591), Sweeps 64/64. Prüfliste: Gruppe 89 um zwei Punkte ergänzt.
- **2026-12-24 (Bestandsreview ledger gebaut, deployt um 14:30):** Auftrag Roman. Bestandsreview ledger mit 45 Befunden in sieben Gruppen
  (`.agentheim/knowledge/reviews/2026-12-24-ledger.md`), daraus drei Tasks in zwei Wellen, alles auf `main`: ledger-qbt3r (eine offene
  Eingabe hält die Karte fest, ein Tipp auf eine Nachricht lässt die Seite stehen, 5ad10850), ledger-w2gaw (die Frage geht auf den Import
  über, der eine Gegenbuchung ersetzt, ca2a3be2) und ledger-k479r (Zahlen, Übertragsziele und Schlangen ziehen nach einer Änderung nach,
  be97fbb7). Nach jeder Welle ein Review-Lauf mit Fixes (436e1898, ffc23cc9, 6356e48f). Endstand 6356e48f: VERIFY: PASS (dotnet 7557,
  node 591), Sweeps 64/64. Prüfliste: Gruppe 89 mit sechs Punkten, davon eine offene Frage („Ansehen“ oder „Neu laden“).
- **2026-12-23 spät abends (Backlog leer gebaut, deployt um 23:50):** Auftrag Roman, fünf Wellen, alles auf `main`:
  infrastructure-h9xj7 (Prüfung 9 im README-Gate), budgeting-nv1td (Ablehnung geht beim Seitenwechsel nicht mehr verloren),
  infrastructure-wk8wp (deutsche Fehlertexte, Abbruch im Budget gelb), infrastructure-pdp2v (toter Code nach YNAB entfernt),
  design-system-b4k7r (Zurücktaste schließt das offene Sheet, ADR 0125), design-system-cz7w7 (Bausteine ohne Aufrufer entfernt),
  budgeting-v7e3k (Ablehnung auch im offenen Sheet), budgeting-c6t9m (überzogene Kategorien zusammen decken aus „Zu tun“),
  budgeting-wnkgj (Budget-Ansichten angeglichen, Unterseiten 860 px) und banking-import-r9tfx (Verlust der Bankverbindung per Web-Push,
  Nachtrag zu ADR 0124). Nach jeder Welle ein Review-Lauf mit Fixes. Endstand 6143ce75: VERIFY: PASS (dotnet 7466, node 591), Sweeps 64/64.
  Prüfliste: Gruppe 88 mit 18 Punkten, davon vier offene Fragen: Abbruch im Kassenbuch rot oder gelb, „3 von 3“ bei Targets anwenden,
  „im Minus“ oder „überzogen“ in „Zu tun“, Platz für den Namen in Targets prüfen.
  **Nach dem Deploy:** Wer BB dabei offen hatte, lädt neu. In der Produktion hat noch kein Gerät Nachrichten eingeschaltet (0 Abos),
  Roman schaltet Fragen und Bankmeldung je Gerät in den Einstellungen ein.
  **Nächster Schritt:** `/architecture-review ledger` (fällig, 14 erledigte ledger-Tasks seit dem letzten
  Bestandsreview). Im Backlog liegen nur die Kann-Sammlungen und banking-import-krjey (Consors-Depot-Sonde, braucht Roman). Vor dem
  2. Februar von Hand: Export und Notizen aus YNAB sichern.
- **2026-12-23 nachmittags (Backlog leer bis auf Kann-Sammlungen und Consors-Sonde):** Auftrag Roman. Die sieben übrigen Tasks sind am Code
  geprüft, verfeinert und in `todo/`. Verworfen ist banking-import-h6m2w (Satz der Bank in der Meldung, Roman).
  **Reihenfolge** (über `depends_on`): budgeting-nv1td (Ablehnung geht beim Seitenwechsel verloren) und infrastructure-h9xj7
  (Prüfung 9 im README-Gate), dann infrastructure-wk8wp (deutsche Fehlertexte) allein, dann infrastructure-pdp2v (toter Code nach YNAB),
  dann design-system-cz7w7 (Bausteine ohne Aufrufer), zuletzt budgeting-wnkgj (Budget-Ansichten angleichen) und banking-import-r9tfx
  (Verlust der Bankverbindung per Web-Push). Danach `/architecture-review ledger` (fällig).
  Bau von Roman beauftragt (2026-12-23), erledigt, siehe „2026-12-23 spät abends“.
- **2026-12-23 nachmittags (vier Bugs aus der Triage gebaut, deployt um 15:43):** Auftrag Roman, zwei Wellen, alles auf `main`.
  budgeting-wks7m („Minus ausgleichen“ nimmt nach verlorener Antwort nicht mehr doppelt zurück, 05fa0342), budgeting-nnn6y (Historie nennt
  die Kategorie beim Namen, 025958b9), ledger-k5g7c (eigenes Memo der Gegenbuchung bleibt, 2e4e5e57), ledger-q8a02 (Zahl „zu prüfen“ zieht
  auf jeder Seite nach, c0827039). Verifier PASS in Iteration 1, budgeting-wks7m in Iteration 2 nach zwei README-Sätzen. Nach jeder Welle ein
  Review-Lauf mit Fixes. Endstand bdca6bf1: VERIFY: PASS (dotnet 7332, node 567), Sweeps 63/63. Prüfliste: Gruppe 87 mit drei Punkten.
  **Nächster Schritt:** budgeting-nv1td (Ablehnung geht beim Seitenwechsel verloren) promoten und bauen, danach infrastructure-wk8wp
  (deutsche Fehlertexte) allein in einer Welle, dann infrastructure-pdp2v (toter Code nach YNAB) und design-system-cz7w7 (Bausteine ohne
  Aufrufer). Danach `/architecture-review ledger` (fällig, 14 erledigte ledger-Tasks seit dem letzten Bestandsreview). Bereit zum Promoten
  sind auch banking-import-r9tfx (Verlust der Bankverbindung melden) und budgeting-wnkgj (Budget-Ansichten). budgeting-bk6tq
  (Auffüllen am Monatswechsel) ist verworfen (Roman). Vor dem 2. Februar von Hand: Export und Notizen aus YNAB sichern.

- **2026-12-23 nachmittags (Backlog aufgeräumt):** Auftrag Roman. Alle Kann-Sammlungen und Backlog-Tasks am Code geprüft, rund 880 Einträge
  mit gut 1.000 Teilbefunden. Von 280 KB bleiben 42 KB in 20 Dateien. Die Sammlungen von ledger, budgeting, design-system, infrastructure und
  factsheets sind neu geschrieben, die von banking-import und categorization entfallen (kein offener Rest). Verworfen:
  infrastructure-phadg (Altlasten Test-Doktrin), infrastructure-p8pt8 und infrastructure-p4wa4 (aufgegangen in infrastructure-h9xj7,
  Prüfung 9 im README-Gate), banking-import-tjdjg (Comdirect per FinTS). Neu: budgeting-wks7m („Minus ausgleichen“ nimmt doppelt zurück),
  budgeting-nv1td (Ablehnung geht beim Seitenwechsel verloren), budgeting-nnn6y (Historie „unbekannte Kategorie“), ledger-k5g7c (Memo der
  Gegenbuchung überschrieben), ledger-q8a02 (Zahl „zu prüfen“ bleibt stehen), infrastructure-wk8wp (deutsche Fehlertexte),
  infrastructure-pdp2v (toter Code nach YNAB), design-system-cz7w7 (Bausteine ohne Aufrufer). Nur Doku, kein Code geändert.
  **Nächster Schritt:** Welle 1 mit budgeting-wks7m, budgeting-nnn6y, ledger-k5g7c und ledger-q8a02. Danach budgeting-nv1td, dann
  infrastructure-wk8wp, dann die zwei Aufräum-Tasks und erst danach `/architecture-review ledger` (fällig, 12 erledigte Tasks).
  Welle 1 ist promotet. banking-import-r9tfx (Verlust der Bankverbindung melden) und budgeting-wnkgj (Budget-Ansichten) sind mit Roman
  entschieden, banking-import-q3v8k (Kontowahl als Sheet) ist verworfen. Offen: budgeting-bk6tq (Auffüllen am Monatswechsel). Vor dem 2. Februar von Hand: Export und Notizen aus YNAB sichern.

- **2026-12-23 mittags (Kopf des Wertpapierkontos, am selben Mittag deployt):** Auftrag Roman. ledger-qg85z (Kopf kündigt einen falschen Betrag
  an, zwei gelöschte Bewertungen zählen doppelt, 4abdaba5): Der Kopf zeigt den Betrag, den die Bewertung bucht, und bei einem Übertrag
  ohne Stücke die Zeile „Übertrag ohne Änderung im Bestand“. Verifier PASS in Iteration 1, Review-Lauf mit vier Agents (79671fb0).
  Endstand: VERIFY: PASS (dotnet 7274, node 567), Sweeps 63/63 auf 79671fb0. Neu in der Prüfliste ist Gruppe 86 mit einem Punkt.
  **Nächster Schritt:** Roman und Lena laden BB auf jedem Gerät neu und beantworten „Wer bist du?“, sonst lehnt BB das Speichern ab.
  Dann auf den Handys die Nachrichten einschalten und testen (Anleitung in Gruppe 85). Offen sind die zwei Fragen in Gruppe 85. Danach banking-import-r9tfx (Verlust der Bankverbindung melden, jetzt über Web-Push) verfeinern. In `todo/` liegt nichts.
  `/architecture-review ledger` ist fällig (12 erledigte ledger-Tasks seit dem letzten Bestandsreview).

- **2026-12-23 vormittags (Web-Push statt ntfy, Romans Antworten umgesetzt, am Mittag deployt):** Auftrag Roman. ledger-fkbqw (Nachrichten
  über Web-Push aus BB selbst, je Gerät eingeschaltet, ein Tipp öffnet „Fragen an dich“, 1a402200) löst ntfy ab, neuer ADR 0124 ersetzt
  0123. ledger-xh9mz (vier Änderungen aus Gruppe 84 der Prüfliste: Kürzel nur mit Namen, ein Hauptknopf bei Rückfragen, Kasten beim
  Durchgehen, 40c8a789). Verifier PASS in Iteration 1 und 2, Review-Lauf mit allen fünf Agents (e41959a4, 1542760a). Endstand 1542760a:
  VERIFY: PASS (dotnet 7261, node 567), Sweeps 63/63. Gruppe 84 ist beantwortet, neu ist Gruppe 85 mit fünf Punkten, davon zwei Fragen.
  **Vor dem Deploy, in dieser Reihenfolge:** (1) `scripts/backup-db.sh backup`. Älterer Code liest die neuen Ereignisse nicht, zurück
  geht es nur mit der Sicherung. (2) Den ganzen Serverstart einmal auf einer Kopie der Produktions-Datenbank laufen lassen, ohne
  `BB_PUBLIC_URL`. Er meldet umgestellte Buchungen und offene Fragen und bricht ab, wenn Log und Zustand nicht zusammenpassen. (3) Auf
  docker-host prüfen, dass `BUDGETBUDDY_ENCRYPTION_KEY` gesetzt ist, sonst gibt es keine Nachrichten. (4) Deploy. (5) Auf jedem Gerät BB
  neu laden und „Wer bist du?“ beantworten, sonst lehnt BB das Speichern ab. (6) Auf den Handys die Nachrichten einschalten und testen
  (Anleitung in Gruppe 85).

- **2026-12-23 früh (Multi-User komplett gebaut, am Mittag deployt):** Auftrag Roman vom 22.12., vier Wellen über Nacht, alles auf
  `main`. infrastructure-dt2ta (Nutzer und Urheber, 06c1679c), infrastructure-hndrc („Wer bist du?“ je Gerät, fdaf17ca),
  ledger-p2hd0 („<Nutzer> fragen“ löst „Lena fragen“ ab, mit Umstellung der alten Lena-Flags, 1f763a50), ledger-g47hp
  (Nachricht über ntfy, c204b354), ledger-g6jy5 („Fragen an dich“ in der Übersicht, c73b4e4c). Neue ADRs 0121 (Nutzer ohne
  Anmeldung), 0122 (Rückfrage als Ereignis, löst 0056, 0061 und 0064 ab) und 0123 (ntfy, ersetzt 0071 Punkt 9). Verifier PASS
  in Iteration 1 bei dt2ta und g47hp, sonst in Iteration 2. Nach jeder Welle ein Review-Lauf mit Fixes. Endstand 355e9853:
  VERIFY: PASS (dotnet 7216, node 558), Sweeps 63/63. Prüfliste: Gruppe 84 mit 16 Punkten, davon 6 Fragen.
  **Vor dem Deploy, in dieser Reihenfolge:** (1) `scripts/backup-db.sh backup`. Älterer Code liest die neuen Ereignisse nicht,
  zurück geht es nur mit der Sicherung. (2) Den ganzen Serverstart einmal auf einer Kopie der Produktions-Datenbank laufen
  lassen. Er meldet, wie viele Buchungen er umstellt und wie viele Fragen offen sind, und bricht ab, wenn Log und Zustand nicht
  zusammenpassen. (3) Deploy. (4) Auf jedem Gerät BB neu laden und „Wer bist du?“ beantworten, sonst lehnt BB das Speichern ab.
  (5) ntfy auf Romans und Lenas Handy einrichten (Anleitung in der Prüfliste).
  **Offen bei Roman:** die sechs Fragen in Gruppe 84. Erledigt auf seinen Auftrag: `CLAUDE.md` und
  `.claude/rules/semantic-messaging.md` nachgezogen, banking-import-r9tfx (Verlust der Bankverbindung melden) hängt jetzt an
  ledger-g47hp, infrastructure-jsys4 (Web-Push-Kanal) ist verworfen.
  **Nächster Schritt:** Mit Roman die Fragen klären, dann Deploy auf seinen Auftrag. Danach ledger-qg85z (Kopf des
  Wertpapierkontos kündigt einen falschen Betrag an) verfeinern. In `todo/` liegt nichts. `/architecture-review ledger` ist bald
  fällig (9 erledigte ledger-Tasks seit dem letzten Bestandsreview, Vorschlag ab 10).

- **2026-12-22 spätabends (sechs Tasks aus dem Bestandsreview ledger gebaut):** Auftrag Roman, drei Wellen, alles auf `main`.
  Welle 1: ledger-eaab1 (Depotbewertung bucht in Randfällen falsche Beträge, f0e6dc59), ledger-t7ghn (YNAB-Reste streichen,
  78b7b20e). Welle 2: ledger-p507t (Aufteilung auf den Cent, alte Sperre weg, eed4562e), ledger-h5d5q („Neue Buchung“: Datum,
  doppeltes Absenden, Bobs Zielkonto, 4322ab10), ledger-etfe2 (alte Stände nach einer Änderung, 9ab5779d). Welle 3:
  ledger-t0na2 (Konten in Übersicht und Kontowahl am Handy, 310055d7). Verifier PASS in Iteration 1, nur ledger-etfe2 erst in
  Iteration 3. Nach jeder Welle ein Review-Lauf mit Fixes. Endstand a21ac2ee: VERIFY: PASS (dotnet 6990, node 550), Sweeps
  63/63. Ausnahme zur Entscheidung „nur gezielte Reparatur“ bei ledger-etfe2: `CategoryChangeOutcome.ChangedEntries` für
  Übertrag und Aufteilung, der Ausbau auf alle Befehle steht in der Kann-Sammlung ledger-k4n2s. Neu im Backlog: ledger-qg85z
  (Kopf des Wertpapierkontos kündigt einen falschen Betrag an, zwei gelöschte Bewertungen zählen doppelt). Prüfliste: Gruppe
  83 mit vier Punkten. Am selben Abend deployt, zusammen mit design-system-bf7ry (Buddy fliegt) und ledger-agmkp (Budget
  lädt schneller). Ladezeit danach in der Produktion gemessen (9 Aufrufe von `getBudgetMonth` in Ruhe): `kb_aktivitaet_ms`
  im Median 349 (vorher 563), `gesamt_ms` 574. Das Ziel unter 250 ms ist verfehlt. Direkt nach dem Neustart lag der Median
  bei 686 (7 Aufrufe).
  **Nächster Schritt:** Mit Roman entscheiden, ob das Readmodel für die Summen bis zum Anker gebaut wird (der nächste Schritt
  laut Eintrag „2026-12-22 spätnachmittags“) oder 574 ms reichen. Roman lädt ein noch offenes BB neu, die Remoting-Typen
  haben sich geändert, und prüft Gruppe 80 bis 83 der Prüfliste. Danach ledger-qg85z verfeinern. In `todo/` liegt nichts. Kein `/architecture-review` fällig (6 erledigte ledger-Tasks seit dem
  letzten Bestandsreview).

- **2026-12-22 abends (Bestandsreview ledger und budgeting):** 50 Befunde, davon 5 hoch, alle in ledger. Berichte
  `2026-12-22-ledger.md` und `2026-12-22-budgeting.md` unter `.agentheim/knowledge/reviews/`. Roman hat fünf Gruppen gewählt,
  jetzt im Backlog: ledger-etfe2 (nach einer Änderung zeigt BB alte Stände), ledger-h5d5q (falsches Datum, 1 Cent Abweichung und
  doppeltes Absenden kommen durch, dazu fällt die Sperre für alte Aufteilungen mit YNAB-Kennung), ledger-eaab1 (Depotbewertung
  bucht in Randfällen falsche Beträge), ledger-t0na2 (Konten in Übersicht und Kontowahl am Handy), ledger-t7ghn (Reste von YNAB im
  Kassenbuch). Der Rest steht in den Kann-Sammlungen ledger-k4n2s und budgeting-h9c3w. Neu ist die Dimension
  `komplexitaet` mit dem Agent `review-complexity`, fest in `/architecture-review`. Nur Doku, kein Code geändert.
  Danach mit Roman verfeinert, aus fünf Tasks wurden sechs: ledger-p507t (1 Cent Abweichung beim Aufteilen, Sperre für alte
  Aufteilungen fällt) ist von ledger-h5d5q abgetrennt. Entscheidungen Roman: Übertrag ohne Stücke im Bestand bucht nur den
  Kurseffekt (Nachtrag ADR 0117, Depots), Hinweise an der Kontozeile auch am Handy ohne Skizze, bei den alten Ständen nur
  die Reparatur. Nachtrag auch in ADR 0058 (Split-Schreibweg).
  **Nächster Schritt:** `/agentheim:work` mit ledger-t7ghn (YNAB-Reste) und ledger-eaab1 (Depotbewertung), beide in `todo/`.
  Danach ledger-etfe2 (alte Stände), ledger-h5d5q („Neue Buchung“) und ledger-p507t promoten, sie warten auf ledger-t7ghn.
  Zuletzt ledger-t0na2 (Konten am Handy), wartet auf ledger-etfe2. Der Deploy aus dem Eintrag darunter steht weiter aus.

- **2026-12-22 spätnachmittags (Buddy fliegt, Budget lädt schneller):** zwei Wellen mit je einer Task. design-system-bf7ry
  (Buddy fliegt eine Runde) integriert (dba5458c, Verifier PASS Iteration 1, ADR 0120): am PC fliegt Buddy, wenn der Zeiger
  1 Sekunde auf der Kachel ruht, und nach jedem Deploy beim Laden einmal „Nah vorbei“. Beim ersten Deploy mit dieser
  Funktion fliegt er noch nicht, der Browser merkt sich die Version da erst. Review-Lauf (alle vier Agents): ace686b8
  (Fehler im Flug räumt auf), 3b0ee962, 348cc08b. Endstand 348cc08b: VERIFY: PASS (dotnet 6897, node 550), Sweeps 63/63.
  Kann-Sammlung design-system-k8s2m: zwei Kleinigkeiten zu Buddy. Prüfliste: Gruppe 82 mit vier Punkten, darunter die Frage,
  ob Buddy vor offenen Dialogen fliegen darf. budgeting-c0kty (Ladezeit auswerten) ist mit Roman erledigt: 561 von 864 ms
  steckten in der Aktivität je Kategorie. Daraus ledger-agmkp (Budget lädt schneller) integriert (8541996e, Verifier PASS
  Iteration 1): ein Durchgang über die Buchungen statt einem je Kategorie, Rechnen in der Messung im Median 30 statt 245 ms.
  Review-Lauf (review-backend, review-tests) ohne Funde, 19a69267 nur ein Kommentar. Endstand 19a69267: VERIFY: PASS
  (dotnet 6900, node 550). Nicht deployt, nicht nach GitHub gepusht.
  **Nächster Schritt:** Deploy auf Romans Auftrag (`scripts/deploy.sh`), dabei baut Docker zum ersten Mal mit `BB_VERSION`.
  Danach prüfen: `getServerVersion` liefert einen Wert, und der Median von `kb_aktivitaet_ms` bei `getBudgetMonth` liegt
  unter 250 ms (vorher 561 ms); sonst ist das Readmodel für die Summen bis zum Anker der nächste Schritt. Roman prüft Gruppe
  80 bis 82 der Prüfliste. In `todo/` liegt nichts. Vorschlag `/architecture-review ledger` (26 erledigte Tasks seit dem
  letzten Bestandsreview) und `/architecture-review banking-import` (10).

- **2026-12-22 nachmittags (Neue Buchung und Report „Vermögen“):** beide Tasks in einer Welle gebaut (Auftrag Roman).
  ledger-p2pgd (angefangene „Neue Buchung“ und Filter gehen still verloren) integriert (a8c002b8, Verifier Iteration 1 FAIL:
  zwei README-Einträge, Iteration 2 PASS): mit Eingabe fragt BB „Angefangene Buchung verwerfen?“, Ankreuzen und Durchgehen
  lassen das Formular stehen, Sprünge setzen Sortierung und „Gelöschte zeigen“ zurück. ledger-xk67j (Vermögen gesamt und
  Verlauf) integriert (8a79ccf9, Verifier Iteration 1 FAIL: README-Satz und fehlender Währungstest, Iteration 2 PASS): Tab
  „Vermögen“ unter Reports (`#/reports/vermoegen`). Review-Lauf (alle vier Agents): 137e7853, 67400b6f, b6b796b0, 3c58491f,
  fb0bbecd, d706359e. Zwei Entscheidungen Roman aus dem Review: Überträge nach dem letzten Depotbestand zählen mit
  (efc2ebd0), Schrittknöpfe am Handy bei mehr als zwölf Balken (61159627). Endstand 2e69090e: VERIFY: PASS (dotnet 6884,
  node 546), Sweeps 63/63. Kann-Sammlungen: ledger-k4n2s sechs Zeilen, design-system-k8s2m vier. Prüfliste: Gruppe 81 mit acht
  Punkten. Deployt am 2026-12-22 13:53 (siehe oben), nicht nach GitHub gepusht.
  **Nächster Schritt:** `/agentheim:work` mit design-system-bf7ry (Buddy fliegt eine Runde), von Roman promotet. Roman prüft
  Gruppe 80 und 81 der Prüfliste. Vorschlag `/architecture-review ledger` (23 erledigte Tasks seit dem letzten Bestandsreview)
  und `/architecture-review banking-import` (10).

- **2026-12-22 mittags (Modellierung):** ledger-p2pgd (angefangene „Neue Buchung“ und Filter gehen still verloren) mit
  Roman verfeinert und promotet: vor dem Öffnen eines Details fragt BB nach. ledger-xk67j (Vermögen gesamt und Verlauf):
  Entscheidung Roman, zweiter Report unter „Reports“; Skizze mit fünf Ansichten unter `design/skizzen/ledger-xk67j/`,
  von Roman freigegeben (Depot zum letzten Kurs, über 24 Monate Jahresende), Task promotet, Nachtrag zu ADR 0115 (Tabs).
  Beide gebaut, siehe den Eintrag darüber.

- **2026-12-22 vormittags (Konten außerhalb des Budgets):** ledger-hhgab (keine Kategorien außerhalb des Budgets) mit
  Roman verfeinert und integriert (a3b02e2e, Verifier Iteration 1 FAIL: Text in „Nach Kategorie“ hell statt grau,
  README-Satz; Iteration 2 PASS): an der Stelle der Kategorie steht grau „außerhalb des Budgets“, kein Weg bietet dort eine
  Kategorie an, der Server lehnt sie ab. Review-Lauf (alle vier Agents): f5efd008 (Kategorie zum Payee nach Kontowechsel),
  b948ed4a, 5c80b8c8 („Kategorie setzen“ gesperrt mit Grund, ruhigeres Textfeld), e6ddb503, 69908a76. ledger-k4d2r („Alle im
  Budget“ nur aus Konten im Budget) integriert (b6870c89, Verifier PASS): ausdrücklicher Umfang in Seiten-, Payee- und
  Monatsanfrage, „Ohne Kategorie“ zählt keine Buchung außerhalb mehr. Review-Lauf (alle vier): c8440223 (Zahl an „Lena“),
  076a373d (leerer Zustand am Depot), 7d64ad3d (Tests). Endstand: VERIFY: PASS (dotnet 6799, node 542), Sweeps 63/63.
  Regel „Wann was läuft“ in `CLAUDE.md` (8f553f66, Entscheidung Roman): je Task zwei volle Gates und höchstens ein
  Sweep-Lauf. Kann-Sammlung ledger-k4n2s: acht Zeilen. Prüfliste: Gruppe 80 mit sechs Punkten (zwei Sichtprüfungen, drei
  Entscheidungen, eine Frage). Deployt am 2026-12-22 11:23 (siehe oben), nicht nach GitHub gepusht.
  **Nächster Schritt:** Roman prüft Gruppe 80 der Prüfliste. Danach ledger-p2pgd (angefangene „Neue Buchung“ und Filter
  gehen still verloren) verfeinern oder eine Skizze zu ledger-xk67j (Vermögen gesamt und Verlauf). Vorschlag
  `/architecture-review ledger` (22 erledigte Tasks seit dem letzten Bestandsreview) und `/architecture-review
  banking-import` (10).

- **2026-12-21 abends (Depot, Schritt 5):** ledger-qj7tk (Depot-Ansicht) mit Roman verfeinert: Server-Seite als
  ledger-be7st abgetrennt; Entscheidungen „Zur Buchung ›“ nur bei genau einem Kauf-Kandidaten (2 %), Satz ohne Basis
  „noch nicht bewertet“; Wertpapierkonten zeigen nie „weicht ab“. ledger-tfcyr (Übertrag Tagesgeld ING → Geldmarkt-ETF)
  als Anleitung für Roman umgeschrieben, bleibt im Backlog bis zum Deploy. ledger-be7st integriert (5e00fbda, Verifier
  PASS Iteration 1): `getDepotAccountView` und `classifySecurity`. Review-Lauf (review-backend, review-tests): cbdac4d7
  (nur jüngster Bestand, Buchungen ab der Basis, Befund einmal gerechnet), 005157fe (Tests). ledger-qj7tk integriert
  (e35ce8b0, Verifier Iteration 1 FAIL nur README, Iteration 2 PASS ohne Codeänderung): Tab „Positionen“, Dialog „Neues
  Papier im Depot“, Hinweis mit Sprung zum Kauf-Kandidaten, Seitenleiste „Budget“/„Vermögen“, Gesamtsicht heißt „Alle im
  Budget“. `skizze:vergleich` Exit 1 nur mit den genannten Abweichungen. Review-Lauf (review-frontend, review-design,
  review-tests): 4942eab2, 22d025bd, d38ae4c9 (drei Bugs mit Regressionstest), b7974d25 (Tastatur nach §7.8), c64fcafc
  (DS statt Nachbau, Inventar), 84909c3c (Tests, Layout-Sweep mit Depot-Sheet, Fokusring). Gate VERIFY: PASS (dotnet 6742,
  node 541), Sweeps 63/63. Neu im Backlog: ledger-k4d2r („Alle im Budget“: Liste und Summen nur aus Budget-Konten,
  Entscheidung Roman). Kann-Sammlung ledger-k4n2s: eine Zeile. Prüfliste: Gruppe 79 mit sieben Punkten (zwei
  Sichtprüfungen, zwei Entscheidungen, drei Fragen). Deployt am 2026-12-21 19:19 (siehe oben), nicht nach GitHub gepusht.
  Danach am Abend: ledger-tfcyr (Übertrag Tagesgeld ING → Geldmarkt-ETF) erledigt, Roman hat in BB 19.986,11 € vom
  Extra-Konto auf den Geldmarkt-ETF übertragen; Bewertungen von ETF und Direkt-Depot beim Abruf geschrieben,
  Bankvergleich aller drei Konten 0,00 € (71bd485d). Neu im Backlog: ledger-hhgab (bug: auf Konten außerhalb des Budgets
  bietet die Oberfläche Kategorien an und zeigt „ohne Kategorie“ gelb; Entscheidung Roman: keine Kategorien dort, der
  Server lehnt sie ab).
  **Nächster Schritt:**
  ledger-hhgab verfeinern (Wortlaut an der Stelle der Kategorie, was statt des Pickers steht) und bauen, zusammen mit
  ledger-k4d2r („Alle im Budget“ nur aus Konten im Budget, Entscheidung Roman). Vorschlag `/architecture-review ledger`
  (20 erledigte Tasks seit dem letzten Bestandsreview) und `/architecture-review banking-import` (10).

- **2026-12-21 nachmittags (Depot, Schritt 4):** ledger-nwd34 (Bewertungsbuchung einmal im Monat) mit Roman verfeinert
  (Nachtrag 2026-12-21 zu ADR 0117 nach Blick in eine Lesekopie der Produktion: Basis ist die letzte Bewertung mit vollem
  Ausgleich, ein Monat gilt erst mit geschriebener Buchung als bewertet, Papiere mit Marke „neu“ zählen nicht, die erste
  Bewertung des Direkt-Depots ersetzt die Anfangsbuchung, Ändern wie Import; ledger-tfcyr hängt jetzt an ledger-qj7tk),
  promotet und integriert (9b890f0e, Verifier Iteration 1 FAIL: Betrag einer Bewertung über den Übertragspartner
  änderbar und Bewertung als Übertragsseite verknüpfbar; Iteration 2 PASS). „Depotbestand beobachten“ schreibt je Konto
  des Depots die fällige Bewertung (`ValuationRecorded`, Actor `DepotFetch`). Nach dem Deploy bucht BB noch nichts, weil
  alle Papiere „neu“ sind. Review-Lauf (review-backend, review-tests, review-frontend, review-design): 26911cf6 (Währung
  von Positionen und Konto), 8c11c109 (Fehler der Bewertung loggen, Bestand bleibt abgelegt), db6dd25f, 77875702 (Picker
  ohne Übertrag an einer Bewertung, „Bewertung angelegt:“), 77dfb3b8 (sieben Tests), fae17351 (README). Gate
  VERIFY: PASS (dotnet 6674, node 539), Sweeps 63/63. Kann-Sammlung ledger-k4n2s: drei Zeilen. Prüfliste: Gruppe 78 mit
  drei Punkten (Sichtprüfung, zwei Fragen). Nicht deployt, nicht nach GitHub gepusht.
  **Nächster Schritt:** deployen auf Romans Auftrag (harmlos, bucht noch nichts); dann ledger-qj7tk (Depot-Ansicht mit
  „Papier einordnen“), danach Papiere einordnen und ledger-tfcyr (Übertrag Tagesgeld ING → Geldmarkt-ETF). Vorschlag
  `/architecture-review ledger` (18 erledigte Tasks seit dem letzten Bestandsreview) und `/architecture-review
  banking-import` (10).

- **2026-12-21 vormittags (Depot, Schritt 3):** banking-import-rrvwj (Depotabruf im Abruflauf) promotet und integriert
  (251df02c, Verifier PASS in Iteration 1): der ING-Abruf fragt nach den Importkonten je gewähltem Depot `/v1/holdings`
  (nur nach belegter Anmeldung; ohne Importkonto ist das Depot der erste Aufruf, Ablehnung setzt die Sperre), „Depotbestand
  beobachten“ legt unbekannte Papiere ins Auffangkonto, speichert den Tagesbestand je Depot und Berliner Tag
  (`depot_snapshots`, `depot_positions`) und setzt je Depot-Konto die Summe der Positionswerte als Bankstand; die
  Depot-Konten erscheinen im Bankvergleich. `ingIsSetUpWith` gilt auch mit Depot ohne Importkonto. Keine Bewertungsbuchung
  (ledger-nwd34). Vor dem Integrieren ein Satz im ledger-Delta zur Fremdwährung korrigiert. Review-Lauf (review-backend,
  review-tests): 3abc975f (Laden der Depots einzeln abgefangen, die Konten laufen weiter), db628fad (eine Transaktion,
  Upsert-SQL des Bankstands einmal), 5c51bc38 (Sommerzeit-Lücke wirft nicht mehr), 15fc7e44 (sechs Tests, Kommentar).
  Gate VERIFY: PASS (dotnet 6635, node 465). Kann-Sammlung banking-import-asr13: zwei Zeilen, ledger-k4n2s: drei Zeilen.
  Prüfliste: kein Punkt (keine neue Ansicht; Depot-Konten im Bankvergleich erst nach einem echten Abruf mit gewähltem
  Depot). Deployt am 2026-12-21 12:43 (siehe oben), nicht nach GitHub gepusht.
  **Nächster Schritt:** Roman wählt in der Karte ING ein Depot und löst „Abrufen“ aus; dann ledger-nwd34 (Bewertung), dann ledger-qj7tk (Depot-Ansicht) und ledger-tfcyr. Vorschlag
  `/architecture-review ledger` (17 erledigte Tasks seit dem letzten Bestandsreview) und `/architecture-review
  banking-import` (10).

- **2026-12-20 nachts (Depot, Schritt 2):** banking-import-h6qw5 (Depot in der Karte ING wählen) integriert (371f0729,
  Verifier Iteration 1 FAIL nur wegen der Aufrufrichtung in einem Satz der ledger-README, Iteration 2 PASS ohne
  Codeänderung): der Verbindungstest liefert die Depots getrennt und nur mit den letzten vier Ziffern, „Konten speichern“
  richtet ein neues Depot über „Depot einrichten“ ein oder übernimmt ein vorhandenes und merkt sich die Wahl unter
  `ing_depots`; Block „Depots“ im Wählen und im Lesen nach der Skizze (`skizze:vergleich` Exit 0). Den Bestand fragt noch
  niemand ab (banking-import-rrvwj). Review-Lauf (review-backend, review-frontend, review-design, review-tests): ffbe88a2
  (Art der Kontenliste als DU, eine Transaktion für Importkonten und Depots, Depotnummer mit höchstens vier Ziffern nicht
  wählbar), 87c5797c (Namensfeld beim Speichern schreibgeschützt, Rückmeldung nennt die Depots), 98998c54 (Kontrast im
  Popover der Kontowahl), 5303a287 (Tests). Gate VERIFY: PASS (dotnet 6606, node 539), Sweeps 63/63. Kann-Sammlung
  banking-import-asr13: drei Zeilen, design-system-k8s2m: drei Zeilen (darunter Popover-Zeilen am Handy 42,5 px).
  Prüfliste: vier Punkte (Touch bei 412 px, Vorbelegung eines gewählten Depots, hellerer Platzhalter, zwei Texte). Nicht
  deployt, nicht gepusht; vor dem Deploy weiter `scripts/backup-db.sh backup`.
  **Nächster Schritt:** banking-import-rrvwj (Depotabruf im Abruflauf) promoten und bauen, dann ledger-nwd34
  (Bewertung), ledger-qj7tk und ledger-tfcyr. Vorschlag `/architecture-review ledger` steht weiter.

- **2026-12-20 spätabends (Depot, Schritt 1):** ledger-zjh7n (Depot einrichten und Papiere einordnen) vorher neu
  verfeinert: Roman hat Umhängen und jeden Übertrag über die Budget-Grenze gestrichen (ADR 0117 Nachtrag 2026-12-20:
  Kauf ins Direkt-Depot ist eine Ausgabe mit Kategorie „Depot“, Verkauf eine Einnahme, Geld zum Geldmarkt-ETF ein
  normaler Übertrag; die Sperre aus b965466d bleibt dauerhaft). budgeting-r7m2x gelöscht, Skizze von ledger-qj7tk
  (Depot-Ansicht) angepasst (Direkt-Depot mit Bewertungslücke statt Abweichung, Positionsdetail ohne Knöpfe, Ansicht
  `neues-papier`). ledger-zjh7n integriert (ff77fc0c, Verifier Iteration 1 FAIL nur wegen der budgeting-README,
  Iteration 2 PASS ohne Codeänderung): Depot als Zustand mit Auffangkonto außerhalb des Budgets, Zuordnung ISIN zu
  Konto mit Marke „neu“, „Papier einordnen“ (Vermögen oder Neues Konto, ohne Buchung), nur Server, ohne Aufrufer bis
  banking-import-h6qw5, banking-import-rrvwj und ledger-qj7tk. Review-Lauf (review-backend, review-tests): 2e57cd25
  (Schreibwege halten „kein Umhängen“ in der DB fest), c3c8accf (`SecurityStatus`, ISIN-Prüfung in
  `Server.Securities`), cef8b0e0 (Tests je Regel). Gate VERIFY: PASS (dotnet 6570, node 465). Kann-Sammlung
  ledger-k4n2s: drei Zeilen; Notiz in banking-import-h6qw5 (Depotnummer nur maskiert an den Client). Prüfliste: kein
  Punkt (keine sichtbare Änderung). Nicht deployt, nicht gepusht; vor dem Deploy weiter `scripts/backup-db.sh backup`
  (zwei neue Tabellen `ledger_depots`, `ledger_depot_securities`).
  **Nächster Schritt:** banking-import-h6qw5 (Depot in den ING-Einstellungen wählen) und banking-import-rrvwj
  (Depotabruf) verfeinern, dann ledger-nwd34 (Bewertung, Regel außerhalb des Budgets aus dem Nachtrag aufnehmen),
  ledger-qj7tk und ledger-tfcyr. Vorschlag `/architecture-review ledger` steht weiter.

- **2026-12-20 abends (Übertragsziel, Schritte 3 und 4 von 4, ADR 0118 fertig):** ledger-fb961 (BB-eigenes Konto als
  Übertragsziel) integriert (cdfae5d1, Verifier Iteration 1 FAIL nur wegen eines veralteten Satzes in der
  ynab-sync-README, Iteration 2 PASS ohne Codeänderung). Einzelübertrag, Rückgängig und Zuletzt-Chip tragen die
  Kassenbuch-Konto-Id, ein offenes BB-eigenes Konto im Budget ist Übertragsziel, die Sperre für BB-eigene Konten beim
  Erfassen ist weg, das Kassenbuch lädt seine Ziele einmal über `getTransferTargets`. Review-Lauf (alle vier Agents):
  b965466d (kein Übertrag über die Budget-Grenze, auch nicht vom Konto der Buchung aus, Entscheidung Roman),
  fb0c03c2, 23cd3b89, 44fd0393, db5216d2. Danach ledger-zhcmq (Kontenwahl mit BB-eigenen Konten) nachverfeinert
  (kein Abschnitt „Übertrag auf Konto“ auf Konten außerhalb), promotet und integriert (65e76d6c, Verifier PASS in
  Iteration 1, Sweeps 63/63). Die Sicht „Übertragsziele“ nimmt offene BB-eigene Konten im Budget hinter den
  gespiegelten auf, die Konto-Auswahl von „Neue Buchung“ zeigt alle offenen BB-eigenen, auch außerhalb (für die
  Anfangsbuchung des Direkt-Depots). Der Worker fand dabei, dass ledger-fb961 den Mock `getBudgetAccounts` aus
  `mockApp` entfernt hatte und die Sweeps außerhalb des Kassenbuchs rot waren; behoben, und seit 63b04ab0 merkt das
  Gate fehlende Mocks über `[flow:navigation]`. Review-Lauf (alle vier Agents): e96c044b (Detail, Split und
  Barabhebung ohne Übertrag auf Konten außerhalb), f5dbc121, e003993a, 63b04ab0, 38018675. Gate VERIFY: PASS
  (dotnet 6543, node 539), Sweeps 63/63. Kann-Sammlung ledger-k4n2s: zwei Zeilen aus pjqs6 aufgelöst, fünf neue.
  Prüfliste: drei Punkte in „BB-eigene Konten als Übertragsziel und in der Kontenwahl“ (Sichtprüfung mit Bildern aus
  den Testdaten, stilles Leeren des Übertragsziels, Kennzeichnung des Depots und Kategorien auf dem Depot). Sichtbar
  wird in Romans BB erst etwas, wenn ein BB-eigenes Konto existiert. Nicht deployt, nicht gepusht. Vor dem Deploy weiter
  `scripts/backup-db.sh backup` (km6rx, h9s8f, Umschlüsselung der Split-Zeilen), danach App auf Handy und PC neu laden
  (`src/Shared` hat geänderte Typen in `setEntryTransfer` und `LedgerEntryView`).
  **Nächster Schritt:** erledigt am späten Abend (Eintrag darüber). ledger-zjh7n (Depot einrichten) war in `todo/`. Beim Verfeinern
  entschieden (ADR 0117 Nachtrag 2026-12-20): kein Umhängen, kein Übertrag über die Budget-Grenze, Kauf ins Direkt-Depot
  ist eine Ausgabe mit Kategorie „Depot“, Verkauf eine Einnahme; budgeting-r7m2x gelöscht, Skizze von ledger-qj7tk
  (Depot-Ansicht) angepasst. Danach banking-import-h6qw5 und banking-import-rrvwj (Depot wählen, Depotabruf),
  ledger-nwd34 (Bewertung), ledger-qj7tk und ledger-tfcyr (Glattziehen). Vorschlag `/architecture-review ledger` steht
  weiter.

- **2026-12-20 nachmittags (Übertragsziel, Schritt 2 von 4):** ledger-pjqs6 (Split-Übertragszeile auf Kassenbuch-Konto-Id)
  integriert (c0eea438). Die Split-Zeile trägt das Kassenbuch-Konto (Diskriminator `ledgerTransfer`, alte Form `transfer`
  über die Abbildung lesbar), beim Start schlüsselt `migrateSplitTransferTargetsOn` Zustand und Split-Index einmal um
  (Marke `split-transfer-ledger-account-id`), der Split-Editor liest die neue Sicht „Übertragsziele“
  (`getTransferTargets`); sichtbar ändert sich nichts. Verifier: Iteration 1 FAIL (zwei veraltete README-Sätze in
  ynab-sync und ledger), Iteration 2 FAIL nur wegen zweier älterer falscher Sätze im neuen design-system-Delta, die der
  Conductor am Code geprüft und selbst korrigiert hat (keine dritte Worker-Iteration); Code unverändert seit dem
  VERIFY: PASS der Iteration 1. Review-Lauf (alle vier Agents, Fixes über einen Fix-Agenten): b7657ecf (toter Helfer,
  Kommentare), 79340550 (Endpoint-Test der Sicht, sechs ältere Ereignisversionen mit alter Split-Form, Betrag-Weg,
  `splitPickerMsg`); zwei Zeilen in der Kann-Sammlung ledger-k4n2s. Gate VERIFY: PASS (dotnet 6519, node 538).
  Prüfliste: ein Punkt in „Split-Übertragsziel auf Kassenbuch-Id“ (Barabhebung und Kontenliste mit echten Daten).
  Nicht deployt, nicht gepusht. Vor dem Deploy weiter `scripts/backup-db.sh backup` (km6rx, h9s8f und jetzt die
  Umschlüsselung der Split-Zeilen), danach App auf Handy und PC neu laden (`src/Shared` hat einen neuen Endpunkt und
  den Typ `LedgerAccountId`).
  **Nächster Schritt:** erledigt am Abend (Eintrag darüber).

- **2026-12-20 mittags (YNAB-Rückbau 5, Kette fertig):** ynab-sync-h9s8f (YNAB-Code löschen, Kontext stilllegen)
  integriert (4fc7cfee). Verifier: Iteration 1 FAIL (sieben README-Sätze im Präsens), Iteration 2 FAIL nur wegen einer
  veralteten Zeilenliste im OUTCOME, die der Conductor aus dem Endstand neu erzeugt hat (keine dritte Worker-Iteration).
  YnabClient, YnabTarget, YNAB-Tests und `test-ynab.fsx` gelöscht, `without_ynab_since` wird beim Start einmal gelöscht,
  Netzwächter auf Comdirect und ING mit Verbot der YNAB-Hosts, ynab-sync stillgelegt, CLAUDE.md mit dem freigegebenen
  Diff, Kann-Sammlung ynab-sync-k9r4v aufgelöst. Review-Lauf (alle vier Agents, Fixes über einen Fix-Agenten):
  e39823f1 (import-rules wählt Kategorien wie der Server, `--clear` in einer Transaktion), 064eec2e (toter Code in
  Shared), 1c454c3e (Kommentare), 059c518c (Mehrfachauswahl mit „Keine Treffer“, Styleguide mit echten Fehlersätzen),
  77b7fc40 (Test für `withoutInternalCategories` zurück). Gate VERIFY: PASS (dotnet 6485, node 538, Sweeps 63 im
  Worktree). Prüfliste: drei Punkte in „YNAB-Rückbau 5“, darunter die Frage, ob `deploy-rules.sh --clear` eine Rückfrage
  bekommt. Nicht deployt, nicht gepusht. Vor dem Deploy `scripts/backup-db.sh backup` (km6rx und h9s8f löschen Zeilen
  aus `settings`), danach App auf Handy und PC neu laden.
  **Nächster Schritt:** ledger-pjqs6 (Split-Zeile auf Kassenbuch-Id), ledger-fb961 (BB-eigenes Konto als Übertragsziel),
  ledger-zhcmq (Kontenwahl mit BB-eigenen Konten), je vorher an ihre Rückbau-Notizen anpassen; dann ledger-zjh7n (Depot
  einrichten) und ledger-qj7tk (Depot-Ansicht, Skizze freigegeben). Vorschlag `/architecture-review ledger` (mehr als 10
  erledigte ledger-Tasks seit dem letzten Bestandsreview).

- **2026-12-20 vormittags (YNAB-Rückbau 4):** budgeting-tehy1 (Budget ohne YNAB) integriert (ea01ac1d); der erste Worker
  wurde beim Nutzungslimit gestoppt, ein zweiter hat den Stand geprüft und fertiggestellt. Verifier PASS in Iteration 2
  (1 FAIL nur wegen Präsens-Sätzen in der budgeting-README). Zweig mit YNAB, Rahmen und Monat aus YNAB, Targets nach
  YNAB, TakeoverWorker und ReferenceWorker, Filter „ausgeblendet“ und vier Endpoints entfernt. Review-Lauf (alle vier
  Agents, Fixes über einen Fix-Agenten): b0c5ada0 (drei verschärfte Geld-Tests; mit Übernahmen vor dem Anker wie in der
  Produktion zeigt der November nach Befehlen vor dem Anker −24 bei Zu verteilen, vom Conductor hergeleitet und
  übernommen) und beda25fd (toter Code, Texte). Gate VERIFY: PASS (dotnet 6686, node 538, Sweeps 63). Prüfliste: zwei
  Punkte in „YNAB-Rückbau 4“. Offen für Roman: in budgeting-h9c3w die Beobachtung, dass eine Zuweisung vor dem Anker
  sich nicht in den nächsten Monat vor dem Anker vorträgt (älter als die Task), Ticket ja oder nein. CLAUDE.md-Diff für
  ynab-sync-h9s8f freigegeben. Nicht deployt, nicht gepusht.
  **Nächster Schritt:** ynab-sync-h9s8f (YNAB-Code löschen), danach Session-Ende.

- **2026-12-20 früh (YNAB-Rückbau 3b):** ledger-cmd1j (Kassenbuch ohne YNAB) integriert (ce59c733), Verifier PASS in
  Iteration 2 (1 FAIL nur wegen falscher Aufrufer in der ledger-README). Push, Rückschreibung, „Erneut senden“, „wartet
  auf YNAB“ und Weichen mit YNAB-Ziel entfernt, acht Endpoints und neun `LedgerEntryView`-Felder weg, Bob-Port verengt,
  Replay-Test für Push- und Rückschreibe-Ereignisse. Review-Lauf (alle vier Agents, Fixes über einen Fix-Agenten):
  dc4f2c16 (Bug: „Buchung löschen“ bei wartender Buchung, Regressionstest) und 9fc9f2cb (Texte, Kommentare,
  Styleguide). Gate VERIFY: PASS (dotnet 7099, node 540 im Worktree, Sweeps 63). Prüfliste: drei Punkte in „YNAB-Rückbau
  2 bis 3b“, darunter die Frage gelb, rot oder gar keine Leiste bei gescheitertem Befehl. Nicht deployt, nicht gepusht;
  Deploy-Hinweis wie unten.
  **Nächster Schritt:** budgeting-tehy1 (Budget ohne YNAB), danach ynab-sync-h9s8f (YNAB-Code löschen, CLAUDE.md-Diff
  nach Romans Freigabe).

- **2026-12-20 nachts (YNAB-Rückbau 3a):** ledger-cmd1j (Kassenbuch ohne YNAB) an ihrer eigenen Grenze geteilt; zuerst
  ledger-wy10y (Kassenbuch ohne Spiegel, Bob ohne Push), integriert (52df402b), Verifier PASS in Iteration 2 (1 FAIL nur
  wegen Präsens-Sätzen zu gelöschtem Spiegel-Code). Spiegel-Lauf, Beobachtung, Kontenabgleich, Lauf-Status und
  `YnabObservations.fs` entfernt, Endpoints `mirrorYnabBudget` und `getLastMirrorRun` weg, Bob antwortet unverändert
  (`pushed_to_ynab: false`), Grenzen ADR 0068 unverändert. Replay-Test für alle Spiegel-Ereignisse, Regressionstest für
  die Kontenreihenfolge. Review-Lauf (review-backend, review-tests): 11 behoben (1941f6a9, 68cd4dfe), 5 als Notiz an
  ledger-cmd1j. Gate VERIFY: PASS (dotnet 7396, node 540). Für Roman nichts sichtbar. Nicht deployt, nicht gepusht;
  Deploy-Hinweis wie unten (App neu laden).
  **Nächster Schritt:** ledger-cmd1j (Push, Rückschreibung, Weichen, Lesesicht), danach budgeting-tehy1 und
  ynab-sync-h9s8f.

- **2026-12-20 nachts (YNAB-Rückbau 2 von 5):** banking-import-h71zn (Import ohne YNAB-Code) integriert (13d51dd3),
  Verifier PASS in Iteration 3 (1 und 2 FAIL nur wegen Sätzen im ynab-sync-README, Code, Gate und Sweeps von Anfang an
  grün). Neu: Modul `ImportPreparation` (ImportId, Memo mit Reference, Payee, Zukunftsfilter, Werte unverändert), der
  Abruf bucht nur ins Kassenbuch, `ImportingToYnab` und `NotInYnab` sind aus `src/Shared` entfernt, die YNAB-
  Duplikatprüfung ist gelöscht. Review-Lauf (review-backend, review-tests, review-frontend): 9 behoben (cbeff960,
  1928447c), darunter ein verlorener Intakt-Test der Duplikatprüfung (Geld, mit Gegenprobe) und die Meldung ohne
  Kassenbuch-Konto ohne „Jetzt spiegeln“; 3 in banking-import-asr13. Gate VERIFY: PASS (dotnet 7643, node 540). Für
  Roman nichts sichtbar, keine Prüflisten-Punkte. Nicht deployt, nicht gepusht. **Deploy-Hinweis:** km6rx und h71zn
  entfernen Felder und Endpoints aus `src/Shared`; nach dem Deploy die App auf Handy und PC einmal neu laden, sonst
  scheitern Aufrufe des alten Bundles.
  **Nächster Schritt:** ledger-cmd1j (Kassenbuch ohne YNAB) nach `todo/` und bauen, danach budgeting-tehy1 und
  ynab-sync-h9s8f.

- **2026-12-19 spät (YNAB-Rückbau 1 von 5, ADR 0119):** Skizze ledger-qj7tk (Depot-Ansicht) von Roman freigegeben
  (7015f898). ADR 0119 angenommen, fünf Rückbau-Tasks als Kette angelegt, Zählung der Produktion ohne Altlasten.
  ynab-sync-km6rx (Einstellungen und Client ohne YNAB) integriert (b7e2e830), Verifier PASS erst in Iteration 3 (1 und 2
  FAIL nur wegen veralteter README-Sätze, Code und Gate von Anfang an grün). Neu: `BookingSettingsApi`, Karte „Konten“
  immer oben, kein Schalter „ohne YNAB“ im Client, der erste Serverstart löscht `ynab_token` und
  `ynab_default_budget_id` hinter einer Marke. Review-Lauf (review-backend, review-frontend, review-design,
  review-tests): 22 behoben (17b67573, 7d34353b, 55f6957d, fdde94fc), 5 in Kann-Sammlungen, 3 verworfen. Gate VERIFY: PASS
  (dotnet 7717, node 540; weniger als vorher, weil die Tests nur für YNAB-Wege mit der Task gefallen sind). learn-Lauf
  (von Roman freigegeben): die vier offenen Rückbau-Tasks tragen ein Kriterium „Abschluss-Suche über alle READMEs“
  (2093a324), der Wächter dafür ist infrastructure-p8pt8 im Backlog. Prüfliste: Gruppe „YNAB-Rückbau 1 von 5“, zwei
  Punkte. Nicht deployt, nicht gepusht. Vor dem Deploy `scripts/backup-db.sh backup` (löscht Zeilen aus `settings`);
  Hinweis aus dem Review: das YNAB-Token in YNAB selbst zu widerrufen, entscheidet Roman.
  **Nächster Schritt:** banking-import-h71zn (Import-Teile aus YnabClient in ein BB-Modul) nach `todo/` und bauen,
  danach ledger-cmd1j, budgeting-tehy1, ynab-sync-h9s8f, je mit Review-Lauf.

- **2026-12-19 nachmittags (partielle Zugriffe):** Aus einer inquire-Bestandsaufnahme (`Option.get`, `.Value` auf
  Optionen, `List.find`, `List.head` mit Guard an anderer Stelle) drei Tasks, eine Welle, alle PASS in Iteration 1, auf
  `main`, nicht deployt, nicht gepusht, für Roman nichts sichtbar. infrastructure-hmg3f (Server: Split-Push ohne
  `Option.get`, bei fehlender Buchung `CategoryNotSent` nach Romans Entscheidung; ING-Kontenwahl in einem Durchgang;
  `RecordedDecision` trägt die ApplicationId), infrastructure-wjwqv (Client: fünf Stellen per Pattern Matching),
  infrastructure-gc8t7 (Rule `.claude/rules/partielle-zugriffe.md`, review-backend und review-frontend verweisen darauf;
  Gegenprobe traf alle acht Stellen und keine sichere). Review-Lauf (review-backend, review-frontend, review-tests): 5
  behoben (950a56c3, 7c4e2fca, 672d9abc, ba7f832e), 1 verworfen. Gate VERIFY: PASS (dotnet 7825, node 542). Neu in der
  Kann-Sammlung infrastructure: `SyncSessionManager.fs` wirft ohne Sitzung.
  **Nächster Schritt:** unverändert wie im Eintrag „vormittags“ (Skizze ledger-qj7tk, Prüfliste „Depot-Grundlagen“).

- **2026-12-19 vormittags (Depots, Welle 2 und 3):** Vier Tasks auf `main`, nicht deployt, nicht gepusht, für Roman
  nichts sichtbar (keine UI). Welle 2: banking-import-g8j9q (MT535-Leser und `judgeHoldings`, PASS Iteration 1, ohne
  Aufrufer bis banking-import-rrvwj), budgeting-wbvzn (Übertrag über die Budget-Grenze, PASS erst in Iteration 3: zuerst
  fehlte das Delta der ledger-README, dann zählte der Report „Einnahmen und Ausgaben“ einen Zugang von außerhalb über
  `getPayeeSharesByMonth` doch als Einnahme, im Code behoben), ledger-k4v9p (Kontrollsumme nur über Konten im Budget,
  PASS Iteration 1; budgeting-README „Kontrollsumme“ und ADR 0107 Nachtrag 2026-12-19 nachgezogen). Alles davon ruht, bis
  es ein Konto außerhalb gibt (ledger-zjh7n). Review-Lauf: 9 behoben (1355e9b0, 3c3ba973), darunter ein Kandidaten-SQL,
  das in der Produktion schon jetzt jeden Übertrag lud. Welle 3: ledger-bvrw9 (Übertragsziel ist intern die
  Kassenbuch-Konto-Id, Schritt 1 aus ADR 0118, PASS Iteration 1): neun Ereignistypen in neuen Versionen, Upcaster für
  alte, einmalige Umschlüsselung von `transfer_account_id` beim Start hinter der Marke
  `transfer-target-ledger-account-id`. Review-Lauf: 12 behoben (2d46066a, ec638a5a), vor allem Tests für alte
  Ereignisversionen auf allen Ladewegen und den Rollback der Umschlüsselung. Gate zuletzt VERIFY: PASS (dotnet 7823,
  node 465). Neu im Backlog: budgeting-r7m2x (Split-Zeile über die Budget-Grenze, braucht Romans Entscheidung zur
  Kategorie). Prüfliste: Gruppe „Depot-Grundlagen“ mit sieben Entscheidungen der Worker.
  **Vor dem nächsten Deploy:** ledger-bvrw9 schreibt beim ersten Start einmal in die echte Datenbank (Platzhalter-Konten,
  Spalte `transfer_account_id`). Vorher `scripts/backup-db.sh backup` (Romans Auftrag).
  **Nächster Schritt:** Roman beurteilt die sieben offenen Punkte der Skizze ledger-qj7tk (Depot-Ansicht) und die
  Prüflisten-Gruppe „Depot-Grundlagen“. Danach ledger-pjqs6 (Split-Zeile auf Kassenbuch-Id, Schritt 2) nach `todo/`.
  Skizzen für banking-import-h6qw5 (Depot in den ING-Einstellungen) und ledger-xk67j (Vermögen und Verlauf) beginnen.
  Vorschlag: `/architecture-review ledger`, seit dem letzten Bestandsreview sind zehn ledger-Tasks erledigt.

- **2026-12-19 früh (Depots: Spike, ADR 0117, erste Welle):** Depot-Sonde gegen die ING (HKWPD ohne TAN, Rohdaten nur
  unter `<DATA_DIR>/fints-probe/`), zwei Research-Berichte (Review PASS), mit Roman `ledger-d3p7v` verfeinert: ADR 0117
  (Depots als Wertpapierkonten, Geldmarkt-ETF im Budget, Direkt-Depot außerhalb, Bewertung einmal im Monat, Käufe als
  Übertrag, Consors erst nach Sonde, `wealth` entfällt) und 13 Bau-Tasks. Befund: die Abweichung des Extra-Kontos ist
  genau der Einstand des Geldmarkt-ETF (Glattziehen in `ledger-tfcyr`). Work-Lauf, eine Welle: banking-import-vypb5
  (Sidecar `/v1/holdings`, PASS Iteration 1) und ledger-r1w23 (Budget-Achse am Konto, PASS Iteration 2 nach README-Fund)
  auf `main`; ledger-fb961 (BB-eigenes Konto als Übertragsziel) zurück ins Backlog, Romans Entscheidung steht in der
  Task (Kassenbuch-Id in Schritten); ledger-d3p7v vom Conductor erledigt (ADR-Nachträge, Vision, Context-Map, README,
  Fahrplan). Neu im Backlog: ledger-k4v9p (Kontrollsumme ohne Konten außerhalb). Review-Lauf (review-backend,
  review-tests): 9 Funde behoben (d9b4159, a17d7eb, 5e3da5d), 3 verworfen, VERIFY: PASS (dotnet 7748, node 542). Nicht
  deployt, nicht gepusht. Für Roman sichtbar ändert sich nichts (keine UI).
  **Nächster Schritt:** ledger-fb961 in drei Schritte teilen (Modeling mit Architect), banking-import-g8j9q,
  budgeting-wbvzn und ledger-k4v9p nach `todo/` und bauen; parallel die erste Skizze (ledger-qj7tk Depot-Ansicht).

- **2026-12-18 abends (Work-Lauf zu den drei Tasks aus der Prüfliste):** Eine Welle, alle drei auf `main`, je PASS in
  Iteration 1: design-system-r7e1m (Hover für ganz klickbare Zeilen, `Tokens.RowHover`, Budget-Gruppenköpfe auf
  `surface-hover-strong`), design-system-f7pe3 (Buddy-Marke ohne Akzentrand), factsheets-f5rb3 (Karte „Personen“ mit
  höchstens drei Schriftgrößen, `ErrorDisplay.attentionNoteSlotXs`). Review-Lauf mit review-frontend und review-design:
  3 behoben (Kontrastwächter und §2 für den Pfeil auf `surface-hover-strong`, Button Blocked nennt
  `attentionNoteSlotXs`, Report-Kopfzelle), 4 verworfen, 1 Zeile Kann-Sammlung design-system, Gate VERIFY: PASS
  (dotnet 7738, node 542). Prüfliste: Gruppe „Zeilen-Hover, Marke, Karte Personen, gebaut 18.12. (deployt 18.12.)“ mit drei
  Sichtprüfungen und zwei Fragen (Hover im Kategorie-Picker auf `surface-elevated`, zählen Fehler und Knopftexte zu
  §7.14). Deployt am 18.12. um 17:21 (Stand f50a6894) samt Label „Steckbriefe“.
  **Nächster Schritt:** Roman sieht die neue Gruppe der Prüfliste durch.

- **2026-12-18 nachmittags (Prüfliste durchgesehen):** Stand 51d78f9e ist deployt (von Roman). Alle 8 Punkte der Gruppe
  „Bestandsreview-Fixes“ ok ohne Anmerkung, die offenen Fragen bleiben wie gebaut. Aus älteren Gruppen drei Tasks in den
  Backlog: design-system-r7e1m (Hover für alle ganz klickbaren Zeilen), design-system-f7pe3 (Buddy-Marke mit mehr Luft,
  eventuell ohne Akzentrand), factsheets-f5rb3 (Karte „Personen“ mit drei Schriftgrößen, Option B). Navigation zeigt
  „Steckbriefe“ statt „Steckbrief“ (Romans Feedback), auf `main`, nicht deployt.
  Die drei Tasks sind verfeinert und in `todo/` (Roman: Akzentrand weg, Nachtrag 2026-12-18 in ADR 0087; nur der Kopf
  der Karte Personen wächst).
  **Nächster Schritt:** Work-Lauf über die drei Tasks; Deploy des Labels und der Tasks auf Romans Auftrag.

- **2026-12-18 nachts (Work-Lauf zu den Tasks aus dem Bestandsreview, Roman nicht am Rechner):** Drei Wellen, alle sechs
  Tasks auf `main`: budgeting-tzvbs (Zugewiesen nach „Minus ausgleichen“ und „decken“), budgeting-wjcqg (Regeln ohne
  YNAB-Übernahme, leerer Monat zählt bei „Zurücklegen“ 0, nur ohne YNAB-Ziel), factsheets-rrdhb (Zurück nach Umweg),
  budgeting-rfa0h (Regel-Kategorien neu lesen), factsheets-grmc9 („Eingaben verwerfen?“, Id aus dem Client),
  factsheets-n5b2z (Datum, Target, Fehler ins Bild). Fünf im ersten Durchgang PASS, n5b2z in Iteration 2 (nur Styleguide-
  Einträge fehlten). Nach jeder Welle `/review-agents` mit allen vier Agents: 60 Funde behoben, Kann-Zeilen in
  budgeting-h9c3w und factsheets-y7vwa. Endstand `VERIFY: PASS` (dotnet 7738, node 542), Sweeps grün in den Worktrees.
  Nicht deployt, nicht gepusht. Vertrag `FactsheetSave` und `CategoryWithoutFactsheet` geändert: nach dem Deploy die
  offene App einmal neu laden, bevor ein Steckbrief gespeichert wird. Prüfliste: Gruppe „Bestandsreview-Fixes, gebaut
  17./18.12.“ mit 8 Punkten, darunter zwei Fragen (zweimal „Abbrechen“, Platz der Meldung nach Löschen ohne Antwort).
  **Nächster Schritt:** Roman sieht die Prüfliste durch, danach Deploy über `scripts/deploy.sh` (auf Auftrag).

- **2026-12-17 abends (Bestandsreview budgeting und factsheets):** `/architecture-review` über beide Kontexte, Stand
  2b7051ce, vier Agents. 54 Befunde (hoch 8, mittel 27, niedrig 19), kein Sicherheitsbefund, die hohen am Code nachgelesen.
  Berichte: `reviews/2026-12-17-budgeting.md` und `reviews/2026-12-17-factsheets.md`. Roman hat sechs Gruppen zur Task
  gewählt: budgeting-tzvbs (Zugewiesen rechnet nach „Minus ausgleichen“ und
  „decken“ mit dem alten Wert), budgeting-wjcqg (Regeln, die noch von der Übernahme aus YNAB ausgehen, etwa beim
  Deaktivieren), budgeting-rfa0h (Regel-Formular zeigt alte Kategorien), factsheets-grmc9 (Eingaben im
  Steckbrief-Formular gehen verloren), factsheets-n5b2z (Formular und Termin zeigen Falsches), factsheets-rrdhb (Sprünge
  führen falsch zurück). Fünf Gruppen stehen als Zeilen in den Kann-Sammlungen. `factsheets` steht jetzt in der BC-Liste
  des Commands.
  Danach alle sechs verfeinert, fünf in `todo/`. Roman hat entschieden: Ein leerer Monat nach dem Anker zählt bei
  „Zurücklegen“ als Zugewiesen 0 (ADR 0084 Nachtrag 2026-12-17), und das Steckbrief-Formular fragt auf jedem Weg
  „Eingaben verwerfen?“, auch bei „Abbrechen“. factsheets-n5b2z hängt an factsheets-grmc9 und wartet im Backlog, bis
  diese erledigt ist. factsheets-grmc9 und budgeting-tzvbs nicht in derselben Welle bauen (beide ändern `inputActive`).
  **Nächster Schritt:** `/agentheim:work` über die fünf, danach factsheets-n5b2z nach `todo/` und bauen.
  Die Prüfliste vom 17.12. bleibt offen. Kein `/architecture-review budgeting` mehr fällig.

- **2026-12-17 nachmittags (Buddy als Marke und Icon):** Eine Welle mit design-system-x1abn (c02b5166: `npm run
  brand:icons` erzeugt alle Icons, `favicon.svg` und das Zeichen der Seitenleiste aus Romans Gemini-Mastern, nur
  Zuschnitt und Skalierung; `Navigation.brandMark` ersetzt das „B“; Vektorentwürfe und alte SVGs entfernt). Verifier
  FAIL in Iteration 1 nur auf ADR 0059 (Marken-Regeln ohne Vermerk „prose-only“), Iteration 2 nur Vermerk im OUTCOME,
  PASS. Vorher den INDEX von design-system nachgezogen (der Promote-Commit 75f13021 hatte die Zeile unter Backlog
  gelassen). Review (review-frontend, review-design, review-tests): 6 Funde behoben in 47f09f8d und ef0a2edc (Doku von
  `BrandMark`, Pixelgrößen an einer Stelle, drei Tests für PNG-Kodierer, `favicon.svg` und JPEG-Kopf), 1 verworfen,
  1 Zeile in die Kann-Sammlung design-system. Gate auf `main`: VERIFY: PASS (dotnet 7654, node 539), Sweeps 63/63 im
  Verifier. Drei Punkte in der Prüfliste (Marke und App-Symbol am Gerät, Saum am Schein der Flamme, 24 px behalten?).
  Nicht deployt.
  Deployt um 15:02 (25af4c6c).
  **Nächster Schritt:** Prüfliste ansehen (auch die Punkte vom Mittag), Buddy am Handy als App-Symbol prüfen.
  `/architecture-review budgeting` bleibt fällig.

- **2026-12-17 mittags (Hand-Cursor und Hover):** Romans Rückmeldung zu den Sprung-Zeilen ohne Hover als
  design-system-mwbje erfasst, dann eine Welle mit dieser einen Task. design-system-mwbje (c192d833, globale Regel für
  den Hand-Cursor im Layer `base`, weil Tailwind 4 ihn nicht mehr setzt; Hover an `JumpRow` wie in „Braucht dich“;
  Invariante 17 im Layout-Sweep mit Gegenbeweis; PASS Iteration 1). Review (review-frontend, review-design,
  review-tests): 5 Funde behoben in 9eb01043 und 72738b66 (Invariante 17 prüft auch Gesperrtes ohne Hand-Cursor, das
  fand „Person entfernen“; Rückfrage: „gesperrt mit Grund“ behält die Hand, markiert mit `data-blocked-reason`;
  `touch-manipulation` an `JumpRow`), 1 verworfen, 1 Zeile in die Kann-Sammlung design-system. Gate auf `main`:
  VERIFY: PASS (dotnet 7654, node 530), Sweeps 63/63. Zwei Punkte in der Prüfliste (Hover im Panel deutlich genug,
  Einzug; Zeilen ohne Hover). Nicht deployt.

- **2026-12-17 morgens (Unterlagen-Link am Steckbrief):** Roman befüllt die Steckbriefe mit Claude über
  `FactsheetApi` (erster Steckbrief: Wohngebäudeversicherung, direkt in der Produktion, Link zu Paperless in der Notiz).
  Daraus factsheets-kc3gf erfasst und mit Roman verfeinert (Name „Unterlagen-Link“, freie Adresse, keine Skizze), dann
  eine Welle mit dieser einen Task. factsheets-kc3gf (56e772ac, drittes Link-Feld `DocumentsUrl` wie Portal- und
  Kündigungslink: Prüfung, Migration der Spalte, Formularfeld, Zeile am PC, dritter Knopf am Handy; PASS Iteration 1).
  Review (review-backend, review-frontend, review-design, review-tests): 5 Funde behoben in 6c864b94 und 4fcc65b0
  (Bearbeiten-Test für alle drei Links, Links an einer Stelle, leerer Knopf in Grundschrift, `touch-manipulation`),
  2 verworfen. Gate auf `main`: VERIFY: PASS (dotnet 7654, node 530), Sweeps 62/62. Ein Punkt in der Prüfliste.
  Am 17.12. deployt, Link umgezogen.
  **Nächster Schritt:** Prüfliste ansehen, weiter Steckbriefe befüllen (beim `saveFactsheet` immer `DocumentsUrl`
  mitschicken, sonst wird es geleert). `/architecture-review budgeting` bleibt fällig.

- **2026-12-16 abends (Steckbriefe mit Budget und Kassenbuch verzahnt):** factsheets-zpdet beim Verfeinern mit Roman
  geklärt (Rückweg „Knopf und Geste“ als Stapel, „mehrere Steckbriefe“ rollt zum Sammeltopf statt eines neuen Filters),
  dann eine Welle mit dieser einen Task. factsheets-zpdet (923cd4cf, Zeile im Kategorie-Detail des Budgets für einen,
  mehrere oder keinen Steckbrief, Sprung-Zeilen im Detail eines Steckbriefs ins Budget und ins Kassenbuch über alle
  Monate, „‹ Budget“/„‹ Steckbriefe“ mit Geste und Browser-Zurück; FAIL in Iteration 1 (README-Sätze: Konten der
  Seitenleiste leerten den Stapel nicht, deaktivierte Kategorie ohne Zeile nicht genannt), PASS in Iteration 2).
  Review (review-frontend, review-design, review-tests): 17 Funde behoben in 6c64bc64, 0d490a58, 1c29f484, faddd8c7,
  darunter ein Fehler (nach zwei Sprüngen durchs Budget ging der Ausgangspunkt verloren) und der Fuß des Panels unter
  dem Bildrand nach einem Sprung; neuer DS-Baustein `JumpRow`. 3 verworfen, 2 Kann-Zeilen (Formular wird beim Sprung
  überschrieben; Fuß des Panels auf Budget und Kassenbuch schon ohne Sprung unter dem Bildrand, design-system). Gate auf
  `main`: VERIFY: PASS (dotnet 7653, node 527), Sweeps 62/62. Vier Punkte in der Prüfliste (Zeile im Budget, Sprünge
  und Rückweg, Entscheidungen, Filter-Chip im Kassenbuch). Nicht deployt, nicht gepusht.
  **Nächster Schritt:** Prüfliste der Steckbrief-Punkte ansehen. `/architecture-review budgeting` bleibt fällig (mehr
  als zehn erledigte Tasks seit dem Bestandsreview vom 5.12.). Deploy nur auf Auftrag.

- **2026-12-16 nachmittags (Skizzen als HTML mit BBs CSS im Repo):** Auf Romans Vorschlag entstehen Skizzen künftig als
  HTML mit BBs eigenen Klassen, damit der Worker sie nur noch nach Feliz überträgt. Zwei Wellen mit je einer Task.
  infrastructure-wva2t (851ba5d3, `design/skizzen/<task-id>/`, `npm run skizze:css`, `npm run skizze:artifact`,
  `guard:classes` und `guard:tokens` auch für Skizzen, `data-ds`-Wächter, `@source not` für `design/`; Romans
  Entscheidungen: Skizze bleibt als Beleg, Vergleich nur während der Task; neue Tokens nur im Block `data-neu-token`;
  PASS Iteration 1). Review (review-tests, a429be49): 7 Funde behoben, darunter der fehlende CLI-Test für Skizzen in
  `guard:classes`. infrastructure-xwkss (7d8cd2ca, `npm run skizze:vergleich -- <task-id>` vergleicht je
  `data-testid` und Breite Klassen und berechnete Stile, `vergleich.mjs` je Skizze, zusätzlich `wurzel` und `seite`;
  PASS Iteration 1). Review (review-tests, 53db1d19): 9 Funde behoben, darunter ein Fehler (deckende Farben mit Blau 0
  galten als durchsichtig). Gate auf `main`: VERIFY: PASS (dotnet 7623, node 522), Sweeps 62/62. Keine sichtbare
  Änderung an BB, deshalb kein Punkt in der Prüfliste. Danach auf Romans Entscheidung infrastructure-k7t3q
  (27bc7829, Skizzen dürfen die Arbitrary-Schriftgrößen tragen, die als Literal in `Tokens.fs` stehen, aus der Datei
  gelesen; PASS Iteration 1). Review (review-tests): 2 Funde behoben, 1 Kann-Zeile. Gate auf `main`: VERIFY: PASS
  (dotnet 7623, node 525). Nicht deployt, nicht gepusht.
  **Nächster Schritt:** `/architecture-review budgeting` ist fällig (mehr als zehn erledigte Tasks seit dem
  Bestandsreview vom 5.12.). Danach factsheets-zpdet (Verzahnung mit dem Budget) verfeinern, mit der ersten Skizze im
  Repo. Deploy nur auf Auftrag.

- **2026-12-15 abends bis 2026-12-16 mittags (Budget-Kopf, „Braucht dich“ einheitlich, Seite Steckbriefe):** Eine
  Welle mit drei Tasks. design-system-n7q3d (64871564, „Braucht dich“ in Budget und Kassenbuch gleich; PASS Iteration
  1). budgeting-hv4t8 (35a23beb, Überziehung als Knopf neben Zu verteilen mit Erklärung, „decken“ mit Rückgängig,
  „Verteilen“ getönt, Kopf-Werkzeuge mit Text ab 1280 px, „Braucht dich“ mit Buchungen ohne Kategorie; FAIL in
  Iteration 1 bis 3 (doppelte Erklärung 768 bis 1023 px, fehlende Tests, Überlauf bei 768 px, Esc im Sheet, 2 px Höhe),
  nach Eskalation auf Romans „Nachbessern“ PASS in Iteration 4). factsheets-rxszj (fcea717a, Seite Steckbriefe als
  fünfter Ort; FAIL in Iteration 1 bis 3 nur wegen Abweichungen von der Skizze, nach Eskalation zwei Zusatzrunden auf
  Romans Auftrag, Felder am PC 14 px von Roman freigegeben, PASS in Iteration 5 nach Merge-Konflikt mit hv4t8).
  Review-Lauf mit allen vier Agents (7b1465ce): 38 Funde behoben in vier Fix-Worktrees, darunter ein Geldfehler
  („decken“ deckte nach Schließen und Öffnen ein zweites Mal, f8764a48), Befehle hingen am Zähler ohne Kategorie
  (94202c52), späte Ladeantwort auf der Seite Steckbriefe (4b2cabce); vier Rückfragen von Roman entschieden (Fokus bleibt
  beim Klick neben die Erklärung, „ohne Kategorie“ Wort gelb und Betrag rot, Gelb der Steckbriefe mit Wort und §2
  erweitert, Kategorie über den CategoryPicker); 5 verworfen, 3 Kann-Zeilen. Gate auf `main`: VERIFY: PASS (dotnet
  7623, node 475, BB_VERIFY_FULL=1), Sweeps 59/59. 6 Punkte in der Prüfliste (Gruppe „Budget-Kopf, Braucht dich,
  Steckbriefe, gebaut 15./16.12.“). Nicht deployt, nicht gepusht.
  `learn` zu den Skizzen-FAILs von Roman übernommen: `.claude/rules/skizze-abgleich.md` geschärft (061020a6), Messwerkzeug
  infrastructure-wqkpe verworfen, ersetzt durch infrastructure-wva2t (siehe den Eintrag darüber).

- **2026-12-15 nachmittags (Steckbriefe: Keiner nötig, Karte, Personen):** Skizze factsheets-mww7f von Roman
  freigegeben (34e6c74f), factsheets-rxszj und factsheets-zpdet verfeinert, Karte und Personen als eigene Tasks
  abgespalten. Eine Welle mit drei Tasks: factsheets-aa7y2 (6d9f645c, „Keiner nötig“ im Server, Tabelle
  `factsheet_not_needed`, Lesemodell mit Liste `NoFactsheetNeeded`; PASS Iteration 1), design-system-hcexn
  (83b5d17c, `Card.factsheet`, `Card.factsheetGroup`, `Lift.card` mit Anheben und Schrumpfen beim Drücken, nur auf
  /styleguide; FAIL Iteration 1 Klick-Zustand der Skizze, Höhe im Inventar, README-Satz; PASS Iteration 2) und
  factsheets-pqk6h (f995920c, Karte „Personen“ in den Einstellungen, erster Aufrufer von `FactsheetApi` in der
  Produktion; vor dem Verifier `main` in den Branch gemerged; FAIL Iteration 1 Knopf und Label gegen das CSS der Skizze,
  FAIL Iteration 2 verschobener Eintrag im Styleguide-Inventar, PASS Iteration 3). Review-Lauf mit allen vier Agents
  (1a29623f): 31 Funde behoben in b18b7bd9, c6277589 (Server und Tests), 9fcf5709 (Karte, Styleguide §2 und §5),
  2d20d93b (Karte Personen: verlorene Eingabe während des Speicherns, zwei kritische Funde von review-frontend; Versionen
  der Leseantworten, Sperren je Schreibweg, Fokus, Live-Region), 4 verworfen, eine Kann-Zeile factsheets, Notiz in
  factsheets-rxszj. Gate auf `main`: VERIFY: PASS (dotnet 7548, node 469, BB_VERIFY_FULL=1), Sweeps 58/58 in den
  Fix-Worktrees. 6 Punkte in der Prüfliste (Gruppe „Steckbriefe, gebaut 15.12. nachmittags“), darunter die Fragen
  Schriftgrößen der Karte Personen (§7.14) und Löschen ohne „Rückgängig“. Nicht deployt, nicht gepusht.
  **Nächster Schritt:** `learn`-Vorschlag zu den Skizzen-FAILs (Worker vergleicht gegen das CSS der Skizze, nicht nur
  gegen den Screenshot) vorlegen, auf Romans Wunsch. Danach, wenn Roman will, factsheets-rxszj (Seite Steckbriefe,
  hängt an aa7y2 und hcexn, beide erledigt) nach todo und bauen, dann factsheets-zpdet (Verzahnung).

- **2026-12-15 mittags (Steckbriefe begonnen):** Auf Romans Auftrag zwei Stränge nebeneinander. factsheets-bzan0
  (Steckbriefe im Server) promotet und gebaut (7e79ad50): Tabellen `factsheets` und `factsheet_persons`, Vertrag
  `FactsheetApi`, Terminregel `Shared.Factsheets.deadlineOf`, Lesemodell mit Eingangskorb, ohne Aufrufer in der
  Produktion bis factsheets-rxszj. FAIL Iteration 1 nur im README_DELTA (zwei Sätze ohne „ohne Aufrufer“), PASS
  Iteration 2 ohne Codeänderung. Review-Lauf mit review-backend und review-tests: 14 Funde behoben (e489a587 Löschen
  und Speichern atomar, f3d853d7 `AnchorState` statt Bool, b7a06c99, f8fec4f9 fehlende Tests mit Mutantenliste), 2
  verworfen, Kann-Sammlung factsheets angelegt (factsheets-y7vwa), Notiz in factsheets-rxszj (70a3add9). Gate auf
  `main`: VERIFY: PASS (dotnet 7479, node 469). 1 Punkt in der Prüfliste (Gruppe „Steckbriefe, Server (15.12.)“, sechs
  vom Worker entschiedene Punkte). Parallel die Skizze factsheets-mww7f gebaut:
  https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW (PC-Übersicht klickbar, Handy mit Detail und Bearbeiten,
  Navigation heute neben fünf Orten, Budget-Inspektor mit Sprung, Personen). Nicht deployt, nicht gepusht.
  **Nächster Schritt:** Roman beantwortet die drei Fragen der Skizze (Eingangskorb mit „Keiner nötig“, Name des
  fünften Orts, Zähler) und gibt sie frei. Bei „Keiner nötig“ kommt ein Nachtrag zum Server dazu. Danach
  factsheets-rxszj und factsheets-zpdet aus der Skizze verfeinern (Dateien unter
  `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/`, nach einem Neustart aus dem Artifact lesen).

- **2026-12-15 vormittags (Zu verteilen bei Überziehung):** budgeting-v7r2k (71d6913b, Bug vom 15.12.: Zu verteilen
  stand im Dezember auf 0, obwohl 78,70 € frei waren). Jetzt mit Deckel K = C(L) − O(H): die offene Überziehung des
  laufenden Monats geht erst im Folgemonat ab, der Folgemonat zeigt den Abzug sofort, unter „Zu verteilen“ bis zu zwei
  Zeilen zur Überziehung (Summen vom Server). PASS Iteration 1. Review-Lauf mit allen vier Agents: 15 behoben, darunter
  ein Geldfehler (der Deckel ohne O(H) gab auch nach H Geld frei; Roman entschied „nur bis H“, ab6ac6e8, ADR 0107
  Nachtrag Punkt 1 ergänzt), Qualität 450b8181, Kann-Zeile budgeting. Zwei Punkte in der Prüfliste (Gruppe „Zu
  verteilen bei Überziehung“): Hinweiszeilen ansehen, Höhe des festen Kopfs am PC. Gate auf `main` grün
  (dotnet 7431, node 469, Sweeps 58/58). Am 15.12. 10:45 deployt (b20974c3), nicht gepusht.
  **Nächster Schritt:** die zwei Prüfliste-Punkte mit echter Überziehung. Messung `Budget-Ladezeit:` läuft weiter, vor
  jedem Deploy den Auszug sichern (Ablage `~/my_apps/budgetbuddy-messung/`).

- **2026-12-14 nachts bis 15.12. früh (Reihe „Auge führen“ komplett):** Auf Romans Auftrag selbständig promotet und
  in drei Wellen gebaut, alle sechs Tasks der Skizze integriert. Welle 1: budgeting-c9z7h (7ea9a263, Budget-Liste mit
  Verfügbar als Pille, „überzogen“ in Rot, Fehlt ohne überzogene, Gruppenkopf mit Summen zum Einklappen; PASS Iteration
  1) und ledger-gssdy (e7ab3734, Eingänge grün in allen Buchungslisten über `Money.entryTone`, Chips ohne 0, Kategorie
  vor Memo am Handy, Stand groß im Feld „Konto“; FAIL Iteration 1 Gewicht der Ausgabe, PASS Iteration 2, danach
  Merge-Konflikt im Token-Wächter, erneut PASS). Welle 2: ledger-rd7gb (d8bc9aa6, Kassenbuch-Panel ohne Auswahl mit
  Übersicht, neue Lesesicht `getLedgerMonthFlow`; PASS Iteration 1) und budgeting-xq9zb (e1a05bd5, Budget-Kopf mit
  Block Zu verteilen und „Verteilen“, Monatserster als eine Zeile; FAIL Iteration 1 und 2 wegen gelöschter
  Styleguide-Beispiele und eines veralteten Verweises, PASS Iteration 3, Merge-Konflikt im Styleguide, erneut PASS).
  Welle 3: budgeting-me13q (0c9a2ccc, Budget-Panel ohne Auswahl mit Monatsübersicht und „Braucht dich“, Rückweg,
  zweiter Klick wählt ab; PASS Iteration 1) und ledger-dxxj7 (fff4e218, Rückweg „‹ Übersicht“, kurze Tastenleiste
  ohne Kästchen mit „Alle Kürzel“; FAIL Iteration 1 nur README-Satz, PASS Iteration 2). Nach jeder Welle Review-Lauf
  mit Fixes: Welle 1 250c9abe, fd99f7ef, 915dd854 (u. a. „zu prüfen“ bei 320 px); Welle 2 3d4a10cf, adaf8a3f (u. a.
  Kacheln beim Kontowechsel); Welle 3 4fe9ebff, 92708bb9 (u. a. Ursache des wackeligen Gate-Tests gefunden: Bobs
  Test-Barbuchung an einem Zufallstag in der geteilten DB, jetzt eigenes Jahrzehnt; „Braucht dich“ als ein DS-Muster).
  Nachträge zu ADR 0049 (zweimal) und 0075. Kann-Zeilen ledger und design-system. 14 Punkte in der Prüfliste (Gruppe
  „Gebaut 14.12. nachts“), darunter drei Fragen: „Gelöschte zeigen“ mit gewählter Buchung, „Braucht dich“ in Budget
  und Kassenbuch gleich machen (Kopf, Farbe von erledigt), zweiter Klick bei offenem Memo-Entwurf; dazu Tastenleiste ohne
  Kästchen als Hausstil in einer Sichtprüfung. Gate auf `main` grün. Am 15.12. deployt (7dca49cb), nicht gepusht.
  **Nächster Schritt:** Prüfliste am echten Bestand durchgehen (die drei Fragen entscheiden). Die Messung aus
  budgeting-j0n8b läuft seit diesem Deploy; vor jedem weiteren Deploy in den Messtagen den Auszug sichern
  (`ssh docker-host "docker logs budgetbuddy-app 2>&1 | grep 'Budget-Ladezeit:'"`). Nach ein paar Tagen
  budgeting-c0kty (Ladezeit auswerten). Vorschlag:
  `/architecture-review budgeting` (18 erledigte Tasks seit dem letzten Bestandsreview) und `modeling` CONSOLIDATE für
  die README ledger (über 900 Zeilen).

- **2026-12-14 spät (Ladezeit messen, Bausteine in gedämpftem Grün):** Zwei Tasks gebaut und integriert.
  budgeting-j0n8b (4eb3b0bd, Verifier FAIL in Iteration 1 wegen eines Rennens auf umgeleitetem stderr,
  PASS in Iteration 2): `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` schreiben je Anfrage eine Zeile
  `Budget-Ladezeit:` ins Server-Log (Zeit je Schritt der Kette ab dem Anker, Anzahlen, nie Beträge oder Namen). Die
  Kette lädt bis zwölf Monate nach dem laufenden, `kette_monate` steht heute also bei etwa 14 (nicht 2 wie in der
  Beispielzeile). design-system-y63wj (94f328f1, PASS in Iteration 1): Token `success-soft` mit zwei Pillen-Flächen,
  `Money.availablePill`, `Button.SuccessFill`, `Detail.backRow`, `Stats.panelFigure`, Nachtrag zu ADR 0087, noch auf
  keiner Seite. Review-Lauf mit allen vier Agents: 12 Funde behoben (eca28e1c, be1c177a), 5 verworfen, 3 Kann-Zeilen
  design-system (5bf2a019). Gate auf `main`: VERIFY: PASS (dotnet 7321, node 469). 1 Punkt in der Prüfliste (Gruppe
  „Gebaut 14.12. spät“). Nicht deployt, nicht gepusht.
  **Nächster Schritt:** deployen (auf Romans Auftrag), damit die Messung läuft; vor jedem weiteren Deploy in den
  Messtagen den Auszug sichern (`ssh docker-host "docker logs budgetbuddy-app 2>&1 | grep 'Budget-Ladezeit:'"`).
  Danach die Seiten-Tasks aus der Skizze „Auge führen“ (budgeting-c9z7h, budgeting-xq9zb, ledger-gssdy, ledger-rd7gb,
  ledger-dxxj7, budgeting-me13q) promoten, sie bauen auf design-system-y63wj auf. Nach ein paar Tagen Messung
  budgeting-c0kty (Auswertung, Readmodel ja oder nein).

- **2026-12-14 abends (Kategorien verwalten als Knopf, Backup-Skript):** Romans Antwort in der Prüfliste
  (e12-oberflaeche-ohne-ynab) als budgeting-px4n7 erfasst, verfeinert und gebaut (62e789f9, Verifier PASS in Iteration
  1): ohne YNAB steht im Budget-Kopf statt des Menüs ⋮ der Knopf „Kategorien verwalten“, am Handy nur das neue Symbol
  `Icons.tag`, am PC mit „Kategorien“ (neue DS-Variante `Button.ghostIconLabelFromMd`). Review-Lauf mit review-frontend,
  review-design und review-tests: 3 Funde behoben (f37db951, 5c80f231), 4 verworfen, 2 Kann-Zeilen budgeting
  (0ffc1a18). Gate auf `main`: VERIFY: PASS (dotnet 7311, node 465), Sweeps 57/57 im Verifier. Außerdem
  `scripts/backup-db.sh` repariert (4f0827a8): nach dem Neustart der App startet es Tailscale mit neu und prüft den
  Abruf über das Tailnet; zwei Sicherungen der Produktion liegen auf docker-host (vor und nach „Ohne YNAB weiter“).
  1 Punkt in der Prüfliste (Gruppe „Gebaut 14.12. abends“). Nicht deployt, nicht gepusht.
  **Nächster Schritt:** deployen (auf Romans Auftrag), dann wie unten: ein paar Tage im Alltag beobachten.

- **2026-12-14 nachmittags (BB läuft ohne YNAB):** Roman hat in den Einstellungen „Ohne YNAB weiter“ gedrückt
  (`without_ynab_since` gesetzt, ohne Rückweg nach ADR 0112). Damit haben ledger-xbgv2 (Abruf ersetzt die offene
  Gegenbuchung), ledger-g4d0b (Übertrag setzen verbindet eine vorhandene Buchung), ledger-s5ytq (verbundenes Paar),
  banking-import-m7b3z (Import ohne YNAB-Ziel) und budgeting-mz7gg (Budget ohne YNAB) erstmals Aufrufer in der
  Produktion. Deployt ist alles bis `main` (4662e134, 14.12. 10:28), also auch categorization-enp54.
  **Nächster Schritt:** ein paar Tage im Alltag beobachten (keine Hinweise „noch nicht in YNAB“, keine Doppelten beim
  Abruf von Comdirect und ING, Überträge als Paar, Kategorien mit Geld oder Soll in der Karte „Konten“). Eine Sicherung
  der Produktions-DB als Stand nach dem Umschalten (`scripts/backup-db.sh backup`, nur auf Romans Auftrag). Prüfliste
  (Gruppen „Gebaut 14.12.“ und „Gebaut 13.12. abends“, die Paare jetzt am echten Bestand). Dann „Konto anlegen,
  schließen, wieder öffnen“ (Etappe 4 Punkt 2, Rest) mit Skizze über `modeling`. Am 1. Januar den ersten Monatswechsel
  ohne Übernahme von Hand prüfen (Vortrag, Zu verteilen); YNAB taugt nicht mehr als Vergleich, weil es seit dem
  14.12. keine Buchungen mehr bekommt. Vor dem 2. Februar von Hand: Export aus YNAB, Notizen an Kategorien, Konten und
  Monaten sichern (BB hat dafür noch keinen Ort, Entscheidung offen). Rückbau (Context `ynab-sync`, Spiegel, Echo,
  Referenz, Übernahme, YNAB-Felder in den Einstellungen), sobald ein paar Tage gut liefen. Vorschlag weiter: `modeling`
  CONSOLIDATE für die README ledger (über 880 Zeilen, Schwelle 600).

- **2026-12-14 (Regel aus einer Buchung prüft, ob sie greift):** Verlorene Fähigkeit aus der Zeit vor dem Design-Umbau
  als categorization-enp54 erfasst und gebaut (701c3ac1, Verifier PASS in Iteration 1): neuer lesender Endpunkt
  `testRuleOnEntry` (Payee und Memo getrennt, Urteil über `RulesEngine.classify`), im Formular aus der Buchung eine Zeile
  „Greift auf diese Buchung“ oder „Greift nicht …“, Speichern bleibt frei. Review-Lauf mit allen vier Agents: 9 Funde
  behoben (6db10d7f, 3ab1d850, d996fa56, f52f8b2b), 2 verworfen, 3 Kann-Zeilen categorization (0f9b2f45). Roman
  entschied drei Rückfragen: Zeile unter dem Feld „Muster“, Zusatz „Regel ist aus“ neutral, letztes Urteil gedämpft
  während der Prüfung. 2 Punkte in der Prüfliste (Gruppe „Gebaut 14.12.“). Gate auf `main`: VERIFY: PASS (dotnet 7310,
  node 465), Sweeps 57/57 im Fix-Worktree. Deployt am 14.12. 10:28 (4662e134).
  **Nächster Schritt:** Prüfliste (Gruppen „Gebaut 14.12.“ und „Gebaut 13.12. abends“), dann deployen und „Ohne YNAB
  weiter“ drücken. Vorschlag weiter: `modeling` CONSOLIDATE für die README ledger (über 880 Zeilen, Schwelle 600).

- **2026-12-13 spät (verbundenes Paar nach `/code-review`):** Ein `/code-review` über die letzten 7 Tage fand zwei
  Geldfehler im verbundenen Paar ohne YNAB-Ziel. Beide als ledger-s5ytq (Verwerfen löst die Verbindung, Memo folgt nur
  bei BBs eigener Gegenbuchung) gebaut und integriert (d70f8f24, Verifier FAIL in Iteration 1 nur wegen eines veralteten
  README-Eintrags, PASS in Iteration 2). Review-Lauf mit review-backend und review-tests: ein weiterer Geldfehler
  behoben (Ziel wechseln am Import eines ersetzten Paars lehnt jetzt ab), dazu Backend- und Test-Funde (752c68c6); README
  ledger und ADR 0113 nachgezogen (6ebb3b65). Ohne Aufrufer in der Produktion bis „Ohne YNAB weiter“. 1 Punkt in der
  Prüfliste (Memo je Paar, Satz beim Ziel wechseln an der Erfassung). Gate auf `main` mit allen Tests: VERIFY: PASS
  (dotnet 7288, node 465). Deployt am 13.12. spät (ba04c9a3).
  **Nächster Schritt:** Prüfliste (Gruppe „Gebaut 13.12. abends“, vier Punkte), dann den Knopf „Ohne YNAB weiter“
  drücken. Vorschlag
  weiter: `modeling` CONSOLIDATE für die README ledger (über 880 Zeilen, Schwelle 600).

- **2026-12-13 abends (Übertrag zwischen den eigenen Konten ohne YNAB):** ledger-g4d0b verfeinert und geteilt, den
  häufigeren Ablauf (ING-Seite zuerst, Comdirect danach) als ledger-xbgv2 vorgezogen (Roman). Beide integriert, je
  Verifier PASS in Iteration 1: ledger-xbgv2 (1393e3f9, der Abruf ersetzt ohne YNAB-Ziel die offene Gegenbuchung durch
  den Import der anderen Seite, Hinweis „Ersetzt die Gegenbuchung vom …“ mit Rückgängig, Lösen statt Wegnehmen bei zwei
  Bankimporten), ledger-g4d0b (51841142, Übertrag setzen verbindet eine passende vorhandene Buchung im Zielkonto, bis 4
  Tage, „✓ Mit Buchung vom … verbunden“). Beide ohne Aufrufer in der Produktion bis „Ohne YNAB weiter“. Je ein
  Review-Lauf mit allen vier Agents: xbgv2 24 Funde behoben (23b546f5, 463b7cb4, neuer DS-Baustein `Feedback.stateNote`),
  g4d0b 21 Funde behoben (fae644ca). Roman entschied drei Rückfragen: Aufheben an BBs Gegenbuchung lehnt mit R1 ab,
  Hinweistext gekürzt, Ziel wechseln an einem verbundenen Paar lehnt ab. 2 Kann-Zeilen ledger. 3 Punkte in der Prüfliste
  (Gruppe „Gebaut 13.12. abends“). Gate auf `main` mit allen Tests: VERIFY: PASS (dotnet 7272, node 465), Sweeps 57/57.
  Nicht deployt.
  **Nächster Schritt:** Prüfliste (Gruppen „Gebaut 13.12. nachts“ und „abends“, die offenen vom 12.12.). Deployt am
  13.12. abends; jetzt „Ohne YNAB weiter“ drücken, erst dann greifen xbgv2 und g4d0b. Vorschlag
  weiter: Skizze für „Konto anlegen, schließen, wieder öffnen“ (Etappe 4 Punkt 2, Rest), `modeling` CONSOLIDATE für die
  README ledger (889 Zeilen, Schwelle 600).

- **2026-12-13 nachts (Bestandsreview banking-import umgesetzt):** alle fünf Tasks integriert: banking-import-t76d4
  (Kartennummer aus dem Repo, Wächter im Gate, Comdirect-Kennung verschlüsselt, 098469e6), banking-import-zm271
  (Abruf-Ergebnis ehrlich, „Vielleicht doppelt“, deutsche Comdirect-Sätze, „Erneut abrufen“, f5c32309),
  banking-import-gc66m (Stichtag ING mit Fehlerzustand, Felder per `for`, Plakette gelb, „Bearbeiten“ rollt die Karte ins
  Bild, 0bc259af; Verifier FAIL in Iteration 1 wegen eines umgangenen Sweep-Zustands, PASS in Iteration 2),
  banking-import-w70sb (Sitzungsende nach „Trennen“ in der Historie, `SyncError` nach Fachbegriff, keine stillen Defaults,
  98d75347), banking-import-fw53m (Stand nach dem Speichern nachlesen, verlorene Antworten gelb, TAN-Fehler in drei
  Gruppen, 2b3a5b22). `/review-agents` mit allen vier Agents über den ganzen Lauf: 17 Funde in 9 Themen behoben
  (727d8cc3 bis 83c7a7b2), darunter nachgetippte ING-Eingaben lagen unsichtbar im geschlossenen Formular, Status und Code
  von Comdirect-Fehlern fehlten im Log, BBs eigene Sätze hießen „Zugangsdaten ungültig“; 11 Kann-Zeilen (banking-import
  10, ynab-sync 1), dazu eine Kann-Zeile ledger für den flaky Test `LedgerMonthSumsTests` (einmal rot, im Wiederholungslauf
  grün). 4 Punkte in der Prüfliste (zwei Sichtprüfungen, fünf Fragen mit fünf festgelegten Punkten, die Comdirect-Sätze).
  Gate auf `main` mit allen Tests (`BB_VERIFY_FULL=1`): VERIFY: PASS (dotnet 7213 grün, node 465 grün), Sweeps 57/57 grün.
  Nicht deployt.
  **Nächster Schritt:** Prüfliste (Gruppe „Gebaut 13.12. nachts“ und die offenen vom 12.12.). Danach deployen (auf Romans
  Auftrag, `scripts/deploy.sh`) und den Knopf „Ohne YNAB weiter“ drücken. Vorschlag weiter: `modeling` CONSOLIDATE für die
  README ledger (über 600 Zeilen).

- **2026-12-12 abends (YNAB verschwindet aus der Oberfläche):** ynab-sync-hvgyk ist integriert (2b6dba7b): der Client
  kennt „ohne YNAB“ aus den Einstellungen des Root (vor dem Laden und bei Ladefehler „mit YNAB“), mit Schalter steht in
  den Einstellungen die Karte „Konten“ (Comdirect-Import-Konto, Konto für Neue Buchung, „Ohne YNAB seit …“) statt „YNAB
  Verbindung“, Kassenbuch ohne „Jetzt spiegeln“ und Spiegel-Stand, Budget ohne „Targets nach YNAB schreiben“, Texte der
  Gruppe 3 ohne YNAB; die „immer“-Sätze zum Import- und Quick-Add-Konto und `NoBbMonthText` sind ohne YNAB formuliert.
  Neuer Flow `[flow:nach-ohne-ynab]`. Verifier FAIL in Iteration 1 (vier „immer“-Sätze ohne Literal-Test, „Jetzt
  spiegeln“ im leeren Kassenbuch ohne reine Funktion), PASS in Iteration 2, Sweeps grün. `/review-agents` mit allen vier
  Agents: 14 Funde in 6 Themen behoben (3389901e bis eac5eb11), darunter die Karte „Konten“ lud ihre Konten nach dem
  Umschalten nicht, beim Kaltstart konnte der Spiegel trotz „ohne YNAB“ anlaufen, der Ablehnungssatz beim offenen
  Ersatz war an fünf von sechs Stellen ohne Test; 7 Zeilen in Kann-Sammlungen (ynab-sync 3, ledger 2, budgeting 2), eine
  Notiz an banking-import-q3v8k; 2 Punkte in die Prüfliste (Sichtprüfung, 3 Fragen und 5 festgelegte Punkte). Gate
  VERIFY: PASS (dotnet 7140, node 465). Nicht deployt. Die README ledger hat 886 Zeilen (Schwelle 600).
  **Nächster Schritt:** Prüfliste (Punkte „Oberfläche ohne YNAB“ und „Gelöscht nach Ursache“). Danach deployen (auf
  Romans Auftrag, `scripts/deploy.sh`) und den Knopf „Ohne YNAB weiter“ drücken; alle Voraussetzungen aus Etappe 4 Punkt 7
  sind gebaut. Vorschlag weiter: `/architecture-review banking-import`, `modeling` CONSOLIDATE für die README ledger.

- **2026-12-12 nachmittags („Gelöscht“ nach Ursache):** ledger-k2p9w ist integriert (4a423cea): `Entry.Removal` trägt den
  Grund der Löschung statt `DeletedInYnab` (sieben Ursachen, Spalten `removed` und `removal_reason` mit Nachtrag aus dem
  Log), Marke, Papierkorb und Detailleiste sind grau und nennen das Wort der Ursache, Ablehnungen und Sperrgründe ebenso,
  „in YNAB gelöscht“ nur bis zum Umschalten (der Server übersetzt mit `without_ynab_since`). Die Detailleiste findet den
  Zeitpunkt jetzt für jede Ursache (`LedgerHistoryLine.Removes`). Kann-Zeile 99 erledigt, 62 gekürzt. Verifier FAIL in
  Iteration 1 (Server-Hälfte der Detailleiste ohne Test), PASS in Iteration 2, Sweeps grün. `/review-agents` mit allen
  vier Agents: 17 Funde behoben (1955e009, 6c2b0cdf, b79fd4a5), darunter der Nachtrag des Löschgrunds lief nach einem
  abgebrochenen ersten Start nie wieder (gelöschte Buchungen hätten im Befehlsweg gezählt), Ablehnungen nach dem
  Umschalten für acht Befehle ohne Test, die graue Leiste war am Handy unsichtbar; 6 Zeilen in die Kann-Sammlung ledger
  (72cb6bbf), 3 Fragen in die Prüfliste. Gate VERIFY: PASS (dotnet 7107, node 464). Nicht deployt.
  **Nächster Schritt:** Prüfliste (Punkte „Gelöscht nach Ursache“: Sichtprüfung und drei Fragen). Dann ynab-sync-hvgyk
  (YNAB verschwindet aus der Oberfläche) promoten, ist verfeinert und jetzt frei. Danach den Knopf „Ohne YNAB weiter“.
  Vorschlag weiter: `/architecture-review banking-import`.

- **2026-12-12 vormittags (Umschalten auf „ohne YNAB“):** ynab-sync-f21nv ist verfeinert (zwei Entscheidungen Roman:
  „in YNAB ausgeblendet“ filtert nach dem Umschalten nichts mehr, die Rückfrage läuft wie „Bank trennen?“) und integriert
  (538db750): Einstellungen, Karte „YNAB Verbindung“, Knopf „Ohne YNAB weiter“ (`Button.Danger`) mit Rückfrage ohne
  Rückweg; `SettingsApi.leaveYnab` macht einen letzten Spiegel-Lauf, deaktiviert die in YNAB ausgeblendeten Kategorien und
  Gruppen (mit Geld oder Soll bleiben sie aktiv und stehen mit Grund in der Karte), setzt `hidden_in_ynab` auf 0 und
  `without_ynab_since` in einer Transaktion. Scheitert der Abgleich, bietet die Karte „Ohne letzten Abgleich umschalten“.
  Damit haben alle Stellen aus ynab-sync-t62zr einen Aufrufer, sobald Roman drückt. Nachtrag in ADR 0112. Verifier PASS in
  Iteration 1, Sweeps grün. `/review-agents` mit allen vier Agents: 22 Funde behoben (6173b2a2, cf783375, f455d1f9,
  b347461e), darunter Deaktivieren außerhalb der Transaktion, ein Spiegel-Lauf im Hintergrund hätte „ausgeblendet“ wieder
  geschrieben, nach jedem Fehlschlag stand der Ausweg ohne Abgleich, eine fehlende Antwort stand rot; Roman entschied
  „Abgleich“ statt „Abruf“ und `Danger` wie „Bank trennen“; 2 Zeilen in die Kann-Sammlung ynab-sync. Gate VERIFY: PASS
  (dotnet 7073, node 464), Sweeps 57/57. Nicht deployt.
  **Nächster Schritt:** Prüfliste (Punkt „Umschalten auf ohne YNAB“, Karte bei 412 px und am PC, Knopf noch nicht drücken).
  Der Knopf wird erst gedrückt, wenn ynab-sync-hvgyk (YNAB verschwindet aus der Oberfläche) gebaut ist; davor
  ledger-k2p9w (im Backlog) verfeinern, dann hvgyk. Vorschlag weiter: `/architecture-review banking-import`.

- **2026-12-12 nachts (Schalter „ohne YNAB“):** ynab-sync-t62zr (Entscheidung „ohne YNAB“) ist verfeinert (Stellenliste
  am Code nachgezogen) und integriert (d3ff9250): die Einstellung `without_ynab_since` ist der dritte Wert der einen
  Entscheidung YNAB-Ziel (`YnabTarget.explain`); gesetzt rufen Spiegel, „Erneut senden“, Budget-Seite samt Befehlen,
  Kategorien, Übernahme, Referenz, Anker, Budget-Liste, Verbindungstest und „Token speichern“ kein YNAB, der Client lädt
  die Kategorien auch ohne YNAB-Budget. Kein Endpoint setzt den Schalter, ohne Aufrufer in der Produktion bis
  ynab-sync-f21nv. Nachtrag in ADR 0112. Verifier FAIL in Iteration 1 (zwei fehlende Tests: `applyTargets` und „Neue
  Buchung“ mit Schalter), PASS in Iteration 2. `/review-agents` mit allen vier Agents: 14 Funde behoben (2433c421,
  4255fcfe, 92906d59, aaf8c40e), darunter „Token speichern“ fragte YNAB auch mit Schalter, `tokenWith` ließ einen Token aus
  Leerzeichen durch, `decide` entfernt, ein tautologischer Test umgeschrieben; 3 Zeilen in die Kann-Sammlungen ynab-sync,
  categorization und ledger. Gate VERIFY: PASS (dotnet 7046, node 394, Client nur Kommentar). Nicht deployt.
  **Nächster Schritt:** Prüfliste (Punkt „Schalter ohne YNAB: sieben Punkte“, dazu weiter „Abruf und Ist neu ohne
  YNAB-Ziel“). Dann ynab-sync-f21nv (Umschalten in den Einstellungen) verfeinern, jetzt frei. Vorschlag weiter:
  `/architecture-review banking-import` (12 erledigte Tasks seit dem letzten Bestandsreview).

- **2026-12-11 spät (Abruf ohne YNAB-Ziel):** banking-import-m7b3z (Abruf bucht ohne YNAB-Ziel ohne Push) ist
  verfeinert und integriert (07048bf5): ohne YNAB-Ziel löst das Importziel von Comdirect und ING ohne Push auf, der Abruf
  schreibt nur ins Kassenbuch (`BookedInBbOnly`, nicht in `NotInYnab`), „Ist neu“ schreibt nur die Entscheidung
  (`WrittenInBbOnly`), Karte, Leiste und Toast nennen YNAB dann nicht (Entscheidung Roman: Texte in dieser Task). Mit
  Ziel unverändert, in der Produktion ohne Aufrufer bis ynab-sync-t62zr. Verifier PASS in Iteration 1, Sweeps grün.
  `/review-agents` mit allen vier Agents: 12 Funde behoben (4c94f9cf, d706a74c, 2729ab61), darunter „Ist neu“ liest das
  Ziel nur einmal (`ynabPushWith`), das Importziel meldet einen deutschen Satz statt `YnabImportFailed`, zwei veraltete
  Sätze in der ledger-README; 3 Zeilen in die Kann-Sammlungen banking-import und ledger. Gate VERIFY: PASS (dotnet 7028,
  node 463). Nicht deployt.
  **Nächster Schritt:** Prüfliste (Punkt „Abruf und Ist neu ohne YNAB-Ziel“, vier Festlegungen). Vorschlag:
  `/architecture-review banking-import` (12 erledigte Tasks seit dem letzten Bestandsreview). Danach ynab-sync-t62zr
  (Schalter) verfeinern, jetzt frei: budgeting-mz7gg und banking-import-m7b3z sind erledigt.

- **2026-12-11 abends (Abruf nur gegen das Kassenbuch, Firefox-Worker):** banking-import-rw1j5 (Abruf prüft Duplikate und
  Order-ID nur gegen das Kassenbuch) ist integriert (7b77c6ee): Comdirect und ING lesen keine YNAB-Buchungen mehr, buchen
  auch ohne YNAB, die Wartemarke trägt die Kassenbuch-Buchung und den neuen Satz, die Schattenprüfung ist ausgebaut
  (Tabelle bleibt stehen). Nachtrag in ADR 0110, ADR 0093 Punkt 8 aufgehoben. Verifier FAIL in Iteration 1
  (Rückbau-Wächter), PASS in Iteration 2. infrastructure-yr83a (Service Worker beantwortet /api/ per NetworkOnly) ist
  integriert (bc81a985), Verifier PASS in Iteration 1, Nachtrag in ADR 0010. `/review-agents` mit review-backend und
  review-tests: 9 Funde behoben (8ecb85a2, 5b9bbc1d, 977d24fc), darunter Kandidaten fest nach Datum sortiert, ein Test
  für die abgelöste YNAB-Id und ein lautes Scheitern statt stillem Push bei einem unsicheren Duplikat ohne Treffer.
  Neue Browser-Kennung `[worker]` (Entscheidung Roman). Gate VERIFY: PASS (dotnet 7014, node 463). Ein Gate-Lauf hing
  40 min in `scripts/remoting-roundtrip.test.mjs` (Worker änderte Server-Dateien während des Laufs), danach nicht mehr.
  **Nächster Schritt:** Deployt (19:55). Prüfliste: Gegenprobe Firefox mit Proxy-Neustart
  (Conductor startet den Proxy), neuer Satz an der Wartemarke, „Übertrag schlägt Payee“. Vorschlag:
  `/architecture-review banking-import` (11 erledigte Tasks seit dem letzten Bestandsreview) und
  `/architecture-review budgeting`. Danach ynab-sync-t62zr (Schalter) verfeinern.

- **2026-12-11 nachmittags (Zurücklegen oder Auffüllen bis):** Anlass war Romans Meldung „laut BB alle Targets erfüllt, laut
  YNAB 143,30 € underfunded“. Ursache: BB rechnete bei NEED mit Fälligkeit immer wie „Auffüllen bis“ und zählte den Übertrag
  (Grundsteuer: BB 0, YNAB 58,39). budgeting-m4r3z (Zurücklegen oder Auffüllen bis bei Fälligkeit) ist integriert (7f7d5777),
  Verifier FAIL in Iteration 1 (README-Eintrag Fehlbetrag), PASS in Iteration 2. Formel „Zurücklegen“ zählt die Zuweisungen der
  Periode aus BBs Faltung, Feld „Ansparen“ im Target-Formular, am Handy „Target speichern“ im festen Fuß (Entscheidungen Roman:
  Periodenbeginn wie bisher, keine Skizze, keine Lücke in goalGaps, fester Fuß, Feldname „Ansparen“). Nachtrag in ADR 0084.
  `/review-agents` mit allen vier Agents: 22 Funde behoben (94147f03 bis f100421d), darunter ein Geldfehler (Zurücklegen ohne
  Rhythmus hätte jeden Monat neu gefordert) und eine Testlücke ohne YNAB-Ziel. Gate VERIFY: PASS (dotnet 7024, node 460).
  Bis zum Deploy: Grundsteuer in YNAB auf „Refill up to“ stellen und in BB nicht ändern (BB schreibt sonst Set Aside zurück).
  **Nächster Schritt:** Deployt. Prüfliste: Feld „Ansparen“
  ansehen, Grundsteuer in BB auf „Auffüllen bis“ stellen und YNABs Underfunded vergleichen (Rest 84,91 €). Vorschlag:
  `/architecture-review budgeting` (13 erledigte Tasks seit dem Bestandsreview vom 05.12.). Danach ynab-sync-t62zr (Schalter)
  verfeinern.

- **2026-12-11 mittags (Historie ohne YNAB-Ziel):** budgeting-h4r7n (Historie ohne YNAB-Ziel) ist integriert (ea3d8259),
  Verifier PASS in Iteration 1. Ohne YNAB-Ziel zeigen Tab Historie und Allgemeine Historie eine Bewegung ohne Ergebnis
  als „geschrieben“ wie der Bericht nach dem Befehl (Entscheidung Roman), mit Ziel bleibt „noch offen“. In der
  Produktion ändert sich nichts, solange Token und Budget gesetzt sind; kein Punkt für die Prüfliste.
  `/review-agents` mit review-backend und review-tests: 3 Funde behoben (53d91413, 591945e9), darunter Historie-Tests
  ohne echte YNAB-Ports; eine Zeile in der Kann-Sammlung budgeting. Gate VERIFY: PASS (dotnet 6999, node 392).
  **Nächster Schritt:** Deployt (12:13). Prüfliste (Dezember zeigt BBs Wert, „YNAB: x“, Report-Kopf) und die
  Lesezeit von `getBudgetMonth` im Log. Dann ynab-sync-t62zr (Schalter) verfeinern; budgeting-h4r7n
  blockt ihn nicht mehr.

- **2026-12-11 mittags (Budget ohne YNAB, Report-Gruppen):** budgeting-ys1w7 (Report startet am PC wie am Handy mit
  Gruppen zu, Schalter für alle Gruppen) ist integriert (dd868883), Verifier PASS in Iteration 1. budgeting-mz7gg
  (Budget ohne YNAB, Etappe 4 Punkt 1 Stufe 2) ist integriert (be0a1261): nach dem Ankermonat zeigen Budget-Seite,
  Übersicht, Picker und Targets prüfen BBs Zahlen aus der Kette, mit YNAB-Ziel steht bei Abweichung grau „YNAB: x“;
  ohne Ziel kein YNAB-Aufruf, neuer Monat ohne Übernahme, Befehle nur in BB. Nachtrag Stufe 2 in ADR 0107. Verifier
  FAIL in Iteration 1 (Weg Monat ohne Ziel nicht per Verhalten belegt), PASS in Iteration 2. Lesezeit mit 24 Monaten
  Kette 16 bis 17 ms, aber mit dem Kassenbuch als Fake gemessen. `/review-agents` mit allen vier Agents: 3 kritische
  Testlücken (Erfolg ohne Ziel, Picker an der Kette, YNAB-Stand bis zum Anker) und 20 weitere Funde behoben
  (2fe4b804 bis 48f742b7), darunter `WriteDestination` statt `BudgetTarget`, ein richtiger Satz in `NoBbMonthText`,
  Schalter als `Button.quietToggle` nur mit wechselndem Namen. Neu im Backlog: budgeting-h4r7n (Historie ohne
  YNAB-Ziel, blockt ynab-sync-t62zr).
  Vor dem Schalter ynab-sync-t62zr: nach dem Deploy die Lesezeit von `getBudgetMonth` und Picker mit echten Daten
  einmal im Log ansehen (Vorschlag review-backend).
  **Nächster Schritt:** Deploy nur auf Romans Auftrag, danach Prüfliste (Dezember zeigt BBs Wert, „YNAB: x“,
  Report-Kopf). Dann budgeting-h4r7n verfeinern.


- **2026-12-11 vormittags (Bankstand geprüft, Comdirect 429):** Prüfpunkt „Liefert die ING beim Abruf einen Saldo?“
  vom Conductor geprüft: beide ING-Konten haben einen Bankstand vom Abruf 05:40 UTC, kein „nicht abgerufen“ im Log.
  Die Differenz +5,10 € bei Comdirect war eine doppelte Buchung vom 04.08.2026 (dieselbe Reference, eine Kopie mit
  zufälliger `import_id` aus dem früheren „Trotzdem importieren“); die Kopie hat der Conductor auf Romans Auftrag per
  YNAB-API gelöscht. Comdirect antwortete beim Abruf gelegentlich mit 429, auch schon vor dem Saldoabruf (06.12., 09.12.,
  11.12.). banking-import-xmn6m (Wiederholung nach 429) ist integriert (bd876d94): Umsatzseite und Saldo werden nach 429
  höchstens zweimal nach 1 s bzw. `Retry-After` wiederholt, sonst steht ein deutscher Satz im Ergebnis. Verifier PASS in
  Iteration 1. `/review-agents` mit review-backend und review-tests: 4 Funde behoben (1f52b57b, `Retry-After: 0`
  ergibt 1 s), Gate VERIFY: PASS (dotnet 6966, node 392). Die REST-Doku von Comdirect nennt kein Ratenlimit. Neu im
  Backlog: banking-import-tjdjg (Recherche Comdirect per FinTS, niedrige Dringlichkeit).
  **Nächster Schritt:** Deploy nur auf Romans Auftrag. Danach budgeting-mz7gg bauen (/agentheim:work).

- **2026-12-10 spät (Backlog-Grooming mit Roman):** verworfen design-system-taytp (Picker vereinheitlichen, Code weg),
  ledger-nb4tv (ETF-Konto in YNAB) und ledger-ayjzq (Sicht „Für mich“, Lena nutzt BB so). Neu im Backlog aus dem
  Bestandsreview ledger: ledger-p2pgd (G1, Eingabe und Filter gehen still verloren) und ledger-k2p9w (G2, „gelöscht“
  nach Ursache). G3 bleibt offen. Zu prüfen nach dem Abschalten: budgeting-wnkgj (Budget-Seite Teil D) neu aufnehmen,
  banking-import-q3v8k zusammen mit dem Umbenennen von „YNAB-Konto“.
  Danach Punkt 7 mit Roman geschnitten (siehe Etappe 4 Punkt 7): budgeting-mz7gg (Budget ohne YNAB),
  ynab-sync-t62zr (Schalter), ynab-sync-hvgyk (YNAB aus der Oberfläche), alle im Backlog.
  Vergleich in der Produktion vom Conductor gelesen: Dezember stimmt je Kategorie, Zu verteilen weicht um 5,95 € ab
  (eine unkategorisierte Buchung, BBs Lesart zieht das Minus schon im laufenden Monat ab; Befund in budgeting-mz7gg).
  2026-12-11: budgeting-mz7gg verfeinert und in todo (Roman: BBs Zahlen ab dem Deploy, YNAB als „YNAB: x“; Minus ohne
  Kategorie senkt Zu verteilen sofort). Prüfliste von Roman durchgesehen, alles ok.
  Schattenprüfung durchgesehen: Tabelle leer, Log seit dem Neustart des Containers am 11.12. ohne neue Umsätze; ein
  echtes Duplikat kam noch nicht vor (Prüfliste d11, Roman provoziert eines).
  **Nächster Schritt:** budgeting-mz7gg bauen (/agentheim:work). banking-import-rw1j5 erst nach d11. Deploy nur auf Romans Auftrag. rw1j5 nach Durchsicht der Schattenprüfung. Deploy nur auf Romans Auftrag.

- **2026-12-10 abends (Etappe 4 Punkt 6 komplett):** budgeting-rp097 (Buchungen zu einem Betrag) ist integriert (6aeab175):
  nach Skizze Board B und D öffnet ein Klick auf einen Monatsbetrag rechts ein Panel mit Betrag, Satz zum Ø und den
  Buchungen des Monats, am Handy ein Tipp auf die Zeile ein Sheet mit Kacheln, Balken je Monat und den ersten drei
  Buchungen; „Im Kassenbuch zeigen“ setzt über die neue Ledger-Nachricht `PresetFilters` Kategorie, Monat und bei Payees
  die Suche. Payees über „Inflow: Ready to Assign“, „Ohne Kategorie“ über die Buchungsliste mit Chip, kein neuer
  Endpoint. Beim Verfeinern festgelegt: „Ohne Kategorie“ öffnet wie eine Kategorie, Buchungen neueste zuerst (Abweichung
  von der Skizze). Ein Sweep-Lauf des Workers mit `--test-name-pattern` hing 19 min und wurde beendet (zweites Mal nach
  budgeting-jjy6p, Zeile in der Kann-Sammlung). Verifier FAIL in Iteration 1 nur im README-Delta (Breiten 768 bis 1023
  px, Fokus nach ×), PASS in Iteration 2 (nur RESULT-Block geändert). `/review-agents` mit review-frontend,
  review-design und review-tests: 22 Funde in 11 Themen behoben (a7bb2377 bis 16cda1c3), darunter fünf Bugs („Erneut
  laden“ ohne Wirkung bei Payees, Screenreader ohne Wort zum Gelb, Drill nach Breitenwechsel unsichtbar, gewählte Zelle
  außer Sicht, „Ohne Kategorie“ zählte höchstens 500). Entscheidung Roman im Review: Panel der Reports erst ab 1280 px,
  darunter das Sheet mit dem geklickten Monat (0f4b798f, Styleguide §7.6 Ausnahme Reports). Gate VERIFY: PASS mit
  `BB_VERIFY_FULL=1` (dotnet 6946, node 459), Sweeps 56 von 56. Prüfliste: t10c (ansehen, mit drei Fragen) und e10c
  (Entscheidungen). Kein `/architecture-review` fällig (budgeting 9 Tasks seit dem letzten Bestandsreview).
  **Nächster Schritt:** Deploy nur auf Romans Auftrag (`scripts/deploy.sh`, läuft die Sweeps vorher). Danach Prüfliste
  t10b, t10c, d10 am echten Bestand. Offen: G1 bis G3 des Bestandsreviews ledger, Etappe 4 Punkt 2 (Stammdaten)
  verfeinern.

- **2026-12-10 nachmittags (Etappe 4 Punkt 6, Seite):** budgeting-jjy6p (Seite Reports) ist integriert (7c6a066d):
  vierter Ort `#/reports` (ADR 0115), Report „Einnahmen und Ausgaben“ nach Skizze A, C und E mit Zeitraum, Kategorienfilter,
  Klappen je Gerät, neuer DS-Baustein `DesignSystem/Report.fs`, Lesesicht trägt `FirstBookingMonth` für „Alles“.
  Entscheidung Roman vor dem Bau: Ausreißer nur bei Ausgaben gelb (Abweichung von Board A). Verifier FAIL in Iteration 1
  (Tasten-Sweep besuchte /reports nicht, Esc-Fokus nach §7.8), FAIL in Iteration 2 (Layout-Sweep 412 px: zwei feste
  Kopfzellen überlappten beim Wischen), PASS in Iteration 3 (Handy-Kopfzeile nicht mehr fest). Ein Testlauf des Workers hing
  38 min und wurde vom Wächter beendet; der Tasten-Sweep hat jetzt Zeitgrenzen je Schritt. Gate VERIFY: PASS (dotnet 6893,
  node 458), Sweeps 51 von 51. Prüfliste: t10b (Seite ansehen), e10b (Entscheidungen des Workers), d10 (Zahlen gegen YNAB).
  `/review-agents` mit review-backend, review-frontend, review-design und review-tests: 38 Funde behoben
  (bf6f67fd Bug: „Alles“ vor der ersten Antwort lud nicht nach; 469281b5 Tabellenaufbau als reine Funktion mit Tests;
  ea9049c7 Bug: › verlor beim Sperren den Fokus, dazu Styleguide, Tastatur in den Menüs, DS-Bausteine; 92e03e9b Bug aus
  dem eigenen Fix, vom Sweep gefunden). Entscheidungen Roman im Review: Netto im laufenden Monat bleibt rot, „Keine“ zeigt
  einen leeren Zustand mit „Alle wählen“, gesperrtes › mit Rand und gedämpftem Pfeil. Gate VERIFY: PASS mit
  `BB_VERIFY_FULL=1` (dotnet 6916, node 458), Sweeps 55 von 55. Prüfliste t10b um die sichtbaren Review-Änderungen ergänzt.
  Hinweis: Liegt auf `main` nur eine uncommittete Datei unter `.agentheim/`, wählt `./verify.sh` den kleinen Umfang
  ohne Browser-Tests (Diff ohne Client-Pfade); nach Code-Commits dann `BB_VERIFY_FULL=1` setzen.
  **Nächster Schritt (überholt, siehe Eintrag darüber):** budgeting-rp097 (Buchungen zu einem Betrag) promoten und bauen. Deploy nur auf Romans Auftrag. Offen: G1 bis G3 des
  Bestandsreviews ledger.

- **2026-12-10 nachmittags (Etappe 4 Punkt 6, Lesesicht):** budgeting-t5ke3 (Lesesicht `getIncomeExpenseReport`) ist
  integriert (90103ae2), Verifier PASS in Iteration 1, ohne Aufrufer in der Produktion bis budgeting-jjy6p.
  `/review-agents` mit review-backend und review-tests, 15 Funde behoben: Bug künftige Monate zählten als volle Monate
  (a31ec9da, `ReportMonth.Kind: MonthKind` statt `IsRunning`), Tests zu Monatsgrenze, Live-Port und Uhr (decad737),
  Lesbarkeit (908d3b19). Zwei Zeilen in der Kann-Sammlung budgeting. Entscheidung Roman: der Anfangssaldo eines neuen
  Kontos („Starting Balance“) zählt als Einnahme. Gate VERIFY: PASS (dotnet 6861). Keine sichtbare Änderung, kein
  Punkt in der Prüfliste.
  **Nächster Schritt:** siehe Eintrag Seite darüber.

- **2026-12-10 mittags (Etappe 4 Punkt 6 verfeinert):** Research zu Reports in Finanz-Apps, zwei Berichte mit Review
  PASS (`knowledge/research/reports-apps-im-vergleich-2026-12-10.md`, `reports-muster-handy-nutzerstimmen-2026-12-10.md`).
  Skizze https://claude.ai/artifact/WSsLp9mZvWhuwJ8Y7GZxag (Boards A bis E), von Roman freigegeben mit: laufender Monat
  gedämpft und nicht im Ø, Ausreißer gelb ab 1,5-fachem Ø und 50 € darüber, Handy-Tabelle mit fester Spalte zum
  Wischen, Nullen als 0,00, kein CSV-Export. Geschnitten in drei Tasks: budgeting-t5ke3 (Lesesicht
  `getIncomeExpenseReport`, todo), budgeting-jjy6p (Seite Reports mit der Tabelle, backlog bis t5ke3 fertig) und
  budgeting-rp097 (Buchungen zu einem Betrag, backlog bis jjy6p fertig).
  **Nächster Schritt:** siehe Eintrag nachmittags darüber.

- **2026-12-10 (Etappe 4 Punkt 5 komplett):** ledger-j7ke3 (Bankvergleich im Kassenbuch) ist integriert (95dfd41d),
  gebaut nach der freigegebenen Skizze Board B (PC) und D (Handy): passt das Konto, eine graue Zeile „✓ Bank stimmt ·
  Zeitpunkt“, sonst ein Block „Weicht um +X € von der Bank ab“ in Gelb mit den Zeilen Bank, Bestätigt und Noch nicht
  bei der Bank; am PC steht „weicht ab“ an der Kontozeile der Seitenleiste. Verifier FAIL in Iteration 1 (kein
  Neuladen nach „Abrufen“ außerhalb des Kassenbuchs), PASS in Iteration 2. `/review-agents` mit review-frontend,
  review-tests und review-design, 17 Funde behoben (a163c8f7, 196be1cf). Entscheidungen Roman im Review: Bank und
  Bestätigt im Minus rot, Abweichung 14 px, Zeilen 12 px. Verworfen: bei einem Fehler nach Erfolg den alten Stand
  behalten (Kriterium „fehlt still“), der Sprung beim ersten Laden steht als Frage in der Prüfliste (t10). Gate
  VERIFY: PASS (dotnet 6835, node 456), Sweeps 49 von 49 grün.
  Prüfliste: t10 (Bankvergleich ansehen) und e10
  (Entscheidungen des Workers), dazu weiter e09 (Bestätigt ohne `importid`) und d09 (ING-Saldo im echten Dialog).
  Bestandsreview ledger am selben Tag (`.agentheim/knowledge/reviews/2026-12-10-ledger.md`): 37 Befunde, keiner hoch.
  G1 (angefangene „Neue Buchung“ geht am PC beim Klick auf eine Zeile still verloren, „Lena“ aus der Übersicht erbt
  „Gelöschte zeigen“), G2 („in YNAB gelöscht“ auch für in BB gelöschte und verworfene Buchungen) und G3 (stille
  Defaults im Server) erfüllen die Schwelle für eine Task; Roman entscheidet später. G4 bis G7 in der Kann-Sammlung.
  **Nächster Schritt:** siehe Eintrag Punkt 6 darüber.

- **2026-12-09 spät (Etappe 4 Punkt 5, drei Tasks gebaut, ohne Roman):** banking-import-xg30v (Comdirect-Saldo als
  Bankstand), banking-import-hgnck (ING-Saldo per HKSAL im selben FinTS-Dialog) und ledger-bvw57 (Lesesicht
  Bankvergleich `getBankComparison`) sind integriert, je Verifier PASS in Iteration 1 und `/review-agents` mit
  review-backend und review-tests, alle Funde behoben oder in den Kann-Sammlungen. Wichtigste Review-Fixes: das
  Saldo-Log trennt fehlendes Konto, unlesbaren Saldo und fehlende Verbindung (Comdirect); der Bankvergleich scheitert
  bei abweichender Währung statt still zu rechnen; bricht die Verbindung beim HKSAL, kommen die ING-Auszüge trotzdem
  zurück. Abgelegt wird der Bankstand nur nach gelungenem Buchen. Entscheidung des Workers mit Nachtrag in ADR 0114:
  eine `importid`-Verknüpfung allein zählt nicht als von der Bank bestätigt (Barbuchungen tragen `BB:`), nur
  `comdirect`, `ing` oder `Cleared`/`Reconciled`; Punkt in der Prüfliste. Ebenfalls in der Prüfliste: ob die ING HKSAL
  im echten Dialog beantwortet (Server-Log nach dem nächsten Abruf). Sichtbar ist noch nichts: die Anzeige kommt mit
  ledger-j7ke3, Skizze https://claude.ai/artifact/DqkUoMViVBeHUhsUJZkFCS (A eine Zeile im Kopf, B Block mit drei
  Zahlen, C Handy) wartet auf Romans Freigabe.
  **Nächster Schritt (überholt, siehe Eintrag darüber):** Skizze freigeben, ledger-j7ke3 bauen.

- **2026-12-09 (Etappe 4 Punkt 5, Abgleich verfeinert):** ADR 0114 mit Romans Entscheidungen: Bankstand nur beim Abruf
  (Comdirect-Girokonto, ING-Importkonten; Consors, Depot, Kreditkarte, Bar ohne Vergleich), Bankstand ist Zustand,
  verglichen wird der von der Bank bestätigte Saldo (Import-Verknüpfung oder `Cleared`/`Reconciled`, weil Importe in BB
  als `Uncleared` kommen), `Reconciled` bleibt, Anzeige im Kassenbuch je Konto. In `todo/`: banking-import-xg30v
  (Comdirect-Saldo als Bankstand). Fertig verfeinert, aber im Backlog, bis xg30v erledigt ist (das Promote-CLI verlangt
  erledigte Abhängigkeiten): banking-import-hgnck (ING-Saldo per HKSAL), ledger-bvw57 (Lesesicht Bankvergleich). Im
  Backlog: ledger-j7ke3 (Anzeige), wartet auf eine Skizze.
  **Nächster Schritt (überholt, siehe Eintrag darüber):** `/agentheim:work` für xg30v, danach hgnck und bvw57 promoten; parallel die
  Skizze zu ledger-j7ke3. Danach Punkt 6 (Report) verfeinern. Weiter empfohlen: `/architecture-review ledger`.

- **2026-12-09 (Etappe 4 Punkt 4, ledger-v7c6q verworfen):** Die 197 unverknüpften Alt-Splits gab es nur in der Dev-DB
  (Stand 08.11.). Dort lief der Vollabruf der Generation 1 (ledger-nkwqb, 13.11.) nie, und der Spiegel verknüpft nur,
  was er in einem Lauf sieht. Gezählt an einer Kopie der Produktion: 201 Splits mit 210 Übertragszeilen (9 mit zwei
  Zeilen), alle verknüpft, jede Gegenbuchung zeigt zurück, keine in YNAB gelöscht. Verweise in ADR 0112, ADR 0113 und
  der Ledger-README nachgezogen. Lehre: Zahlen vor dem Schalter an der Produktion zählen, nicht an der Dev-DB.
  **Nächster Schritt (überholt, siehe Eintrag darüber):** Punkt 5 oder Punkt 6 verfeinern. Punkt 4 ist bis auf
  banking-import-m7b3z (Import-Push ohne Ziel, nach rw1j5) fertig.

- **2026-12-09 (Gate, aus `/learn`):** infrastructure-w7x9j ist gebaut und integriert (17354d80, Verifier PASS in
  Iteration 1). Anlass: viermal Verifier-FAIL, weil ein README-Satz einen nicht angeschlossenen Weg als live beschrieb.
  `check:readme-delta --hand <datei>` prüft jetzt die Handänderungen (ALT genau einmal, Prüfung 7 auf dem Endstand),
  Prüfung 8 meldet jeden Satz mit der Task-Id ohne „ohne Aufrufer“, sobald das Delta den Hinweis trägt oder
  `--unwired` gesetzt ist. CLAUDE.md macht `--hand` zur Pflicht für Worker, Verifier und Conductor. Gegenprobe mit
  ledger-s2f8v: Iteration 1 rot, Iteration 2 grün. Zwei Kann-Zeilen in infrastructure-hgbey. Gate auf `main`:
  `VERIFY: PASS` (dotnet 6785, node 454). Nicht deployt (nur Werkzeug), nicht gepusht.
  Review-Lauf (review-tests): 9 Funde behoben (ae65a6ff), 1 verworfen; sechs überlebende Mutanten jetzt rot. Gate danach `VERIFY: PASS` (node 456).
  **Nächster Schritt (überholt, siehe Eintrag darüber):** ledger-v7c6q (Altbestand der
  Split-Gegenbuchungen verknüpfen) verfeinern. Weiter empfohlen: `/architecture-review ledger`.

- **2026-12-09 (Etappe 4 Punkt 4, Übertragszeilen im Split ohne YNAB-Ziel gebaut):** ledger-s2f8v ist mit Roman verfeinert,
  gebaut und integriert (c87e3c9a, Verifier FAIL in Iteration 1 nur an einem README-Satz ohne „ohne Aufrufer“, PASS in
  Iteration 2 mit übernommenem Gate nach CLAUDE.md). Ohne YNAB-Ziel legt BB je Übertragszeile eine Gegenbuchung im
  Zielkonto an und zieht sie beim Speichern des Splits, beim Memo, beim Löschen (auch an der Gegenbuchung, F3), Verwerfen
  und Wiederherstellen nach. Zuordnung über Zielkonto und Betrag, `EntryRecategorized` Version 2 mit
  `SplitTransferCounterparts`; keine neue Ereignisart, kein Feld in `src/Shared/`, am Client nichts. Roman beim Verfeinern:
  Löschen an der Gegenbuchung nimmt alles mit, Memo der Zeile sonst der Buchung, alles in einer Task, Altbestand eigene
  Task. Dev-Daten: bei 197 von 198 alten Splits mit Übertragszeile kennt BB die Gegenbuchung nicht; daher
  **ledger-v7c6q** (Altbestand der Split-Gegenbuchungen verknüpfen) im Backlog, muss vor dem Schalter laufen. Nachträge
  in ADR 0112 und ADR 0113, vier Kann-Zeilen in ledger-k4n2s. Gate auf `main` vor dem Commit: `VERIFY: PASS` (dotnet
  6775, node 370, Browser-Tests außer `[fable]` übersprungen). Nicht deployt, `origin/main` nicht gepusht.
  Prüfliste: ein Punkt in „Gebaut 09.12. (nicht deployt)“ (fünf Dinge, die ohne Roman festgelegt wurden).
  Review-Lauf (review-backend, review-tests): 14 Funde behoben (3c7d31d7), 2 verworfen, 1 Rückfrage (eigene Sperrsätze, Roman: ja). Der wichtigste: eine Gegenbuchung galt schon über ihren Zeiger als Teil der Gruppe; ein veralteter Zeiger löschte eine fremde Aufteilung mit. Gate danach `VERIFY: PASS` (dotnet 6785, node 370).
  **Nächster Schritt (überholt, siehe Eintrag darüber):** ledger-v7c6q (Altbestand der Split-Gegenbuchungen verknüpfen) verfeinern.
  Roman prüft weiter den Punkt „Übertrag nach dem Deploy mit echten Daten“. Weiter empfohlen: `/architecture-review ledger`.

- **2026-12-09 (Etappe 4 Punkt 4, Wiederherstellen ohne YNAB-Ziel gebaut):** ledger-w4r8t ist verfeinert, gebaut und
  integriert (5898aec1, Verifier PASS in Iteration 1). Ohne YNAB-Ziel holt „Rückgängig“ an einem ganzen Übertrag beide
  Seiten in einem Anhängen zurück: `EntryRestoredInBb` ohne YNAB-Ids an der gelöschten Seite, das neue Ereignis
  `TransferCounterpartRestoredInBb` (nur `PartnerEntryId`) an der anderen, eigener Zweig `restoreTransferWithoutYnab`,
  der Weg mit Ziel ist nicht umgebaut. Beim Verfeinern entschieden: keine Version 3 von `EntryRestoredInBb` (ohne Ziel
  bleiben beide Seiten verknüpft), und kennt BB die andere Seite nicht, lehnt Wiederherstellen mit „BB kennt die andere
  Seite dieses Übertrags nicht.“ ab. Lebt die andere Seite, kommt nur die eigene zurück; ist sie zusammengelegt,
  zurückgehalten oder hat einen offenen Ersatz, lehnt BB ab. Übertragszeilen im Split lehnen weiter ab (bis
  ledger-s2f8v). Kein Feld in `src/Shared/`, am Client nichts geändert. Nachträge in ADR 0112 und ADR 0113, zwei
  Kann-Zeilen in ledger-k4n2s (eine davon: ein Test in `LedgerCashBookingTests` mit zufälligem Datum machte das Gate des
  Verifiers einmal rot, der zweite Lauf war grün). Gate auf `main` vor dem Commit: `VERIFY: PASS` (dotnet 6753, node
  370, Browser-Tests außer `[fable]` übersprungen). **Deployt am 2026-12-09 über `scripts/deploy.sh`** samt Review-Fixes
  (`deploy/main` auf 622dd56a, Sweeps grün, alle Container healthy); damit sind auch die Review-Fixes zu ledger-n2c7d in
  der Produktion. `origin/main` nicht gepusht.
  Prüfliste: ein weiterer Punkt in „Gebaut 09.12. (nicht deployt)“ (vier Dinge, die ohne Roman festgelegt wurden).
  Review-Lauf (review-backend, review-tests): 5 Funde behoben, 1 verworfen, keine Rückfrage. Der wichtigste: die Sperren
  der anderen Seite waren bei lebender anderer Seite ungetestet. Gate danach `VERIFY: PASS` (dotnet 6752, node 370).
  **Nächster Schritt (überholt, siehe Eintrag darüber):** ledger-s2f8v (Übertragszeilen im Split, nur ohne Ziel) verfeinern und bauen. Roman prüft weiter den Punkt „Übertrag nach dem
  Deploy mit echten Daten“. Weiter empfohlen: `/architecture-review ledger`.

- **2026-12-09 (Etappe 4 Punkt 4, Überträge ohne YNAB-Ziel gebaut):** ledger-n2c7d ist integriert (0a564ce1, Verifier
  PASS in Iteration 1). Ohne YNAB-Ziel schreiben Übertrag setzen, Ziel wechseln, Aufheben, Betrag ändern, „Neue
  Buchung“ als Übertrag, Verwerfen und Löschen beide Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne Fehlschlag, ohne
  Spiegel. Je Befehl ein eigener Zweig neben dem Weg mit Ziel (`setTransferWithoutYnab`, `clearTransferWithoutYnab`,
  `transferAmountWithoutYnab`, `addTransferBookingWithoutYnab`, `removalRefusalWithoutYnab`); das Outcome nennt je
  Befehl, was am Schalter wegfällt. Das Ziel prüft BB nur gegen die eigene Kontenliste
  (`Validation.checkTransferTargetInLedger`). Keine neue Ereignisart, kein neues Feld in `src/Shared/`, am Client
  nichts geändert. Weiter abgelehnt: Wiederherstellen (bis ledger-w4r8t), Übertragszeilen im Split (bis ledger-s2f8v).
  Nachträge in ADR 0112 und ADR 0113, drei Kann-Zeilen in ledger-k4n2s. Gate auf `main` vor dem Commit:
  `VERIFY: PASS` (dotnet 6733, node 370, Browser-Tests außer `[fable]` übersprungen, weil der Diff keinen Client-Pfad
  berührt). **Deployt am 2026-12-09 über `scripts/deploy.sh`** (`deploy/main` auf c4f8201e, Sweeps 49 grün, alle Container
  healthy); damit sind auch ledger-g6x1m und die Gate-Kette in der Produktion. `origin/main` nicht gepusht.
  Review-Lauf (review-backend, review-tests) nach dem Deploy: 15 Funde behoben (299e6e14, 0d532013), 1 verworfen,
  1 Rückfrage (abgeglichene andere Seite wird mitverändert: Roman klärt es mit Punkt 5, Kann-Zeile). Behoben unter
  anderem: falscher Satz an der Gegenbuchung einer Split-Zeile, gleiches Ziel bei unbekannter anderer Seite, Betrag
  einer Aufteilung mit Gegenbuchung, Sperrgründe beim Betrag ohne Ziel jetzt getestet. Gate danach `VERIFY: PASS`
  (dotnet 6744, node 370). **Die Review-Fixes sind nicht deployt** (nur Wege ohne Ziel, ohne Aufrufer in der
  Produktion).
  Prüfliste: ein Punkt in „Gebaut 09.12. (nicht deployt)“ (zwei Sätze und die Sackgasse beim alten Übertrag ohne
  bekannte andere Seite, vom Worker entschieden).
  **Nächster Schritt (überholt, siehe Eintrag darüber):** Roman prüft den Punkt „Übertrag nach dem Deploy mit echten Daten“. Dann ledger-w4r8t (Wiederherstellen ohne Ziel) verfeinern und bauen, dann ledger-s2f8v (Übertragszeilen im Split,
  nur ohne Ziel). Weiter empfohlen: `/architecture-review ledger`.

- **2026-12-08 bis 2026-12-09 (Gate-Kette, vorgezogen):** Drei infrastructure-Tasks sind integriert, jede mit
  Review-Lauf (`review-tests`). **Nicht deployt, nicht gepusht** (`deploy/main` und `origin/main` stehen weiter auf
  737caf20).
  infrastructure-mshaf (Gate ohne Sweeps, 4062729d, Verifier PASS in Iteration 2): Layout- und Tasten-Sweep samt
  Gegenbeweisen laufen nicht mehr in `./verify.sh`, sondern über `npm run test:sweeps` und vor einem Deploy über
  `scripts/deploy.sh` (`--skip-sweeps` überspringt); zwei Stränge statt vier; bei einem Diff ohne Client-Pfade laufen
  von den Browser-Tests nur die mit `[fable]`; Obergrenze `MAX_LAYOUT_STATES`. Review: 5 Funde behoben (33bac402).
  infrastructure-s4w7k (Zustandsliste des Sweeps, 79bf948b, PASS in Iteration 2): 61 statt 165 Zustände, 109 statt
  271 Läufe, `npm run test:sweeps` rund 228 s statt 302 s. Iteration 1 scheiterte an fünf Zuständen mit Bugbezug, die
  ohne Ersatz gestrichen waren; jeder Umzug mit Bugbezug hat jetzt eine Gegenprobe mit zurückgedrehtem Fix. Review:
  7 Funde behoben (17b0372a), darunter Meldungen mit Bug-Id an den umgezogenen Wartebedingungen.
  infrastructure-b2d9t (Browser-Tests ausdünnen, 243bfdb8, PASS in Iteration 2): 77 statt 96 Browser-Tests (erwartet
  waren 60 bis 70; geblieben sind Tests mit Bugbezug und die täglichen Abläufe), 25 Flows; `test:scripts` läuft in
  zwei Teilen nacheinander, ohne Browser mit 6 Strängen, mit Browser mit 2. Iteration 1 scheiterte an zwei
  gestrichenen Tests mit Bugbezug (design-system-ytgnc, 77a47444). Review: 8 Funde behoben (458da26a), darunter:
  ein Signal im ersten Teil startete noch den Browser-Teil, ein abgestürzter Teil verschwand still aus der
  Zusammenfassung.
  **Gemessen:** `./verify.sh` auf `main` bei vollem Umfang rund 315 s (vorher rund 366 s, unter Last mehrfach rot);
  `test:scripts` 192 s statt 251 s bei vollem Umfang und 71 s statt 86 s ohne Browser; ein reiner Server-Diff brauchte
  nach infrastructure-mshaf 223 s im kalten Worktree und ist seitdem nicht neu gemessen. Die Ziele aus dem Verfeinern
  (unter 4 und unter 2,5 Minuten) sind nicht erreicht; die festen Schritte (dotnet build, Expecto, `npm run build`)
  kosten über zwei Minuten.
  Prüfliste: zwei Punkte in „Gebaut 08.12. (nicht deployt)“ (fünf Lagen, die der Sweep nicht mehr meldet; neun
  Klicks, die kein Browser-Test mehr prüft).
  **Nächster Schritt (überholt, siehe Eintrag darüber):** ledger-n2c7d (Überträge ohne YNAB-Ziel) ist am 2026-12-09 mit Roman verfeinert, geschnitten
  und in `todo/`: sieben Wege ohne neue Ereignisse, eigener Zweig ohne Ziel, der Weg mit Ziel bleibt unberührt, damit
  der Rückbau am Schalter Zweige löscht. Danach ledger-w4r8t (Wiederherstellen ohne Ziel, abgeteilt), dann
  ledger-s2f8v (Übertragszeilen im Split, nur ohne Ziel). Vor dem Promoten am Code nach ledger-g6x1m nachsehen,
  was Wiederherstellen und Split mit Ziel heute tun. banking-import-m7b3z (Import-Push ohne Ziel) wartet auf
  banking-import-rw1j5 (Januar). Empfohlen vor weiteren Übertrags-Tasks: Deploy über `scripts/deploy.sh` (fährt jetzt
  vorher die Sweeps, rund 4 Minuten) und den Punkt „Übertrag nach dem Deploy mit echten Daten“ prüfen. Vorgeschlagen:
  `/architecture-review ledger` (rund 15 erledigte ledger-Tasks seit dem Bestandsreview vom 2026-12-05, Funde nur zum
  Betrieb mit YNAB aussortieren), `/architecture-review design-system` und `/architecture-review infrastructure`,
  falls dort zehn erledigte Tasks seit dem letzten Bestandsreview zusammenkommen.

- **2026-12-08 (Etappe 4 Punkt 4, Gegenbuchung gebaut, Kurswechsel):** ledger-g6x1m (BB legt die Gegenbuchung eines
  Übertrags mit YNAB-Ziel selbst an und führt beide Seiten als Paar; der Spiegel verknüpft YNABs Gegenbuchung über eine
  eigene Stufe) ist integriert (3451bc0f, Verifier PASS in Iteration 2, Iteration 1 scheiterte nur an Sätzen in ADR und
  Kann-Zeilen; ADR 0113). Gate auf `main` nach der Integration: `VERIFY: PASS` (dotnet 6715, node 465).
  Review-Lauf (review-backend, review-tests): 13 Funde behoben (d2b59236), 1 verworfen, 3 Kann-Zeilen. Der wichtigste:
  Scheiterte das Setzen eines Übertrags an einer Buchung ohne Payee, schickte „Erneut senden“ eine leere Kategorie
  statt des Übertrags; YNAB hatte dann keinen Übertrag, die Gegenbuchung in BB wartete dauerhaft, der Saldo des
  Zielkontos war falsch. Jetzt fragen Befehl und `observe` dieselbe Funktion.
  **Gate nach dem Review: Expecto 6720 grün, `test:scripts` in drei Läufen rot** durch wechselnde Browser-Timeouts unter
  Last (Lastschnitt 11 bis 13), `src/Client` und `src/Shared` unberührt. Roman hat den Commit ausdrücklich
  freigegeben. **Nicht deployt, nicht gepusht** (`deploy/main` und `origin/main` stehen weiter auf 737caf20).
  **Entscheidung Roman (ADR 0112, Nachtrag 2026-12-08):** Für den Rest von Etappe 4 wird eine neue Fähigkeit nur für
  den Fall ohne YNAB-Ziel gebaut; mit Ziel bleibt, was heute in der Produktion läuft. Anlass: Fast alle Funde des
  Review-Laufs lagen im Zwischenzustand „BB hat geschrieben, YNAB noch nicht“, den es ohne Ziel nicht gibt.
  ledger-g6x1m bleibt, wie gebaut. Geschlossen ohne Bau: ledger-r8b3k (Wiederherstellen mit Ziel; der BB-Teil steht in
  ledger-n2c7d), ledger-h7de3 (Fehlertexte für YNAB), ynab-sync-c7aag (YNABs Payee-Zuordnung). ledger-s2f8v
  (Übertragszeilen im Split) gilt nur ohne Ziel; mit Ziel bleibt der heutige Weg über YNAB und den Spiegel, Romans
  Einkauf mit Bargeld ist das Kriterium. Gilt auch für Konto anlegen und für die Sperren durch `Reconciled`.
  Bei Punkt 4 sind damit sieben von zehn Tasks erledigt.
  Prüfliste: zwei Punkte in „Gebaut 07.12. (nicht deployt)“ (Gegenbuchung mit Bildern und Entscheidungen; Kontrolle
  nach dem Deploy mit echten Daten).
  **Nächster Schritt (überholt, siehe Eintrag darüber):** infrastructure-mshaf (Gate schneller und stabil) ist vorgezogen, Roman will die Browser-Tests
  wirklich reduzieren, nicht nur anders verteilen. Danach ledger-n2c7d (Überträge ohne YNAB-Ziel), dann ledger-s2f8v.
  banking-import-m7b3z (Import-Push ohne Ziel) wartet auf banking-import-rw1j5 (Januar). Vor weiteren Übertrags-Tasks
  empfohlen: deployen und den Punkt „Übertrag nach dem Deploy mit echten Daten“ prüfen. Vorgeschlagen:
  `/architecture-review ledger` (rund 15 erledigte ledger-Tasks seit dem Bestandsreview vom 2026-12-05, Funde nur zum
  Betrieb mit YNAB aussortieren) und `/architecture-review design-system`.

- **2026-12-07 (Etappe 4 Punkt 4, dritte Welle gebaut):** ledger-h5d2n (Split ohne YNAB-Ziel allein in BB, Übertrag
  setzen lehnt ab) und ledger-c9j4q (Bobs Commit ohne YNAB-Ziel) sind integriert (35f1dda2, d795fb2f), parallel gebaut,
  ohne Merge-Konflikt im Code. c9j4q: Verifier PASS in Iteration 1, die Bob-Grenzen (ADR 0068) am Diff geprüft.
  h5d2n: PASS in Iteration 2 (Iteration 1 scheiterte nur am README: das Bullet „Betrag bearbeiten“ sagte noch „prüft
  bis ledger-h5d2n wie mit Ziel“ und stand nicht im Delta). Damit sind bei Punkt 4 fünf von acht Tasks erledigt.
  Gate auf `main` nach dem Review-Lauf: `VERIFY: PASS` (dotnet 6694, node 465). **Nicht deployt, nicht gepusht**
  (`deploy/main` und `origin/main` stehen weiter auf 737caf20).
  Gebaut: `splitWriteTools` und `transferWriteTools` sind eine Option über `ynabPushWith`, `ynabWriteToolsWith` und
  die abgelehnten Werkzeuge sind weg. Ohne Ziel schreiben `setEntrySplits` und `setEntrySplitsWithAmount` nur ihre
  Ereignisse, auch an einer nicht verknüpften Buchung, ohne Tracking-Prüfung und ohne Fehlschlag. Übertrag setzen lehnt
  ab („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“, bis ledger-g6x1m), eine Übertragszeile im Split ebenso
  („Eine Aufteilung mit Übertrag lässt sich ohne YNAB noch nicht ändern.“, bis ledger-s2f8v). Bobs Commit liest das
  Ziel je Versuch unter der Buchungssperre; ohne Ziel bucht er nur `CashExpenseAdded` und antwortet
  `pushed_to_ynab: false`, `push_error: null`. Mit Ziel ist nichts geändert, sichtbar ist nichts.
  Review-Lauf (review-backend, review-tests): kein kritischer Fund, 7 Funde behoben (4ce7e684), 1 Kann-Zeile. Der
  wichtigste: Hat der Betragsweg einen Push, aber keinen Tracking-Port (die Einstellung wechselt zwischen zwei
  Lesungen im Endpoint), ließ er den Betrag eines Übertrags mit Tracking-Konto durch; jetzt lehnt er geschlossen ab.
  Dazu drei fehlende Tests, ein zu weites Muster im Strukturwächter für Bobs Anschluss und der Fachtyp statt Bool in
  Bobs Antwort-Abbildung.
  Prüfliste: Gruppe „Gebaut 07.12. (nicht deployt)“ mit zwei weiteren Punkten (Bob ohne Ziel mit der Frage, ob Bob
  `pushed_to_ynab: false` als Problem wertet; Aufteilen ohne Ziel und die Ablehnungssätze).
  **Verfeinert am selben Tag:** ledger-g6x1m (Gegenbuchung eines Übertrags in BB) hat ein taktisches Modell
  (`knowledge/research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md`) und ist in vier Tasks geschnitten:
  ledger-q5p0v (Probelauf gegen YNAB), ledger-g6x1m (Kern mit YNAB-Ziel), ledger-r8b3k (Wiederherstellen beider
  Seiten), ledger-n2c7d (ohne YNAB-Ziel). Roman hat sechs Fragen entschieden: Die Gegenbuchung sieht aus wie YNABs;
  bei Abweichung verknüpfen, YNAB gilt; an der Gegenbuchung geht alles wie an der Ursprungsbuchung, die andere Seite
  folgt (gegen die Empfehlung, ein Übertrag ist damit ein Paar gleichrangiger Buchungen); nach dem Setzen den Spiegel
  anstoßen; Ziel wechseln und Aufheben lehnen ab, wenn die wegfallende Seite ein Bankimport ist; Wiederherstellen holt
  die mit weggenommene Seite zurück. Bei Punkt 4 sind damit fünf von elf Tasks erledigt.
  **Probelauf gelaufen (ledger-q5p0v, 72873b03, Verifier PASS in Iteration 1, Romans Go):** YNAB legt die
  Gegenbuchung bei PUT und POST gleich an (Datum und Memo der Quelle, Gegenbetrag, „Transfer : <Quellkonto>“,
  ungeprüft). Ziel wechseln verschiebt die andere Seite mit derselben Id ins neue Konto (das Modell nahm „weg und neu“
  an), Aufheben und DELETE nehmen die andere Seite mit, auch einen Import. Laut Log des ersten Laufs führt YNAB ein
  geändertes Memo an der anderen Seite nach. Das Ergebnis steht in der Research-Datei („Probelauf 2026-12“) und ist in
  ledger-g6x1m eingearbeitet. Bei Punkt 4 sind sechs von elf Tasks erledigt.
  Review-Lauf (review-tests): 7 Funde behoben (f0da2e22), 1 Kann-Zeile. Der wichtigste: Die Memo-Erwartung verglich
  nur beide Seiten miteinander und hätte auch ohne Nachführen bestanden. Die nachgeschärften Erwartungen und das
  umgebaute Aufräumen sind kompiliert, aber noch nicht gegen YNAB gelaufen: Roman hat einen zweiten Lauf freigegeben,
  die Prüfung im Auto-Modus hat ihn dem Agent abgelehnt.
  Zweiter Lauf, von Roman selbst gestartet: grün (45 Anfragen, 13 beim Aufräumen, nichts übrig). Das Memo ist jetzt
  als Erwartung belegt: YNAB führt es an der anderen Seite nach, in beiden Richtungen.
  **Nächster Schritt:** ledger-g6x1m (Kern mit YNAB-Ziel) promoten und bauen, dann ledger-r8b3k, ledger-n2c7d und
  ledger-s2f8v (Übertragszeilen im Split). banking-import-m7b3z (Import-Push
  ohne Ziel) wartet auf banking-import-rw1j5 (Januar). Vorgeschlagen: `/architecture-review ledger` (13 erledigte
  ledger-Tasks seit dem letzten Bestandsreview) und `/architecture-review design-system`.

- **2026-12-07 (Etappe 4 Punkt 4, zweite Welle gebaut):** ledger-t8k2h (Neue Buchung, Verwerfen, Löschen,
  Wiederherstellen ohne YNAB-Ziel allein in BB) und ledger-w3r9d (Lesesicht „wartet auf YNAB“) sind integriert
  (35c37507, 8c30460d), parallel gebaut, ohne Merge-Konflikt im Code. t8k2h: Verifier PASS in Iteration 1. w3r9d: PASS
  in Iteration 2 (Iteration 1 scheiterte nur am README-Delta, fünf Bullets ohne den Satz „ohne Aufrufer bis Punkt 7“).
  Gate auf `main` nach dem Review-Lauf: `VERIFY: PASS` (dotnet 6670, node 465). **Nicht deployt, nicht gepusht.**
  Beim Verfeinern geteilt: Split ohne Ziel und Übertrag setzen sind die neue Task ledger-h5d2n (Backlog), ledger-g6x1m
  hängt jetzt an ihr. Vom Conductor entschieden, Roman per Prüfliste informiert: Alles, was ohne Ziel einen Übertrag
  anfasst (Neue Buchung als Übertrag, Verwerfen, Löschen, Wiederherstellen, später Setzen und Aufheben), lehnt mit
  festem Satz ab, bis ledger-g6x1m die Gegenbuchung baut; Übertragszeilen im Split bis ledger-s2f8v.
  Gebaut: Die vier Befehle lesen `YnabTarget.readWith`, ohne Ziel schreiben sie nur ihr Ereignis.
  `EntryDiscardedInBb`, `EntryDeletedInBb` und `EntryRestoredInBb` haben Schema-Version 2 mit optionaler YNAB-Id,
  Version 1 liest sich unverändert. `LedgerEntryView.AwaitsYnab` (nicht verknüpft und YNAB-Ziel aktiv) speist Marke,
  Detailleiste, Löschen-Knopf, „Zu tun“ und die Sperren für Betrag und Payee; der Client liest `LinkedToYnab` nicht
  mehr. Mit Ziel ist sichtbar nichts geändert (Screenshots vorher und nachher gleich).
  Review-Lauf (review-backend, review-frontend, review-tests): kein kritischer Fund, 21 Funde behoben (49edf9a4), 2 als
  Kriterien in banking-import-m7b3z, 4 Kann-Zeilen. Die wichtigsten: Löschen ohne Ziel bei halbem Split-Ersatz verlor
  die in YNAB schon gelöschte Id; nach „Ist neu“ blieb die Betragssperre stehen, wenn das Durchgehen schon zu war; vier
  fehlende Tests (darunter Konten ohne YNAB-Konto) und ein Replay-Test mit dem neuen Code als Maßstab.
  Zwei Browser-Tests fielen je einmal aus, während zwei Gates parallel liefen (Kann-Zeile, bei Wiederholung Ticket).
  Prüfliste: Gruppe „Gebaut 07.12. (nicht deployt)“ mit zwei Punkten (Entscheidungen, nichts zu sehen).
  **Nächster Schritt:** ledger-h5d2n (Split ohne Ziel, Übertrag setzen lehnt ab) vor dem Promoten an den neuen Zeilen
  nachsehen und bauen. Danach ledger-g6x1m (Gegenbuchung eines Übertrags in BB): braucht vorher ein taktisches Modell
  und vermutlich eine Rückfrage. ledger-c9j4q (Bobs Push ohne Ziel) kann neben ledger-h5d2n laufen.

- **2026-12-07 (Deploy):** Roman hat den Stand 737caf20 deployt und nach GitHub gepusht (`deploy/main` und
  `origin/main` stehen auf 737caf20, geprüft per `git fetch`). Damit laufen in der Produktion: die Kategorienliste und
  die Kontenwahl aus BB, ihre Leser (Picker, Seite Kategorien, Regeln, Bob), die Schreibwege der Seite Kategorien und
  die Entscheidung „YNAB-Ziel“ (ledger-p4n7c). Die Vermerke „Nicht deployt, nicht gepusht“ in den Einträgen vom 06.12.
  darunter sind damit überholt. Prüfliste: die Gruppen „Gebaut 06.12. nachmittags“, „abends“, „spätabends“ und „nachts“
  heißen jetzt „(deployt 07.12.)“, elf Punkte. Erst jetzt prüfbar, jeweils nach einem ersten „Jetzt spiegeln“: die
  Sichtprüfungen zu Kontenwahl, Picker, Seite Kategorien und Bob, und im Server-Log die erste Zeile des
  Schattenvergleichs von Kategorienliste und Konten.
  **Nächster Schritt:** unverändert, ledger-t8k2h und ledger-w3r9d am Code verfeinern (siehe Eintrag darunter).

- **2026-12-06 nachts (Etappe 4 Punkt 4, erste Task gebaut):** Punkt 4 ist in sieben Tasks geschnitten (ADR 0112,
  Liste bei Punkt 4 unten). ledger-p4n7c (eine Entscheidung „YNAB-Ziel“, Feld-Schreibwege ohne Ziel) ist integriert
  (799c426d), Verifier PASS in Iteration 1. Gate auf `main` nach dem Review-Lauf: `VERIFY: PASS` (dotnet 6629,
  node 465). **Nicht deployt, nicht gepusht.**
  Gebaut: `Server.YnabTarget.decide` entscheidet an einer Stelle, ob es ein YNAB-Ziel gibt. Die neun Feld-Fabriken
  (Prüfvermerk, Kategorie, Lena fragen, Memo, Payee, Betrag, je einzeln und für eine Auswahl), die Kategorie-Befehle,
  die Split- und Übertrags-Werkzeuge und die Budget-Übernahme lesen sie. Ohne Ziel schreiben die Feld-Befehle nur ihr
  Ereignis und antworten `…NotSent`, „Erneut senden“ tut nichts. Mit Ziel ist nichts geändert, außer dass ein Token
  oder Budget nur aus Leerzeichen als kein Ziel gilt.
  Review-Lauf (review-backend, review-tests): 13 Funde behoben (83887877), einer verworfen, 3 Kann-Zeilen. Die
  wichtigsten: Ohne Ziel hätte der Betrag eines Übertrags nur eine Seite geändert; er und die Kategorie auf einem
  Übertrag lehnen jetzt ab, bis ledger-g6x1m und ledger-t8k2h sie bauen (in beiden Tasks vermerkt). Zwei Retry-Tests
  erreichten ihren Wächter nicht.
  Prüfliste: Gruppe „Gebaut 06.12. nachts (nicht deployt)“ mit einem Punkt.
  **Nächster Schritt:** ledger-t8k2h (Neue Buchung, Split, Übertrag setzen, Verwerfen, Löschen, Wiederherstellen ohne
  Ziel) am Code verfeinern, dabei prüfen, ob sie geteilt wird, und ledger-w3r9d (Lesesicht „wartet auf YNAB“)
  daneben. Offen in der Prüfliste: die Frage zum Satz „In YNAB gespeichert, in BB noch nicht sichtbar“.
- **2026-12-06 nachts (Etappe 4 Punkt 2, Kategorien fertig gebaut):** ledger-b3q6w (Bob liest Kategorien aus BBs
  Kategorienliste) und budgeting-w6s2a (Schreibwege der Seite Kategorien schreiben in BBs Liste) sind integriert
  (69926c16, 106ad1e3), beide Verifier PASS in Iteration 1, parallel gebaut, ohne Merge-Konflikt. Gate auf dem
  zusammengeführten `main` nach dem Review-Lauf: `VERIFY: PASS` (dotnet 6595, node 465). **Nicht deployt, nicht
  gepusht.**
  Gebaut, Bob: `GET /bot/categories`, Vorschau und Commit lesen Kategorien und Gruppen je Anfrage aus der Liste, ohne
  YNAB-Aufruf und ohne Cache. Der Commit nimmt die Gruppe unter `bookingGate` aus der Liste, die Lücke von fünf
  Minuten ist zu. Nicht lesbare Liste heißt 503 `category_state_unavailable` statt 502 `ynab_unavailable`. Die
  Bob-Grenzen (ADR 0068) sind unverändert, eigens geprüft. Nachtrag in ADR 0097.
  Gebaut, Seite Kategorien: Anlegen, Umbenennen, Verschieben und die Gruppen-Befehle prüfen gegen die Liste und
  schreiben Liste und `ledger_categories` in derselben Anfrage, mit YNAB-Ziel nach YNABs Antwort mit dessen Id. Ohne
  YNAB-Ziel (Token oder Budget fehlt) schreibt nur BB mit eigener Guid; das hat in der Produktion bis Punkt 7 keinen
  Aufrufer. `Categories.ynabTarget` ist die eine Stelle für diese Entscheidung, Punkt 7 hängt sie an den Schalter.
  `RefreshMirror`, `FetchGroups` und `FetchMonth` sind aus `CategoryPort` weg. Deaktivieren liest Verfügbar aus dem
  gespeicherten Stand des laufenden Monats und lehnt ohne Stand ab. Nachtrag in ADR 0088.
  Damit ist Punkt 2 bis auf die Zeile „Konto anlegen, schließen, wieder öffnen“ (nach Punkt 4, mit Skizze) gebaut.
  Prüfliste: Gruppe „Gebaut 06.12. spätabends (nicht deployt)“ mit vier Punkten. Kann-Zeilen: drei in budgeting,
  zwei in ledger. README ledger hat 834 Zeilen (Schwelle für `modeling` CONSOLIDATE rund 600).
  Review-Lauf (review-backend, review-tests, review-design): 14 Funde behoben (bd4aa451, 70ad5818, 67f6a090), keiner
  verworfen, eine Rückfrage in der Prüfliste, eine Kann-Zeile. Die wichtigsten: Die Befehle der Seite Kategorien
  laufen jetzt unter einer Sperre (`CategoryCommandGuard`), vorher ergab ein Doppelklick auf „Speichern“ zwei
  Kategorien desselben Namens. Bobs zweites Lesen der Kategorienliste unter `bookingGate` hatte keinen Test. Der
  Satz beim Deaktivieren ohne Monatsstand steht ohne den Vorsatz „BB-Daten nicht lesbar“. Für Punkt 7 vermerkt: Der
  Spiegel-Lauf würde eine nur in BB angelegte Kategorie als gelöscht markieren.
  Danach modelliert: Etappe 4 Punkt 4 (Schreibwege ohne YNAB) ist in sieben Tasks geschnitten (ADR 0112, Liste bei
  Punkt 4 unten), alle im Backlog.
  Die erste davon, ledger-p4n7c, ist im Lauf danach gebaut (Eintrag darüber).
- **2026-12-06 später Abend (Etappe 4 Punkt 2, dritte Task gebaut):** budgeting-h5n8x (Picker, Seite Kategorien und
  Regeln lesen BBs Kategorienliste) ist integriert (5f673b99), Verifier PASS in Iteration 1, ohne Merge-Konflikt. Gate
  auf `main` nach dem Review-Lauf: `VERIFY: PASS` (dotnet 6578, node 465). **Nicht deployt, nicht gepusht.**
  Gebaut: `YnabApi.getCategories`, `CategoryApi.getCategoryGroups` und das Anlegen und Ändern einer Regel lesen die
  Liste, ohne Token und ohne YNAB-Aufruf. Verfügbar und Zu verteilen im Picker sind BBs Zahlen wie auf der
  Budget-Seite, gelesen nur aus dem gespeicherten Stand des laufenden Berliner Monats (ohne Stand keine Zahl, kein
  Beobachten). Was YNAB in einem Abruf nicht mehr liefert, gilt als in YNAB gelöscht (Nachtrag in ADR 0111, BB führt
  die Stammdaten); ein Abruf ohne Gruppen markiert nichts. Nach einem Schreiben auf der Seite Kategorien zieht
  `RefreshMirror` auch die Liste nach. `YnabApi.getPayees` und `YnabClient.getReadyToAssign` sind weg.
  Beim Verfeinern am Code gefunden und in die Task geschrieben: alte Kategorien aus der Historie wären sonst im
  Picker gelandet, die Seite Kategorien hätte Neues erst nach dem Spiegel-Lauf gezeigt, „Inflow: Ready to Assign“
  wäre aus dem Picker gefallen.
  Review-Lauf (review-backend, review-tests): 10 Funde behoben (1f1ae486, d9e08639, 9b695808), einer verworfen, 2
  Kann-Zeilen. Der wichtigste: Ein Spiegel-Lauf konnte eine während seines Abrufs angelegte Kategorie als gelöscht
  markieren; markiert wird jetzt nur, was vor dem Abruf in der Liste stand. Dazu fehlte ein Test für die Berliner
  Monatsgrenze im Picker.
  Nach dem Deploy zu beachten: Bis zum ersten Spiegel-Lauf stehen alte, nur aus `ledger_categories` übernommene
  Kategorien ohne Gruppe am Ende des Pickers; der erste Lauf markiert sie und meldet sie einmal im Log als „fehlt in
  YNAB“. Am Monatsersten zeigt der Picker kein Verfügbar, bis der neue Monat einen Stand hat.
  Prüfliste: Gruppe „Gebaut 06.12. abends (nicht deployt)“ mit den Punkten zu dieser Task.
  Die beiden Folge-Tasks budgeting-w6s2a und ledger-b3q6w sind im Lauf danach gebaut (Eintrag darüber).
  Deploy auf Romans Anweisung (Ziel 22.12.2026). Offen bleiben die 200 € aus dem Ketten-Rücktest und
  `/architecture-review design-system`.


- **2026-12-06 abends (Etappe 4 Punkt 2, die ersten zwei Tasks gebaut):** budgeting-c4t7k (Kategorienliste in BB mit
  Schattenvergleich) und ledger-a7k4t (Kontenwahl aus dem Kassenbuch) sind integriert, beide mit Verifier PASS in
  Iteration 2, ohne Merge-Konflikt. Gate auf `main` nach dem letzten Review-Lauf:
  `VERIFY: PASS` (dotnet 6565, node 465). **Nicht deployt, nicht gepusht.**
  budgeting-c4t7k (00cf27d1, Review-Fixes 53f41af8): BB führt eine eigene Liste der Gruppen und Kategorien mit Art
  (`budget_category_list_groups`, `budget_category_list_categories`), beim Start einmal gefüllt, je Spiegel-Lauf per
  Upsert nachgezogen. Davor vergleicht BB sie im Schatten mit YNAB (`category_list_comparisons`, festgehalten nur bei
  geänderter Menge, Läufe in `category_list_comparison_runs`, Log-Zeile in jedem Lauf). Kein Leser nutzt die Liste vor
  budgeting-h5n8x. Verifier-FAIL in Iteration 1: kein Test belegte die Log-Zeile im Lauf.
  ledger-a7k4t (af541473): Übertragsziele, Kontowahl in „Neue Buchung“, ING-Kontenauswahl und die Zielprüfung lesen
  `ledger_accounts` ohne YNAB-Aufruf, in YNABs Reihenfolge (`ynab_position`). Der Spiegel schreibt die
  `transfer_payee_id` je Konto, der Split-Push nimmt sie von dort. Schattenvergleich der Konten je Spiegel-Lauf
  (`ledger_account_comparisons`). Cache `budgetAccounts` und `withTrackingLocks` sind weg. Verifier-FAIL in
  Iteration 1: die Konten kamen nach Name statt in der heutigen Reihenfolge.
  Review-Lauf nach Welle 1 (review-backend, review-tests): 14 Funde behoben, keiner verworfen, 5 Kann-Zeilen. Die
  wichtigsten: ledger hing an einem budgeting-Typ (jetzt der Rückruf `MirrorFetchers.OnCategoriesFetched`), die
  Vergleichstabelle hätte je Lauf dieselben Zeilen geschrieben, ein Wurf im Upsert der Liste loggte `ex.Message`.
  Review-Lauf über ledger-a7k4t (review-backend, review-tests): 14 Funde behoben (d5cfa05e, c1525346), einer
  verworfen, 8 Kann-Zeilen. Gate auf `main` danach `VERIFY: PASS` (dotnet 6565, node 465). Die wichtigsten: Übertrag
  setzen und erfassen holt eine fehlende Übertrags-Payee jetzt aus YNABs Payee-Liste (die Task verlangte den Rückfall,
  gebaut war er nur beim Split); ein Konto, das aus YNABs Kontenliste fällt, verliert seine Stelle; der gemischte Fall
  beim Push (ein Ziel bekannt, eines nicht) war nicht getestet.
  Nach dem Deploy zu beachten: Bis zum ersten Spiegel-Lauf (startet beim Laden des Kassenbuchs) stehen die Konten der
  Kontenwahl nach Name; ein Übertrag geht in dieser Zeit über YNABs Payee-Liste. Der erste Lauf ist auch der, der zeigt, ob der
  Kategorienliste etwas fehlt; spätere Läufe zeigen nur noch Änderungen in YNAB.
  Prüfliste: Gruppe „Gebaut 06.12. nachmittags (nicht deployt)“ mit drei Punkten (zwei Entscheidungen, eine
  Sichtprüfung nach dem Deploy).
  **Nächster Schritt:** budgeting-h5n8x (Leser auf die Kategorienliste umstellen) promoten und bauen; ledger-b3q6w und budgeting-w6s2a hängen daran. Deploy auf
  Romans Anweisung (Ziel 22.12.2026, damit beide Vergleiche über den Jahreswechsel laufen). Offen bleiben die 200 €
  aus dem Ketten-Rücktest (Eintrag darunter) und `/architecture-review design-system`.


- **2026-12-06 (Deploy):** Roman hat den Stand b4f30186 deployt (Deploy-Remote `deploy/main` steht auf b4f30186,
  geprüft per `git fetch deploy`). Damit laufen die Läufe vom 05.12. und 06.12. in der Produktion. Nicht nach GitHub
  gepusht (`main` 58 Commits vor `origin/main`). Prüfliste: die Gruppen „Gebaut 05.12.“ und „Gebaut 06.12.“ heißen
  jetzt „(deployt 06.12.)“; offen sind dort 15 Punkte vom 06.12. und 21 vom 05.12.
  Erst jetzt prüfbar: „BB rechnet: x“ im Budget-Kopf und „Vortrag BB: x, YNAB: y“ im Kategorie-Detail (brauchen den
  Anker, den der tägliche Lauf in der Produktion schreibt), der Anker für November im Log neben der Zeile `control-sum`
  des Ketten-Rücktests, die Schattenprüfung der Duplikate (`import_duplicate_comparisons`).
  Nach dem Deploy in der Produktion nachgesehen (nur gelesen, Log und Datenbank): alle Container healthy. Die
  Referenz wurde neu gelesen (26 Monate, Kettenende 2027-01). Ketten-Rücktest: bis Oktober 2026 jede Zeile gleich,
  Kontrollsumme in allen Monaten gleich. Ab November weicht eine Zeile ab: YNABs interne Kategorie „Uncategorized“
  trägt im November eine Aktivität, BB keine; im Kassenbuch steht am 09.11. ein Übertrag gleichen Betrags, dessen
  Gegenbuchung ein Split ist. Ursache offen (Roman sieht die Buchung in YNAB nach). Der Anker für 2026-11 ist
  festgehalten, sein Stand am Monatsende gleicht der Zeile `control-sum` des Ketten-Rücktests für November.
  `import_duplicate_comparisons` ist leer bis zum nächsten Abruf.
  **Nächster Schritt:** Roman geht die Prüfliste am Gerät durch, danach die Antworten lesen und über
  `/agentheim:modeling` Tasks ableiten. Vorgeschlagen bleibt `/architecture-review design-system`.

- **2026-12-06 (zehn Tasks aus den Bestandsreviews gebaut, drei Wellen, drei Review-Läufe):** Alle zehn Tasks sind
  integriert, jede mit Verifier PASS in Iteration 1, ohne Merge-Konflikt. Gate auf `main` nach dem letzten Review-Lauf
  `VERIFY: PASS` (dotnet 6523, node 465). **Nicht deployt, nicht gepusht.**
  Welle 1: budgeting-vk926 (Sheet „Minus ausgleichen“ schließt, wenn der gezeigte Monat weiterrückt, die Antwort nach dem
  Schließen steht in der Leiste), ledger-mmh7k (jede Einzeländerung im Kassenbuch läuft über `applyEntryChange`: Detail,
  Summenzeile, Filter und Sortierhinweis stimmen danach; Summenabfrage mit eigener Nummer), ledger-nt03p (deutsche, feste
  Fehlertexte bei Neue Buchung, Einstellungen und Bob; höchstens zwei Nachkommastellen), design-system-bh4kx (ein Knopf
  zeigt seinen Aufruf nur über `IsBusy`, Felder bleiben beim Speichern `ReadOnly`, „Rest“ im Split-Editor als Pille).
  Welle 2: ledger-rjzht (Duplikat-Karte: der Spinner dreht am getippten Knopf), ledger-dgf6p (Lade-Nummern für Konten,
  Stände und Lena-Farbe in Kassenbuch und Übersicht), ledger-y67ys (Sammel-„Geprüft“ setzt eine nicht verknüpfte Buchung
  wie der Einzelweg, mit Hinweis), budgeting-wyhhr (leere Kategorie-Ids an der Grenze abgelehnt, Target-Übernahme
  entscheidet am Berliner Monat).
  Welle 3 (in dieser Session promotet): ledger-xeza9 (Bob sieht und bucht keine in BB deaktivierten Kategorien, ein
  unlesbarer Zustand sperrt mit 503; Nachtrag 2026-12-06 in ADR 0097, Bob-Grenzen), budgeting-kyxjj (Ablehnungen im Budget
  stehen rot über dem Hauptknopf, nur der getippte Knopf dreht, „Zu verteilen danach“ im Minus rot).
  Review-Läufe (alle vier Agents je Welle): Welle 1 mit 20 behobenen Funden, Welle 2 mit 7, Welle 3 mit 14; drei
  verworfen, 29 neue Zeilen in den Kann-Sammlungen (budgeting, ledger, design-system, categorization; aus Reviews und
  von den Workern), kein Ticket. Die
  wichtigsten Funde: Die Summenzeile im Kassenbuch verlor den Anteil einer nicht geladenen Gegenbuchung, wenn eine zweite
  Änderung die Abfrage überholte (jetzt startet sie neu); der Sammel-Prüfvermerk schrieb den Fehlvermerk einer nicht
  verknüpften Buchung erst nach dem PATCH (jetzt im selben Schreiben davor); Bobs Commit prüfte gegen einen Zustand, der
  vor dem Warten auf die Buchungssperre gelesen war (jetzt zweites Lesen unter der Sperre).
  Prüfliste: 15 Punkte in der Gruppe „Gebaut 06.12.“ (acht Sichtprüfungen, fünf Entscheidungen, zwei Fragen mit
  Optionen zu Fehlertexten). Offen bei Roman aus den Tasks [human-eye]: Tastatur am Galaxy bei Memo, Split und im Tab
  Geld; „Rest“-Pille neben der in „Minus ausgleichen“; Herunterwischen bei laufendem „Zurücknehmen“.
  Beobachtet: Der Test „Target pausieren … gilt sie dort nicht“ war im vollen Lauf eines Workers einmal rot
  (`KeyNotFoundException` in `categoryIn`), in allen späteren vollen Läufen grün (Zeile in der Kann-Sammlung ledger,
  gehört fachlich zu budgeting).
  Unterbrechung: Der Lauf stand von 01:55 bis 08:18 wegen eines Nutzungslimits, der Worker von budgeting-wyhhr wurde
  danach im selben Worktree fortgesetzt.
  **Nächster Schritt:** Prüfliste durchgehen, dann Deploy auf Romans Anweisung (Ziel 22.12.2026). Vorgeschlagen:
  `/architecture-review design-system` (noch kein Bestandsreview, über 50 erledigte Tasks). Die offenen Punkte aus den
  Einträgen darunter gelten weiter.

- **2026-12-06 nachts (Bestandsreviews budgeting und ledger, Tasks verfeinert):** Beide Reviews gelaufen (Berichte
  `.agentheim/knowledge/reviews/2026-12-05-budgeting.md` mit 57 Befunden, hoch 1, und `2026-12-05-ledger.md` mit 63
  Befunden, hoch 4; alle fünf hohen am Code bestätigt, Security ohne hohen Befund). Roman hat je BC die Gruppen G1 bis
  G3 als Tasks gewählt, G4 bis G7 stehen als Zeilen in den Kann-Sammlungen. Aus den sechs Tasks sind beim Verfeinern
  zehn geworden. **In `todo/`:** budgeting-vk926 (Minus ausgleichen: Sheet überlebt den Monatswechsel, hoch),
  ledger-mmh7k (Kassenbuch zeigt nach einer Änderung den alten Stand, hoch), ledger-rjzht (Duplikat-Karte: Spinner am
  falschen Knopf, hoch), ledger-dgf6p (Lade-Nummern für Konten und Übersicht), ledger-y67ys („Geprüft“ für eine
  Auswahl bei nicht verknüpfter Buchung), ledger-nt03p (deutsche und feste Fehlertexte an der Server-Grenze),
  budgeting-wyhhr (Kategorie-Ids ungeprüft, Übernahme in UTC), design-system-bh4kx (Laufender Aufruf hält Fokus und
  Tastatur). **Verfeinert im Backlog, warten auf eine Abhängigkeit:** ledger-xeza9 (Bob bucht auf deaktivierte
  Kategorien, nach ledger-nt03p), budgeting-kyxjj (Rückmeldungen im Budget, nach design-system-bh4kx); beide nach dem
  Bau ihrer Abhängigkeit promoten. Entschieden (Roman, 2026-12-05): Schließen von „Minus ausgleichen“ bleibt während
  eines Aufrufs möglich, die Antwort geht in die Leiste; Bob bekommt für eine deaktivierte Kategorie
  `category_not_found`, der Commit prüft neu (`category_deactivated`); Sammel-„Geprüft“ setzt eine nicht verknüpfte
  Buchung auf geprüft mit Hinweis (ADR 0050 Punkt 12). Prüfliste: zwei Fragen unter „Zu entscheiden (05.12.,
  Bestandsreview)“ (Hauptknopf in „Targets anwenden“, negatives Zugewiesen am Handy). Nichts gebaut, nichts gepusht.
  **Nächster Schritt:** `/agentheim:work`. Vorschlag für die Wellen wegen gemeinsamer Dateien: Welle 1 mit
  budgeting-vk926, ledger-mmh7k, ledger-nt03p, design-system-bh4kx; Welle 2 mit ledger-rjzht, ledger-dgf6p,
  ledger-y67ys, budgeting-wyhhr; danach ledger-xeza9 und budgeting-kyxjj. ledger-h7de3 (Fehlertexte in Ereignissen)
  nicht in derselben Welle wie ledger-nt03p. Deploy weiter auf Romans Anweisung (Ziel 22.12.2026).

- **2026-12-05 spät (laufender Vergleich gebaut):** budgeting-q2h9k erledigt, Verifier PASS in Iteration 1, integriert in
  9ac59180, Gate auf `main` danach `VERIFY: PASS` (dotnet 6275, node 462). **Nicht deployt, nicht gepusht.** BB rechnet
  beim Lesen und beim Nachziehen der Budget-Seite seine Kette ab dem jüngsten Anker bis zum Kettenende BB (der Anker
  wird damit in der Produktion gelesen), schreibt nach jedem Beobachten Zeilen der Art `laufend` in
  `budget_balance_comparisons` und zeigt Abweichungen als „BB rechnet: x“ unter Zu verteilen und als „Vortrag BB: x,
  YNAB: y“ im Kategorie-Detail. Die Seite zeigt weiter die Werte nach ADR 0101. Ein Budget-Befehl auf einem Monat
  markiert die YNAB-Stände aller anderen Monate als veraltet. Vom Worker entschieden (Nachtrag „Bau budgeting-q2h9k“
  in ADR 0107, Prüfliste): Der Vergleich schreibt die Zeilen des Ketten-Rücktests (Verfügbar mit Zerlegung) statt
  nur den Vortrag, die Kette lädt bis zwölf Monate voraus, „BB rechnet“ steht auch unter dem roten Feld. Der
  Live-Anschluss in `Api.fs` ist über den Strukturwächter belegt, nicht per Verhaltenstest (Grund: geteilte Test-DB;
  Zeile in der Kann-Sammlung budgeting, dort drei neue Zeilen). Prüfliste: drei neue Punkte in „Gebaut 05.12.“ (zwei
  Sichtprüfungen mit Bildern, eine Entscheidung). Damit sind die drei Tasks zu Etappe 4 Punkt 1 gebaut.
  Offen aus der Task [human-eye]: Am 1. Januar 2027 nach dem Monatswechsel Januar und Dezember öffnen, jede
  Abweichung braucht einen bekannten Grund (Zeilen `laufend` in der Datenbank), Ergebnis in die Notes der Task.
  Die offenen Punkte aus dem Eintrag darunter gelten weiter.
  Review-Lauf über 9ac59180 (165bd83e, 28257757, b4a27c71; 15 Funde behoben, 7 verworfen, 2 Rückfragen beantwortet):
  „BB rechnet“ fehlt nach einem Zuweisen, Verschieben oder Targets anwenden bis zur frischen Antwort (vorher zeigte
  es eine Abweichung aus dem alten Wert); der geltende Anker liest nur noch den Stream des jüngsten Ankermonats;
  Ausnahmen der Kette stehen mit Meldung und Stack im Log; drei fehlende Tests ergänzt, die API-Adapter sind per
  Verhalten belegt. Entschieden (Roman, 2026-12-05): Der Kopf wird mit dem Hinweis höher und die Liste springt beim
  Blättern, das wird bis zur Umschaltung hingenommen; der Hinweis bleibt am Handy mit €. Gate auf `main` danach
  `VERIFY: PASS` (dotnet 6283, node 462). Offen zum Beobachten nach dem Deploy: `getBudgetMonth` rechnet die Kette bei
  jedem Lesen, auch für die Übersicht (Kann-Sammlung budgeting, Last nicht gemessen).
  **Nächster Schritt:** Deploy auf Romans Anweisung (Ziel 22.12.2026). Vorgeschlagen bleiben `/architecture-review budgeting`
  (letzter Bestandsreview 07.11.) und `/architecture-review ledger` (letzter 19.11.).

- **2026-12-05 abends (sechs Tasks gebaut, zwei Wellen):** Alle sechs Tasks aus `todo/` sind integriert und reviewt, Gate auf
  `main` nach dem zweiten Review-Lauf `VERIFY: PASS` (dotnet 6258, node 462). **Nicht deployt, nicht gepusht.**
  Welle 1, mit Review-Lauf (28 Funde behoben, keiner verworfen, Gate danach grün): budgeting-j5v7a (Anker: der Dienst
  „YNAB-Referenz“ hält einmal je Berliner Tag YNABs Vormonat als Ereignis `BudgetAnchoredFromYnab` fest, über den
  Befehl `anchorFromYnabWith`; `balanceOfAnchor` und der Leser des geltenden Ankers haben bis budgeting-q2h9k nur
  Tests als Aufrufer), banking-import-sw1zc (Schattenprüfung: jeder Abruf urteilt neben YNAB gegen das Kassenbuch
  und schreibt Abweichungen in `import_duplicate_comparisons`, gebucht wird weiter nach YNAB) und
  design-system-m4e7q (Esc schließt jeden Dialog auch ohne Fokus darin, der Fokus geht auf den Auslöser zurück,
  auch aus „Neue Buchung“ auf der Übersicht). design-system-m4e7q brauchte zwei Iterationen (Kriterien 2 und 3
  hatten zuerst keinen Test im Repo); der Review fand danach, dass der Rücksprung des Fokus ungetestet war, behoben
  mit Gegenprobe.
  Welle 2: ledger-zqst5 (Kassenbuch unter 1024 px: Suche, Filter-Knopf und Chips haften oben,
  Layout-Sweep mit Invariante 15), ledger-fp4wn (Auswahl zählt auch Buchungen außerhalb des geladenen Fensters,
  Betrag aus `PickedRows`; zwei Iterationen, die zweite nur am README-Delta) und budgeting-vksa6 (Budget-Seite hält
  den laufenden Monat beim Betreten, liest still nach, zieht danach mit YNAB nach).
  Review-Lauf über Welle 2 (6e99e4ab, 17277584, d0214f0d; 20 Funde behoben, zwei verworfen, zwei Rückfragen von
  Roman beantwortet): Die haftende Zone im Kassenbuch am Handy hat 85 % Hintergrund mit Unschärfe wie die anderen
  Leisten; das Auswahl-Panel rechnet nicht geladene gewählte Buchungen in Ausgaben, Einnahmen, „Davon zu prüfen“ und
  Kategorien ein; die Budget-Seite führt das Betreten über `FrameOutcome` und `MonthEntry`. Nebenfund: Im gebauten
  CSS fehlte die Unschärfe aller haftenden Leisten für Chrome, behoben, Invariante 15 misst es.
  Prüfliste: elf Punkte in der Gruppe „Gebaut 05.12.“. Offen bei Roman: zwei Entscheidungen mit Optionen (Fokus nach
  Schließen per Knopf, Kopf „Kassenbuch“ haftend wie in der Skizze) und die Sichtprüfungen, neu darunter die
  Unschärfe der Leisten in Kassenbuch und Budget.
  Offen aus den Tasks [human-eye]: nach dem Deploy den Anker für November im Log suchen und mit der Zeile
  `control-sum` vergleichen; die Tabelle der Schattenprüfung nach etwa drei Wochen mit Roman durchgehen (danach
  banking-import-rw1j5); Seitenwechsel Kassenbuch zu Budget am Handy ansehen.
  **Nächster Schritt:** budgeting-q2h9k (laufender Vergleich) ist promotet (hängt jetzt auch an design-system-001,
  Styleguide-Gate), bauen mit `/agentheim:work`. Vorgeschlagen:
  `/architecture-review budgeting` (letzter Bestandsreview 07.11., seither über zehn Tasks) und
  `/architecture-review ledger` (letzter 19.11.). Deploy-Ziel 22.12.2026.

- **2026-12-05 (Ketten-Rücktest gebaut):** budgeting-f9m2x erledigt, Verifier PASS in Iteration 1, integriert in
  af982068. Zu verteilen heißt im Modell jetzt Stand am Monatsende (`MonthBalance.EndOfMonthToBeBudgeted`), für YNABs
  Zahlen ab dem Kettenende L zurückgerechnet (`endOfMonthToBeBudgeted`). Der Ein-Schritt-Rücktest nimmt diesen Stand
  als Startwert und vergleicht in YNABs Lesart (Bugfix zur Zeile `to-be-budgeted`, Regressionstest). Der Dienst
  „YNAB-Referenz“ liest zuerst `GET /months` und dann bis L (im Normalfall 28 Aufrufe je Lauf, höchstens 39), das
  Kettenende steht in der neuen Tabelle `ynab_reference_chain_end`. Neu ist der Ketten-Rücktest mit BBs Soll und
  Kassenbuch und der Zeile `control-sum` je Monat. Gate im Worktree und beim Verifier `VERIFY: PASS` (dotnet 6172,
  node 458); beim Worker fiel im ersten Lauf einmal `[fokus] Beim Fokus ist der Inhalt des Felds markiert`
  (`scripts/budget-money-tab.test.mjs`), allein und im zweiten vollen Lauf grün, beim Verifier nicht aufgetreten.
  Vom Worker entschieden (Nachtrag „Bau budgeting-f9m2x“ in ADR 0107, Prüfliste): Die Kategorie-Zeilen des
  Ketten-Rücktests vergleichen Verfügbar statt Vortrag, der Startmonat wird nicht verglichen. Ledger-README nennt den
  Aufrufer, sechs Zeilen in der Kann-Sammlung budgeting. **Nicht deployt, nicht gepusht.** Nach dem Deploy liest der
  Dienst sofort neu (eine Referenz ohne Kettenende gilt als veraltet); dann offen aus der Task [human-eye]: Im ersten
  Referenzlauf darf keine Zeile `to-be-budgeted` des Ein-Schritt-Rücktests abweichen, danach Ketten-Liste und
  Kontrollsumme mit Roman durchgehen und jede Datenlücke benennen. `/review-agents` über af982068 (review-backend,
  review-tests) ist gelaufen: Fehlte die Übernahme für das Kettenende L, schrieb der Ketten-Rücktest keine Zeile;
  L rechnet jetzt mit leerem Soll (Regressionstest), dazu vier fehlende Tests und zwei Testnamen. Gate danach
  `VERIFY: PASS` (dotnet 6177, node 458) auf `main`. Fünf weitere Zeilen in der Kann-Sammlung budgeting.
  budgeting-j5v7a (Anker) ist promotet. Dazu modelliert (Roman, 2026-12-05): Etappe 4 Punkt 3 als zwei Tasks
  nach ADR 0110, banking-import-sw1zc (Duplikatprüfung gegen das Kassenbuch im Schatten neben YNAB, in `todo/`) und
  banking-import-rw1j5 (Umstieg auf das Kassenbuch allein, Backlog bis zur Durchsicht der Vergleichsliste im
  Januar). Entschieden: Kandidaten sind alle Buchungen im Kontostand, Abweichungen in Tabelle und Log, kein
  Spiegel-Lauf vor der Prüfung. Promotet sind außerdem design-system-m4e7q (Esc im Dialog), ledger-fp4wn (Auswahl
  außerhalb des Fensters), ledger-zqst5 (Filter haften am Handy) und budgeting-vksa6 (Monat beim Ortswechsel halten,
  nachgezogen nach budgeting-ffjk9). In `todo/` liegen sechs Tasks. **Nächster Schritt:** `/agentheim:work`, danach
  budgeting-q2h9k promoten und bauen.
  Vorgeschlagen: `/architecture-review budgeting` (letzter Bestandsreview 07.11.). Deploy-Ziel 22.12.2026.

- **2026-12-05 (Verfeinerung nach der Probe):** budgeting-f9m2x (Ketten-Rücktest mit Kontrollsumme, dazu der Fix am
  Ein-Schritt-Rücktest), budgeting-j5v7a (Anker) und budgeting-q2h9k (laufender Vergleich) sind nach dem Bericht
  nachgezogen (Orchestrator mit tactical-modeler), dritter Nachtrag vom 05.12. in ADR 0107. Entschieden (Roman):
  f9m2x wird nicht geteilt; der Anker trägt den Stand am Monatsende aus der Rückrechnung ab YNABs letztem Monat und
  wird auch bei abweichender Kontrollsumme geschrieben; ein Budget-Befehl markiert die YNAB-Stände aller anderen
  Monate als veraltet; Buchungen in der Zukunft kommen nicht vor. budgeting-f9m2x ist inzwischen gebaut (Eintrag
  darüber). Im Backlog, fertig verfeinert: budgeting-j5v7a, budgeting-q2h9k (wartet auf j5v7a).

- **2026-12-05 (Probe):** budgeting-t6w3b erledigt, Verifier PASS in Iteration 1 (Formel, Kontrollsumme und Rückbau
  aus den Rohdaten nachgerechnet). Ergebnis: Die Kette aus ADR 0107 Punkt 1 ist der Stand am Monatsende, die
  Kontrollsumme trifft sie in jedem Stand. YNAB meldet je Monat den kleineren Wert aus Kette und dem, was am Ende der
  Kette frei ist (nie unter 0 gedeckelt, ein Monat im Minus zeigt sein eigenes Minus). Das erklärt den Befund aus der
  Produktion für alle 25 Monate. Empfehlung für den Anker: Stand am Monatsende aus YNABs letztem Monat
  zurückgerechnet, die Kontrollsumme als Selbstprüfung. Bericht
  `research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`, zweiter Nachtrag vom 05.12. in ADR 0107. Das
  Test-Budget gleicht dem Ausgangszustand. **Offen für Roman:** Bestätigung des Startwerts für den Anker. **Nächster
  Schritt:** budgeting-f9m2x, budgeting-j5v7a und budgeting-q2h9k mit dem Bericht nachziehen
  (`/agentheim:modeling`), dann promoten und bauen. Deploy-Ziel dafür bleibt der 22.12.2026.

- **2026-12-05 (nach dem Deploy):** Der Dienst „YNAB-Referenz“ (budgeting-r6c4t) lief in der Produktion zum ersten
  Mal: 25 Monate gelesen, Ein-Schritt-Rücktest gerechnet. Alle Kategorie-Zeilen sind gleich. In jedem Monat weicht
  genau eine Zeile ab, immer Zu verteilen: YNAB meldet abgeschlossene Monate als 0, nur der laufende trägt einen
  Wert. Deutung (nicht belegt): YNAB zeigt je Monat nur, was auch kein späterer Monat verbraucht. Folge: YNABs
  Monatswert taugt weder für den Ein-Schritt-Vergleich noch als Startwert des Ankers. Entschieden (Roman): eine Probe
  im Test-Budget zuerst (budgeting-t6w3b, in `todo/`), BB zeigt vergangene Monate wie YNAB. Nachtrag in ADR 0107.
  budgeting-f9m2x (Ketten-Rücktest), budgeting-j5v7a (Anker) und budgeting-q2h9k (laufender Vergleich) tragen den
  Befund und warten im Backlog auf den Bericht der Probe. **Nächster Schritt:** `/agentheim:work budgeting-t6w3b`,
  danach die drei Tasks nachziehen und promoten. Termin unverändert: Punkt 1 der Etappe 4 vor dem 31.12.2026.

- **2026-12-05 (mittags):** Work-Lauf, zwei Wellen, dazwischen `/review-agents` (review-frontend, review-design,
  review-tests) mit Fixes auf `main` (Override C). Erledigt: budgeting-baw01 (Leiste Monatserster: Feld „verteilen“
  zeigt bei Minus den Betrag rot mit „ausgleichen“ und öffnet „Minus ausgleichen“, neuer Kachel-Zustand `TileAlert`;
  PASS in Iteration 1), ledger-k7e3s (Durchgehen: nach „Aufteilen“ auf der Karte führt jeder Ausgang des Split-Editors
  zur Karte, das Detail schließt mit; PASS in Iteration 1), infrastructure-r3k7w (Remoting-Rundreise gegen den echten
  Server für jede Typform der Verträge über `src/Client/RemotingProbe.fs`, ADR 0109; kein Fehler im Kompilat gefunden,
  Gegenprobe ohne SimpleJson-Patch macht alle Fälle rot; PASS in Iteration 2), design-system-r7kfe (ungültige
  Betragsfelder mit rotem Rand, Sweep-Invariante 14 für jedes Feld mit `aria-invalid`; PASS in Iteration 2). Beide
  FAILs in Iteration 1 betrafen nur README-Sätze (Regel ohne Vermerk „nur Prosa“; „ohne Schütteln“ für alle Aufrufer,
  obwohl der Betragsfilter schüttelt), der Code blieb jeweils unverändert. Review-Fixes zu Welle 1 (b7f18484,
  98694fdf, 5f4b69ef): nach dem Speichern von der Karte lädt keine Historie mehr, die rote Kachel ist beim
  Monatswechsel gesperrt wie der Kopf-Knopf, die Rundreise belegt auch eine gefüllte Liste im Anfrage-Record. Danach
  `/review-agents` über design-system-r7kfe (b30f7fba, e3ed5fdc): Invariante 14 meldet auch eine Fehlerklasse ohne
  `aria-invalid` und ein Feld ohne Rand und läuft am Ende des Laufs, `/styleguide` zeigt das ungültige Hero-Feld auch
  mit roten Ziffern. Entschieden (Roman): Tastaturfokus am ungültigen Feld mit 3 px Ring wie der Akzentring
  (d59d4d4a). Letzter Code-Stand d59d4d4a, Gate dort VERIFY: PASS (dotnet 6145, node 458). **Deployt** auf Romans
  Anweisung (2026-12-05, ff454f98): alle Container healthy, Egress-Probe bestanden. Das Deploy-Remote stand schon auf
  ff6e3c27, dessen Bau am Morgen gescheitert war; damit läuft jetzt auch alles seit dem 03.12. Offene in der Produktion (infrastructure-v8f6m, budgeting-r6c4t mit dem Dienst
  „YNAB-Referenz“, budgeting-n4k8s, ledger-w3n8d, infrastructure-kjbhs). Nicht nach GitHub gepusht. Die Empfehlung „infrastructure-r3k7w vor dem Deploy“ ist erfüllt. Prüfliste, Gruppe „Gebaut 05.12.“: sechs Punkte,
  darunter die Entscheidung, ob die Testhilfe `RemotingProbe.fs` im ausgelieferten Bündel bleibt. Hinweise zum Deploy
  aus dem Eintrag darunter gelten weiter (`npm ci` nach dem Holen, neuer Service Worker, Liste des
  Ein-Schritt-Rücktests). Nächster Schritt danach wie bisher: budgeting-f9m2x und budgeting-j5v7a nachziehen und
  promoten. `todo/` ist leer.

- **2026-12-05:** Deploy vom Morgen scheiterte im Docker-Bau (FS0243 im `postinstall` von vite-plugin-fable 0.2.1 mit
  SDK 10.0.404), die Produktion blieb auf dem alten Stand. infrastructure-v8f6m (Client-Bau ohne Installationsskripte)
  gebaut, Verifier PASS in Iteration 1, integriert in 866fee46: vite-plugin-fable 0.6.1, Vite 8.4.1, Fable 5.21,
  Feliz 3.4.0, Tailwind 4.3.5; Frontend-Stufe des Dockerfiles auf dem Microsoft-SDK-Image mit Node per apk und
  `npm ci --ignore-scripts`; Wächter `scripts/client-build-ohne-installskripte.test.mjs`. Entschieden (Roman): eine
  Task ohne Notbehelf, Microsoft-Image für beide Stufen, Wächter plus einmaliger Docker-Bau als Beleg. Zwei Brüche des
  neuen Kompilats behoben (ADR 0108): `src/Client/UrlRouter.fs` ersetzt `React.router` aus Feliz.Router 4.0.0 (im
  Kompilat `throw 1`, leere App), `scripts/simplejson-list-fix.mjs` lässt Fable.SimpleJson Liste und Option wieder
  richtig serialisieren (sonst scheitert jede Remoting-Anfrage mit Liste oder Option). Bildvergleich alt gegen neu auf
  fünf Routen ohne Abweichung. Gate VERIFY: PASS (dotnet 6132, node 447), Docker-Bau lokal mit SDK 10.0.404 durch.
  **Nicht deployt, nicht gepusht.** Vor dem Deploy empfohlen: infrastructure-r3k7w (Remoting-Rundreise gegen den
  echten Server für Liste in der Anfrage, Map, Set, Result, int64; liegt im Backlog) und `/review-agents`
  (review-frontend, review-tests) über 866fee46. Nach dem Deploy: App am Handy und PC öffnen (neuer Service Worker,
  Hinweis „Neue Version“), eine Buchung aufteilen und eine Kategorie ändern; der Dienst „YNAB-Referenz“ aus
  budgeting-r6c4t läuft an, danach die Liste des Ein-Schritt-Rücktests mit Roman durchgehen. `main` braucht nach dem
  Holen einmal `npm ci`. Die Vermerke „Nicht deployt“ weiter unten bei infrastructure-wn83c, budgeting-ejezq,
  banking-import-gjm4f und ledger-t7k2w sind überholt: laut Roman (2026-12-05) sind sie deployt. Nächster Schritt
  danach wie bisher: budgeting-f9m2x und budgeting-j5v7a nachziehen und promoten. `todo/` ist leer.

- **2026-12-04 (Nacht):** Erste Welle von Etappe 4 Punkt 1, alle drei Verifier PASS in Iteration 1.
  budgeting-n4k8s (Probe im Test-Budget): Minus auf Uncategorized am Monatsende senkt Zu verteilen des Folgemonats
  (belegt), ein Plus wird vorgetragen (neu), Uncategorized zählt mit Vorzeichen in die Summe Verfügbar (Korrektur);
  Nachtrag ADR 0107, Bericht `research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`. Der Conductor hat
  budgeting-r6c4t während des Laufs nachgezogen (Abschnitt „Nachtrag aus der Probe“ in der Task). ledger-w3n8d: zwei
  Abfragen im Kassenbuch, noch ohne Aufrufer. budgeting-r6c4t: Kette, Dienst „YNAB-Referenz“ (liest nur, 25 Monate,
  einer je 30 s), Ein-Schritt-Rücktest nach `budget_balance_comparisons`; die Budget-Seite ändert sich nicht. Danach
  `/review-agents` (review-backend, review-tests): kritische Lücke geschlossen (kein Test belegte, dass der Start die
  neuen Tabellen anlegt), Lauf ohne Monat jetzt im Log, Konsistenzprüfung nur über gerechnete Felder. Gate VERIFY:
  PASS (dotnet 6132, node 434). **Nicht deployt.** Nach dem Deploy (Ziel 12.12.) die Liste des Ein-Schritt-Rücktests
  mit Roman durchgehen ([human-eye] in budgeting-r6c4t). Nächster Schritt: budgeting-f9m2x und budgeting-j5v7a nach
  dem Bericht der Probe nachziehen und promoten. `todo/` ist leer.

- **2026-12-04 (später Abend):** ledger-t7k2w erledigt (Roman nach Vergleich von sechs Varianten): keine Tagesköpfe
  und keine Tagessumme mehr. Am PC steht bei Sortierung nach Datum das Datum nur in der ersten Zeile eines Tages, eine
  1-px-Linie (`ListRoles.dayLine`) trennt die Tage; am Handy ist die Liste flach mit Datum vorn in Zeile 2. Nachtrag
  zu ADR 0049 Punkt 8. Verifier PASS in Iteration 2 (Iteration 1: README-Absatz „Liste.“ nicht nachgezogen, vom
  Conductor von Hand gesetzt). Danach `/review-agents` (frontend, design, tests): gelöschte Zeile beginnt immer in der
  Spalte Payee (Regressionstest), Tagesgrenze als DS-Token, pnjz3-Fall für `tableDayRows`. Gate VERIFY: PASS
  (dotnet 6083, node 434). **Nicht deployt.** Offen für Roman: Blick auf die Liste am PC ([human-eye]). Die beiden
  Tasks in `todo/` (ledger-w3n8d, budgeting-r6c4t) kamen aus einer parallelen Sitzung und liefen hier nicht mit.

- **2026-12-04 (Termin):** Roman hat das YNAB-Abo gekündigt. Ab dem 2. Februar 2027 ist YNAB nicht mehr nutzbar,
  letzter Tag ist der 1. Februar (Kontoseite bei YNAB, Bild von Roman). „YNAB abschalten“ hat damit einen Termin, die Vision trägt eine Revision. Die Bestandsaufnahme, was
  heute ohne YNAB nicht läuft, steht im neuen Abschnitt „Etappe 4 · Ohne YNAB“. Termin und Umfang hält ADR 0106
  fest (Roman: ein Report, kein eigener Abgleich-Schritt, keine ETF-Bewertung bis zum Termin, kein Kreditkartenkonto,
  keine geplanten Buchungen). Die Reihenfolge ist ein Vorschlag des Conductors. Nichts gebaut. Aus Etappe 3 offen:
  Schnitt 10 Teil D (budgeting-wnkgj) und Schnitt 11 (design-system-x1abn, Logo), beide ohne Bezug zum Termin.
  Etappe 4 Punkt 1 (Vortrag und Zu verteilen selbst rechnen) ist verfeinert und von Roman bestätigt: ADR 0107 mit
  Nachtrag. In `todo/`: ledger-w3n8d und budgeting-r6c4t. Im Backlog, fertig verfeinert, bis die Vorgänger erledigt
  sind: budgeting-f9m2x, budgeting-j5v7a, budgeting-q2h9k (dann nur noch promoten). Punkt 1 muss vor dem 31.12.2026
  laufen. Nächster Schritt: `/agentheim:work` über ledger-w3n8d, budgeting-r6c4t und die Probe budgeting-n4k8s
  (von Roman freigegeben, schreibt nur ins Test-Budget).

- **2026-12-04 (spätabends):** `learn` zum zweimal aufgetretenen sudo-Fehler im Deploy-Setup (19d87b0a, 202cc3a9),
  freigegeben von Roman, direkt modelliert und gebaut: infrastructure-kjbhs, Wächter `scripts/no-sudo.test.mjs`
  (kein sudo in `scripts/` rekursiv und `compose.yaml`, auch `/usr/bin/sudo` und `"sudo"` als Argument),
  `setup-deploy-remote.sh` ohne sudo-Fallbacks. Verifier PASS in Iteration 1, danach `/review-agents` (review-tests),
  Fixes auf `main`. Gate VERIFY: PASS (dotnet 6084, node 433). **Nicht deployt.** Kann-Sammlung infrastructure: Layout-Sweep
  in den ING-Einstellungen bei 412 px einmal rot im vollen Gate, allein grün. `todo/` ist leer.

- **2026-12-04 (Abend):** Vor der Welle `/review-agents` über 202cc3a9 (Setup ohne sudo, infrastructure-kdrft):
  Regressionstest `scripts/setup-deploy-remote.test.mjs` mit Stellvertretern für ssh, scp und sudo (296f21d2). Eine
  Welle mit zwei Tasks, beide Verifier PASS in Iteration 1. budgeting-ejezq (Bug von Roman: Jahrestarget
  Unfallversicherung stand ein Jahr auf „erfüllt“ mit 0 € auf der Kategorie): Die Periode eines Targets mit
  Fälligkeit beginnt jetzt im späteren von Anlegemonat und Monat nach der vorigen Fälligkeit (Entscheidung Roman nach
  dem Befund, dass YNAB das Datum jedes Jahr weiterschiebt; F3 verlangt bewusst mehr als YNAB), Nachtrag ADR 0084.
  infrastructure-wn83c: Netz `fints` ist `internal`, der Sidecar erreicht nur über den Egress-Proxy
  `budgetbuddy-fints-egress` (tinyproxy) `fints.ing.de:443`; der Deploy baut den Proxy, startet Tailscale nach einem
  Netzwechsel neu und prüft den Egress mit `scripts/fints-egress-probe.sh`. Danach `/review-agents` (review-tests,
  review-backend): Compose-Wächter prüft Image, volumes, command, entrypoint des Proxys, Doc-Kommentare zum
  Periodenbeginn nachgezogen. Letzter Code-Stand 2e144157, Gate VERIFY: PASS (dotnet 6084, node 428). **Nicht
  deployt.** Beim Deploy: Tailscale startet einmal neu; Compose-Version auf docker-host ungeprüft (legt sie das Netz
  `fints` nicht neu an, endet der Deploy mit Exit 1 aus Probe (a)). Prüfliste nach dem Deploy: Unfallversicherung im
  Dezember 2026 mit Fehlbetrag 305,81 € minus Zugewiesen; andere Jahrestargets zeigen jetzt Fehlbeträge, Targets
  anwenden verlangt mehr. Offen für Roman: `learn` zum zweimal aufgetretenen sudo-Fehler im Deploy-Setup (19d87b0a,
  202cc3a9). Nächste Kandidaten: design-system-x1abn (Logo), budgeting-wnkgj (Budget Teil D). `todo/` ist leer.

- **2026-12-03 (Abend):** Eine Welle, danach `/review-agents` mit Fixes auf `main`. Erledigt:
  banking-import-gjm4f (Farben bei unsicherem Ausgang: „Der Abruf läuft noch.“ blau, fehlende Antwort in den Karten
  Comdirect und Sync und bei „Bank trennen“ gelb, Ablehnung rot; ein auf dem anderen Gerät abgebrochener Abruf öffnet
  das geschlossene Sheet nicht, der Satz steht beim nächsten Öffnen), PASS in Iteration 1. infrastructure-h4q8n
  (Expecto-Hänger): Ursache per Stackdump gefunden, Verklemmung zwischen der Sperre von Console.Out und Expectos
  Puffer-Sperre, behoben in `src/Tests/Main.fs`; dazu Zeitgrenze 15 min für den Expecto-Schritt (`BB_EXPECTO_TIMEOUT`),
  PASS in Iteration 2 (Iteration 1: Regressionstest unter `dotnet test` rot). Review-Fixes: „Ansehen“ beendet den
  wartenden Satz, Phasentabelle für `fetchInFlight`, Aufzählung mit Abbruch auf anderem Gerät, blauer Hinweis mit
  Abstand wie der gelbe, Konsolen-Test im Gate streng. Roman: Satz bei fehlender Antwort auf „Trennen“ jetzt „Die
  Verbindung kann trotzdem getrennt sein, BB liest den Stand neu.“ Letzter Code-Stand 831f4f3b, Gate VERIFY: PASS
  (dotnet 6078, node 399). **Nicht deployt**, Deploy-Hinweise vom Nachtlauf gelten weiter. Offen für Roman: Regel
  „Wächter nach 20 min“ in CLAUDE.md lockern, jetzt wo das Gate selbst abbricht; Prüfliste: blauer und gelber Kasten im
  Sheet bei 412 px unterscheidbar. Nächste Kandidaten: infrastructure-wn83c (Egress-Regel für den Sidecar),
  design-system-x1abn (Logo), budgeting-wnkgj (Budget Teil D). `todo/` ist leer.

- **2026-12-03 (Vormittag):** Bestandsreview banking-import abgearbeitet, zwei Wellen, nach Welle 1 `/review-agents`
  mit Fixes auf `main` (Override C). Erledigt, alle Verifier PASS in Iteration 1: banking-import-bf3v9 (Sheet
  „Abrufen“ folgt einer laufenden Sitzung statt zu hängen; Karte Comdirect und Sync binden Test, TAN und Speichern an
  Laufzustände, keine zweite Push-TAN mehr), banking-import-c7y43 (nur feste deutsche Fehlersätze nach außen, Text der
  Ausnahme ins Server-Log), banking-import-j1jy8 (Tests für die README-Invarianten Konto-Id, Transaktion, Endstand),
  banking-import-kksz1 (tote Typen und tautologische Tests weg), banking-import-kqj13 (Karten Comdirect und Sync nach
  dem Muster der Karte ING: „Nicht eingerichtet“ gelb, Sync-Kopf ohne „Verbunden“, Zeitraum als Auswahl 7 bis 90 Tage,
  „Ich habe bestätigt“, „Erneut versuchen“, Rückfrage „Bank trennen“ als DS-Block). Review-Fixes: gegenseitige Sperre
  von „Zugangsdaten speichern“ und „Verbindung testen“, `IsBusy` statt `disabled` (neu `Form.submitButtonBusy`),
  Nachlesen bei fehlender Antwort auf „Automatisch abrufen“, „läuft noch“ hält „Neue Version“ nicht zurück. Neue
  Task infrastructure-h4q8n (Expecto hängt unter Last ohne Ausgabe, dreimal beobachtet). Letzter Code-Stand dcd4b2a7,
  Gate grün (Verifier kqj13 auf dem kombinierten Stand: dotnet 6065, node 393). **Nicht deployt**, die Deploy-Hinweise
  vom Nachtlauf darunter gelten weiter. Rückfragen aus dem Review entschieden und als banking-import-gjm4f
  (Farben bei unsicherem Ausgang) in `todo/`: „läuft noch“ blau, „Antwort fehlt“ gelb, fremder Abbruch öffnet das Sheet
  nicht. Offen aus dem Nachtlauf: Kontowahl am Handy, ING-Sperre im Sheet, Ergebnis-Kopf, PC-Toast. `/review-agents` für Welle 2 lief danach (24c0ec37): Rückfrage
  „Bank trennen?“ ohne Zeitlimit, Sperren bei offener Rückfrage, Layout-Invariante misst Schieberegler; Gate auf
  `main` 7c9bc815 grün (dotnet 6065, node 394). Neue Regel in CLAUDE.md: Hintergrundläufe mit Wächter (20 min),
  nachdem das Gate 3 h 51 min hing; infrastructure-h4q8n (Zeitgrenze im Gate) liegt in `todo/`. Nächste Kandidaten: banking-import-gjm4f, infrastructure-h4q8n,
  infrastructure-wn83c (Egress-Regel für den Sidecar), design-system-x1abn (Logo), budgeting-wnkgj (Budget Teil D).

- **2026-12-03 (Nachtlauf):** ING fertig für den Deploy. Zwei Wellen, nach jeder `/review-agents` mit Fixes auf
  `main` (Override C). Erledigt, alle Verifier PASS in Iteration 1: banking-import-n4z2a (Karte ING in den
  Einstellungen nach der Skizze: Zugangsdaten, Verbindungstest, Konten mit YNAB-Ziel und Stichtag, Sperrhinweis;
  „Automatisch abrufen“ für beide Banken oben in Sync-Einstellungen), banking-import-kxjj1 (Sheet „Abrufen“ mit einer
  Zeile je Bank, Meldung „ING nicht abgerufen“ mit „Ansehen“, Kopfzeile „Import: ING … · Comdirect …“, „Zu tun“-Eintrag
  „ING-Abruf gesperrt“), banking-import-q7vd2 (confirmTan steht vor der Anmeldung schon auf „Abruf läuft“),
  ledger-t4rk8 (Betrag eines Übertrags in BB ändern, die Gegenbuchung zieht nach; mit Tracking-Konto bleibt gesperrt),
  infrastructure-rm6zb (Gate-Wächter gegen Formatangaben in interpolierten Strings). Wichtige Review-Fixes: „Erneut
  senden“ an einem Übertrag prüft die Gegenbuchung; ein Abbruch während confirmTan mit Ausnahme endet als „Abruf
  abgebrochen.“; die Karte ING zeigt nach „Konten speichern“ die gesendeten Konten; Server-Sätze sagen „Passwort“ statt
  „PIN“; `Input.text` zeigt im Fehlerzustand überall den roten Rand; späte Antworten setzen Stand und Sperre in der
  Übersicht nicht mehr zurück. Dazu ein wackelnder Gate-Test behoben (96c6a5f4). Letzter Code-Stand 733efc23, Gate dort
  VERIFY: PASS (dotnet 6040, node 393). **Nicht deployt.** Vor dem Deploy: owner-run-Schritte aus infrastructure-kdrft
  (Prüfliste Gruppe 26). Nach dem Deploy in der Karte ING Zugangsdaten eingeben, „Verbindung testen“, Konten wählen;
  dann YNABs eigene ING-Verbindung abschalten. Offene Rückfragen (Prüfliste): Kontowahl am Handy Dropdown oder Sheet;
  Farbe „Nicht eingerichtet“ in beiden Karten; ING-Sperre im Sheet rot oder gelb; Ergebnis-Kopf größer als
  Sheet-Titel; PC-Toast mit „Ansehen“ nach 5 s weg. Nächste Kandidaten: infrastructure-wn83c (Egress-Regel für den
  Sidecar), design-system-x1abn (Logo), budgeting-wnkgj (Budget Teil D). `/architecture-review banking-import` lief
  danach (904787c4), die Gruppen G1 bis G5 sind am Vormittag gebaut.

- **2026-12-02:** Work-Lauf über die ING-Kette (banking-import-r28hx), fünf Wellen, nach jeder Welle `/review-agents`
  mit Fixes auf `main` (Override C, Roman). Erledigt, alle Verifier PASS: banking-import-xhvs8 (FinTS-Sidecar),
  budgeting-z3we7 (Pausieren in Targets anwenden), banking-import-qtta4 (Abruf quellneutral), banking-import-pg8ba
  (CAMT-Leser und ING-Schlüssel, ADR 0105), ledger-jebte (`EntryImportedFromIng`), banking-import-jjwms
  (ING-Einstellungen im Server), infrastructure-kdrft (Sidecar im Compose und Deploy), banking-import-pf5n2 (ING-Abruf
  je Konto, PASS in Iteration 3 nach zwei README-FAILs, daraus die CLAUDE.md-Regel „README-Deltas beschreiben das
  heutige Produktionsverhalten“), banking-import-t7adz (ein Abruflauf für beide Banken, ADR 0103: „Abrufen“ und der
  automatische Abruf holen erst die ING, dann Comdirect), banking-import-qyasr (Netz „Bei der ING geändert?“).
  Entschieden (Roman): `IngLoginGate` merkt Ablehnungen auch im Speicher; laufende Zeile in der Targets-Vorschau
  `opacity-60`; bis banking-import-kxjj1 hängt „Abrufen“ das Problem einer Bank als Satz an das Ergebnis im Sheet.
  Wichtige Review-Fixes: nach unklaren Fehlern kein zweiter Anmeldeversuch bei der ING im selben Lauf; ein
  abgebrochener Abruf endet in der Historie `Failed` „Abruf abgebrochen.“ mit dem Ergebnis der ING. Letzter Code-Stand
  270b0fe3, Gate dort VERIFY: PASS (dotnet 5977, node 384). **Nicht deployt.** Offen für Roman vor dem Deploy:
  owner-run-Schritte von infrastructure-kdrft (Hook erneuern, `FINTS_PRODUCT_ID` in die `.env` des Hosts, DB sichern,
  beide Container `healthy`, `bb-bot` im Netz, Liste im Outcome der Task). Nach dem Deploy holt BB die ING noch nicht: Zugangsdaten und Importkonten lassen sich erst mit
  banking-import-n4z2a (Karte ING in den Einstellungen) eingeben. Danach YNABs eigene ING-Verbindung abschalten,
  sonst warten Doppelte als unsichere Duplikate. Rollback auf ein älteres Image geht nicht mehr, sobald ein `EntryImportedFromIng`
  geschrieben ist. Ergebnis im Sheet zeigt das Problem einer Bank, der Toast bei geschlossenem Sheet noch nicht
  (Rückfrage an Roman offen). Nächste Kandidaten im Backlog: banking-import-n4z2a (zuerst, ohne sie keine ING), banking-import-kxjj1 (Ergebnis und Übersicht je Bank),
  infrastructure-wn83c (Egress-Regel für den Sidecar). Vorgeschlagen:
  `/architecture-review banking-import` (21 erledigte Tasks, noch nie ein Bestandsreview).

- **2026-12-01:** budgeting-pb4wf (Fehlbetrag ohne Weggeschobenes) gebaut. Anlass: Beate (Target 60 €/Monat) zeigte
  nach 606,75 € Verschieben „fehlt 666,75 €“. Entschieden (Roman): Bei Monatlich und Wöchentlich erhöht Geld, das in eine
  andere Kategorie verschoben wird, den Fehlbetrag nicht, BB weicht hier bewusst von YNAB ab (Nachtrag ADR 0084 Punkt
  7). Mit dem Orchestrator verfeinert: **Weggeschoben** liegt in der Monatsfaltung (`MovedAway`, `ConfirmedMovedAway`)
  und folgt dem Soll bei Rückschreibung, Zurückziehen, Beobachtung und Übernahme. Verifier PASS in Iteration 1,
  integriert in 2c181d6b. Nebenbei: zwei Tests in `LedgerReviewClientTests` waren seit dem 1.12. auch auf `main` rot
  (festes Novemberdatum gegen `DateTime.Today`), repariert. Review-Lauf (review-backend, review-tests), 5 Funde behoben
  in 0a3ff388..95c33aa9, darunter ein fehlender Test für Zurückziehen nach geschriebener Verschiebung. Gate auf
  95c33aa9: VERIFY: PASS (dotnet 5716, node 360). **Deployt** auf Romans Anweisung (2026-12-01, 9bdb7f54, über Tailscale, weil docker-host unter 192.168.178.138 nicht antwortete). Neu im Backlog: budgeting-z3we7 (Pausieren in
  Targets anwenden, braucht eine Skizze). Offen für Roman: nach dem Deploy im Tab Historie von Beate prüfen, ob die
  606,75 € als BB-Verschiebung stehen (sonst greift der Fix für diesen Fall nicht). Vorgeschlagen:
  `/architecture-review budgeting` (22 erledigte Tasks seit dem letzten Bestandsreview).

- **2026-11-30:** budgeting-q8m4z (Minus in „Zu verteilen“ ausgleichen) gebaut, von der Skizze bis zum Review:
  Eintrag ganz oben in „Zu tun“, Kopf-Knopf „Ausgleichen ›“ auf der Budget-Seite, Sheet und Panel mit Betragsfeld je
  Kategorie, Sammelbefehl `assignMany` mit Rückgängig für den ganzen Lauf (ADR 0104, `AssignmentChangedInBb` Version 2
  mit `Lines`). Verifier PASS in Iteration 3 (Iteration 1: Felder, Texte, Sheet-Höhe, „Rest“ gegen die Skizze; Iteration
  2: Doku der neuen DS-Bausteine), integriert in fb1633df. Review-Lauf mit allen vier Agents, 36 Funde behoben in
  80061255..952d2a43, darunter: Antwort eines geschlossenen Laufs landete beim nächsten, unklarer Ausgang hieß „Nicht
  zurückgenommen“, fehlende Handler-Tests (Sperre je Monat, Id in anderem Monat), rote Feldkante. Entschieden (Roman):
  Erfolgszeile nach DS-Regel (nur ✓ grün). Neues Ticket design-system-r7kfe (Input.Error ohne roten Feldrand). Gate auf
  952d2a43: VERIFY: PASS (dotnet 5699, node 360). **Deployt** auf Romans Anweisung (2026-11-30, 02beb5ac). Offen für Roman: [human-eye] am Galaxy
  S25 Ultra (Feldwechsel ohne Schließen der Tastatur, Zifferntastatur ohne Minus); die ING-Kette (banking-import-xhvs8,
  pg8ba, qtta4 bereit) wartet auf einen eigenen Lauf.

- **2026-11-21 nachmittags:** Zweiter Work-Lauf (Romans Auftrag „1 und 4“), beide Verifier PASS in Iteration 1:
  budgeting-ffjk9 (Nachziehen beim Öffnen: Budget-Seite und Übersicht zeigen sofort BBs Stand und gleichen danach still
  mit YNAB ab, 66f4ee27) und infrastructure-q8f3n (Gate ohne Flakes, 96c5f8a8: BankImport-Listen schrieben außerhalb der
  DB-Gruppe ins Kassenbuch, AC14 prüft den Zugriffsplan statt einer Wanduhr, Design-System-Export verlor seinen
  Modal-Klick an den Geisterklick-Schutz, Layout-Sweep maß mitten im weichen Scrollen; fünf PASS, zwei unter Last).
  Review-Lauf mit allen vier Agents, 19 Funde behoben in 810c4964..d958f655, darunter: eine späte Antwort des
  Nachziehens nahm eine frisch gesetzte Pause oder ein Target zurück, die Übersicht übernahm eine überholte Antwort.
  Entschieden (Roman): der Hinweis „YNAB-Stand von …“ nennt „gestern“ oder das Datum, wenn der Stand nicht von heute
  ist (Nachtrag ADR 0101 Punkt 8). Gate auf d958f655: VERIFY: PASS (dotnet 5618, node 358). **Deployt** auf Romans
  Anweisung (2026-11-21, 648fa30c): alles vom 21.11., also sbbh8, cyd1t, nyx75, m5pqn, yx51n, ffjk9 und q8f3n samt
  Review-Fixes. Prüfpunkte und Fragen in der BB Prüfliste (Gruppen 20 bis 22). Offen für Roman: [human-eye] ledger-cyd1t (Aufteilen auf der Karte) und budgeting-nyx75 (Kategorie-Gruppe
  deaktivieren) am Gerät; banking-import-y7m4r (FinTS-Sonde); Produktfragen in der Kann-Sammlung budgeting („Neu laden“
  außer Sicht in Targets prüfen, zwei Hinweise übereinander). Vorgeschlagen: `/architecture-review budgeting` und
  `/architecture-review ledger` (je 20 erledigte Tasks seit dem letzten Bestandsreview).

- **2026-11-21:** Work-Lauf über Nacht (Roman offline), alle Verifier PASS: ledger-sbbh8 (Durchgehen neueste zuerst; die
  Entscheidung „älteste zuerst“ vom 2026-11-11 ist damit am 2026-11-20 geändert), ledger-cyd1t (Aufteilen auf der Karte,
  Skizze Version 4), budgeting-m5pqn (Budget-Monat aus BB, ADR 0101 Teil 1, PASS in Iteration 3: zweimal veraltete
  README-Sätze, dabei fiel der Hinweis „Abweichung Kassenbuch/YNAB“ aus, jetzt Vergleich mit `ActivityInYnab`),
  budgeting-nyx75 (Kategorie-Gruppe deaktivieren, Skizze Version 4), budgeting-yx51n (Budget-Rahmen aus BB, ADR 0101
  Teil 2). Review-Lauf mit allen vier Agents, Funde behoben in 52e62aa5..a0c70fff (darunter: Wisch und Abflug im
  Durchgehen beachteten die Sperre von „Später“ nicht), dazu der Gate-Flake `targets-pruefen-nicht-neu-gelesen`
  behoben (9c5b15da). Gate auf 9c5b15da: VERIFY: PASS (dotnet 5583, node 358). Nicht gepusht, nicht deployt.
  Deploy zusammen mit budgeting-ffjk9 (seit dem Nachmittag erledigt, siehe oben).

- **2026-11-20 abends:** Romans Prüfliste zu ledger-vf5h6 (Gruppen 14 bis 19) durch, ein Fund: „Letzte rückgängig“
  in der Endansicht des Durchgehens gestrichen (af561401, deployt). Gate schneller: Layout-Sweep nur noch bei 412 und
  1440 px (39cb9ce6, Romans Entscheidung), infrastructure-x7p2e (Expecto 29,5 statt 65 s, DB-Listen als eine Gruppe,
  ADR 0100, 652298b7, Verifier PASS in Iteration 1). Review-Lauf fc632ba8..0d446553: 17 Funde behoben in 85757ce1,
  faa2ea33, f8495c4f. Gate auf f8495c4f: VERIFY: PASS (dotnet 5495, node 357), ganzes Gate rund 6 statt 7,5 min.
  Nicht gepusht. Nur af561401 ist deployt, der Rest betrifft Tests. Offen: banking-import-y7m4r (FinTS-Sonde, mit
  Roman), `/architecture-review ledger` vorgeschlagen.

- **Etappe 1 · Bedeutungen:** erledigt, 5 von 5 (Skizze und Prototyp, Layout-Sweep, Muster im
  Styleguide, Designwert-Tests aufgeräumt, Palette 2 im Token-Layer). Romans Blick auf dak16 neben
  dem Prototyp: freigegeben (2026-11-08). Entschieden (Roman, 2026-11-08): Fokusring, Textlinks und
  Marke im Akzent, gescheiterter Push bleibt Gelb (Nachtrag ADR 0087).
  Panel ab 1024 px (Roman, 2026-11-07).
- **Etappe 2 · Lücken schließen:** erledigt, 8 von 8. Neu (2026-11-09): ledger-z6sya (Buchung
  löschen im Detail, mit Rückgängig, cceec154) und ledger-m7mye (Betrag bearbeiten im Detail, 5d569c6f),
  beide nach ADR 0092; Review 3ec60cf9..9437d630 mit Fixes 5019a9e7..1b3187f4 (unter anderem doppelte
  Neuanlage nach halbem Split-Ersatz behoben). Romans Blick auf beide am Handy und PC (2026-11-10): passt;
  Abweichungen roter Grund, Höhe und Position des Lösch-Knopfs und Modal-Hintergrund angenommen. Leerer
  Betrag als Meldung am Feld statt Toast: ledger-q42pg. Bank-Referenz nach Betragsänderung per Test belegt,
  im Alltag beim nächsten Import auf Duplikat achten. Folge-Spike ledger-m7a9q (Betrag eines Übertrags per Update) im
  Backlog, danach kann die Sperre für Überträge fallen. ledger-nb4tv (ETF-Konto und Abgleich) nach
  Etappe 3 verschoben (Roman, 2026-11-10).
  Deployt (2026-11-10, 2ef30650): ledger-m7k2d, ledger-z6sya, ledger-m7mye.
- **Etappe 3 · Ein Produkt:** in elf Schnitte geteilt (Roman, 2026-11-11). 8 erledigt (8 Kassenbuch ordnen, siehe Work-Lauf 2026-11-14/15 unten, deployt 2026-11-15, ec65f450; 6 categorization-n3sxw mit ledger-hg5m5, 7 ledger-ea70s, siehe Work-Lauf 2026-11-13/14 unten; deployt 2026-11-14, aa831f67), davon 1 design-system-k6kfw, 2 ledger-s1weh
  (beide deployt), 3 budgeting-w9yt4 (Angepinnte Kategorien, 8c19a2d6), 4 banking-import-d0fey (Import direkt, ADR 0093, 49c5c6ed)
  mit ledger-r7h2w (wartendes Duplikat übernehmen oder verwerfen, 1da42240), ledger-fxt09 (Payee ändern, 0f04e1ea) und
  banking-import-t4raw (automatisch abrufen, Vorgabe an, 0e880d41), 5 ledger-v6s7c (Durchgehen, b542fd8f). Work-Lauf
  2026-11-12 nachts, Roman offline: alle Verifier PASS (w9yt4, d0fey, v6s7c in Iteration 2), zwei Review-Läufe mit Behebung
  (9d65b471..49c5c6ed: 45 Funde, darunter Import-Push ohne Schreib-Sperre; 12ab0f60..b542fd8f: 28 Funde, darunter ein
  schräger Scroll, der als Wisch „Passt“ auslöste). Gate auf d5e1c972: VERIFY: PASS (dotnet 4751, node 316). Nicht gepusht,
  nicht deployt. Entschieden (Roman, 2026-11-11): wartende Duplikate im Kontostand mitgezählt, Abruf im Intervall mit
  Vorgabe an, alle Funktionen der heutigen Prüfung bleiben (Regel aus der Buchung mit Schnitt 6), Durchgehen älteste zuerst
  und nach §7.14, 4 und 5 werden gemeinsam deployt.
  Romans Blick am Handy und PC (2026-11-13): siehe Eintrag unten. Bestätigt (Roman, 2026-11-13): „Ist doppelt, verwerfen“
  im Akzent, Texte „Alle“ und „Eine Push-TAN fragt es nie an.“ in den Einstellungen.
  ledger-s1weh (Übersicht mit Zu tun): Abweichungen (a) bis (c) vom Prototyp in der Task. Romans Blick am Handy und PC
  (2026-11-11): passt, (a) bis (c) und der Dialog am PC bestätigt.
  Review 400d3d68..HEAD (2026-11-11): 22 Funde behoben in c0d06204..aef32c7d, darunter Budget aus Zu tun öffnete bei wartender
  Rückkehr im gewählten statt im laufenden Monat und überholte Antworten setzten Zähler zurück. Entschieden (Roman):
  „Buchung“ auf der Übersicht am PC als Dialog (Modal ab 1024 px).
  Deployt 2026-11-11 (c82d7adf): ledger-s1weh samt Review-Fixes. Reihenfolge und Zuordnung im Abschnitt Etappe 3.
- **Laufend erledigt (2026-11-10):** ledger-mj3a9 (Bob gesperrt bei ungültigem `BOT_MAX_AMOUNT_EUR`, Nachtrag
  ADR 0068), ledger-q42pg (Feldfehler am Betrag statt Toast), ledger-m7a9q (Probelauf: YNAB zieht die Gegenbuchung
  eines Übertrags mit, Nachtrag ADR 0092); Review faa82975..HEAD mit Fixes 94573b37 und 725e7ec8. Neu im Backlog:
  ledger-t4rk8 (Betrag eines Übertrags in BB ändern, braucht Romans Entscheidungen beim Verfeinern). Danach
  design-system-ak97z (Umschalter Ausgabe/Einnahme hält die Tastatur offen, 8818ec94) mit Review 6a04edad. Deployt 2026-11-11 (6db8f57e).
- **Blick Roman (2026-11-11):** ledger-q42pg und design-system-ak97z am Handy geprüft, passt.
- **Review design-system-k6kfw (2026-11-11):** 31 Funde behoben in 010ccb03..dbc91d48, darunter „Abrufen“ startet den
  Sync erst nach dem Lesen der Sitzung (kein zweiter Start, keine zweite Push-TAN) und sichtbare Ladefehler der Konten.
  Entschieden (Roman): Schriftgrößen der Übersicht nach §7.14 (Kriterium in ledger-s1weh), Abbrechen-Pfeil im
  Sync-Ablauf in die Kann-Sammlung banking-import.
- **Blick Roman (2026-11-11):** design-system-k6kfw (Navigation mit drei Orten) am Handy und PC geprüft, passt.
- **Bestandsreview ledger (2026-11-12):** 107 Befunde, Bericht `.agentheim/knowledge/reviews/2026-11-12-ledger.md`. Gruppen G1,
  G2, G4, G5 verfeinert und in 10 Tasks gebaut, alle Verifier PASS (ct3cx in Iteration 2, f8bjm in Iteration 3): ledger-xqqnv
  (vorhandene import_id heißt angekommen, auch bei Barbuchungen), ledger-vfr4h (Sperre und Auslöser belegt), ledger-smv1s
  (Zeilen-Sperre `whenRowIdle`), ledger-sjbvc (Sammellauf in einem Feld), ledger-ct3cx (Liste behält Auswahl, Seiten und
  Scrollstand nach Spiegel-Lauf), ledger-nc708 (Historie an Ladevorgänge gebunden), ledger-ng110 (Split-Editor: offener Rest
  gelb, zu viel rot), ledger-vf6z5 (Neue Buchung mit Feldfehlern), ledger-dn4vy (Filter und Liste nach Styleguide,
  Kontrast-Invariante 10), ledger-f8bjm (Ersatz-POST mit verlorener Antwort: neue Ereignisse und Spalte `pending_replacement`,
  Nachträge ADR 0058 und 0092). Entschieden (Roman, 2026-11-12): Rest gelb/rot, 409 bei Barbuchung angekommen, ausgegraute
  Zeile in `text-muted`. Gate auf 379911b7: VERIFY: PASS (dotnet 4886, node 322). Nicht gepusht, nicht deployt. G3
  (ledger-h7de3, Fehlertexte in Ereignissen) noch unverfeinert, wartet nicht mehr.
- **Review-Lauf 9bce4247..1dcf9e83 (2026-11-12):** 4 Agents, 29 Funde behoben in 0496ce32..500aec55, darunter: Nachladen
  überschrieb neuere Zeilen, gescheitertes „Lena fragen“ verwarf eine offene Eingabe, die Kontoliste bei „Neue Buchung“
  zeigte Laden/Fehler/leer nie (FS0020, jetzt in allen Projekten ein Build-Fehler), die Aufzählung der Zeilen-Sperre stellte
  keine Antworten zu, ein offener Ersatz ohne Fehlschlag blieb gesperrt. Entschieden (Roman): gelbe Hinweise bleiben in der
  ausgegrauten Zeile, „Ersatz“-Texte passen, Toast am Handy als Ticket design-system-vf94m. Gate: VERIFY: PASS (dotnet 4899,
  node 322).
- **Deployt 2026-11-12 (ab2cf9ff):** Schnitte 3 bis 5 (w9yt4, d0fey mit r7h2w, fxt09, t4raw, v6s7c) und die zehn Tasks aus dem
  Bestandsreview ledger samt Review-Fixes. Automatischer Abruf ab jetzt an (alle 6 Stunden, bucht direkt), Migration
  `pending_replacement` (ledger-f8bjm). Health-Check grün.
- **Blick Roman (2026-11-13) auf den Deploy ab2cf9ff:** Angepinnt, Abrufen und Import, automatisch abrufen, Durchgehen,
  Auswahl und Scrollstand passen; Payee ändern, Split, Filter und ausgegraute Zeile noch ohne Rückmeldung. Ein Wisch nach links im Durchgehen zeigte
  einmal „Erst eine Kategorie wählen“, nicht reproduzierbar (Roman: wohl falsch gewischt). Neue Buchung am Handy: Memo steht
  neben dem Datum, Ticket ledger-yhemh. Keine wartenden Duplikate gesehen, dafür ein Kontostand-Fehler: ein von YNAB
  abgeglichener Übertrag (ING an Girokonto) steht im Kassenbuch doppelt, weil der Spiegel
  `matched_transaction_id` nicht liest und der Import einen Übertrag nicht als mögliches Duplikat erkennt. Ticket ledger-nkwqb
  (Geld betroffen). In YNAB ist die Buchung einmal da; Roman entfernt dort die Kategorie am Übertrag und gibt ihn frei,
  in BB wird nichts gelöscht (DELETE scheitert am 404, die Comdirect-Referenz ginge verloren). Roh dazu:
  ynab-sync-c7aag (YNABs Payee-Zuordnung überschreibt Importe), banking-import-r28hx (alle Konten per FinTS).
- **Work-Lauf 2026-11-13 (laufend):** ledger-nkwqb (Spiegel legt von YNAB abgeglichene Buchungen zusammen, Vollabruf-Generation 1,
  9f393a58) und banking-import-pknvp (YNAB-Übertrag als mögliches Duplikat beim Import, 85cf3c15), beide Verifier PASS in
  Iteration 1. Nachträge ADR 0014, 0015, 0093. Gate im Worktree über den kombinierten Stand: VERIFY: PASS (dotnet 4936, node 322).
  Probelauf gegen eine Kopie der Produktion (nur GET bei YNAB): 3 Zusammenlegungen (zwei ING-Überträge auf dem Girokonto, eine
  Barbuchung von Bob, die YNAB mit einer älteren Buchung gleichen Betrags abgeglichen hat), danach stimmen alle Kontostände mit
  YNAB. Nicht gepusht, nicht deployt.
- **Probelauf deckte Fehler auf (2026-11-13):** YNAB hatte eine Barbuchung von Bob mit einer eine Woche älteren Zahlung
  gleichen Betrags abgeglichen (zwei echte Zahlungen); ledger-nkwqb wäre YNAB blind gefolgt. Roman hat den Abgleich in YNAB
  aufgehoben. Entschieden (Roman): Zusammenlegen nur bei Überträgen. ledger-nnd2f (nur Comdirect-Import in einen Übertrag,
  1c907a8a), Verifier PASS in Iteration 1, Gate VERIFY: PASS (dotnet 4940, node 322), Ergänzung im Nachtrag ADR 0015. Zweiter
  Probelauf gegen eine frische Kopie: genau zwei Zusammenlegungen (die ING-Überträge), danach stimmen alle Konten mit YNAB.
  Neu im Backlog: ledger-ay81j (YNAB verschluckt Barbuchungen aus BB, Geld, unverfeinert). Nicht gepusht, nicht deployt.
- **Review-Lauf f05a3174..HEAD (2026-11-13):** backend-code-quality und qa-milestone-reviewer, 9 Funde behoben in 93ef8b52
  (eine Regel für Vor- und Schleifenprüfung der Zusammenlegung, Log nur mit Grund, zwei ungedeckte Prüfungen wieder
  getestet, Testnamen), 1 in die Kann-Sammlung. Gate auf main: VERIFY: PASS (dotnet 4951, node 322). Dritter Probelauf: zwei
  Zusammenlegungen, keine Log-Zeilen, alle Kontostände gleich YNAB.
- **Deployt 2026-11-13 (fb4ce317):** ledger-nkwqb, banking-import-pknvp, ledger-nnd2f samt Review-Fix. Health-Check grün.
  Erster Spiegel-Lauf in der Produktion geprüft: Vollabruf-Marker gesetzt, zwei Zusammenlegungen, alle Kontostände gleich
  YNAB. Roman: sieht gut aus.
- **Work-Lauf ledger-ay81j (2026-11-13):** in BB erfasste Buchungen (Quick Add, Bob, Neue Buchung) gehen beim ersten Push
  und beim Erneut senden ohne `import_id` an YNAB, der Spiegel verknüpft eine offene Erfassung nach Konto, Tag, Betrag und
  Payee, Erneut senden lässt vorher den Spiegel laufen (1dc1193c). Verifier PASS in Iteration 3, beide FAILs nur README.
  Review-Lauf mit backend-code-quality und qa-milestone-reviewer, Fixes e1f53ffc und 739ae627. Entschieden (Roman): Ersatz und
  Wiederherstellen einer Erfassung wieder mit Ersatz-`import_id` vom Stamm `BB:<EntryId>` (sonst legt ein Wiederholen nach
  verlorener Antwort in YNAB eine zweite Buchung an), Korrektur in ADR 0058 und 0092. Behoben außerdem: doppelte Verknüpfung
  im Lauf, wenn die Beobachtung ohne `import_id` vor der mit `import_id` kam. Gate auf main: VERIFY: PASS (dotnet 4986, node
  322). Probelauf gegen eine frische Kopie der Produktion: keine Änderung, kein Fehler. Learn: infrastructure-ewasy
  (Delta-Gate meldet alten Wortlaut) nachgeschärft, wird verfeinert. Nicht gepusht, nicht deployt.
- **Deployt 2026-11-13 (2fc2f056):** ledger-ay81j samt Review-Fixes. Health-Check grün. Keine Migration, der Spiegel
  startet beim Öffnen des Kassenbuchs.
- **Work-Lauf 2026-11-13 abends:** infrastructure-ewasy (Delta-Gate meldet alten Wortlaut: Prüfung 7 mit `--keep`, Liste
  „ganz nachlesen“, 6df8ca78) und Schnitt 6 categorization-n3sxw (Regeln als Tab im Kassenbuch, Panel und Sheet, Löschen mit
  Rückgängig über `restoreRule`, ADR 0094, b25d1977), beide Verifier PASS in Iteration 2 (ewasy: Testlücke bei der
  Schwelle; n3sxw: Abweichungen von der Skizze). Entschieden (Roman): zwei Tasks für Schnitt 6, Löschen mit Rückgängig,
  Payee-Override, Export/Import und Neu laden entfallen, Regel aus der Buchung als fester Eintrag und als Angebot nach
  Kategorie-Änderung (ledger-hg5m5, Angebot als Zeile im Detail statt im Toast), DS-Tabs und Umschalter wie überall, Panel
  wie bei den Buchungen, Karte statt Tabelle von 1024 bis 1279 px. categorization-krscs ist in n3sxw aufgegangen und
  verworfen (Roman, b60a16b6). Gate auf main: VERIFY: PASS (dotnet 4991, node 333). Nicht gepusht,
  nicht deployt.
- **Review-Lauf bb0c97a7..HEAD (2026-11-13):** 4 Agents, rund 40 Funde behoben in d4c397a0..6d00fabc, darunter: eine
  Speicherantwort schrieb in ein inzwischen anderes Panel (Eingabe verloren), Umordnungen liefen parallel, Kategorien-Fehler
  ließ den Picker ewig laden, „Jetzt spiegeln“ fehlte am PC auf dem Tab Regeln, drei Bug-Regressionen der alten Regelseite
  fehlten. Entschieden (Roman): „aktiv“ und „Passt nicht“ ruhig statt Grün und Rot. Der Sweep fand danach den überdeckten
  Kopf bei 1024 px (behoben). Kann-Sammlungen categorization und design-system ergänzt. Gate: VERIFY: PASS (dotnet 5012,
  node 338). Deployt 2026-11-14 (aa831f67).
- **Work-Lauf 2026-11-13/14 nachts, Roman offline:** Schnitt 7 ledger-ea70s (Ein Erfassen: Quick Add als Ort entfällt,
  `#/quickadd` öffnet „Neue Buchung“ auf der Übersicht, ohne Kontofilter ist das Quick-Add-Konto vorbelegt, Fokus im Betrag
  am PC, Schutz vor dem Neuladen, Konto- und Kategorie-Auswahl ersetzen an allen vier Stellen den Sheet-Inhalt, Memo unter
  dem Datum am Handy; nimmt design-system-taytp und ledger-yhemh auf; d6b3682b) und ledger-hg5m5 (Regel aus der Buchung:
  „Regel anlegen“ im Detail und auf der Karte des Durchgehens, Angebot nach einer Kategorie-Änderung mit Urteil vom Server;
  d0588292). Beide parallel, beide Verifier PASS in Iteration 1, Merge ohne Konflikt, Gate auf dem zusammengeführten Stand
  grün. Review-Lauf e6e405b8..56eb8ea3 mit 4 Agents, 30 Funde behoben in 003128c5..2a709e6c, darunter: am PC wechselten
  ↑/↓ die Buchung, während das Regel-Formular im Panel stand, und verwarfen so den Entwurf; Esc im Regel-Dialog des
  Durchgehens tat nichts (`Modal.CloseOnEscape` wird nirgends ausgewertet); eine Memo-Regel warf bei Memo `null`;
  `addCashBooking` ohne Aufrufer entfernt; Angebotszeile als `Detail.offerRow` im DS. Kann-Sammlungen ledger,
  design-system und neu ynab-sync ergänzt. Gate: VERIFY: PASS (dotnet 5009, node 340). Deployt 2026-11-14 (aa831f67), Health-Check grün.
  Für Romans Blick am Handy und PC: (1) Karte im Durchgehen: „Regel anlegen“ als Textlink neben „Details“ statt eigener
  Zeile (sonst rutscht „Passt, weiter“ aus dem Bild); (2) am Handy führt im Regel-Sheet das × zur Buchung zurück, ein
  beschriftetes „Zurück“ gibt es nur im Panel am PC; (3) „Regel anlegen“ als Feldzeile im Detail: als Aktion erkennbar?;
  (4) Höhensprung, wenn die Auswahl den Inhalt des Sheets ersetzt („+ Buchung“, Konto antippen); (5) gebogene Akzentkante
  der aktiven Zeile in „Konto wählen“ (älter, jetzt prominent); (6) Satz unter „Quick-Add-Konto“ in den Einstellungen
  („Konto für manuell erfasste Transaktionen“) besser „Vorbelegt bei „+ Buchung“ ohne Kontofilter, auch für Bob“?
- **Romans Blick 2026-11-14 auf ledger-ea70s (teilweise):** Bar ohne Kontofilter passt, mit Filter auf dem
  Girokonto kommt Bar (Import-Konto gesperrt), auch richtig. Nicht so schnell wie Quick Add: die Zuletzt-Chips zeigen die
  üblichen Bar-Buchungen nicht, neu ledger-sre0f (Chips aus dem gewählten Konto, fünf mit Memo, Entscheidungen in der Task).
  Learn: Abgleichsregel in CLAUDE.md geschärft (44f7ec40). Eine neue Regel stand oben, sie soll ans Ende
  (categorization-m47g8, für „Regel anlegen“ und „Neue Regel“). Sichtpunkt 6 entschieden: der Satz lautet wörtlich
  „Vorbelegt bei „+ Buchung“ ohne Kontofilter“, der Name „Quick-Add-Konto“ bleibt (ledger-wj0b8). Am Handy standen mit
  „Zu prüfen“ leere Tagesköpfe und ein Tag zweimal (ledger-pnjz3, Roman: nie leere Blöcke, jeder Tag einmal).
- **Work-Lauf 2026-11-14 mittags:** categorization-m47g8 (neue Regeln bekommen die niedrigste Priorität und stehen am Ende,
  81370005), ledger-pnjz3 (Tagesgruppen je Kalendertag; Ursache: die Spalte `date` mischt Kinds, im Browser trennte das einen
  Tag in zwei Gruppen mit demselben React-Key, React ließ alte Köpfe im DOM stehen; b704d198) und ledger-wj0b8 (Satz in den
  Einstellungen, db4a89a1). Alle drei Verifier PASS in Iteration 1, Gate auf dem zusammengeführten Stand VERIFY: PASS
  (dotnet 5013, node 340). Review-Lauf da5a4ec7~1..9bc7fb47 mit 4 Agents, 6 Funde behoben in 1fb9152e..f7053a68: die
  Prioritätsprüfung lehnte die 0 und negativen Werte ab, die der Server jetzt selbst vergibt; eine neue Regel konnte nach
  einem Neuladen doppelt in der Liste stehen; beide Ansichten holen ihre Tagesgruppen über `dayGroups` (Richtung getestet);
  ein Handler-Test war gegen parallele Tests nicht stabil. Kann-Sammlungen ledger und categorization ergänzt. Gate:
  VERIFY: PASS (dotnet 5016, node 340). Deployt 2026-11-14 (07597132), Health-Check grün. Für Romans Blick: am Handy mit
  „Zu prüfen“ und ungefiltert keine leeren Tagesköpfe, jeder Tag einmal; eine neue Regel steht am Ende des Tabs Regeln.
  Vorschlag: `/architecture-review ledger` (17 erledigte Tasks seit dem letzten Bestandsreview).
- **Work-Lauf 2026-11-14 abends:** ledger-sre0f (Zuletzt-Chips in „Neue Buchung“ aus dem gewählten Konto: je offenem
  Kassenbuch-Konto ohne Import-Konto die letzten fünf Vorlagen aus dem Kassenbuch, gleich wer gebucht hat, eine Abfrage
  mit `ROW_NUMBER`, der Client filtert beim Kontowechsel ohne neue Anfrage, ein Tipp setzt das Memo genau, Überträge
  bleiben Vorlagen; c96e5bb4). Verifier PASS in Iteration 1. Review-Lauf dacc87d3~1..92a54960 mit backend-code-quality,
  frontend-architecture und qa-milestone-reviewer, 5 Funde behoben in d9c9baa8..a836c099: zwei Chips mit gleichem Text
  teilten sich einen React-Key, jetzt aus Konto, Payee, Ziel, Betrag und Richtung; Abfrage-Test für Gelöschte und die
  Grenze; Endpoint-Zeile ohne Abhängigkeit von der geteilten DB. Kann-Sammlung ledger 123 bis 125. Gate: VERIFY: PASS
  (dotnet 5031, node 340). Nicht gepusht, nicht deployt. Entschieden (Roman): Einnahmen stehen im Chip mit „+“ vor dem Betrag.
  Für Romans Blick nach dem Deploy: „+ Buchung“, Konto Bar wählen, die üblichen Bar-Buchungen stehen als Chips, ein Tipp
  füllt Payee, Kategorie, Betrag und Memo.
- **Work-Lauf 2026-11-14/15 nachts, Roman offline:** Schnitt 8 Kassenbuch ordnen nach Prototyp Version 17, drei Tasks
  nacheinander. ledger-d9z3n (Handy unter 1024 px: Auswahlfeld „Konto“, freie Suche statt Payee- und Memo-Filter,
  „Filter (n)“ mit Filter-Sheet, gesetzte Filter als Chips mit „×“, „Filter löschen“ außer Konto, Betragsfilter als Höhe
  ohne Vorzeichen mit Umschalter „Alle | Ausgaben | Einnahmen“ nach Romans Regel, ADR 0095; 7874dcdc, Verifier PASS in
  Iteration 2). ledger-cnaz3 (PC ab 1024 px: Kopf mit Konto, Saldo, „Abrufen“, „n durchgehen“, Filterleiste mit Suche
  rechts, Tabelle ohne Status und Prüf-Knopf, Panel immer da und ab zwei gewählten als Zusammenfassung, Strg-, Umschalt-
  Klick, Umschalt+↑↓, L, „/“, ADR 0096; 0aa4c90b, Verifier PASS in Iteration 3: zweimal traf eine Sammelaktion eine
  Buchung ohne Häkchen, jetzt wählt kein Weg eine nicht geladene oder ausgegraute Buchung). ledger-zfj78 (Detail: Payee
  als Kopf, Prüf-Knopf statt Schalter, Knopfzeile Aufteilen und Lena, aufklappbare Historie mit Betrag als DS-Baustein
  `HistoryList`, „Buchung löschen“ nur mit rotem Rand; 1d887de5, Verifier PASS in Iteration 2). Review-Lauf
  873f5e17..db8b2a66 mit 4 Agents, 37 Funde behoben in 9bffa949..b3767232, darunter: die Suche nahm `%` und `_` als
  Platzhalter (bei „alle zeigen“ am Payee zu viele Treffer), ein alter Client ohne Richtung bekam 500, das Ausgrauen
  kannte Suche und Betrag nicht, die gelbe Prüfkante verschwand in der Ankerzeile, negativer Saldo ohne Rot. Kann-Sammlung
  ledger 126 bis 144, budgeting-h9c3w (Historie im Budget auf `HistoryList`). Gate auf main: VERIFY: PASS (dotnet 5101,
  node 339). Deployt 2026-11-15 (ec65f450) mit ledger-sre0f, Health-Check grün, keine Fehler im Log.
- **Für Romans Blick (nachts selbst entschieden oder offen), Route `#/ledger`, am Handy 412 px und am PC 1440 px:**
  - Rückfragen aus dem Review, unverändert gelassen:
    (1) Eine gewählte Buchung, die beim Nachladen aus dem geladenen Fenster rutscht, bleibt gewählt (ledger-ct3cx); die
    Leiste zählt sie dann nicht mehr, „Geprüft“ und „Kategorie setzen“ treffen sie aber. Soll sie aus der Auswahl fallen,
    oder sollen Leiste und Panel sie mitzählen?
    (2) „nicht in YNAB“ steht in der Zeile jetzt Rot (Prototyp), im Detail die Leiste „Noch nicht in YNAB“ weiter Gelb
    (ADR 0087 Punkt 3). Eine Farbe für beides?
    (3) Am Handy scrollen Suche, Filter-Knopf und Chips mit weg; §7.3 verlangt haftende Filter.
    (4) Kategorie, Zeitraum und Sortieren öffnen aus dem Filter-Sheet ein zweites Sheet; §7.15 will den Inhalt ersetzen.
    (5) Im Filter-Sheet heißt die Aktion „Zurücksetzen“, sonst „Filter löschen“ (beides Prototyp).
    (6) Die Historie zeigt bei Erfassungen in BB „ROMAN“, auch wenn Lena gebucht hat; „BB“ wäre genauer.
  - Nachts selbst entschieden (steht als Abweichung oder Entscheidung in der Task):
    ledger-d9z3n: „Filter löschen“ setzt auch Sortierung und „Gelöschte zeigen“ zurück; die Zahl am Filter-Knopf zählt die
    Chips ohne Suche; „Abrufen“ mit dem Rahmen von `Button.Secondary`; voller Kontoname in der Zeile; ein Betrag von 0 ist
    bei gesetzter Richtung weder Ausgabe noch Einnahme; am PC trägt der Chip „Betrag“ Betrag und Richtung.
    ledger-cnaz3: (f) die Kompaktliste ab 1024 px behält die Handy-Zeile; (g) Kopfknöpfe, Tabs und Chips in den DS-Größen;
    (h) das Panel beginnt unter dem Kopf; „n durchgehen“ zählt in einem Konto über die Übersicht; „Lena fragen“ am PC ohne
    Zahl; „Kategorie: <Name> +k“ bei mehreren; Strg- oder Umschalt-Klick nimmt die im Panel offene Buchung mit.
    ledger-zfj78: (c) Tag im Kopf „Di., 03.11.“, mit Jahr nur bei älteren Jahren; (d) runder Schließen-Knopf im Sheet.
  - Hinweise der Verifier: im Konto-Sheet hat die gewählte Zeile nur Rahmen und Haken (Prototyp hinterlegt sie leicht);
    im Filter-Sheet fehlen die Trennlinien des Prototyps; „Abrufen“ und „Jetzt spiegeln“ sehen bei 412 px fast gleich aus.
- **Prüfliste (seit 2026-11-15):** Romans offene Sichtprüfungen, nachts getroffene Entscheidungen und Rückfragen stehen als
  Punkte in der Seite „BB Prüfliste“ (https://claude.ai/artifact/L6YCruuxKW9SjWJf7hsJjW). Roman setzt je Punkt „Passt“,
  „Passt nicht“ oder „Später“ mit Notiz; Claude liest die Urteile per `ArtifactData` aus der Sammlung `checks` (Punkte in
  `items`, Schlüssel = Punkt-Id) und trägt neue Punkte nach jedem Lauf dort ein, statt sie nur hier aufzuzählen.
- **Work-Lauf 2026-11-15 nachmittags, Roman online:** Schnitt 9 design-system-gcpws (Liste mit Panel überall), 6a2e3b9b.
  Panel ab 1024 px überall dieselbe Hülle mit `clamp(380px, 30vw, 520px)` aus `panelWidthFor`, eine Tastenregel
  `ListKeys.actionFor` für Kassenbuch, Regeln, Budget, Kategorien und Targets prüfen (.NET-Aufzählung gegen Orakel,
  Browser-Tasten-Sweep, `[fokus]`-Test), Gruppe in „Kategorie bearbeiten“ als kurze Auswahl, Wächter gegen feste
  Panelbreiten. Verifier: Iteration 1 FAIL (task-under-specified, drei Abweichungen vom Prototyp), Roman entschied G11 bis
  G13 in der Prüfliste, Iteration 2 PASS. Gate im Worktree: VERIFY: PASS (dotnet 5123, node 348). Nicht gepusht, nicht
  deployt. Abweichungen: Budget-Tabelle ab rund 1340 px (G11), Panel unter dem Seitenkopf (G12).
  Vorher am Tag: Review-Rückfragen q-roman (Historie „BB“), q-farbe („nicht in YNAB“ Gelb), q-wort („Filter löschen“)
  umgesetzt (f44a05ee). Logo design-system-x1abn zurückgestellt (Roman), später eigener Durchgang.
  Neu im Backlog: design-system-m4e7q (Modal: Esc ohne Fokus, Fokus zurück), ledger-fp4wn (Auswahl außerhalb des
  geladenen Fensters mitzählen, Roman q-fenster), ledger-zqst5 (Suche und Filter am Handy haften, Roman q-sticky).
- **Review-Lauf 15cced3e..b4728873 (2026-11-15):** gcpws mit 4 Agents, Fixes in 346cc2d8..b4728873, darunter: Esc in
  einem Feld von „Neue Buchung“ verlässt erst das Feld, das nächste Esc schließt das Formular (Roman, b4728873). Kann-Zeilen
  6a9162cd, Protokoll 05ddcb02. Gate auf main: VERIFY: PASS (dotnet 5128, node 348).
- **Work-Lauf ledger-pkrwd (Payee einer Buchung entfernen), fc235a4f:** „Payee entfernen“ in der Payee-Auswahl, derselbe
  Befehl `setEntryPayee` mit Ziel `None`, `EntryPayeeChangedInBb` jetzt Schema-Version 2 (Version 1 bleibt lesbar), PUT mit
  `payee_id` und `payee_name` null (Probelauf gegen Budget „Test“ grün). Verifier: Iteration 1 FAIL (Flow-Test fand den
  abgehenden Toast nach dem Merge von main, Timing, kein App-Fehler), Iteration 2 PASS. Platzhalter bleibt „ohne Payee“ klein
  wie in der Übersicht. Sichtpunkte pk1 bis pk3 in der Prüfliste. Nicht gepusht, nicht deployt.
- **Review-Lauf 05ddcb02..8a221ee6 (2026-11-15, ledger-pkrwd):** 4 Agents, 14 Funde behoben in 37490c90..8a221ee6:
  V2-Codec verlangt `newPayee` (ein fehlendes Feld war still „Payee entfernt“), „Rückgängig“ auch nach dem ersten Payee,
  „ohne Payee“ überall gleich gedämpft (Liste, Detail, Karte, Übersicht, Rolle `ListRoles.primaryMissing`). Gate: VERIFY:
  PASS (dotnet 5148, node 348). Sichtpunkte pk1 bis pk4 in der Prüfliste.
- **Verfeinerung Schnitt 10 (2026-11-18):** Bestandsaufnahme gegen Prototyp Version 17 in budgeting-wnkgj, Romans Antworten
  w01 bis w11 (ohne w07) übernommen, Teilung in A bis D. Aus q-sheet A neu ledger-npqcb (Filter-Sheet ersetzt den Inhalt).
- **Work-Lauf 2026-11-18/19 (Roman offline):** erledigt budgeting-ht88a (Targets prüfen: neutraler Kopfsatz, Gelb nur an
  „Gibst du mehr aus?“ und den Balken, 1ad667c3), budgeting-h2brj (Wochentag als Auswahlfeld, DS `Input.requiredSelectField`,
  c201d534), ledger-npqcb (Filter-Sheet am Handy ersetzt den Inhalt, 47e6b45e), budgeting-yarty (Budget-Historie: Feld „Zeigen“,
  Zeilen nach §7.11 über `HistoryList`, auch im Tab Historie, edecd45e). Verifier: ht88a und npqcb in Iteration 1, h2brj und
  yarty in Iteration 2, beide Male nur, weil das README-Delta veraltete Nachbar-Bullets stehen ließ (Kandidat für `learn`).
  Review-Lauf 3574a5b6..e22de46e (review-frontend, review-design, review-tests): behoben in b05af169..147bc530, darunter Esc in
  Targets prüfen nach Neuladen unter offener Wochentag-Auswahl (Regressionstest). Gate: VERIFY: PASS (dotnet 5163, node 348).
  Nicht gepusht, nicht deployt.
- **Für Roman (offen nach dem Lauf):** [human-eye] je Task neben der Skizze (Screenshots im Scratchpad der Sitzung, Pfade im
  Outcome der Tasks). Entscheidungen: (a) × in einer ersetzten Auswahl mit „Zurück“: im Filter-Sheet schließt × alles, beim
  Wochentag führt × zurück zum Formular; eine Regel für §7.15? (b) Größe kurzer Auswahl-Dialoge am PC: Wochentag `Modal.Small`,
  „Historie zeigen“ und Gruppe `Modal.Large`; eine Größe für §7.9? (c) Wochentag-Auswahl am Handy: „Sonntag“ liegt bei 412 px
  unter dem Rand, reicht Scrollen? (d) gelbe Mini-Balken in „Gibst du weniger/nie aus?“ als „braucht dich“ lesbar? (e) gewählte
  Zeile der kurzen Auswahl: Skizze mit Akzentrahmen und Fläche, BB nur Haken.
- **Bestandsreview ledger (2026-11-19):** 79 Befunde, Bericht `.agentheim/knowledge/reviews/2026-11-19-ledger.md`. G1, G2,
  G3, G5 verfeinert und in 10 Tasks gebaut (Roman, 2026-11-19: Bob-Commit nach Mitternacht abgelehnt, alte Kontostände
  bleiben mit rotem Hinweis, Lena-Filter heißt „Lena“, leerer Zustand mit „Abrufen“, „Abbrechen“ im Formular-Fuß als Outline,
  DS-Optik übernommen). G6 und G7 in der Kann-Sammlung. Erledigt: ledger-b7k2q (Bob-Grenzen, ADR 0097, e212a69b),
  ledger-hme9k (eine Ebene in Durchgehen und Detail, a237e628), ledger-y8xrr (Liste behält Stand nach eigenen Aktionen,
  c018f4b5), ledger-awf5b (Betragsfilter mit Komma, 0f612800), ledger-ef068 (Liste nach DS, b2f36813), ledger-gy77x (Knöpfe nach
  DS, 889470db), ledger-pfhdq (Lade-Nummern, alte Kontostände mit Hinweis, 04213377), ledger-rb3xw (Begriffe und leerer
  Zustand, 369611f9), ledger-zf6zg („Neue Buchung“ nach DS, b6d4572a), ledger-pz028 (State aufgeräumt, eb48f36a). Verifier:
  b7k2q in Iteration 2 (fehlendes ADR), alle anderen in Iteration 1. Review-Lauf a0b9922c^..8ee1b2e1 (alle vier Agents): 17 Funde
  behoben in 33898b8f..d11d1424, darunter Rumpfgrenze mit Umlauten belegt; entschieden (Roman): „Abrufen“ mit eigenem Symbol
  `Icons.fetch`, Lena-Marke am Handy „Lena“. Gate: VERIFY: PASS (dotnet 5214, node 351). Nicht gepusht, nicht deployt.
- **Für Roman (offen nach dem Lauf):** [human-eye] am Galaxy (412 px, Touch) und PC für ledger-hme9k, -ef068, -gy77x, -pfhdq,
  -rb3xw, -zf6zg und die Review-Fixes (Bilder im Scratchpad der Sitzung unter `shots/<task>/` und `shots/review-fixes/`,
  gemockt). Dabei ansehen: Fuß von „Neue Buchung“ im Panel bei offener Kontowahl (1440 × 900, angeschnitten?), Silbentrennung
  „zurück-nehmen“ auf der Karte im Durchgehen in Chrome auf Android, der Hinweis „Kontostände konnten nicht aktualisiert
  werden“ mit dem neuen Kopf. Aus dem Lauf davor weiter offen: Blick auf Schnitt 10 A bis C und ledger-npqcb, Antworten (a)
  bis (e).
- **Design-Exploration Durchgehen am Handy (ledger-vf5h6, 2026-11-19 abends):** Skizze
  https://claude.ai/artifact/GESk5E9GWEHhSTXbQTpRqL Version 9 freigegeben: Wischen A1, letzte Aktion unter dem Knopf B3,
  am Handy kein Toast (R3, ADR 0098), Memo auf der Karte nur lesen (C3), Karte füllt den Platz, Rückgängig nach
  Verschiebung im Budget (ADR 0099). design-system-vf94m darin abgelöst.
- **Work-Lauf 2026-11-19/20 nachts (ledger-vf5h6 gebaut):** alle 18 Bau-Tasks erledigt, Verifier PASS (11 im ersten
  Anlauf; gwr9j, gtrgk, vwhfm, p3sk0, p5y9s, enjex mit zweiter Runde oder Merge-Auflösung). Am Handy kein Toast mehr
  (Regel R3, ADR 0098): Baustein `Feedback` (design-system-ytgnc), ein Meldungsplatz mit Leiste und „+ Buchung“
  (-gkded); Kassenbuch (ledger-gwr9j, -p5y9s, -k68sd, -enjex), Durchgehen (ledger-s2cg3 Wischen, -wg42w Memo nur lesen,
  -pz5wv letzte Aktion, -mf2bg Kategorie am Feld), Memo-Block im Detail (design-system-x045q), Budget (budgeting-gtrgk,
  -y1kkr Rückgängig nach Verschiebung, ADR 0099, -p3sk0, -sx9v5), Regeln (categorization-t6j00), Einstellungen und
  Abrufen (banking-import-vwhfm, -ns4re). Am PC: Rückmeldung am Ort ohne Toast, der eine Toast nur für Meldungen ohne
  Ort. Review-Lauf 6adb5e91..9451e60d: 4 Agents, 31 Funde behoben in 68b0578e..f6e311ab (darunter: alte Bestätigung
  tauchte nach Seitenwechsel in der Leiste auf, Hintergrund-Spiegeln verdrängte ein Rückgängig, „YNAB-Token ungültig:
  kein Token gespeichert“, fehlender Test zur neuen Befehls-Id beim Rückgängig einer Verschiebung). Gate auf
  f6e311ab: VERIFY: PASS (dotnet 5479, node 357). Deployt 2026-11-20 (c0b31775, ab ec65f450, also mit den Läufen vom 19.11.), Health-Check grün; nicht nach GitHub gepusht. Kann-Sammlungen ledger,
  design-system, budgeting (neu: budgeting-k7m3q), banking-import, categorization ergänzt.
- **Nächster Schritt:** Romans Blick in die Prüfliste https://claude.ai/artifact/L6YCruuxKW9SjWJf7hsJjW, neue Gruppen
  16 bis 19 (Durchgehen, Kassenbuch, andere Seiten, nachts entschieden; mit Bildern) und weiter offen 14 und 15. Teil D budgeting-wnkgj fertig verfeinern, sobald Roman w07 beantwortet hat. Verfeinern bei
  Gelegenheit: ledger-fp4wn, ledger-zqst5, design-system-m4e7q, ledger-h7de3, ledger-t4rk8 (Geld, Roman entscheidet),
  ledger-ayjzq nach Gespräch mit Roman. Lehre aus dem Lauf: Tasks auf denselben Kassenbuch-Dateien nacheinander statt
  parallel; der Layout-Sweep flackert unter Last (Kann-Sammlung design-system).
- Verfeinert wird nur die nächste Etappe. Spätere Etappen haben Zeilen, keine Tickets.
- Neue Ideen für spätere Etappen kommen hier als Zeile dazu.
- Bestehende Tasks tragen einen Tag: `etappe-1`, `etappe-2`, `etappe-3`, `laufend`, `danach`.
- Funde ohne Geld-, Daten-, Sicherheits- oder Alltagsfehler gehen in die Kann-Sammlung des BC.

## Etappe 1 · Bedeutungen festlegen (erledigt 2026-11-08)
Ziel: Jede Farbe und jedes Muster heißt überall dasselbe, und die drei Orte sind als Skizze
freigegeben. Klein halten.

Entschieden in ADR 0087 (Palette 2, Lena als Flag, drei Orte, Panel statt Dialog, Tastenregeln).
Vorlage für alles Weitere: Prototyp https://claude.ai/artifact/CE3WJZHhPX6NABosJaviRg (Version 17,
Handy und PC), Skizze https://claude.ai/artifact/HPpe24Y1owgpSZLWvtdGWd (Version 2).

Reihenfolge: `infrastructure-nx14s` → `infrastructure-jc1y1` → `design-system-dak16`;
`design-system-bcdqy` läuft unabhängig. `jc1y1` und `dak16` sind verfeinert und warten in
`backlog/`, bis ihr Vorgänger erledigt ist; dann promoten.

- [x] Skizze und Prototyp der drei Orte, von Roman freigegeben (2026-11-07)
- [x] `infrastructure-nx14s` Layout-Invarianten als ein Sweep (2026-11-07)
- [x] `infrastructure-jc1y1` Designwert-Tests aufräumen (2026-11-08, Verifier PASS in Iteration 4)
- [x] `design-system-dak16` Palette 2 im Token-Layer, Kontrast-Wächter (2026-11-08, Verifier PASS in Iteration 2, Blick Roman freigegeben)
- [x] `design-system-bcdqy` Muster im Styleguide (2026-11-07, von Roman freigegeben)

## Etappe 2 · Lücken schließen (erledigt 2026-11-10)
Ziel: Nichts zwingt mehr zu YNAB außer Reports.

- ✓ `ledger-at63w` Buchung im Kassenbuch erfassen für jedes Konto ohne Import, mit Vorbelegung
  (Roman 2026-11-08: Import-Konto erst mit Abgleich, der kommt später).
- ✓ `budgeting-pscgb` Kategorien verwalten: anlegen, umbenennen, Gruppe wechseln, Gruppen (ADR 0088)
- ✓ `budgeting-sn2sn` Kategorie deaktivieren und eigene Reihenfolge, nur in BB (ADR 0088)
- ✓ `budgeting-t7dka` Bug: Targets anwenden übergeht in BB deaktivierte Kategorien (Nachtrag ADR 0088)
- ✓ `budgeting-e2z7v` Targets beim Speichern direkt nach YNAB (Nachtrag ADR 0084, Roman 2026-11-08)
- ✓ `ledger-qvjvs` Buchung zum Übertrag machen (Konten im Picker des Details, Schreibweg nach YNAB)
- ✓ `ledger-p3vq8` Push gelungen, Verknüpfung nicht geschrieben
- ✓ `ledger-z6sya` Buchung löschen im Detail (auch in YNAB), mit Rückgängig (Blick Roman 2026-11-10: passt).
- ✓ `ledger-m7mye` Betrag einer Buchung bearbeiten im Detail (auch in YNAB), im Prototyp ab Version 15
  (Roman, 2026-11-08); Blick Roman 2026-11-10: passt, Feldfehler statt Toast in `ledger-q42pg`.
  Überträge gesperrt bis Spike `ledger-m7a9q`.

## Etappe 3 · Ein Produkt
Ziel: Drei Orte, eine Sprache, Seite für Seite an der Skizze.

Prototyp Version 15 bis 17 (Roman, 2026-11-08, am Handy durchgegangen) korrigieren Version 14:
Budget-Tabs mit fester Höhe, Monatsbalken in der Historie mit Beträgen (Styleguide „Monatsbalken“),
Split-Beträge ohne Vorzeichen und Tastatur bleibt beim Feldwechsel offen, Konten als Ziel in jeder
Kategorieauswahl einer Buchung (Detail, Durchgehen, Erfassen, Split; Übertrag mit Gegenbuchung),
Betrag im Buchungsdetail bearbeiten, Amazon nur als Link mit Bestellnummer (keine API).

Schnitte (Roman, 2026-11-11). Zuerst 1 und 2, die Navigation geht mit einer schlichten Übersicht live.
Bis 4 und 5 stehen, zeigt „Zu tun“ auf den heutigen Sync-Ablauf; der Sync ist dann kein Ort mehr.
Baut ein Schnitt eine Seite um, gilt die Zeile „Browser-Tests beim Umbau“ als Kriterium.

1. ✓ `design-system-k6kfw` Navigation mit drei Orten, Zahnrad, ab 768 px links (2026-11-11)
2. ✓ `ledger-s1weh` Übersicht als Einstieg (Zu tun, Monat, Konten am Handy, „+ Buchung“) (2026-11-11)
3. ✓ `budgeting-w9yt4` Angepinnte Kategorien (2026-11-12)
4. ✓ `banking-import-d0fey` Import direkt ins Kassenbuch (2026-11-12) (nimmt `banking-import-t4raw`, `categorization-hz6vj` auf)
5. ✓ `ledger-v6s7c` Durchgehen Karte für Karte (2026-11-12)
6. ✓ `categorization-n3sxw` Regeln ins Kassenbuch (2026-11-13) (nimmt `categorization-krscs` auf), danach ✓ `ledger-hg5m5` Regel aus der Buchung (2026-11-14)
7. ✓ `ledger-ea70s` Ein Erfassen, Quick Add entfällt (2026-11-14) (nimmt `design-system-taytp` und `ledger-yhemh` auf)
8. ✓ Kassenbuch ordnen (2026-11-15): `ledger-d9z3n` (Handy, unter 1024 px), `ledger-cnaz3` (PC) und
   `ledger-zfj78` (Detail); `ledger-ayjzq` (Sicht „Für mich“) bleibt eigene Task
9. ✓ `design-system-gcpws` Liste mit Panel überall, generischer Tastentest (6a2e3b9b, 2026-11-15)
10. Budget angleichen, geteilt (Roman, 2026-11-18): `budgeting-ht88a` Targets prüfen (Gelb), `budgeting-h2brj` Wochentag als
    Auswahlfeld, `budgeting-yarty` Budget-Historie, alle drei in todo; `budgeting-wnkgj` (Rest von Teil D, neu geschnitten 2026-12-23) ist entschieden, bereit zum Promoten
11. ✓ `design-system-x1abn` Logo und Icon (c02b5166, 2026-12-17)

Eigenständig bleiben `banking-import-q7vd2` (confirmTan-Fehlerzweig) und `ledger-nb4tv` (ETF-Konto).
Die Zeilen darunter sind die Quelle der Schnitte.

- Übersicht als Einstieg statt Sync, Variante A: Zu tun (eine Hauptaktion), Monat mit Balken und
  Marke „heute“, Angepinnt, am Handy Konten.
- Angepinnte Kategorien (wählbar auf der Übersicht und im Kategorie-Detail, Zustand, kein Ereignis).
- Import ins Kassenbuch: direkt in Kassenbuch und YNAB als „zu prüfen“, nur unsichere Duplikate
  warten; automatisch und jederzeit von Hand anstoßbar.
- Durchgehen neuer Buchungen, Karte für Karte bestätigen, mit Amazon-Link und Duplikat-Karte.
- „+ Buchung“ auch in der Übersicht.
- PC: Seitenleiste mit Konten, Liste plus Panel überall (auch Regeln, Erfassen, Targets prüfen,
  Kategorien), Mehrfachauswahl mit Zusammenfassung im Panel.
- Tastenregel aus dem Budget für alle Listen; Auswahl-Dialoge mit Fokus in der Suche.
- Regeln ins Kassenbuch.
- Quick Add hört auf, ein eigener Ort zu sein.
- Budget an die Bedeutungen angleichen (Targets prüfen: zu viel Orange).
- Kassenbuch: Seitenpanel ordnen, Historie wie im Budget.
- Am PC große Leerflächen, am Handy Kontowahl mal Pillenleiste, mal Selectbox: vereinheitlichen.
- Navigation nur mit den drei Orten, Einstellungen hinter einem Symbol (heute sechs Punkte;
  Styleguide §7.4).
- Kassenbuch am Handy: die zwei wischenden Leisten entfallen, Filter-Knopf mit Sheet und gesetzte
  Filter als Chips (Styleguide §7.5).
- Wochentag eines Targets als Auswahlfeld statt sieben Knöpfe im `Segmented` (Styleguide §7.5).
- Panel rund 30 % der Breite und ab 1024 px (heute fest 340, 360 und 420 px;
  Styleguide §7.6).
- Kategorie-Picker nicht mehr über einem Sheet stapeln (`CategoryPicker.sheetLayered`); die Auswahl
  ersetzt den Inhalt des Sheets und führt zurück (Styleguide §7.15).
- Rückmeldung am PC über der Auswahl-Leiste des Kassenbuchs statt auf ihr (Styleguide §7.13).
- Budget-Historie: Filter nach Art als Auswahlfeld „Zeigen“ statt `ChipBar` (Styleguide §7.11).
- Browser-Tests beim Umbau: Wird eine Seite umgebaut, fliegen ihre `[flow]`-, `[tastatur]`-,
  `[fokus]`- und `[scroll]`-Tests raus und werden gegen die Muster aus dem Styleguide neu
  geschrieben, je Flow einer. Nicht nachziehen. `[fable]`, der Layout-Sweep und die Backend-Tests
  bleiben (Roman, 2026-11-07).
- Tastenregeln aus Styleguide §7.8 und §7.9 als ein generischer Test über alle Listen mit Panel,
  wie der Layout-Sweep, statt eines Tests je Seite.
- Navigation ab 768 px (`md`) links als Seitenleiste oder Rail (heute Leiste oben; Styleguide §7.4
  und §7.15).
- Logo und Icon: Vorlage Buddy in `standards/frontend/brand/` (Entwurf 2026-11-07, Palette 2).
- `banking-import-t4raw` zeitgesteuertes Vorbereiten
- `banking-import-q7vd2` confirmTan-Fehlerzweig
- `categorization-hz6vj` Kategorisieren im Import
- `design-system-taytp` Kategorie-Picker vereinheitlichen: Import und Erfassen nutzen nur `CategoryPicker`,
  `BottomSheet.categoryPicker` entfällt (aus Etappe 2 verschoben, Roman 2026-11-08)
- ~~`categorization-krscs` Regel-Dialog~~ (in categorization-n3sxw aufgegangen, verworfen 2026-11-13)
- `ledger-hg5m5` Regel-Angebot nach Kategorie-Änderung
- `ledger-ayjzq` Sicht „Für mich“ (Lena-Filter)
- `ledger-nb4tv` ETF-Konto und Abgleich (aus Etappe 2 verschoben, Roman 2026-11-10)

## Etappe 4 · Ohne YNAB (Termin: 2. Februar 2027)
Ziel: BB läuft ohne YNAB. Roman hat das Abo am 2026-12-04 gekündigt. Ab dem 2. Februar 2027 ist YNAB nicht mehr
nutzbar, letzter Tag ist der 1. Februar. Bis dahin lässt sich das Abo auf der Kontoseite wieder aufnehmen („Resume
Subscription“), das ist der Rückweg. Angenommen wird, dass ab dem 2. Februar jeder Aufruf der YNAB-API scheitert
(ungeprüft).
Termin und Umfang stehen in ADR 0106. Die Reihenfolge ist ein Vorschlag des Conductors (2026-12-04), Roman bestätigt
sie je Punkt beim Verfeinern. Verfeinert wird nur der nächste Punkt, die übrigen bleiben Zeilen.

Regel für die Reihenfolge: Was YNAB als Vergleich braucht, kommt zuerst, solange YNAB noch rechnet. Was YNAB nur
abschaltet, kommt zuletzt.

Was heute ohne YNAB nicht läuft (Bestandsaufnahme 2026-12-04, Beleg in Klammern):

1. **Vortrag und Zu verteilen selbst rechnen**, parallel zu YNAB und mit sichtbarer Abweichung. Heute kommen beide
   aus dem YNAB-Stand (ADR 0101 Punkt 3 und 4; selbst rechnen ist dort verworfen als „später mit Parallelrechnung“).
   Jeder Budget-Befehl liest zuerst den Monat aus YNAB und endet ohne ihn mit einem Fehler (ADR 0084 Punkt 3,
   `Budgeting/CommandHandlers.fs`). Ein neuer Monat beginnt mit einer Übernahme aus YNAB. Zum Vergleichen bleiben zwei
   Monatswechsel: der 1. Januar mit einem Monat zum Nachbessern und der 1. Februar mit einem einzigen Tag. Die
   Rechnung muss also vor dem 31.12.2026 stehen.
   Verfeinert am 2026-12-04 (ADR 0107 mit Nachtrag), von Roman bestätigt. Erledigt am 2026-12-04, nicht deployt:
   [x] `ledger-w3n8d` (unkategorisierte Summen und Kontosalden im Kassenbuch), [x] `budgeting-r6c4t` (reine Kette,
   Ein-Schritt-Rücktest an nachgelesenen YNAB-Monaten), Deploy-Ziel 12.12., und [x] `budgeting-n4k8s` (Probe im
   Test-Budget: Uncategorized ist eine Kategorie ohne Zuweisung, ein Plus wird vorgetragen; Nachtrag ADR 0107).
   Erledigt am 2026-12-05, nicht deployt: [x] `budgeting-f9m2x` (Ketten-Rücktest mit BBs Daten, Kontrollsumme) und
   [x] `budgeting-j5v7a` (Anker als Ereignis). [x] `budgeting-q2h9k` (laufender Vergleich, Hinweise auf der
   Budget-Seite; erledigt am 2026-12-05, nicht deployt), Deploy-Ziel 22.12. Alle drei lagen im Backlog und wurden beim Promoten nach dem Bericht der Probe
   nachgezogen
   (`research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`, Abschnitt „Was sich in den Tasks ändert“).
   Roman: kein Konto außerhalb des Budgets; spät kategorisierte Buchungen müssen über den Monatswechsel stimmen.
   Stufe 2, im Januar nach dem Vergleich am 1.1., bleibt eine Zeile: umschalten auf BBs Werte (die Seite liest
   Vortrag und Zu verteilen aus der Kette, Befehle ohne Lesen aus YNAB und ohne Echo, ein neuer Monat ohne Übernahme,
   Bezugssummen des Ankers anwenden, Lesezeit messen). Stufe 2 braucht die Kategorienliste aus `budgeting-c4t7k`
   (Punkt 2): die Budget-Seite nimmt Namen, Gruppen und Reihenfolge dann aus ihr, die Kette erkennt die internen
   Kategorien an der Art (ADR 0111 Punkt 3 und 5).
2. **Stammdaten in BB führen.** Kategorien und Gruppen: Liste, Anlegen und Umbenennen laufen über YNAB (ADR 0088
   Punkt 1), die Kategorieauswahl und die Regeln lesen ihre Liste dort (`getCategories` in `Api.fs`). Payees kommen
   aus YNAB (`getPayees`). Jedes Konto ist YNAB-gespiegelt, ein BB-eigenes gibt es nicht (ADR 0016); Anlegen und
   Schließen eines Kontos fehlen.
   Verfeinert am 2026-12-06 (ADR 0111, Roman hat vier Fragen entschieden): [x] `budgeting-c4t7k` (Kategorienliste in
   BB mit Schattenvergleich, Deploy-Ziel 22.12.), [x] `budgeting-h5n8x` (Picker, Seite Kategorien und Regeln lesen die
   Liste), [x] `ledger-b3q6w` (Bob liest die Liste, Cache entfällt), [x] `budgeting-w6s2a` (Schreibwege schreiben in
   die Liste, ohne YNAB-Ziel mit eigener Id), [x] `ledger-a7k4t` (Kontenwahl aus `ledger_accounts`, Schattenvergleich
   der Konten). Payees sind erledigt: die Vorschläge kommen schon aus den Buchungen. Neue Konten legt Roman bis zum
   Termin in YNAB an. Bleibt eine Zeile, nach Punkt 4, mit Skizze: Konto anlegen (Art, Anfangssaldo als Buchung),
   schließen bei Saldo 0 und wieder öffnen. In YNAB ausgeblendete Kategorien werden beim Schalter (Punkt 7)
   deaktiviert.
3. **Import ohne YNAB-Abgleich.** Ein Abruf bucht nichts, wenn das Lesen der YNAB-Buchungen scheitert (ADR 0093
   Punkt 8). Nötig ist die Duplikatprüfung allein gegen das Kassenbuch, für Comdirect und ING.
   Verfeinert am 2026-12-05 (ADR 0110): `banking-import-sw1zc` (Schattenprüfung, Deploy-Ziel 22.12.), danach
   `banking-import-rw1j5` (Umstieg, nach Durchsicht im Januar). Auch der Order-ID-Vorschlag liest heute YNAB und
   zieht mit rw1j5 um.
4. **Schreibwege ohne YNAB.** Erfassen, Kategorie, Split, Memo, Payee, Prüfvermerk und Lena fragen schreiben erst ins
   Kassenbuch und pushen dann (ADR 0021); ohne YNAB bleibt an jeder Buchung „noch nicht in YNAB“. Das Verwerfen einer
   Erfassung geht zuerst zu YNAB und scheitert (ADR 0091). Bei einem Übertrag legt YNAB die Gegenbuchung an, das muss
   BB selbst tun. Bob liest die Kategorien aus YNAB und pusht dorthin (`BotApi.fs`). Bobs Lesen ist nach Punkt 2 gezogen
   (`ledger-b3q6w`), hier bleibt sein Push.
   Geschnitten am 2026-12-06 (ADR 0112, Roman hat vier Fragen entschieden: ohne Ziel nur BB ohne Vormerkung,
   Gegenbuchung ab sofort immer, Übertragszeilen im Split mitbauen, Bob meldet `pushed_to_ynab: false` ohne Fehler).
   Acht Tasks, seit dem 2026-12-07 elf (ledger-g6x1m in vier geschnitten), seit dem 2026-12-08 zehn (ledger-r8b3k
   gestrichen, Nachtrag ADR 0112: neue Fähigkeiten nur noch ohne YNAB-Ziel), in dieser Folge: [x] `ledger-p4n7c` (eine Entscheidung „YNAB-Ziel“, Feld-Schreibwege ohne
   Ziel), [x] `ledger-t8k2h` (Neue Buchung, Verwerfen, Löschen, Wiederherstellen ohne Ziel),
   [x] `ledger-w3r9d` (Lesesicht „wartet auf YNAB“), [x] `ledger-h5d2n` (Split ohne Ziel, Übertrag setzen lehnt ab bis
   g6x1m; abgeteilt aus t8k2h), [x] `ledger-q5p0v` (Probelauf gegen YNAB für Überträge), [x] `ledger-g6x1m`
   (Gegenbuchung in BB mit YNAB-Ziel, beide Seiten als Paar, der Spiegel verknüpft YNABs), ~~`ledger-r8b3k`~~
   (Wiederherstellen mit Ziel, gestrichen), [x] `ledger-n2c7d` (Überträge ohne YNAB-Ziel, Ablehnungen fallen,
   Wiederherstellen abgeteilt), [x] `ledger-w4r8t` (Wiederherstellen ohne Ziel), [x] `ledger-s2f8v` (Übertragszeilen im Split, nur ohne Ziel), [x] `ledger-c9j4q` (Bobs Push ohne Ziel),
   [ ] `banking-import-m7b3z` (Import-Push ohne Ziel, nach `banking-import-rw1j5`). ~~`ledger-v7c6q`~~ (Altbestand der
   Split-Gegenbuchungen, verworfen 2026-12-09: in der Produktion alle 210 Übertragszeilen schon verknüpft). Die Sperren durch `Reconciled`
   bleiben bei Punkt 5.
5. **Abgleich und ETF** (Roman, 2026-12-04). Einen eigenen Abgleich-Schritt braucht BB nicht, der Vergleich von
   Kontostand und Bankstand reicht. Beim Verfeinern prüfen, ob BB den Bankstand heute neben dem Kontostand zeigt, und
   was für Buchungen gilt, die YNAB als `Reconciled` markiert hat (heute sperrt das Befehle). Die Bewertung des
   Geldmarkt-ETF braucht Roman bis zum Termin nicht. `ledger-nb4tv` ist verworfen (Grooming 2026-12-10, setzte ein
   YNAB-Konto voraus), das ETF-Konto kommt mit der Zeile „Konto anlegen“ aus Punkt 2. Das ETF-Konto selbst
   bleibt ein Konto im Kassenbuch (Punkt 2).
   Verfeinert am 2026-12-09 (ADR 0114, Roman): Bankstand nur beim Abruf (Comdirect, ING), verglichen mit dem von der
   Bank bestätigten Saldo (Import oder geprüft), `Reconciled` und seine Sperren bleiben, Anzeige im Kassenbuch je Konto.
   [x] `banking-import-xg30v` (Comdirect-Saldo als Bankstand), [x] `banking-import-hgnck` (ING-Saldo per HKSAL),
   [x] `ledger-bvw57` (Lesesicht Bankvergleich), [x] `ledger-j7ke3` (Anzeige im Kassenbuch, nach Skizze B und D).
6. **Report „Ausgaben je Kategorie und Monat“** (Roman, 2026-12-04, Vorbild YNABs „Income v Expense“). Gewählte
   Kategorien als Zeilen, Monate als Spalten. Je Kategorie die Summe des Zeitraums, je Monat die Summe aller gewählten
   Kategorien, unten rechts die Gesamtsumme. Zeitraum: letzte 3, 6 oder 12 Monate, letztes Jahr, frei. Die Zelle ist
   die Aktivität aus dem Kassenbuch, die das Budget schon rechnet (`Ledger.QueryHandlers.getMonthlyActivityByCategory`),
   das Kassenbuch hält die ganze Historie aus YNAB (Vollabruf ab 1900-01-01). Braucht YNAB nicht, lässt sich aber bis
   zum Termin gegen YNABs Report prüfen. Beim Verfeinern klären: Spalte Durchschnitt, Einnahmen nach Payee,
   Kontofilter, Ort in BB (Vorschlag: Tab im Budget), Skizze. Mehr Reports baut BB bis zum Termin nicht.
   Verfeinert am 2026-12-10 (Research, Skizze, Roman): eigene Seite Reports, mit Ø, Gruppen und Einnahmen nach Payee,
   ohne Kontofilter. [x] `budgeting-t5ke3` (Lesesicht), [x] `budgeting-jjy6p` (Seite), [x] `budgeting-rp097` (Buchungen zum Betrag).
7. **Abschalten.** Ein Schalter „ohne YNAB“ (kein Spiegel, kein Push, kein Echo, kein Nachziehen, keine Hinweise
   „noch nicht in YNAB“) und ein Probelauf im Januar, solange das Abo als Rückweg noch läuft. Vor dem Probelauf hat
   die Übernahme im Hintergrund alle alten Budget-Monate geholt. Am 1. Februar, nach dem Monatswechsel: den Februar
   ein letztes Mal beobachten (YNABs Vortrag als letzter Vergleichswert), letzter Vollabruf des Spiegels, Export aus
   YNAB (der Export enthält laut YNAB keine Targets und keine Notizen). Danach Rückbau: Context `ynab-sync`, Spiegel, Echo,
   Rückschreibung, YNAB-Felder in den Einstellungen.
   Vor dem Schalter zu klären (Review-Lauf 2026-12-06 über budgeting-w6s2a): Der Spiegel-Lauf markiert jede Zeile der
   Kategorienliste als in YNAB gelöscht, die vor seinem Abruf in der Liste stand und in YNABs Antwort fehlt
   (`CategoryList.rowsAfterFetch`). Eine ohne YNAB-Ziel in BB angelegte Kategorie oder Gruppe (eigene Guid) verschwände
   so aus Seite, Picker und Bobs Liste, sobald noch einmal gespiegelt wird (Probelauf mit Rückweg). Der Spiegel darf
   Zeilen, die nur BB kennt, dann nicht markieren.
   Verfeinert am 2026-12-10 (Roman): umschalten, sobald alles gebaut ist, **ohne Rückweg** (BB holt nichts nach YNAB
   nach, YNAB bleibt bis zum 1. Februar Nachschlagewerk). Damit tritt der Spiegel-Fall oben nicht ein (mit Ziel geht
   jede neue Kategorie nach YNAB, nach dem Schalter spiegelt nichts mehr). Sichtbare YNAB-Texte verschwinden mit dem
   Schalter, der Code danach. Folge: [x] `budgeting-mz7gg` (Budget ohne YNAB, Punkt 1 Stufe 2 mit den Befehlen, 2026-12-11), [x] `budgeting-h4r7n` (Historie ohne YNAB-Ziel nicht „noch offen“, 2026-12-11),
   [x] `banking-import-rw1j5` und `banking-import-m7b3z` (Punkt 3 und 4, 2026-12-11), [x] `ynab-sync-t62zr` (Entscheidung „ohne
   YNAB“, alle Stellen hören darauf, 2026-12-12), [x] `ynab-sync-f21nv` (Umschalten in den Einstellungen, letzter Spiegel-Lauf,
   ausgeblendete Kategorien deaktivieren und danach sichtbar, 2026-12-12; Zielkonten bleiben als YNAB-Konto-Id bis „Konto anlegen“), [x] `ledger-k2p9w` („Gelöscht“ nach Ursache benennen, 2026-12-12), [x] `ynab-sync-hvgyk` (YNAB verschwindet aus der
   Oberfläche, 2026-12-12). [x] Umgeschaltet: Roman hat „Ohne YNAB weiter“ am 2026-12-14 gedrückt. Danach als Zeilen: Rückbau (Context `ynab-sync`, Spiegel, Echo, Referenz, Übernahme), sobald ein
   paar Tage ohne YNAB gut liefen; Konto anlegen, schließen, wieder öffnen (Punkt 2) kurz nach dem Schalter, mit
   Skizze; Export aus YNAB von Hand vor dem 2. Februar. Der Export enthält keine Notizen: Notizen an Kategorien,
   Konten und Monaten in YNAB vorher von Hand sichern (BB hat dafür noch keinen Ort; Research
   `research/ynab-funktionen-katalog-2026-12-11.md`).

Erledigt sich mit dem Termin: `ynab-sync-c7aag` (YNABs Payee-Zuordnung überschreibt Importe), geschlossen am 2026-12-08.

Entschieden (Roman, 2026-12-04, ADR 0106): ein Report (Punkt 6), kein eigener Abgleich-Schritt, keine ETF-Bewertung
bis zum Termin. In YNAB gibt es weder ein Kreditkartenkonto noch geplante Buchungen, die Rechnung in Punkt 1 braucht
dafür keine Regeln.

## Laufend
Unabhängig von den Etappen, weil es im Alltag stört, eine Sicherheitsgrenze betrifft oder
jede Arbeit bremst.

- `infrastructure-g4wy8` Verbindungsabbrüche
- ✓ `categorization-sr0zs` Regeln prüfen beim Abruf denselben Text, den BB anzeigt (2027-01-02)
- ✓ `ledger-mj3a9` Bob-Betragsdeckel (2026-11-10)
- `ledger-t4rk8` Betrag eines Übertrags in BB ändern
- ✓ `design-system-ak97z` Umschalter im Sheet Betrag hält die Tastatur offen (2026-11-10)
- `infrastructure-mshaf` Gate schneller und stabil
- `infrastructure-rm6zb` Wächter gegen Formatangaben in interpolierten Strings (Fable)
- ✓ `banking-import-y7m4r` Spike FinTS-Sonde gegen die ING (2026-11-22, ADR 0102)
- ING per FinTS (aus `banking-import-r28hx`, ADR 0102 und 0103), bereit: `banking-import-qtta4` (Abruf quellneutral),
  `banking-import-xhvs8` (Sidecar), `banking-import-pg8ba` (CAMT-Leser), danach `infrastructure-kdrft` (Compose und
  Deploy), `ledger-jebte` (Ereignis), `banking-import-jjwms` (Einstellungen im Server), `banking-import-pf5n2` (Abruf),
  `banking-import-qyasr` (Bei der ING geändert?), `banking-import-t7adz` (ein Lauf für beide Banken). Wartet auf eine
  Skizze: `banking-import-n4z2a` (Karte ING) und `banking-import-kxjj1` (Ergebnis je Bank). Roh: `infrastructure-wn83c`
  (Sidecar nur zur ING).

## Danach, bei Bedarf
- Regeln (Roman, 2027-01-01, Vision „Regeln · Sehen, was sie tun“), nach `categorization-sr0zs` in dieser Reihenfolge:
  - Übersicht nach Kategorie mit letztem Treffer und Anzahl, dazu Vorrang für ein Paar statt der Prioritätenliste mit Pfeilen
    und der Betrag als Zusatzbedingung (genauer Betrag), mit dem Angebot, ihn nach einer Preisänderung anzupassen: `categorization-a008q`, `categorization-k57rh`, `categorization-gkrpn` (fertig, nicht deployt, ADR 0128).
  - „Regeln prüfen“ wie „Targets prüfen“: neue Regeln vorschlagen, kaputte und oft korrigierte anpassen, doppelte und lange stille löschen.
    Gerechnet, kein LLM: `categorization-xy7vk`.
- Steckbriefe (Roman, 2026-12-14, ADR 0116, Kontext `factsheets`): Übersicht aller Verträge und Finanzdinge an der
  Kategorie, fünfter Ort. Erste Version in Wochenendgröße, Umfang in der Vision. Ob vor, neben oder nach Etappe 4, ist
  offen (Vision, Open questions). Server factsheets-bzan0 erledigt (15.12.), Skizze factsheets-mww7f wartet auf Freigabe,
  Seite factsheets-rxszj und Verzahnung factsheets-zpdet danach.
- Weitere Reports (Roman, 2026-12-04): die Aufteilung der Ausgaben als Anteile (YNABs „Spending Breakdown“) nutzt er
  selten, also erst, wenn sie fehlt. Vermögen über die Zeit („Net Worth“) ist da
  (`ledger-xk67j`, erledigt 2026-12-22, ADR 0117), der Immobilienkredit später. Der eine Report, den er braucht, steht in Etappe 4 Punkt 6.
- Report „Ausgabenentwicklung“ (Roman, 2026-12-26): wofür mehr und weniger ausgegeben wurde als in denselben Monaten davor, mit
  Ursache. Als `budgeting-cjv3s` (Lesesicht) und `budgeting-s0shb` (Seite) verfeinert, die Lesesicht in
  `todo/`, die Seite im Backlog, bis die Lesesicht fertig ist. Skizze unter `design/skizzen/budgeting-s0shb/`.
- Sparrate (Roman, 2027-01-02, Vision „Sparrate · Sind wir auf einem guten Weg?“), noch kein Ticket: je Kategorie eine Verwendung
  (Vermögensaufbau, gebunden, frei), dazu „davon Vermögen“ für die Kreditrate und ein Monatsbetrag für das, was außerhalb von BB läuft, und
  ein vierter Tab unter „Reports“ mit den letzten zwölf Monaten und dem Jahr davor. Der vierte Tab braucht einen Nachtrag zu ADR 0115. „Gebunden“ beantwortet
  auch, was bei der Idee „Feste Kosten“ (nächster Punkt) als fest gilt: beim Verfeinern zusammen ansehen.
- Ideen für weitere Reports (Roman, 2026-12-26), nur festgehalten, kein Ticket:
  - Feste Kosten: was das Leben je Monat fest kostet, Jahresbeiträge als Zwölftel, daneben der bewegliche Rest und wie viele
    Monate das Geld im Budget die festen Kosten deckt. Offen: was als fest gilt (Vorschlag: Kategorien mit laufendem
    Steckbrief, dazu eine Handauswahl).
  - Verträge im Preisverlauf: Jahreskosten je Steckbrief seit Beginn, letzte Erhöhung und nächster Kündigungstermin. Sauber nur,
    wo eine Kategorie genau einem Vertrag entspricht.
  - Gespart oder Kursgewinn: die Veränderung des Vermögens getrennt nach Einzahlungen und Kursbewegung. Braucht einige Monate
    Depotbestände.
  - Wo das Budget nicht hält: welche Kategorien Roman regelmäßig durch Verschieben auffüllt und welche das Geld hergeben.
    Braucht einige Monate Bewegungen in BB. „Targets prüfen“ vergleicht nur Target und Ausgaben.
  - Das Jahr als Muster: Kategorie × Kalendermonat über alle Jahre, welche Monate immer teuer sind. Nur Rückblick, Prognosen
    bleiben Nicht-Ziel der Vision.
- Budget-Stufe 3: erwartete Einnahme, Leihen, Entwurf, Targets mit Deckel.
  ✓ Die erwartete Einnahme (Kindergeld, gelb statt rot) ist gebaut und deployt, ADR 0127, 2027-01-01:
  `budgeting-sctz7` (hinterlegen und erkennen) und `budgeting-wht0m` (gelbe Anzeige). YNABs „Expected Income“ ist nach den Quellen nur ein Monatswert neben der Summe der Targets und ändert Zu verteilen
  vermutlich nicht.
- „Zählt ab“ (Roman, 2027-01-01, `ledger-j9a13` im Backlog): das früh gekommene Gehalt prüfen und erst ab dem Ersten im Budget zählen
  lassen. Nach der erwarteten Einnahme.
- Offene Auslagen (Roman, 2027-01-01), nur festgehalten, kein Ticket: ein Merker „kommt zurück“ an der Buchung, mit Person, erledigt durch die
  Zuordnung der Erstattung, dazu eine Liste der offenen mit Summe und Alter. Ohne Wirkung auf Zu verteilen und Buddy. Davor ausprobieren, ob eine
  Kategorie „Auslagen“ mit festem Puffer reicht, auf die auch die Erstattung gebucht wird.
- Ideen aus dem YNAB-Katalog (Research `research/ynab-funktionen-katalog-2026-12-11.md`, Roman 2026-12-11):
  - Kategorien mit freiem Geld zeigen (Filter oder Sortierung nach „Frei“), für die Suche, woher Geld für eine
    größere Anschaffung kommt (YNAB „Focused View: Money Available“).
  - Rückgängig für Zuweisen und Verschieben als Gegenereignis, Vorstufe zum Entwurf (YNAB Undo).
  - Zuweisen wie im Vormonat oder nach Ø der Ausgaben, für Kategorien ohne Target am Monatsersten (YNAB Auto-Assign).
  - Tempo je Kategorie: Ausgegeben gegen den Fortschritt des Monats, etwa als Balken mit Marke „heute“
    (Toolkit for YNAB „Pacing“).
  - Summe aller Targets des Monats als eine Zahl, zusammen mit der erwarteten Einnahme (YNAB „Cost to Be Me“).
- ETF-Bewertung. ING-Import ist nach „Laufend“ gerückt (2026-11-20).
- Depots (ADR 0117, Roman 2026-12-18, `ledger-d3p7v`): ING-Direkt-Depot als zwei Konten (Geldmarkt-ETF im Budget,
  Direkt-Depot außerhalb), Bestand per HKWPD, Bewertung einmal im Monat. Kette: `banking-import-vypb5` (erledigt),
  `ledger-r1w23` (erledigt), `ledger-fb961` (aufteilen, Entscheidung Roman steht), `banking-import-g8j9q`,
  `budgeting-wbvzn`, `ledger-k4v9p`, `ledger-zjh7n`, dann `banking-import-h6qw5`, `banking-import-rrvwj`,
  `ledger-nwd34` (erledigt 2026-12-21), `ledger-qj7tk`, `ledger-tfcyr` (Glattziehen mit Roman, nach dem Einordnen in ledger-qj7tk) und `ledger-xk67j` (erledigt 2026-12-22). Consors ist
  per FinTS lesbar (Sonde `banking-import-krjey`, 2026-12-31), eine TAN beim ersten Login. ✓ In BB gebaut (ADR 0126, 2026-12-31, noch nicht deployt):
  `banking-import-x8aj9` (Sidecar), `banking-import-khyrs` (Server) und `banking-import-nqgt0` (Karte und TAN). Wie lange es ohne TAN geht, zeigt `consors.sh --tan-vorab` (etwa am 7. Januar und Ende Januar).
- Benachrichtigungen: ✓ `ledger-fkbqw` (neue Fragen über Web-Push, 2026-12-23, löst `ledger-g47hp` über ntfy ab), offen `banking-import-r9tfx` (Verlust der
  Bankverbindung melden, über Web-Push)
- ~~`budgeting-bk6tq`~~ Auffüllen auf einen festen Betrag am Monatswechsel, verworfen (Roman, 2026-12-23): „Zurücklegen“ reicht
