---
id: ADR-0124
title: Nachricht über Web-Push an die Geräte des Gefragten, gebündelt und ohne Buchungsdaten
scope: global
status: accepted
date: 2026-12-23
supersedes: [0123]
superseded_by: []
amends: [0071]
related_tasks: [ledger-fkbqw, ledger-g47hp, banking-import-r9tfx, infrastructure-jsys4, ledger-qbt3r]
related_adrs: [0010, 0057, 0071, 0083, 0121, 0122, 0123]
related_research: []
---

# ADR-0124: Nachricht über Web-Push an die Geräte des Gefragten, gebündelt und ohne Buchungsdaten

## Context

ADR 0123 schickte die Nachricht bei neuen Fragen über ntfy. Gebaut, aber nie deployt. Roman hat das am 2026-12-23 verworfen: Er will
keine zweite App, die Nachricht soll von BB kommen, und ein Tipp soll zu den Fragen führen. Roman und Lena nutzen Android und PCs.
Souls nutzt Web-Push auf Android.

BB erzeugt seinen Service Worker mit Workbox (`generateSW`, ADR 0010, ADR 0057). Der Server schickt Anfragen an Adressen, die ein
Client nennt.

## Decision

**Aus ADR 0123 bleibt:**

1. **Entprellung:** fällig 5 Minuten nach der jüngsten oder 30 Minuten nach der ältesten noch nicht gemeldeten Frage. Eine reine
   Funktion mit der Uhr als Parameter, geprüft im Takt von einer Minute.
2. **Zustand je Frage** in `question_notifications`. Zu melden ist eine offene Frage an einer sichtbaren Buchung, gestellt seit dem
   Einschalten und nicht in der Tabelle.
3. **Erst senden, nach 2xx genau die gezählten Fragen eintragen.** Scheitert das Eintragen, merkt sich der laufende Server die Fragen
   und trägt sie im nächsten Takt nach.
4. **Inhalt:** Name der Fragenden und Zahl. Buchung, Betrag, Kategorie, Memo und Ids stehen nie darin.
5. **Pausen** nach 1, 5, 15 und je 60 Minuten bei 429, 5xx und fehlender Antwort, nur im Speicher. Andere 4xx: kein neuer Versuch.
6. **Ohne `BB_PUBLIC_URL` sendet BB nichts.** Ein lokaler Server mit einer Kopie der Produktionsdaten schreibt damit niemandem.

**Neu:**

7. **Kanal ist Web-Push.** Paket `Lib.Net.Http.WebPush` 3.3.1 mit eingespeistem `HttpClient`, `aes128gcm` (RFC 8291) und VAPID
   (RFC 8292). Keine eigene Kryptografie. Keine Umleitungen, Zeitlimit 10 Sekunden, Dringlichkeit `high`, weil Android Nachrichten
   sonst im Ruhezustand zurückhält. Der Rumpf trägt Satz und Ziel (`#/fragen`).
8. **Abo je Gerät** in `push_subscriptions`, der Endpoint ist der Schlüssel. Wechselt der Nutzer des Geräts, gehört das Abo ihm, mit
   neuem `enabled_since`. Eine Frage gilt als gemeldet, sobald ein Gerät angenommen hat. Fällig ist sie je Nutzer über die Geräte, die
   gerade dürfen; Pausen und Ablehnungen gelten je Gerät. 404 und 410 löschen das Abo.
9. **BBs Schlüsselpaar** entsteht beim ersten Bedarf, eine Zeile in `push_keys`, der private Teil verschlüsselt. Lässt er sich nicht
   entschlüsseln, erzeugt BB kein neues, das entwertete jedes Abo. Absender (`sub`) ist `BB_PUBLIC_URL`, deshalb nur noch https.
10. **Erlaubte Endpoints:** https auf `fcm.googleapis.com` und `updates.push.services.mozilla.com`. Sonst wäre der Server ein Weg,
    Anfragen an beliebige Adressen im Tailnet zu schicken. Endpoint, `p256dh` und `auth` stehen nie in Log oder Fehlertext.
11. **Der Service Worker bleibt von Workbox erzeugt.** `push-sw.js` kommt über `importScripts` dazu, ohne `fetch`-Listener und nicht im
    Precache. Beide Dateien gehen mit `Cache-Control: no-cache` hinaus.
12. **Ein Tipp** holt die offene App nach vorn und bittet sie um die Seite; sie bestätigt und navigiert selbst. Ist auf
    Kassenbuch, Durchgehen oder „Fragen an dich“ eine Eingabe an einer Buchung offen (Memo, Betrag, Payee oder Aufteilung) und
    führt die Nachricht auf eine andere Seite, bestätigt die App ebenso, bleibt aber auf der Seite und zeigt „Seite nicht
    gewechselt“ mit „Ansehen“. Erst „Ansehen“ wechselt und verwirft den Entwurf (Entscheidung Roman 2026-12-24, ledger-qbt3r).
    Bis dahin wechselte sie sofort, und der Entwurf ging verloren. Eine angefangene „Neue Buchung“ bleibt beim Seitenwechsel
    erhalten und hält ihn nicht auf. Ohne Bestätigung navigiert der Worker ihr Fenster, ohne offene App öffnet er eines.
13. **„An“ steht nur da, wenn der Browser ein Abo hat und der Server genau dieses bestätigt.** Der Browser merkt sich Endpoint und
    Nutzer. Hat er das Abo ersetzt oder verworfen oder gehört das Gerät jemand anderem, zieht der nächste Start der App es nach.
    Einen Handler für `pushsubscriptionchange` gibt es nicht. Kennt nur der Server das Abo nicht mehr, steht „Abo verloren“ da: Ein
    totes Abo neu zu melden brächte dieselbe Ablehnung.

## Consequences

### Positive
- Keine zweite App. Die Nachricht trägt BBs Namen und Symbol, der Tipp führt zu den Fragen.
- Die Ausnahme von „Secrets gehen nie an den Client“ entfällt.
- Der Push-Dienst sieht Zeitpunkt, Größe und die Adresse von BB, nicht den Text.
- Ein weiterer Anlass (Verlust der Bankverbindung) kann Kanal, Abo und Pausen mitbenutzen.

### Negative
- Jedes Gerät schaltet einzeln ein.
- Ein Gerät, das gerade pausiert, erfährt eine Frage nicht mehr, wenn ein anderes sie angenommen hat.
- Browser mit anderem Push-Dienst (Edge) lehnt BB ab.
- Geht der Schlüssel der Verschlüsselung verloren, muss jemand die Zeile in `push_keys` von Hand löschen, und jedes Gerät schaltet
  neu ein.
- Ohne Anmeldung (ADR 0121) kann ein Gerät im Tailnet ein Abo für einen anderen Nutzer anlegen. Vertretbar, weil dasselbe Gerät alle
  Buchungen lesen kann.
- Zum Öffnen braucht das Handy Tailscale. Dass die Nachricht ohne Tailscale ankommt, ist auf dem Gerät noch nicht belegt.

### Neutral
- Mit `npm run dev` gibt es keinen Service Worker, Einschalten geht nur am Build.
- Nichts davon ist auf das iPhone ausgelegt.

## Alternatives considered

- **ntfy (ADR 0123):** zweite App, ein Thema als Secret auf dem Handy, kein direkter Weg zu den Fragen.
- **`WebPush` 1.0.13 wie in Souls:** sendet nur `aesgcm`, den Vorläufer von RFC 8291.
- **Eigener Service Worker (`injectManifest`):** gäbe Precache und `/api`-Regeln aus ADR 0010 und 0057 in eigene Hand, für zwei Handler.
- **Neues Abo im Handler `pushsubscriptionchange`:** kennt dort weder Nutzer noch Remoting und ist nicht in jedem Browser mit dem alten
  Schlüssel versorgt. Der Start der App deckt denselben Fall ab.
- **Fälligkeit je Gerät:** Das erste fällige Gerät hätte die Fragen als gemeldet eingetragen, das zweite bekäme nichts.

## Nachtrag 2026-12-23 (Review-Lauf)

- Punkt 9: Ohne `BUDGETBUDDY_ENCRYPTION_KEY` erzeugt BB kein Schlüsselpaar. Der Ersatzschlüssel aus dem Rechnernamen gälte nach einem
  Deploy nicht mehr (ADR 0071 Punkt 4).
- Punkt 12: Steht „Fragen an dich“ beim Tipp schon da, kommen die neuen Fragen hinten an die Schlange.
- Punkt 13: Nachziehen, Lesen und Einschalten laufen nacheinander. Gemerkt wird ein Gerät nur, wenn das Abo nach der Antwort des Servers
  noch im Browser steht, sonst schaltete der nächste Start ein eben ausgeschaltetes Gerät wieder ein.

## Nachtrag 2026-12-23 (banking-import-r9tfx)

Es gibt eine zweite Art von Nachricht: den Verlust der Bankverbindung (ADR 0071 Punkt 9). Sie benutzt Kanal, Abo, Schlüsselpaar,
Pausen und Ablehnungen aus diesem ADR.

- **Empfänger:** nur Geräte von Roman (`romanUserId`). Das entscheidet der Server, beim Speichern des Schalters und beim Senden.
- **Eigener Schalter je Gerät**, am Anfang aus. Punkt 8 gilt mit einer Ergänzung: `push_subscriptions` trägt je Nachricht einen
  Schalter (`questions`, `bank_loss`), das Abo gibt es, solange einer an ist. Abos von vorher melden weiter Fragen und keine Bank.
  `enabled_since` gilt nur für Fragen. Wechselt das Gerät den Nutzer, ist die Bankmeldung aus.
- **Zustand** in `bank_connection_losses`: Zeitpunkt, gemeldet am, erledigt am, höchstens ein offener. Der Grund steht nur im Log.
  Geschrieben wird im Hintergrund, die Bankverbindung wartet nie darauf.
- **Fällig** 5 Minuten nach dem Verlust, von 22 bis 8 Uhr (Europe/Berlin) erst um 8 Uhr. Verbindet Roman vorher neu oder trennt er die
  Bank, entfällt sie. Fragen haben keine Nachtruhe.
- **Punkt 7:** Der Rumpf trägt Satz, Ziel und Kennung. Die Bankmeldung öffnet die Übersicht (`#/`) und hat eine eigene Kennung
  (`bb-bank`), sonst ersetzte sie eine ungelesene Frage und umgekehrt. Ohne Kennung gilt `bb-fragen`.
- **Punkt 13:** Der Browser merkt sich auch, welche Nachrichten an sind, damit ein ersetztes Abo sie behält.

Folge wie bei Fragen: Gemeldet ist ein Verlust, sobald ein Gerät angenommen hat. Ein Gerät, das gerade pausiert, erfährt ihn dann nicht.
