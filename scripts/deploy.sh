#!/usr/bin/env bash
set -euo pipefail

# ============================================
# Deploy BudgetBuddy to docker-host
#
# Pushes current main branch to the deploy remote.
# The post-receive hook on docker-host checks out main and runs
# scripts/deploy-build.sh from the repo, which:
#   1. builds budgetbuddy-fints:latest and budgetbuddy:latest natively
#      (aborts before compose up if either build fails)
#   2. restarts the stack via docker compose
#   3. waits until budgetbuddy-app and budgetbuddy-fints are healthy
# Rollback caveat and FINTS_PRODUCT_ID: see the header of scripts/deploy-build.sh.
#
# First-time setup: ./scripts/setup-deploy-remote.sh
#
# Vor dem Push laufen Layout- und Tasten-Sweep (npm run test:sweeps, infrastructure-mshaf);
# sie laufen nicht im Gate. Bei Rot bricht der Deploy ab. --skip-sweeps überspringt sie.
# Vor dem Push sichert es die Messzeilen `Budget-Ladezeit:` nach `~/my_apps/budgetbuddy-messung/`.
# ============================================

REMOTE_NAME="deploy"
BRANCH="main"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"

SKIP_SWEEPS=0
for arg in "$@"; do
    case "$arg" in
        --skip-sweeps) SKIP_SWEEPS=1 ;;
        *) echo "ERROR: Unbekanntes Argument '$arg' (erlaubt: --skip-sweeps)."; exit 2 ;;
    esac
done

if [ "$SKIP_SWEEPS" -eq 1 ]; then
    echo "==> Sweeps übersprungen (--skip-sweeps): Layout- und Tasten-Sweep sind für diesen Stand nicht geprüft."
else
    echo "==> npm run test:sweeps (Layout- und Tasten-Sweep, überspringen mit --skip-sweeps)..."
    if ! (cd "$ROOT" && npm run test:sweeps); then
        echo ""
        echo "ERROR: npm run test:sweeps ist rot, Deploy abgebrochen."
        echo "Ursache beheben oder bewusst überspringen: scripts/deploy.sh --skip-sweeps"
        exit 1
    fi
fi

# Messzeilen der Sonde `Budget-Ladezeit:` (budgeting-j0n8b) sichern, bevor der Deploy den Container ersetzt: sie
# stehen nur im Log des laufenden Containers budgetbuddy-app. Keine Zeile ist kein Fehler; scheitert das Lesen
# (ssh, docker), bricht der Deploy ab.
MESS_DIR="$HOME/my_apps/budgetbuddy-messung"
mkdir -p "$MESS_DIR"
MESS_FILE="$MESS_DIR/budget-ladezeit-$(date +%Y%m%d-%H%M).log"
echo "==> Messzeilen Budget-Ladezeit sichern nach $MESS_FILE..."
set +e
ssh docker-host "docker logs budgetbuddy-app 2>&1 | grep 'Budget-Ladezeit:'" > "$MESS_FILE"
MESS_EXIT=$?
set -e
if [ "$MESS_EXIT" -eq 1 ]; then
    rm -f "$MESS_FILE"
    echo "    Keine Messzeilen im Log des laufenden Containers."
elif [ "$MESS_EXIT" -ne 0 ]; then
    echo "ERROR: Messzeilen ließen sich nicht lesen (Exit $MESS_EXIT), Deploy abgebrochen."
    exit 1
else
    echo "    $(wc -l < "$MESS_FILE" | tr -d ' ') Zeilen gesichert."
fi

# Check that deploy remote exists
if ! git remote get-url "$REMOTE_NAME" &>/dev/null; then
    echo "ERROR: Git remote '$REMOTE_NAME' not found."
    echo "Run ./scripts/setup-deploy-remote.sh first."
    exit 1
fi

# Check we're on main or allow explicit branch push
CURRENT_BRANCH=$(git rev-parse --abbrev-ref HEAD)
if [ "$CURRENT_BRANCH" != "$BRANCH" ]; then
    echo "WARNING: You're on '$CURRENT_BRANCH', not '$BRANCH'."
    read -p "Push '$CURRENT_BRANCH' as '$BRANCH' to deploy? [y/N] " -n 1 -r
    echo
    if [[ ! $REPLY =~ ^[Yy]$ ]]; then
        echo "Aborted."
        exit 0
    fi
    echo "==> Pushing $CURRENT_BRANCH -> $BRANCH on $REMOTE_NAME..."
    git push "$REMOTE_NAME" "$CURRENT_BRANCH:$BRANCH"
else
    echo "==> Pushing $BRANCH to $REMOTE_NAME..."
    git push "$REMOTE_NAME" "$BRANCH"
fi

echo ""
echo "==> Push complete. Build is running on docker-host."
echo "    Watch logs: ssh docker-host 'tail -f /tmp/budgetbuddy-deploy.log'"
