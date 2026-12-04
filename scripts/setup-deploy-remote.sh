#!/usr/bin/env bash
set -euo pipefail

# ============================================
# Setup: Bare Git repo + post-receive hook on docker-host
# Run this ONCE to set up the deploy pipeline. Erneut ausführen, wenn sich der Hook
# ändert (etwa für infrastructure-kdrft: der Hook ruft seitdem scripts/deploy-build.sh).
# ============================================

# Übersteuerbar per Umgebung nur für scripts/setup-deploy-remote.test.mjs, der Host nutzt die Vorgaben.
REMOTE="${REMOTE:-docker-host}"
BARE_REPO="${BARE_REPO:-/opt/repos/budgetbuddy.git}"
STACK_DIR="${STACK_DIR:-/opt/stacks/budgetbuddy}"
REMOTE_TMP="${REMOTE_TMP:-/tmp}"
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
REPO_DIR="${REPO_DIR:-$(dirname "$SCRIPT_DIR")}"

# sudo nur, wenn etwas fehlt: auf docker-host gibt es kein sudo, Bare-Repo und
# compose.yaml gehören dem Deploy-Nutzer (2026-12-04).
echo "==> Creating bare repo on $REMOTE (if missing)..."
ssh "$REMOTE" "test -d $BARE_REPO || { sudo mkdir -p $BARE_REPO && sudo git init --bare $BARE_REPO && sudo chown -R \$(whoami):\$(whoami) $BARE_REPO; }"

echo "==> Creating post-receive hook..."
ssh "$REMOTE" "cat > $BARE_REPO/hooks/post-receive" << 'HOOK'
#!/usr/bin/env bash
set -euo pipefail

STACK_DIR="/opt/stacks/budgetbuddy"
BUILD_DIR="/tmp/budgetbuddy-build"
LOG="/tmp/budgetbuddy-deploy.log"

exec > >(tee -a "$LOG") 2>&1
echo ""
echo "========================================"
echo "  BudgetBuddy Deploy — $(date)"
echo "========================================"

# Only deploy on main branch
while read oldrev newrev refname; do
    BRANCH=$(git rev-parse --symbolic --abbrev-ref "$refname" 2>/dev/null || echo "$refname")
    if [ "$BRANCH" != "main" ]; then
        echo "==> Push to $BRANCH, skipping deploy (only main triggers deploy)"
        exit 0
    fi
done

# Checkout source to temp build dir
echo "==> Checking out source..."
rm -rf "$BUILD_DIR"
mkdir -p "$BUILD_DIR"
git --work-tree="$BUILD_DIR" checkout -f main

# Bauen, Stack neu starten, Health prüfen: alles in scripts/deploy-build.sh aus
# dem Repo (infrastructure-kdrft), damit Änderungen am Deploy mit dem Code wandern.
# Bricht der Build eines der beiden Images ab, endet der Hook hier (set -e), bevor
# `docker compose up` läuft.
echo "==> Running scripts/deploy-build.sh from the checkout..."
bash "$BUILD_DIR/scripts/deploy-build.sh" "$BUILD_DIR" "$STACK_DIR"

# Cleanup
rm -rf "$BUILD_DIR"

echo "==> Done."
HOOK

ssh "$REMOTE" "chmod +x $BARE_REPO/hooks/post-receive"

echo "==> Syncing initial compose.yaml to stack dir..."
scp "$REPO_DIR/compose.yaml" "$REMOTE:$REMOTE_TMP/budgetbuddy-compose.yaml"
ssh -t "$REMOTE" "if [ -w $STACK_DIR/compose.yaml ]; then cat $REMOTE_TMP/budgetbuddy-compose.yaml > $STACK_DIR/compose.yaml && rm $REMOTE_TMP/budgetbuddy-compose.yaml; else sudo mkdir -p $STACK_DIR && sudo mv $REMOTE_TMP/budgetbuddy-compose.yaml $STACK_DIR/compose.yaml; fi"

echo "==> Adding git remote 'deploy' locally..."
cd "$REPO_DIR"
if git remote get-url deploy &>/dev/null; then
    git remote set-url deploy "$REMOTE:$BARE_REPO"
    echo "    Updated existing 'deploy' remote"
else
    git remote add deploy "$REMOTE:$BARE_REPO"
    echo "    Added new 'deploy' remote"
fi

echo ""
echo "========================================"
echo "  Setup complete!"
echo "========================================"
echo ""
echo "  To deploy, simply run:"
echo "    git push deploy main"
echo ""
echo "  Or use: ./scripts/deploy.sh"
echo ""
