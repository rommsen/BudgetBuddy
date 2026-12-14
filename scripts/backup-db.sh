#!/usr/bin/env bash
set -euo pipefail

# ============================================
# Sichern und Zurückspielen der Produktions-Datenbank auf docker-host
#
#   scripts/backup-db.sh backup [name] [--local]   Sicherung anlegen
#   scripts/backup-db.sh list                      Sicherungen auflisten
#   scripts/backup-db.sh restore <datei>           Sicherung zurückspielen
#
# Gedacht vor einem Schritt ohne Rückweg, etwa „Ohne YNAB weiter“: Sicherung davor,
# im Notfall zurückspielen. Alles nach der Sicherung ist dann verloren.
#
# Ablauf: Der App-Container wird für die Kopie kurz gestoppt (SQLite im Rollback-Journal,
# ein gestoppter Prozess heißt eine vollständige Datei ohne halbe Schreibung), die Datei
# per `docker cp` aus dem gestoppten Container kopiert, der Container wieder gestartet und
# auf healthy gewartet. Kein sqlite3 auf dem Host nötig.
#
# Der Tailscale-Container hängt per `network_mode: service:budgetbuddy-app` im Netzwerk der
# App. Startet die App neu, bekommt sie ein neues Netzwerk, Tailscale bleibt im alten und BB
# ist über das Tailnet nicht mehr erreichbar, obwohl die App healthy meldet. Deshalb startet
# das Skript Tailscale nach jedem Start der App mit neu und prüft danach den Abruf über die
# Tailnet-Adresse (Fehler beim Backup am 14.12.2026).
#
# Die Sicherungen liegen auf docker-host unter ~/budgetbuddy-backups/ (Datei je Sicherung,
# etwa 50 MB, kein automatisches Löschen). Mit --local kommt eine Kopie nach
# ~/my_apps/budgetbuddy-backups/ auf diesem Rechner, außerhalb des Repos: die Datei enthält
# echte Buchungen und darf nie ins Repo.
#
# restore legt vorher selbst eine Sicherung „vor-restore“ des aktuellen Stands an und fragt
# nach. Die Datenbank passt zum Code, mit dem sie gesichert wurde, und zu jedem neueren (die
# Migrationen laufen beim Start). Ist der Code seither zurückgegangen, erst den Code zurück.
# ============================================

HOST="docker-host"
REMOTE_DIR="budgetbuddy-backups"
LOCAL_DIR="${HOME}/my_apps/budgetbuddy-backups"

usage() {
    sed -n '7,9p' "$0" | sed 's/^# //'
    exit 2
}

# Läuft auf docker-host. $1 = Aktion, weitere Argumente je Aktion.
remote() {
    ssh -o BatchMode=yes "$HOST" bash -s -- "$@" <<'REMOTE'
set -euo pipefail
CONTAINER="budgetbuddy-app"
TAILSCALE="tailscale_budgetbuddy"
DB="/app/data/budgetbuddy.db"
DIR="$HOME/budgetbuddy-backups"
mkdir -p "$DIR"
chmod 700 "$DIR"

wait_healthy() {
    for _ in $(seq 1 60); do
        status=$(docker inspect --format '{{.State.Health.Status}}' "$CONTAINER" 2>/dev/null || echo unbekannt)
        if [ "$status" = "healthy" ]; then
            echo "==> $CONTAINER healthy."
            return 0
        fi
        sleep 2
    done
    echo "FEHLER: $CONTAINER nach 120 s nicht healthy (Status: $status). Prüfen: docker ps" >&2
    return 1
}

# App starten und Tailscale neu in ihr Netzwerk holen.
start_app() {
    docker start "$CONTAINER" >/dev/null
    docker restart "$TAILSCALE" >/dev/null
}

# BB über die Tailnet-Adresse abrufen, wie es ein Browser tut. Die Adresse kommt aus
# Tailscale selbst, damit der Tailnet-Name nicht im Repo steht.
wait_reachable() {
    url=""
    for _ in $(seq 1 60); do
        if [ -z "$url" ]; then
            name=$(docker exec "$TAILSCALE" tailscale status --json --peers=false 2>/dev/null \
                | sed -n 's/.*"DNSName": *"\([^"]*\)\.".*/\1/p' | head -n 1 || true)
            [ -n "$name" ] && url="https://$name/"
        fi
        if [ -n "$url" ] && curl -sf -o /dev/null -m 5 "$url"; then
            echo "==> Über Tailscale erreichbar: $url"
            return 0
        fi
        sleep 2
    done
    echo "FEHLER: BB nach 120 s über Tailscale nicht erreichbar (${url:-Adresse unbekannt})." >&2
    echo "        Prüfen: docker logs $TAILSCALE, notfalls docker restart $TAILSCALE" >&2
    return 1
}

is_sqlite() {
    [ "$(head -c 15 "$1")" = "SQLite format 3" ]
}

copy_out() {
    target="$DIR/$1"
    if [ -e "$target" ]; then
        echo "FEHLER: $target gibt es schon." >&2
        return 1
    fi
    echo "==> Stoppe $CONTAINER für die Kopie..."
    docker stop "$CONTAINER" >/dev/null
    trap 'start_app || true' EXIT
    docker cp "$CONTAINER:$DB" "$target"
    chmod 600 "$target"
    start_app
    trap - EXIT
    if ! is_sqlite "$target"; then
        echo "FEHLER: $target ist keine SQLite-Datei." >&2
        return 1
    fi
    echo "==> Gesichert: $target ($(du -h "$target" | cut -f1))"
    wait_healthy
    wait_reachable
}

case "$1" in
    backup)
        copy_out "$2"
        ;;
    list)
        ls -lh "$DIR" | tail -n +2
        ;;
    restore)
        source="$DIR/$2"
        if [ ! -f "$source" ] || ! is_sqlite "$source"; then
            echo "FEHLER: $source fehlt oder ist keine SQLite-Datei." >&2
            exit 1
        fi
        copy_out "$(date +%Y%m%d-%H%M%S)-vor-restore.db"
        echo "==> Stoppe $CONTAINER und spiele $2 zurück..."
        docker stop "$CONTAINER" >/dev/null
        trap 'start_app || true' EXIT
        docker cp "$source" "$CONTAINER:$DB"
        start_app
        trap - EXIT
        echo "==> Zurückgespielt: $2"
        wait_healthy
        wait_reachable
        ;;
esac
REMOTE
}

[ $# -ge 1 ] || usage

case "$1" in
    backup)
        shift
        name=""
        local_copy=0
        for arg in "$@"; do
            case "$arg" in
                --local) local_copy=1 ;;
                -*) echo "FEHLER: Unbekannte Option '$arg'."; exit 2 ;;
                *) name="$arg" ;;
            esac
        done
        if [ -n "$name" ] && ! [[ "$name" =~ ^[A-Za-z0-9._-]+$ ]]; then
            echo "FEHLER: Der Name darf nur Buchstaben, Ziffern, Punkt, Binde- und Unterstrich enthalten."
            exit 2
        fi
        file="$(date +%Y%m%d-%H%M%S)${name:+-$name}.db"
        remote backup "$file"
        if [ "$local_copy" -eq 1 ]; then
            mkdir -p "$LOCAL_DIR"
            chmod 700 "$LOCAL_DIR"
            scp -q "$HOST:$REMOTE_DIR/$file" "$LOCAL_DIR/$file"
            chmod 600 "$LOCAL_DIR/$file"
            echo "==> Lokale Kopie: $LOCAL_DIR/$file"
        fi
        ;;
    list)
        remote list
        ;;
    restore)
        [ $# -eq 2 ] || usage
        file="$(basename "$2")"
        echo "Zurückspielen von $file auf $HOST ersetzt die Produktions-Datenbank."
        echo "Alles, was seit dieser Sicherung in BB passiert ist, geht verloren"
        echo "(vorher wird der aktuelle Stand als „…-vor-restore.db“ gesichert)."
        read -r -p "Zum Fortfahren „zurückspielen“ tippen: " answer
        if [ "$answer" != "zurückspielen" ]; then
            echo "Abgebrochen."
            exit 0
        fi
        remote restore "$file"
        ;;
    *)
        usage
        ;;
esac
