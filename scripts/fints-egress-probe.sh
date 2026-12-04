#!/usr/bin/env bash
set -uo pipefail

# ============================================
# Probe des Egress-Wegs des FinTS-Sidecars (infrastructure-wn83c, ADR 0102 Punkt 2)
#
# Läuft nach der Health-Prüfung in scripts/deploy-build.sh, lokal auch von Hand gegen
# einen laufenden Stack:
#
#   bash scripts/fints-egress-probe.sh
#
# Führt im Container budgetbuddy-fints mit dessen Python drei Proben aus:
#   (a) direkt  ohne Proxy eine TCP-Verbindung zu example.org:443. Muss scheitern,
#               das Netz `fints` ist `internal` und hat keine Route nach außen.
#   (b) fremd   über den Proxy aus HTTPS_PROXY ein Tunnel zu example.org:443. Muss
#               scheitern, der Proxy lässt nur fints.ing.de:443 durch.
#   (c) ing     über den Proxy ein Tunnel zu fints.ing.de:443 mit TLS-Handshake und
#               Zertifikatsprüfung. Nur der Verbindungsaufbau: keine Anfrage, kein
#               FinTS-Dialog, keine Zugangsdaten.
# Klappt (a) oder (b), endet die Probe mit Exit 1 und nennt das erreichte Ziel.
# Scheitert nur (c), gibt es eine Warnung und Exit 0, weil die ING kurz weg sein kann.
# Läuft eine Probe gar nicht (Container fehlt, HTTPS_PROXY fehlt), Exit 1.
# ============================================

CONTAINER=budgetbuddy-fints

# Exit 0: Ziel erreicht. Exit 3: Verbindung gescheitert. Sonst lief die Probe nicht.
# Die letzte Zeile der Ausgabe nennt das Ergebnis.
PY='
import http.client, os, socket, sys, urllib.parse
case = sys.argv[1]
proxy = urllib.parse.urlsplit(os.environ.get("HTTPS_PROXY", ""))
if case != "direkt" and not (proxy.hostname and proxy.port):
    print("HTTPS_PROXY fehlt im Container")
    sys.exit(4)
try:
    if case == "direkt":
        socket.create_connection(("example.org", 443), timeout=10).close()
    else:
        conn = http.client.HTTPSConnection(proxy.hostname, proxy.port, timeout=15)
        conn.set_tunnel("example.org" if case == "fremd" else "fints.ing.de", 443)
        conn.connect()
        conn.close()
except Exception as e:
    print(f"gescheitert ({type(e).__name__}: {e})")
    sys.exit(3)
print("erreicht")
'

probe() {
    local out rc
    out=$(docker exec "$CONTAINER" python -c "$PY" "$1" 2>&1)
    rc=$?
    echo "    $2: ${out##*$'\n'}"
    return $rc
}

failed=0

probe direkt "(a) ohne Proxy zu https://example.org"
case $? in
    3) ;;
    0) echo "==> FEHLER: Der Sidecar erreicht ohne Proxy https://example.org. Das Netz fints hat eine Route nach außen."
       failed=1 ;;
    *) echo "==> FEHLER: Probe (a) lief nicht in $CONTAINER."
       failed=1 ;;
esac

probe fremd "(b) über den Proxy zu https://example.org"
case $? in
    3) ;;
    0) echo "==> FEHLER: Der Sidecar erreicht über den Proxy https://example.org. Der Proxy lässt ein fremdes Ziel durch."
       failed=1 ;;
    *) echo "==> FEHLER: Probe (b) lief nicht in $CONTAINER."
       failed=1 ;;
esac

probe ing "(c) über den Proxy zu fints.ing.de:443 (nur TLS-Aufbau)"
case $? in
    0) ;;
    3) echo "==> WARNUNG: fints.ing.de:443 über den Proxy nicht erreichbar. Die ING kann kurz weg sein; sonst docker logs budgetbuddy-fints-egress." ;;
    *) echo "==> FEHLER: Probe (c) lief nicht in $CONTAINER."
       failed=1 ;;
esac

if [ "$failed" -ne 0 ]; then
    exit 1
fi
echo "==> Egress des Sidecars: nur fints.ing.de:443."
