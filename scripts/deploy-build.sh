#!/usr/bin/env bash
set -euo pipefail

# ============================================
# Deploy-Build für docker-host (infrastructure-kdrft, ADR 0102)
#
# Aufgerufen vom Post-receive-Hook (scripts/setup-deploy-remote.sh) nach dem
# Checkout. Weil das Skript im Repo liegt, wandern Änderungen am Deploy mit dem
# Code; der Hook auf dem Host ruft nur noch dieses Skript.
#
#   bash scripts/deploy-build.sh <build-dir> <stack-dir>
#
# Ablauf:
#   1. baut budgetbuddy-fints:latest (fints-sidecar/, mit seinen Tests in der Stufe
#      `test`), budgetbuddy-fints-egress:latest (fints-egress/, der Egress-Proxy des
#      Sidecars) und budgetbuddy:latest (Dockerfile im Repo). Scheitert ein Build,
#      bricht das Skript ab, bevor `docker compose up` läuft; der laufende Stack
#      bleibt unberührt.
#      budgetbuddy:latest bekommt den Zeitpunkt (UTC) als Build-Argument BB_VERSION. Damit hat
#      jeder Deploy ein neues Image der App und eine neue Version des Servers, auch ohne
#      geänderten Code (design-system-bf7ry).
#   2. kopiert compose.yaml ins Stack-Verzeichnis und startet `docker compose up -d`.
#      War das Netz `budgetbuddy_fints` noch nicht `internal` (Stack von vor
#      infrastructure-wn83c), legt Compose es dabei neu an und startet die App dafür
#      nur neu, ohne sie neu zu erstellen, wenn ihr Image gleich geblieben ist (seit
#      design-system-bf7ry hat sie je Deploy ein neues Image, die Prüfung bleibt als Netz).
#      tailscale_budgetbuddy säße dann im alten, leeren Netz-Namensraum der App, und
#      BB wäre über Tailscale nicht erreichbar. Deshalb: ist die App nach dem
#      Tailscale-Container gestartet, startet das Skript ihn neu.
#   3. wartet, bis budgetbuddy-app, budgetbuddy-fints und budgetbuddy-fints-egress
#      `healthy` melden. Sonst Exit 1 mit dem Hinweis auf `docker logs`.
#   4. ruft scripts/fints-egress-probe.sh: erreicht der Sidecar ein anderes Ziel als
#      fints.ing.de:443 und brokerage-hbci.consorsbank.de:443, Exit 1.
#
# Die Produktnummer FINTS_PRODUCT_ID steht in der .env des Stack-Verzeichnisses
# (nie im Repo). Fehlt sie, läuft der Stack, nur budgetbuddy-fints bleibt
# unhealthy (/health 503 "Produktnummer fehlt."), und dieses Skript endet mit Exit 1.
#
# Rückweg auf ein älteres Image: Sobald das Kassenbuch ein `EntryImportedFromIng`
# (Actor `IngImport`, ledger-jebte) enthält, kann ein Image von vor dem ING-Import
# das Kassenbuch nicht mehr lesen; der unbekannte Actor bricht das Laden ab. Ein
# Rückweg geht dann nur nach vorn (Fix auf main, neu deployen), nicht durch
# Zurücksetzen auf einen älteren Commit.
#
# Umgebung (für lokale Proben, Produktion nutzt die Vorgaben):
#   DEPLOY_HEALTH_TIMEOUT   Sekunden bis zum Abbruch der Health-Prüfung (Vorgabe 120)
#   DEPLOY_HEALTH_INTERVAL  Sekunden zwischen zwei Abfragen (Vorgabe 5)
# ============================================

BUILD_DIR="${1:?Aufruf: deploy-build.sh <build-dir> <stack-dir>}"
STACK_DIR="${2:?Aufruf: deploy-build.sh <build-dir> <stack-dir>}"
HEALTH_TIMEOUT="${DEPLOY_HEALTH_TIMEOUT:-120}"
HEALTH_INTERVAL="${DEPLOY_HEALTH_INTERVAL:-5}"
CONTAINERS=(budgetbuddy-app budgetbuddy-fints budgetbuddy-fints-egress)
PROBE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/fints-egress-probe.sh"

echo "==> Baue budgetbuddy-fints:latest (fints-sidecar/)..."
docker build -t budgetbuddy-fints:latest "$BUILD_DIR/fints-sidecar"

echo "==> Baue budgetbuddy-fints-egress:latest (fints-egress/)..."
docker build -t budgetbuddy-fints-egress:latest "$BUILD_DIR/fints-egress"

echo "==> Baue budgetbuddy:latest..."
docker build -t budgetbuddy:latest --build-arg "BB_VERSION=$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$BUILD_DIR"

echo "==> Kopiere compose.yaml ins Stack-Verzeichnis..."
cp "$BUILD_DIR/compose.yaml" "$STACK_DIR/compose.yaml"

echo "==> Starte den Stack neu..."
cd "$STACK_DIR"
docker compose up -d

# Startzeit als vergleichbarer Text, beide in UTC. Docker kürzt Nullen am Ende der
# Nanosekunden (`...53.1Z` neben `...53.12Z`); mit dem `Z` am Ende verglichen läge
# `.1Z` hinter `.12Z`. Ohne `Z` ordnet der Textvergleich richtig.
started_at() {
    local t
    t=$(docker inspect --format='{{.State.StartedAt}}' "$1" 2>/dev/null) || return 1
    echo "${t%Z}"
}
app_started=$(started_at budgetbuddy-app || true)
ts_started=$(started_at tailscale_budgetbuddy || true)
if [ -n "$app_started" ] && [ -n "$ts_started" ] && [[ "$app_started" > "$ts_started" ]]; then
    echo "==> budgetbuddy-app lief neu an, starte tailscale-budgetbuddy in ihrem Netz-Namensraum neu..."
    docker compose restart tailscale-budgetbuddy
fi

echo "==> Warte auf die Health aller Container (höchstens ${HEALTH_TIMEOUT}s)..."
waited=0
while :; do
    pending=()
    for c in "${CONTAINERS[@]}"; do
        status=$(docker inspect --format='{{.State.Health.Status}}' "$c" 2>/dev/null || echo "unbekannt")
        [ "$status" = "healthy" ] || pending+=("$c:$status")
    done
    if [ "${#pending[@]}" -eq 0 ]; then
        echo "==> Alle Container healthy."
        break
    fi
    if [ "$waited" -ge "$HEALTH_TIMEOUT" ]; then
        echo "==> FEHLER: nicht healthy nach ${HEALTH_TIMEOUT}s: ${pending[*]}"
        echo "    Logs: docker logs budgetbuddy-app, docker logs budgetbuddy-fints, docker logs budgetbuddy-fints-egress"
        exit 1
    fi
    sleep "$HEALTH_INTERVAL"
    waited=$((waited + HEALTH_INTERVAL))
done

echo "==> Prüfe den Weg des Sidecars nach außen..."
bash "$PROBE"
echo "==> Deploy erfolgreich."
