"""Logging des Sidecars (ADR 0102 Punkt 2, Logs).

Eine Zeile je Anfrage mit Pfad, Status, Dauer, Rückmelde-Codes und Zählungen. Nie Anfrage- oder Antwortrumpf, nie
Benutzerkennung, PIN, Produktnummer, IBAN, Depotnummer, CAMT- oder MT535-Inhalt.

python-fints schreibt auf DEBUG ganze Nachrichten samt Signatur (HNSHA mit PIN) und jede Rückmeldung der Bank samt
Text und Parametern (`FinTS3Client._log_response`: 3xxx auf WARNING, 9xxx auf ERROR). Deshalb ist der Logger `fints`
stumm: er gibt nichts an die Wurzel weiter und hat nur einen `NullHandler`. Die Codes stehen in der eigenen Zeile je
Anfrage. `urllib3` und `requests` stehen fest auf WARNING, unabhängig von der Stufe des Wurzel-Loggers.
"""

import logging
import sys

LOGGER_NAME = "sidecar"
SILENT_LOGGER = "fints"
QUIET_LOGGERS = ("urllib3", "requests")

logger = logging.getLogger(LOGGER_NAME)


def quiet_libraries() -> None:
    silent = logging.getLogger(SILENT_LOGGER)
    silent.propagate = False
    silent.handlers = [logging.NullHandler()]
    silent.setLevel(logging.CRITICAL)
    for name in QUIET_LOGGERS:
        logging.getLogger(name).setLevel(logging.WARNING)


def configure() -> None:
    logging.basicConfig(
        level=logging.INFO,
        stream=sys.stdout,
        format="%(asctime)s %(levelname)s %(name)s %(message)s",
    )
    quiet_libraries()


def log_request(path: str, status: int, duration_ms: int, codes=(), counts=None) -> None:
    counts_text = " ".join(f"{key}={value}" for key, value in sorted((counts or {}).items()))
    logger.info(
        "path=%s status=%d duration_ms=%d codes=%s %s",
        path,
        status,
        duration_ms,
        ",".join(codes) if codes else "-",
        counts_text,
    )


def log_failure(path: str, error: BaseException) -> None:
    # Nur der Typname, der Text einer Ausnahme kann Werte aus Anfrage oder Bankantwort tragen.
    logger.error("path=%s failure=%s", path, type(error).__name__)


def log_product_id_missing() -> None:
    logger.error("Produktnummer fehlt, Bank-Endpunkte antworten mit 503.")
