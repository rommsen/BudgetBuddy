---
id: ADR-0123
title: Nachricht über ntfy an den Gefragten, gebündelt, ohne Buchungsdaten, das Thema als Secret
scope: global
status: superseded
date: 2026-12-23
supersedes: []
superseded_by: [0124]
amends: [0071]
related_tasks: [ledger-g47hp, ledger-p2hd0, infrastructure-hndrc]
related_adrs: [0071, 0083, 0121, 0122]
related_research: []
---

# ADR-0123: Nachricht über ntfy an den Gefragten, gebündelt, ohne Buchungsdaten, das Thema als Secret

## Context

Seit ADR 0122 fragt ein Nutzer einen anderen zu einer Buchung. Der Gefragte sieht das nur, wenn er BB öffnet. ADR 0071 Punkt 9
sah für Nachrichten einen eigenen Web-Push-Kanal vor (Schlüssel, Abos, Service Worker), gebaut wurde er nicht. Roman hat am
2026-12-22 ntfy gewählt, die Nachricht 5 Minuten nach der letzten Frage und als Inhalt nur Name und Zahl.

ntfy.sh ist ein fremder Dienst. Wer den Namen eines Themas kennt, liest mit und kann selbst senden, eine Anmeldung gibt es dort
nicht. In BB gilt „Secrets gehen nie an den Client“. Das Thema muss trotzdem auf das Handy, sonst lässt es sich nicht abonnieren.

## Decision

1. **Kanal ist ntfy.sh.** BB schickt JSON per POST an die Wurzel, das Thema steht im Rumpf und in keiner Adresse. Umleitungen
   folgt BB nicht. Zeitlimit 10 Sekunden.
2. **Inhalt sind drei Felder:** Thema, Satz und die Basis-Adresse von BB als Ziel des Tipps. Der Satz nennt die Fragenden und die
   Zahl der Fragen. Buchung, Betrag, Kategorie, Memo und Ids stehen nie darin.
3. **Entprellung:** fällig 5 Minuten nach der jüngsten oder 30 Minuten nach der ältesten noch nicht gemeldeten Frage. Eine reine
   Funktion mit der Uhr als Parameter, geprüft im Takt von einer Minute.
4. **Zustand je Frage.** `question_notifications` hält die Id jeder gemeldeten Frage. Zu melden ist eine offene Frage an einer
   sichtbaren Buchung, gestellt seit dem Einschalten (`user_notifications.enabled_since`) und nicht in der Tabelle. Alte Lena-Flags
   und eine wieder geöffnete Frage brauchen damit keinen Sonderfall.
5. **Erst senden, nach 2xx genau die gezählten Fragen eintragen.** Ein Absturz dazwischen gibt höchstens eine doppelte Nachricht.
   Scheitert das Eintragen, merkt sich der laufende Server die Fragen und trägt sie im nächsten Takt nach.
6. **Störungen** stehen nur im Speicher, je Nutzer und Thema. 429, 5xx und eine fehlende Antwort: neuer Versuch nach 1, 5, 15 und
   danach je 60 Minuten, die Zahl wird je Versuch neu berechnet. Andere 4xx: kein neuer Versuch bis zu einer Änderung in den
   Einstellungen, einer angenommenen Testnachricht oder einem Neustart; die Einstellungen nennen den Status.
7. **Das Thema ist ein Secret mit einer benannten Ausnahme.** 22 zufällige Zeichen (128 Bit) ohne Namen und ohne Hinweis auf BB,
   verschlüsselt gespeichert, nie in Log, Fehlertext, `AppSettingsView` oder Nutzerliste. `NotificationsApi` gibt es nur an den Nutzer
   aus `X-BB-User` heraus und nur, solange seine Nachrichten eingeschaltet sind. Jeder kann sein Thema ersetzen.
8. **Ohne `BB_PUBLIC_URL` sendet BB nichts.** In der Produktion setzt `compose.yaml` die Variable. Ein lokaler Server mit einer Kopie
   der Produktionsdaten schreibt damit niemandem.

## Consequences

### Positive
- Kein eigener Push-Kanal mit Schlüsseln, Abos und Service Worker.
- Fragen hängt nicht an ntfy: Eine Störung dort verzögert nur die Nachricht.
- Ein weiterer Anlass (etwa der Verlust der Bankverbindung) kann Kanal, Thema und Störungsregeln mitbenutzen.

### Negative
- ntfy.sh sieht Zeitpunkt, Vornamen, Zahl der Fragen und den Hostnamen von BB. Der Hostname steht schon öffentlich im Repo.
- Ohne Anmeldung (ADR 0121) kann ein Gerät im Tailnet einen anderen Nutzer angeben und dessen Thema lesen. Vertretbar, weil
  dasselbe Gerät alle Buchungen lesen kann.
- Jedes Handy braucht die App ntfy und für den Tipp auf die Nachricht Tailscale.
- Fehlt die Antwort, obwohl ntfy die Nachricht angenommen hat, kommt sie doppelt.

### Neutral
- Nach dem Ausschalten bleibt das Thema gespeichert, wieder eingeschaltet gilt dasselbe Abo.

## Alternatives considered

- **Web-Push (ADR 0071 Punkt 9):** eigene Schlüssel, Abos je Gerät und ein Handler im Service Worker. Für einen Satz zu viel.
- **Ein Zeiger „zuletzt gemeldet“ je Nutzer:** versagt, wenn während des Sendens eine Frage dazukommt.
- **Erst eintragen, dann senden:** ein Absturz dazwischen verlöre die Nachricht.
- **Die Nachricht als Ereignis im Log:** sie ist keine Entscheidung und bewegt kein Geld (ADR 0083).
- **Eigener ntfy-Server:** ein weiterer Dienst im Homelab, der von außerhalb des Tailnets erreichbar sein müsste.
