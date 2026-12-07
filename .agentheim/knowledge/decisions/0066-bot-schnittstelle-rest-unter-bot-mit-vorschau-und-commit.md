---
id: 0066
title: Bot-Schnittstelle als REST unter /bot/ mit Vorschau und Commit, getrennt von Fable.Remoting
scope: ledger
status: accepted
date: 2026-10-27
supersedes: []
superseded_by: []
related_tasks: [ledger-b0b7q, ledger-ay81j, ledger-c9j4q]
related_adrs: [0004, 0013, 0067, 0068]
related_research: []
---

# ADR 0066: Bot-Schnittstelle als REST unter /bot/ mit Vorschau und Commit

## Context
Bob (Hermes-Agent auf einer Hetzner-VM) soll Barbuchungen anlegen wie Quick Add. Bob liest
Mails und Webseiten, eine Prompt-Injection ist realistisch. Alles, was Bob liest, geht an
die VM und an den LLM-Anbieter. BB hat keine eigene Anmeldung; die Fable.Remoting-API ist
für den eigenen Client gebaut und ihr Wire-Format ist ein internes Detail.

## Decision
1. **Eigene REST-Routen unter `/bot/`**, als Giraffe-Handler vor dem SPA-Fallback, getrennt
   von Fable.Remoting. Kein MCP-Server; kommen später Lesezugriffe dazu, lässt sich diese
   Schicht als MCP verpacken.
2. **Zwei Schritte: Vorschau, dann Commit.** Die Vorschau prüft und löst auf, schreibt aber
   nichts ins Kassenbuch und nichts nach YNAB. Der Commit bucht genau die Vorschau und ist
   idempotent über die `preview_id`.
3. **Vorschauen im Speicher**, 15 Minuten gültig. Nach einem Neustart verfallen sie; die
   Idempotenz gilt für die Lebenszeit des Prozesses.
4. **Bearer-Token aus der Umgebung** als zweite Schicht hinter dem Proxy-Stack im
   Homelab-Repo (Caddy lässt nur `/bot/*` durch). Das Token liegt nicht in der Datenbank.
5. **Enge Rechte:** nur Ausgaben aufs Quick-Add-Konto (ADR 0004), Betragsobergrenze per
   Umgebung (Vorgabe 500 €), keine Lese-Route für Buchungen oder Salden, nur Kategorien.
   Ergänzt durch ADR 0067 (2026-10-28): Bob darf auf dem Quick-Add-Konto auch Einnahmen buchen.
6. **Eigene Herkunft `Bob`** als neuer Fall des `Actor` (ADR 0013) und der `LedgerOrigin`.
   Additiv: alte Ereignisse lesen sich unverändert, die Payload-Schema-Versionen bleiben.

## Consequences
- Bob kann den Kassenbuch-Stand nicht sehen; Rückfragen laufen über Kategorien und die
  eigene Vorschau.
- Ein kompromittierter Bob kann je Buchung höchstens bis zur Obergrenze buchen (seit ADR 0067 auch Bareinnahmen); die Grenzen über den Tag, das Datumsfenster und die Drosselung regelt ADR 0068, sichtbar
  an der Herkunft `Bob`.
- Ein Deploy zwischen Vorschau und Commit lässt den Commit mit 404 scheitern; Bob muss die
  Vorschau neu anlegen.

## Nachtrag 2026-11-07 (infrastructure-vp308)

Das Bearer-Token wird in konstanter Zeit über die SHA-256-Hashes beider Seiten verglichen (`tokenMatches` in `src/Server/BotApi.fs`). `CryptographicOperations.FixedTimeEquals` auf den rohen Bytes kehrt bei ungleicher Länge sofort zurück und verriet so die Länge des Tokens über die Antwortzeit. Die Hashes sind immer 32 Bytes lang. `push_error` und die `message` von `ynab_unavailable` sind feste deutsche Sätze, YNABs Antworttext steht nur im Server-Log. Die Grenzen aus ADR 0068 sind unverändert.

## Nachtrag 2026-11-13 (ledger-ay81j, Roman)

Bob-Buchungen gehen ohne `import_id` an YNAB (ADR 0004, Nachtrag 2026-11-13). Der Fall „YNAB kennt die `import_id` schon,
`pushed_to_ynab: true`“ entfällt. Bei einer verlorenen Antwort meldet der Commit `pushed_to_ynab: false` mit `push_error`,
und der Spiegel verknüpft die Buchung später. Ein erneuter Commit derselben `preview_id` liest den Stand aus dem
Kassenbuch und pusht nicht. Texte und Grenzen (ADR 0068) sind unverändert.

## Nachtrag 2026-12-07 (ledger-c9j4q, ADR 0112 Punkt 7)

Ohne YNAB-Ziel (`YnabTarget.readWith`: Token oder Standard-Budget fehlen oder bestehen nur aus Leerzeichen) bucht der
Commit nur ins Kassenbuch, ohne Push, ohne Fehlschlag-Ereignis und ohne Spiegel-Auslöser. Die Antwort ist 200 `booked`
mit `pushed_to_ynab: false` und `push_error: null`, auch bei einem erneuten Commit derselben `preview_id`;
`pushed_to_ynab: false` ohne `push_error` heißt „ohne YNAB gebucht, nichts zu tun“. Das Ziel liest jeder Versuch einmal
unter der Buchungssperre, vor dem Blick ins Kassenbuch; es entscheidet keine Prüfung. Mit Ziel bleibt die Antwort wie
bisher. Der Vertrag (Vorschau und Commit, Felder der Antwort, keine Lese-Route) und die Grenzen aus ADR 0068 sind
unverändert, eine ohne Ziel gebuchte Buchung zählt in Tagessumme und Tageszahl wie jede andere. In der Produktion sind
Token und Budget eingerichtet; der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer.
