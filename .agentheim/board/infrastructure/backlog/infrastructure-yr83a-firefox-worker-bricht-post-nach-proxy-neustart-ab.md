---
id: infrastructure-yr83a
title: "Firefox-Worker bricht nach Proxy-Neustart POST-Anfragen ab, nur Abmelden hilft"
status: backlog
type: bug
context: infrastructure
created: 2026-12-11
completed:
depends_on: []
blocks: []
tags: [netzwerk, firefox, tailscale, service-worker, pwa]
related_adrs: [0010, 0057]
related_research: []
prior_art: [infrastructure-g4wy8, infrastructure-y6atr, infrastructure-bnbdc]
---

## Why
Der Fall aus infrastructure-g4wy8 (Spike Verbindungsabbrüche) ist nach einem Deploy zurück. Laut Spike ist das der
Anlass für einen eigenen Bug mit Abhilfe in der Worker-Konfiguration. Roman sah im Kassenbuch und auf der Budget-Seite
wiederholt „… konnte nicht geladen werden“, bis er den Worker in Firefox von Hand abmeldete. Das darf nach einem
Deploy nicht nötig sein.

## Befund 2026-12-11 (Produktion, Logs vom Conductor gelesen)
- Der Deploy um 14:55 (budgeting-m4r3z) hat `tailscale_budgetbuddy` neu erstellt (StartedAt 13:55:15Z).
- Danach meldete der Proxy in Wellen `GOAWAY` und `context canceled`: 13:59Z (45 / 91), 14:04Z (65 / 91), 15:37Z
  (156 / 283). Die letzte Welle kam 1 h 40 min nach dem Neustart, ohne neuen Neustart.
- Die App sah bei POST `Unexpected end of request content` (Fehler 500) quer über alle Bereiche: `getLedgerEntriesPage`,
  `getSyncHistory`, `getBudgetMonth`, `syncBudgetMonth`, `YnabApi/getCategories`. Alle GET-Anfragen in derselben Zeit
  endeten mit 200. Der Server hatte keinen eigenen Fehler.
- 15:37Z: 120 Anfragen, 16 mit 500, Mittel 501 ms. Nach dem Abmelden des Workers in Firefox (`about:serviceworkers`,
  „Abmelden“, neu laden): 15:39Z bis 15:40Z 111 Anfragen, alle 200, kein GOAWAY, Mittel 227 bis 283 ms.
- Der abgemeldete Worker war erst seit dem 2026-12-05 registriert (Abmelden im Spike). Die Vermutung des Spikes, ein
  Worker altere erst nach Wochen in diesen Zustand, trägt damit nicht.
- Schon nach dem Deploy um 12:13 gab es um 11:26Z vier abgebrochene POST bei `syncBudgetMonth`. Das Proxy-Log dazu ist
  mit dem Neustart um 13:55Z verloren.

## What
Nach einem Neustart des Tailscale-Proxys (jeder Deploy) laufen POST-Anfragen aus Firefox mit installiertem Worker ohne
Abbrüche weiter, ohne dass Roman den Worker von Hand abmeldet.

## Acceptance criteria
- [ ] Ursache, warum ein Firefox-Worker nach dem Proxy-Neustart HTTP/2-Verbindungen kündigt, ist eingegrenzt oder die
      Abhilfe greift ohne sie (Gegenprobe: Proxy neu starten, Firefox mit installiertem Worker, Kassenbuch und Budget
      öffnen, Proxy-Log ohne `GOAWAY`, App-Log ohne `Unexpected end of request content`).
- [ ] Die Abhilfe liegt in der Worker-Konfiguration (`vite.config.js`, `src/Client/Pwa.fs`) oder im Weg der Anfragen,
      `compose.yaml` nur mit Grund.
- [ ] Ein Deploy mit offener Seite in Firefox führt zu keiner Meldung „… konnte nicht geladen werden“. [human-eye]

## Notes
- Prior art: infrastructure-g4wy8 (Spike, Ursache Proxy-Neustart plus alter Firefox-Worker, Gegenproben vom
  2026-12-04), infrastructure-y6atr (Retry bei Status 0), infrastructure-bnbdc (Worker übernimmt neuen Stand).
- Offene Fragen fürs Verfeinern: Hält der Worker selbst Verbindungen (`fetch`-Handler für `/api/`?) oder läuft `/api/`
  am Worker vorbei? Hilft es, `/api/` im Worker gar nicht abzufangen (`navigateFallbackDenylist`, kein Runtime-Caching
  für `/api/`)? Tritt es nur in Firefox auf (Spike: Chrome und privates Fenster fehlerfrei)?
- Bis zum Fix: nach einem Deploy in Firefox `about:serviceworkers`, BudgetBuddy „Abmelden“, neu laden.
