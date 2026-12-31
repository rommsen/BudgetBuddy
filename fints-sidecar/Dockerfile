# FinTS-Sidecar (ADR 0102). Bauen: npm run test:fints-sidecar (nur Tests) oder npm run dev:fints.
# Basis per Digest fest; Abhängigkeiten nur aus dem Lockfile mit Hashes.
FROM python:3.15-slim@sha256:0f67aa500f18586fe4e9bb124c4431661e28e5254fddab76027fc8b8fc751b8a AS base
ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PIP_DISABLE_PIP_VERSION_CHECK=1
WORKDIR /app
COPY requirements.lock ./
RUN pip install --no-cache-dir --root-user-action=ignore --require-hashes --no-deps -r requirements.lock \
    && useradd --system --uid 10001 --no-create-home --shell /usr/sbin/nologin fints

# Tests laufen beim Bauen; ein roter Test bricht docker build ab. Ohne Netz, damit kein Test eine echte Bank erreicht.
FROM base AS test
COPY app.py bank.py consors.py contract.py logsetup.py ./
COPY contract/ ./contract/
COPY tests/ ./tests/
USER fints
RUN --network=none python -m unittest discover -s tests -t . -v \
    && echo ok > /tmp/tests-passed

# Laufzeit ohne Tests. Die Kopie der Marke zwingt BuildKit, auch hier die Teststufe zu bauen.
FROM base AS runtime
COPY --from=test /tmp/tests-passed /app/.tests-passed
COPY app.py bank.py consors.py contract.py logsetup.py ./
USER fints
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=5s --retries=3 \
    CMD ["python", "-c", "import sys, urllib.request; sys.exit(0 if urllib.request.urlopen('http://127.0.0.1:8080/health', timeout=3).status == 200 else 1)"]
CMD ["python", "app.py"]
