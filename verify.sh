#!/usr/bin/env bash
# BudgetBuddy: das eine Gate-Kommando (infrastructure-dvy29).
#
# Läuft immer alle sechs Schritte, auch wenn ein früher Schritt rot ist:
#   1. dotnet build            (BudgetBuddy.sln)
#   2. Expecto über die Tests.dll (src/Tests, JUnit-Bericht, nur nach grünem Build,
#                               Zeitgrenze BB_EXPECTO_TIMEOUT Sekunden, Vorgabe 15 min)
#   3. npm run build           (vite build, Fable; das Bundle dist/public nutzt Schritt 6 mit)
#   4. npm run guard:classes   (Tailwind-Klassen-Wächter)
#   5. npm run guard:tokens    (Token-Wächter)
#   6. npm run test:scripts    (node --test, Playwright-Wächter; BB_GUARD_DIST=dist/public,
#                               wenn Schritt 3 grün war, sonst eigener Build; ohne die Sweeps,
#                               die über npm run test:sweeps laufen; ohne Browser-Tests außer
#                               [fable], wenn der Diff keine Client-Pfade berührt, siehe
#                               scripts/gate-scope.mjs, BB_VERIFY_FULL=1 erzwingt alle)
# Am Ende steht genau eine Zeile "VERIFY: PASS" oder "VERIFY: FAIL", bei FAIL mit
# den roten Schritten und den Namen der roten Tests. Exit 0 nur bei PASS.
#
# Übersprungene Pflichttests zählen als rot. Erlaubt sind nur die opt-in-
# Integrationstests gegen echte YNAB- und Comdirect-APIs ("(requires .env)").
#
# Parallelität: Expecto läuft in-memory, build und dist/ liegen je Worktree, das
# braucht kein Lock. Nur Schritt 6 ist serialisiert, über ein Lock im gemeinsamen
# git-Verzeichnis (für alle Worktrees derselbe Pfad). Anlass war `vite preview` in
# export-design-system.mjs, das unter der Last zweier Läufe nicht in festen
# 5 Sekunden startete (ERR_CONNECTION_REFUSED). Seit infrastructure-r5k2w wartet
# das Skript auf den Port (höchstens 60 s); das Lock blieb. Ein Lock eines nicht
# mehr laufenden Prozesses wird übernommen (scripts/verify-lib.sh).
#
# Kein set -e: Exit-Codes werden je Schritt geprüft.

ROOT="$(cd "$(dirname "$0")" && pwd)"
cd "$ROOT" || exit 2
# shellcheck source=scripts/verify-lib.sh
source "$ROOT/scripts/verify-lib.sh"

if [ -t 1 ]; then
    RED=$'\033[0;31m'; GREEN=$'\033[0;32m'; YELLOW=$'\033[1;33m'; NC=$'\033[0m'
else
    RED=""; GREEN=""; YELLOW=""; NC=""
fi

LOG_DIR="$(mktemp -d "${TMPDIR:-/tmp}/bb-verify.XXXXXX")"
LOCK_DIR="$(vl_lock_path "$ROOT")"
KEEP_LOGS=0

cleanup() {
    vl_lock_release "$LOCK_DIR"
    if [ "$KEEP_LOGS" -eq 0 ]; then rm -rf "$LOG_DIR"; fi
}
trap cleanup EXIT
trap 'echo ""; echo "verify.sh abgebrochen (INT)"; exit 130' INT
trap 'echo ""; echo "verify.sh abgebrochen (TERM)"; exit 143' TERM

FAILED_STEPS=()
RED_TESTS=()
SUMMARY=()

fail_step() { FAILED_STEPS+=("$1"); echo "${RED}  ✗ $1: $2${NC}"; }
ok_step() { echo "${GREEN}  ✓ $1${NC}"; }

# run_step <nr> <name> <befehl...>: Ausgabe nach $LOG_DIR/<nr>.log, gibt den Exit-Code zurück.
run_step() {
    local nr="$1" name="$2" start rc
    shift 2
    echo ""
    echo "${YELLOW}[$nr/6]${NC} $name"
    start=$SECONDS
    "$@" > "$LOG_DIR/$nr.log" 2>&1
    rc=$?
    echo "  (Exit $rc, $((SECONDS - start))s, Log $LOG_DIR/$nr.log)"
    return "$rc"
}

show_tail() { tail -n "${2:-15}" "$1" | sed 's/^/    /'; }

echo "BudgetBuddy verify.sh in $ROOT"

# ── 1. dotnet build ─────────────────────────────────────────────────────
if run_step 1 "dotnet build" env DOTNET_CLI_UI_LANGUAGE=en dotnet build BudgetBuddy.sln --nologo -v q; then
    ok_step "dotnet build"
else
    grep -E "error [A-Z]+[0-9]+" "$LOG_DIR/1.log" | sort -u | head -20 | sed 's/^/    /'
    if grep -q "MSB3030" "$LOG_DIR/1.log"; then
        echo "    Hinweis: MSB3030 entsteht oft durch ein parallel laufendes dotnet watch. verify.sh erneut starten."
    fi
    fail_step "dotnet build" "Build fehlgeschlagen"
fi

# ── 2. Expecto über die Tests.dll ───────────────────────────────────────
# Direktaufruf statt `dotnet test` (infrastructure-d1dwb): 14 statt 168
# Sekunden, die Differenz kostete der VSTest-Adapter. Schritt 1 hat die
# Tests.dll gebaut; ist er rot, wäre die DLL veraltet oder fehlt, dann läuft
# Schritt 2 nicht und ist rot.
# test.runsettings greift hier nicht: USE_MEMORY_DB und TZ stehen deshalb im
# Aufruf (ADR 0030, TZ für den Kalendertag-Regressionstest aus ynab-r9k4t).
# Main.fs setzt USE_MEMORY_DB zusätzlich, TestDatabaseGuardTests prüft :memory:.
# --fail-on-focused-tests: ein vergessenes ftestCase schaltet sonst still alle
# anderen Tests ab. Wächter für den Aufruf: scripts/verify-lib.test.mjs.
JUNIT="$LOG_DIR/expecto.xml"
TESTS_DLL="src/Tests/bin/Debug/net10.0/Tests.dll"
if [[ " ${FAILED_STEPS[*]} " == *" dotnet build "* ]]; then
    echo ""
    echo "${YELLOW}[2/6]${NC} Expecto (Tests.dll)"
    fail_step "Expecto" "nicht gelaufen, Build rot"
else
    # Zeitgrenze (infrastructure-h4q8n): Expecto blieb mehrfach ohne Ausgabe stehen,
    # einmal 3 h 51 min. Nach BB_EXPECTO_TIMEOUT Sekunden (Vorgabe 15 min) endet der
    # Schritt samt Kindprozessen und das Gate wird rot.
    EXPECTO_TIMEOUT="$(vl_timeout_seconds "${BB_EXPECTO_TIMEOUT:-}")"
    run_step 2 "Expecto (Tests.dll, Zeitgrenze $(vl_duration_text "$EXPECTO_TIMEOUT"))" \
        vl_run_with_timeout "$EXPECTO_TIMEOUT" env USE_MEMORY_DB=true TZ=Europe/Berlin dotnet "$TESTS_DLL" \
        --junit-summary "$JUNIT" --fail-on-focused-tests
    DOTNET_EXIT=$?
    D_TOTAL="$(vl_junit_count "$JUNIT" Total)"
    D_PASSED="$(vl_junit_count "$JUNIT" Passed)"
    D_FAILED="$(vl_junit_count "$JUNIT" Failed)"
    D_SKIPPED="$(vl_junit_count "$JUNIT" Skipped)"
    echo "  Total ${D_TOTAL:-?}, Passed ${D_PASSED:-?}, Failed ${D_FAILED:-?}, Skipped ${D_SKIPPED:-?}"

    i=0
    while IFS= read -r name; do
        [ -n "$name" ] || continue
        i=$((i + 1))
        RED_TESTS+=("dotnet: $name")
        echo "${RED}    ✗ $name${NC}"
        msg="$(vl_junit_first_message "$JUNIT" "$i")"
        [ -n "$msg" ] && echo "        $msg"
    done < <(vl_junit_tests "$JUNIT" failed)

    OPTIONAL_SKIPS=0
    MANDATORY_SKIPS=0
    while IFS= read -r name; do
        [ -n "$name" ] || continue
        if vl_is_optional_skip "$name"; then
            OPTIONAL_SKIPS=$((OPTIONAL_SKIPS + 1))
        else
            MANDATORY_SKIPS=$((MANDATORY_SKIPS + 1))
            RED_TESTS+=("dotnet (übersprungen): $name")
            echo "${RED}    ﹣ übersprungen: $name${NC}"
        fi
    done < <(vl_junit_tests "$JUNIT" skipped)

    if [ "$DOTNET_EXIT" -eq 124 ]; then
        show_tail "$LOG_DIR/2.log"
        fail_step "Expecto" "nach $(vl_duration_text "$EXPECTO_TIMEOUT") ohne Ende abgebrochen (Hänger, infrastructure-h4q8n)"
    elif grep -q "focused tests were found" "$LOG_DIR/2.log"; then
        show_tail "$LOG_DIR/2.log"
        fail_step "Expecto" "fokussierte Tests gefunden (ftestCase, ftestList), Exit $DOTNET_EXIT"
    elif [ -z "$D_TOTAL" ] || [ -z "$D_PASSED" ] || [ -z "$D_FAILED" ] || [ -z "$D_SKIPPED" ]; then
        show_tail "$LOG_DIR/2.log"
        fail_step "Expecto" "JUnit-Bericht nicht lesbar, ein unlesbares Ergebnis ist kein bestandenes"
    elif [ "$D_TOTAL" -eq 0 ]; then
        fail_step "Expecto" "0 Tests gelaufen"
    elif [ "$DOTNET_EXIT" -ne 0 ] || [ "$D_FAILED" -ne 0 ]; then
        [ "$D_FAILED" -eq 0 ] && show_tail "$LOG_DIR/2.log"
        fail_step "Expecto" "$D_FAILED rot (Exit $DOTNET_EXIT)"
    elif [ "$MANDATORY_SKIPS" -ne 0 ] || [ "$((D_SKIPPED - OPTIONAL_SKIPS))" -ne 0 ]; then
        fail_step "Expecto" "$((D_SKIPPED - OPTIONAL_SKIPS)) Pflichttests übersprungen"
    else
        ok_step "Expecto: $D_PASSED grün, $OPTIONAL_SKIPS opt-in-Integrationstests übersprungen (requires .env)"
        SUMMARY+=("dotnet $D_PASSED grün")
    fi
fi

# ── 3. npm run build ────────────────────────────────────────────────────
# BUILD_DIST: das Bundle aus diesem Schritt (build.outDir in vite.config.js), nur bei grünem Build gesetzt.
BUILD_DIST=""
if run_step 3 "npm run build" npm run build; then
    ok_step "npm run build"
    BUILD_DIST="$ROOT/dist/public"
else
    show_tail "$LOG_DIR/3.log" 25
    fail_step "npm run build" "vite build fehlgeschlagen"
fi

# ── 4./5. Wächter ───────────────────────────────────────────────────────
if run_step 4 "npm run guard:classes" npm run guard:classes; then
    ok_step "guard:classes"
else
    show_tail "$LOG_DIR/4.log" 25
    fail_step "guard:classes" "Verstöße gefunden"
fi

if run_step 5 "npm run guard:tokens" npm run guard:tokens; then
    ok_step "guard:tokens"
else
    show_tail "$LOG_DIR/5.log" 25
    fail_step "guard:tokens" "Verstöße gefunden"
fi

# ── 6. npm run test:scripts (unter Lock) ────────────────────────────────
# Umfang nach den geänderten Pfaden (infrastructure-mshaf): erste Zeile "alle" oder
# "ohne-browser", zweite der Grund. Scheitert die Auswahl, läuft alles.
SCOPE_OUT="$(node scripts/gate-scope.mjs 2>/dev/null)"
GUARD_SCOPE="$(printf '%s\n' "$SCOPE_OUT" | sed -n 1p)"
SCOPE_REASON="$(printf '%s\n' "$SCOPE_OUT" | sed -n 2p)"
if [ "$GUARD_SCOPE" != "ohne-browser" ]; then
    GUARD_SCOPE="alle"
    SCOPE_REASON="${SCOPE_REASON:-Auswahl gescheitert}"
fi
echo ""
echo "Umfang test:scripts: $GUARD_SCOPE ($SCOPE_REASON); Sweeps nicht im Gate (npm run test:sweeps)"
echo "Lock für test:scripts: $LOCK_DIR"
if vl_lock_acquire "$LOCK_DIR"; then
    # Bei grünem Schritt 3 nutzen run-guards.mjs und der Design-System-Export dessen Bundle,
    # sonst baut test:scripts selbst (infrastructure-shsvf).
    if [ -n "$BUILD_DIST" ]; then
        run_step 6 "npm run test:scripts" env BB_GUARD_SCOPE="$GUARD_SCOPE" BB_GUARD_DIST="$BUILD_DIST" npm run test:scripts
    else
        run_step 6 "npm run test:scripts" env -u BB_GUARD_DIST BB_GUARD_SCOPE="$GUARD_SCOPE" npm run test:scripts
    fi
    NODE_EXIT=$?
    # Was der Lauf ausgelassen hat (Sweeps, bei ohne-browser die Browser-Dateien), steht im Log von run-guards.mjs.
    grep -E "^(Nicht in diesem Lauf|Umfang ohne-browser):" "$LOG_DIR/6.log" | sed 's/^/  /'
    vl_lock_release "$LOCK_DIR"
    N_TESTS="$(vl_node_count "$LOG_DIR/6.log" tests)"
    N_PASS="$(vl_node_count "$LOG_DIR/6.log" pass)"
    N_FAIL="$(vl_node_count "$LOG_DIR/6.log" fail)"
    N_SKIPPED="$(vl_node_count "$LOG_DIR/6.log" skipped)"
    N_CANCELLED="$(vl_node_count "$LOG_DIR/6.log" cancelled)"
    echo "  tests ${N_TESTS:-?}, pass ${N_PASS:-?}, fail ${N_FAIL:-?}, cancelled ${N_CANCELLED:-?}, skipped ${N_SKIPPED:-?}"
    while IFS= read -r name; do
        [ -n "$name" ] || continue
        RED_TESTS+=("node: $name")
        echo "${RED}    ✗ $name${NC}"
    done < <(vl_node_failed_tests "$LOG_DIR/6.log")
    while IFS= read -r name; do
        [ -n "$name" ] || continue
        RED_TESTS+=("node (übersprungen): $name")
        echo "${RED}    ﹣ übersprungen: $name${NC}"
    done < <(vl_node_skipped_tests "$LOG_DIR/6.log")

    if [ -z "$N_TESTS" ] || [ -z "$N_PASS" ] || [ -z "$N_FAIL" ] || [ -z "$N_SKIPPED" ]; then
        show_tail "$LOG_DIR/6.log" 25
        fail_step "test:scripts" "Zusammenfassung nicht lesbar (Build im Lauf gescheitert?)"
    elif [ "$N_TESTS" -eq 0 ]; then
        fail_step "test:scripts" "0 Tests gelaufen"
    elif [ "$NODE_EXIT" -ne 0 ] || [ "$N_FAIL" -ne 0 ] || [ "${N_CANCELLED:-0}" -ne 0 ]; then
        [ "$N_FAIL" -eq 0 ] && show_tail "$LOG_DIR/6.log" 25
        fail_step "test:scripts" "$N_FAIL rot, ${N_CANCELLED:-?} abgebrochen (Exit $NODE_EXIT)"
    elif [ "$N_SKIPPED" -ne 0 ]; then
        fail_step "test:scripts" "$N_SKIPPED Pflichttests übersprungen"
    else
        ok_step "test:scripts: $N_PASS grün"
        if [ "$GUARD_SCOPE" = "ohne-browser" ]; then
            SUMMARY+=("node $N_PASS grün, Browser-Tests außer [fable] übersprungen")
        else
            SUMMARY+=("node $N_PASS grün")
        fi
    fi
else
    fail_step "test:scripts" "Lock $LOCK_DIR nicht erhalten, Schritt nicht gelaufen"
fi

# ── Ergebnis ────────────────────────────────────────────────────────────
echo ""
echo "══════════════════════════════════════════════"
if [ "${#FAILED_STEPS[@]}" -eq 0 ]; then
    echo "${GREEN}VERIFY: PASS (${SUMMARY[0]}, ${SUMMARY[1]}, dotnet build, npm run build, guard:classes, guard:tokens grün)${NC}"
    exit 0
fi
KEEP_LOGS=1
steps="${FAILED_STEPS[0]}"
for s in "${FAILED_STEPS[@]:1}"; do steps="$steps, $s"; done
echo "${RED}VERIFY: FAIL (rote Schritte: $steps)${NC}"
if [ "${#RED_TESTS[@]}" -gt 0 ]; then
    echo "Rote Tests (${#RED_TESTS[@]}):"
    for t in "${RED_TESTS[@]}"; do echo "  ✗ $t"; done
fi
echo "Logs: $LOG_DIR"
exit 1
