# Bot-Schnittstelle für Bob (`/bot/`)

Entscheidung: ADR 0066 (ledger-b0b7q). Eigene REST-Routen, getrennt von Fable.Remoting.
Bob legt Barbuchungen in zwei Schritten an: Vorschau, dann Commit.

## Umgebungsvariablen

| Variable | Bedeutung |
|---|---|
| `BOT_API_TOKEN` | Bearer-Token aller `/bot/`-Routen. Ohne Wert sind die Routen abgeschaltet (401). Erzeugen mit `openssl rand -hex 32`. Live gesetzt seit 2026-10-28: nicht neu erzeugen ohne Absprache mit der Homelab-Sitzung, sonst verliert Bob still den Zugang. Prüfen nur auf Vorhandensein (`grep -c '^BOT_API_TOKEN=.'`), nie den Wert ausgeben. |
| `BOT_MAX_AMOUNT_EUR` | Obergrenze einer Buchung in Euro. Optional, Vorgabe 500. Nur Dezimalpunkt (`250.50`), "500,00" und "1,000" sind ungültig und ergeben die Vorgabe. Der Code deckelt bei 500 EUR, die Umgebung darf nur absenken. Der wirksame Wert steht beim Start im Log. |

Beide stehen in `.env.example` und werden in `compose.yaml` an den Container durchgereicht.

## Routen

Alle Routen verlangen `Authorization: Bearer <BOT_API_TOKEN>`, sonst 401. Unbekannte Pfade
unter `/bot/` antworten 404 als JSON.

Pfadregel: Als Bot-Pfad gelten `/bot`, `/bot/…` und `/bot%2f…`, jeweils ohne Groß-/Kleinschreibung.
Sie landen alle im Bot-Handler: ohne gültiges Token 401, mit Token 404 JSON, außer bei den
bekannten Routen. Der Caddy-Proxy auf bb-bot ist strenger: er matcht `^/bot(/|$)` mit
Groß-/Kleinschreibung, `/BOT` und `/Bot` enden dort mit 403 und erreichen BB nicht. Die
großzügigere Regel in BB greift nur, wenn eine Anfrage auf einem anderen Weg ankommt. Die Routen selbst sind exakt kleingeschrieben:
`/Bot/categories` mit gültigem Token antwortet 404 JSON, nicht mit den Kategorien. `/botanik` und
`/api/…` gehören nicht dazu.

- `POST /bot/transactions/preview` mit `amount` (Zahl in Euro, positiv, höchstens zwei
  Nachkommastellen), `direction` (`outflow` oder `inflow`), `payee`, `category` (Name oder Id),
  `date` (`JJJJ-MM-TT`, von heute minus 31 Tage bis heute, Europe/Berlin; sonst 400 mit Feld
  `date`), optional `memo`. Ein Konto-Feld gibt es nicht: gebucht wird immer auf
  das Quick-Add-Konto. Antwort 200 mit `preview_id`, `expires_at` (15 Minuten) und der
  aufgelösten Buchung. Fehler: 400 mit `fields` (Feldnamen), 422 bei Betrag über der Grenze,
  Betrag 0 oder negativ, erreichter Tagesgrenze (Code `daily_limit_reached`), fehlendem Quick-Add-Konto sowie keiner oder mehrdeutiger Kategorie
  (mit `candidates`). Eine in BB deaktivierte Kategorie gilt wie eine unbekannte: 422
  `category_not_found` mit "Keine Kategorie passt zu '…'", sie steht auch nicht in `candidates`. Bricht die Vorschau an einem internen Fehler ab, antwortet sie 500 mit
  `preview_failed` und der Meldung "Die Vorschau ist fehlgeschlagen, es wurde nichts gebucht. Eine
  neue Vorschau ist sicher." Es wird keine Vorschau gespeichert, der Grund steht nur im Server-Log.
- `POST /bot/transactions/{preview_id}/commit` bucht genau die Vorschau. 404 unbekannt,
  410 abgelaufen, 422 mit `daily_limit_reached`, wenn die Tagesgrenze inzwischen erreicht ist
  (mehrere offene Vorschauen können zusammen darüber liegen), 422 mit `category_deactivated`, wenn die Kategorie
  oder ihre Gruppe nach der Vorschau in BB deaktiviert wurde ("Die Kategorie '<Name>' ist in BB deaktiviert, bitte
  eine neue Vorschau anlegen"). Ein zweiter Aufruf bucht nicht noch einmal und liefert das erste Ergebnis, auch eine
  dieser Ablehnungen.
  Die Antwort nennt `entry_id`, `pushed_to_ynab` und bei einem Fehlschlag `push_error`.
  `push_error` ist ein fester deutscher Satz, etwa "YNAB hat abgelehnt: Buchung ungültig (HTTP 400)"
  oder "Netzwerkfehler: YNAB nicht erreichbar"; YNABs Antworttext steht nur im Server-Log.
  - Push gescheitert: Die Buchung steht trotzdem im Kassenbuch. Antwort 200 mit
    `status: "booked"`, der `entry_id` dieser Buchung, `pushed_to_ynab: false` und
    `push_error`. Bob legt dann keine neue Vorschau an. Ein zweiter Commit liefert dasselbe
    Ergebnis und versucht den Push nicht noch einmal; den Weg nach YNAB übernehmen
    "Erneut senden" in BB und der Spiegel (ADR 0021).
  - Commit abgebrochen: Antwort 500 mit `commit_failed`. Bob wiederholt den Commit mit
    derselben `preview_id`, keine neue Vorschau. Die Id der Buchung steht schon vor dem Buchen
    fest. Steht die Buchung im Kassenbuch, liefert die Wiederholung 200 `booked` mit dieser
    `entry_id` (`pushed_to_ynab` und `push_error` aus dem Kassenbuch). Steht sie nicht da,
    bucht die Wiederholung genau einmal, wieder mit Prüfung der Tagesgrenze (422
    `daily_limit_reached`, wenn sie inzwischen erreicht ist). Eine Vorschau, deren Commit
    schon begonnen hat, verfällt nicht mehr mit 410.
  - Push-Zustand unbekannt: Brach der erste Commit im Push ab (oder beim Speichern der
    YNAB-Verknüpfung danach), steht die Buchung ohne Verknüpfung und ohne Push-Fehlschlag im
    Kassenbuch. Die Wiederholung liefert 200 `booked` mit `pushed_to_ynab: false` und
    `push_error: "Ob der Push zu YNAB gelang, ist unbekannt; der Spiegel gleicht ab"`. Bob
    bucht dann nicht neu; den Abgleich mit YNAB übernimmt der Spiegel (ADR 0021).
  - Ohne YNAB-Ziel (in den Einstellungen fehlen YNAB-Token oder Standard-Budget oder sind leer, auch nur aus
    Leerzeichen, ADR 0112 Punkt 7): Der Commit bucht nur ins Kassenbuch, ohne Push. Antwort 200 `booked` mit `pushed_to_ynab: false` und `push_error: null`, auch bei
    einer Wiederholung. `pushed_to_ynab: false` ohne `push_error` heißt: ohne YNAB gebucht, nichts zu tun. Tagesgrenze,
    Datumsfenster und Kategorieprüfung gelten unverändert. In der Produktion sind Token und Budget eingerichtet; der
    Fall tritt dort erst mit dem Schalter „ohne YNAB“ (Etappe 4 Punkt 7) auf.
  - Wurde die Vorschau inzwischen weggeworfen (eine Stunde nach Ablauf), antwortet der Commit
    404 `preview_not_found` und bucht nicht.
- `GET /bot/categories` liefert `id`, `name`, `group` der wählbaren Kategorien (ohne interne,
  in YNAB versteckte, in YNAB gelöschte und in BB deaktivierte, auch nicht die Kategorien einer in YNAB gelöschten oder
  in BB deaktivierten Gruppe), in der Reihenfolge von BBs Kategorienliste. Vorschau und diese Route lesen die Liste bei
  jeder Anfrage, ohne Cache und ohne YNAB-Aufruf. Ist die Liste leer (frische Installation vor dem ersten Spiegel-Lauf),
  antwortet die Route 200 mit leerer Liste und die Vorschau 422 `category_not_found`. Bricht das Laden an einem
  internen Fehler ab, antwortet die Route 500 mit `categories_failed` und der Meldung "Die
  Kategorien ließen sich nicht laden. Ein erneuter Aufruf ist sicher." Der Grund steht nur im
  Server-Log.

## Deaktivierte Kategorien

Was in BB deaktiviert ist (die Kategorie selbst oder ihre Gruppe, ADR 0088), kann Bob nicht wählen und nicht buchen
(ADR 0097, Nachtrag 2026-12-06). BBs Kategorienliste und BBs Zustand werden bei jeder Anfrage frisch gelesen, nicht
gecacht: Eine eben deaktivierte Kategorie fehlt ab der nächsten Anfrage. Ist die Liste oder der Zustand nicht lesbar,
sperrt die Schnittstelle:
Vorschau, Commit und `GET /bot/categories` antworten 503 `category_state_unavailable` mit "BBs Kategorie-Zustand ist
nicht lesbar, Bob kann gerade nicht buchen". Es entsteht keine Vorschau und keine Buchung. Ein Commit mit dieser
Antwort hat nicht begonnen: Bob kann ihn später mit derselben `preview_id` wiederholen, nach den 15 Minuten gilt 410.

Der Commit liest BBs Kategorienliste und BBs Zustand zweimal: vor dem Start und noch einmal direkt vor dem Buchen, wenn
kein anderer Commit mehr bucht. Geprüft wird mit dem zweiten Stand, eine in der Wartezeit deaktivierte Kategorie wird
nicht gebucht. Die Gruppe der Kategorie kommt aus diesem zweiten Lesen der Liste: Wechselt die Kategorie nach der
Vorschau in eine in BB deaktivierte Gruppe, lehnt schon der nächste Commit ab. Steht die Kategorie nicht mehr in der
Liste, zählt nur ihr eigener Zustand. Eine nach der Vorschau in YNAB gelöschte oder ausgeblendete Kategorie prüft der
Commit nicht (die Vorschau gilt 15 Minuten).

## Herkunft der Kategorien

Bob liest seine Kategorien aus BBs Kategorienliste (ADR 0111 Punkt 6), nicht aus YNAB. Eine direkt in YNAB angelegte
Kategorie kennt Bob nach dem nächsten Spiegel-Lauf. Für das Lesen der Kategorien braucht BB weder YNAB-Token noch
Budget; ist YNAB nicht erreichbar, scheitert nur der Push einer Buchung (`pushed_to_ynab: false` mit `push_error`).

## Drosselung

Auf `/bot/` sind höchstens 10 Anfragen pro Minute erlaubt, gezählt über alle Bot-Anfragen vor
der Anmeldung, auch die mit 401 (so wird das Raten des Tokens gebremst). Darüber antwortet die
Schnittstelle 429 mit Code `rate_limited` im üblichen JSON-Fehlerformat und dem Kopf
`Retry-After` in Sekunden. Abgewiesene Anfragen zählen nicht mit. Die Zählung liegt im
Speicher, ein Neustart setzt sie zurück.

## Tagesgrenze

Je Kalendertag (Europe/Berlin) höchstens 500 EUR Summe (Beträge ohne Vorzeichen, Ausgaben und
Einnahmen zusammen) und höchstens 10 gebuchte Bob-Commits. Gezählt werden die im Kassenbuch
gespeicherten Buchungen mit Herkunft `Bob` nach dem Zeitpunkt des Commits, ein Neustart setzt
nichts zurück. Geprüft wird in der Vorschau und noch einmal im Commit, dort unter einer
Sperre, damit gleichzeitige Commits die Grenze nicht gemeinsam überschreiten. Die Meldung
nennt Summe und Anzahl des Tages. Die Werte stehen als Konstanten im Code (`src/Server/Ledger/Bot/Domain.fs`).
Es gibt keine Benachrichtigung und kein Flag: Bob-Buchungen stehen in YNAB unbestätigt.

Die Herkunft der Buchung ist `Bob`. Es gibt keine Lese-Route für Buchungen oder Salden.
Vorschauen liegen im Arbeitsspeicher und verfallen beim Neustart.
