"""Die Consorsbank als zweite Bank (ADR 0126): nur Konten und Depotbestand, mit TAN beim Login.

Drei Stellen, an denen python-fints 5.0.1 nicht zur Consorsbank passt (Live-Befund im README `banking-import`):
- HNSHK trägt im Zwei-Schritt-Verfahren fest PIN:1, die Bank verlangt PIN:2 wie in HNVSK (`TwoStepSignature`).
- Die 0030 auf den Login hängt an HKIDN, python-fints sucht sie nur an HKTAN (`complete_login`).
- `get_sepa_accounts` lässt das Depot weg, weil es in HISPA kein SEPA-Kennzeichen hat (`_depot_from_upd`).

Der Sidecar bleibt zustandslos: verlangt die Bank eine TAN und die Anfrage trägt keine, endet der Dialog. Der nächste
Aufruf meldet sich neu an und bringt sie mit.
"""

import logging

from fints.client import NeedTANResponse
from fints.formals import CUSTOMER_ID_ANONYMOUS, SecurityMethod, SecurityProfile
from fints.message import MessageDirection
from fints.models import SEPAAccount
from fints.security import PinTanTwoStepAuthenticationMechanism

from bank import (
    PRODUCT_VERSION, STAGE_END, STAGE_INIT, STAGE_TAN, TYPED_TAN_CODE, BankDialogFailed, BankUnreachable,
    FeedbackRecorder, RecordingPinTanClient, accounts_from_upd, fetch_holdings, is_transport_error, last_message,
    raise_or_reject,
)
from contract import AccountsResult, HoldingsResult
from logsetup import LOGGER_NAME

CONSORS_URL = "https://brokerage-hbci.consorsbank.de/hbci"
CONSORS_BLZ = "76030080"
# python-fints liest aus der BIC nur das Land der Kontoverbindung.
CONSORS_BIC = "CSDBDE71XXX"

# Die TAN aus der Consorsbank-App. Verfahren 900 verlangt einen TAN-Generator.
TAN_METHOD = "901"

# Eine TAN wird auch mit 3955 verlangt, als Freigabe in der App statt zum Abtippen (`TYPED_TAN_CODE`).
APP_APPROVAL_CODE = "3955"
DIALOG_ABORTED_CODE = "9800"

HOLDINGS_ORDER = "HKWPD"


class LoginRejected(Exception):
    """Die Bank lehnte ab, ohne dass python-fints selbst wirft. Die Codes stehen im Recorder."""


class TwoStepSignature(PinTanTwoStepAuthenticationMechanism):
    """PIN:2 auch im Signaturkopf, bis python-fints PR 214 veröffentlicht ist."""

    def sign_prepare(self, message):
        super().sign_prepare(message)
        self.pending_signature.security_profile = SecurityProfile(SecurityMethod.PIN, 2)


class ConsorsClient(RecordingPinTanClient):
    def _ensure_system_id(self):
        """Synchronisiert wie python-fints und wählt danach das Verfahren. python-fints nähme das erste erlaubte (900)."""
        super()._ensure_system_id()
        if TAN_METHOD not in self.get_tan_mechanisms():
            raise BankDialogFailed(self._recorder.codes())
        self.set_tan_mechanism(TAN_METHOD)

    def _new_dialog(self, lazy_init=False):
        dialog = super()._new_dialog(lazy_init=lazy_init)
        if self.selected_security_function == TAN_METHOD:
            dialog.auth_mechanisms = [TwoStepSignature(self, TAN_METHOD, self.pin)]
        return dialog

    def complete_login(self, tan: str | None) -> bool:
        """Beendet den Login im offenen Dialog, mit höchstens einer TAN. `False` heißt: es fehlt eine (andere) TAN.

        Eine Freigabe in der App (3955) hat die Bank nie verlangt. Ohne TAN gilt sie als fehlende TAN, damit BB nicht
        bei jedem Lauf eine neue Freigabe auslöst. Mit TAN bricht der Dialog ab: sie passt nicht, und auf die Freigabe
        zu warten hielte den Sidecar fest.
        """
        if self._recorder.rejected_before_end():
            self._leave_aborted_dialog()
            raise LoginRejected()
        demanded = self._demanded_at(STAGE_INIT)
        if not demanded:
            return True
        if tan is None:
            return False
        if APP_APPROVAL_CODE in demanded:
            raise BankDialogFailed(self._recorder.codes())
        request = last_message(self._standing_dialog, MessageDirection.FROM_INSTITUTE).find_segment_first("HITAN")
        self.send_tan(NeedTANResponse(None, request, "_continue_dialog_initialization"), tan)
        self._leave_aborted_dialog()
        # Bei einer falschen PIN und bei 9010 wirft python-fints schon in `send_tan`. Jede andere 9xxx lehnt die TAN ab.
        return not self._recorder.rejected_before_end() and not self._demanded_at(STAGE_TAN)

    def _demanded_at(self, stage: str) -> set[str]:
        """Die Codes, mit denen die Bank auf dieser Stufe eine TAN verlangt, gleich an welchem Segment sie hängen."""
        return {f.code for f in self._recorder.dialog if f.stage == stage} & {TYPED_TAN_CODE, APP_APPROVAL_CODE}

    def _leave_aborted_dialog(self) -> None:
        """Nach 9800 hat die Bank den Dialog beendet, python-fints soll kein Dialogende mehr schicken. Eine 9800 auf das
        Ende der Synchronisierung betrifft diesen Dialog nicht."""
        if any(f.code == DIALOG_ABORTED_CODE and f.stage != STAGE_END for f in self._recorder.dialog):
            self._standing_dialog.open = False


def _depot_from_upd(upd, depot_number: str) -> SEPAAccount | None:
    """Das Depot mit dieser Nummer. Kontoart und IBAN fehlen, erkennbar ist es an HKWPD unter den erlaubten Aufträgen."""
    for account in accounts_from_upd(upd):
        if account.account_number == depot_number and HOLDINGS_ORDER in account.operations:
            return SEPAAccount(account.iban, CONSORS_BIC, depot_number, None, CONSORS_BLZ)
    return None


class ConsorsBank:
    """Ein Aufruf: Bankparameter holen, synchronisieren, anmelden (mit TAN, falls verlangt), Daten, Dialogende."""

    def __init__(self, product_id: str):
        if not product_id:
            raise ValueError("Produktnummer fehlt.")
        self._product_id = product_id

    def accounts(self, user_id: str, pin: str, tan: str | None = None) -> AccountsResult:
        recorder = FeedbackRecorder()
        accounts, tan_required = self._logged_in(
            user_id, pin, tan, recorder, lambda client: accounts_from_upd(client.upd)
        )
        return AccountsResult(
            dialog=tuple(recorder.dialog),
            order=tuple(recorder.order),
            accounts=accounts or (),
            tan_required=tan_required,
        )

    def holdings(self, user_id: str, pin: str, depot_number: str, tan: str | None = None) -> HoldingsResult:
        """Depotbestand per HKWPD, ohne HKTAN: laut Bankparametern braucht der Auftrag keine TAN, mit HKTAN meldet die
        Bank neben den Daten eine 9050."""
        recorder = FeedbackRecorder()

        def fetch(client):
            depot = _depot_from_upd(client.upd, depot_number)
            return None if depot is None else fetch_holdings(client, depot, recorder)

        parts, tan_required = self._logged_in(user_id, pin, tan, recorder, fetch)
        return HoldingsResult(
            dialog=tuple(recorder.dialog),
            order=tuple(recorder.order),
            depot_found=parts is not None,
            parts=parts or (),
            tan_required=tan_required,
        )

    def _client(self, client_class, user_id: str, pin: str | None, recorder: FeedbackRecorder):
        return client_class(
            bank_identifier=CONSORS_BLZ,
            user_id=user_id,
            pin=pin,
            server=CONSORS_URL,
            product_id=self._product_id,
            product_version=PRODUCT_VERSION,
            recorder=recorder,
        )

    def _logged_in(self, user_id: str, pin: str, tan: str | None, recorder: FeedbackRecorder, work):
        """Führt `work(client)` nach dem Login aus. Zurück kommt das Ergebnis (`None` nach einer Ablehnung) und ob die
        Bank noch eine TAN braucht."""
        parameters = self._bank_parameters()
        result = None
        fetched = tan_required = False
        try:
            client = self._client(ConsorsClient, user_id, pin, recorder)
            client.bpa, client.bpd, client.bpd_version = parameters.bpa, parameters.bpd, parameters.bpd_version
            with client:
                tan_required = not client.complete_login(tan)
                if not tan_required:
                    result = work(client)
                    fetched = True
        except Exception as error:  # noqa: BLE001 - jede Ausnahme wird ohne Text übersetzt
            # Steht fest, dass eine TAN fehlt, oder sind die Daten da, ändert eine tote Verbindung am Dialogende daran
            # nichts. Ein Fehler kostete eine neue TAN.
            if fetched and is_transport_error(error):
                logging.getLogger(LOGGER_NAME).warning(
                    "Dialogende der Consorsbank ohne Antwort, die Daten gelten: failure=%s", type(error).__name__
                )
            elif not tan_required:
                raise_or_reject(error, recorder)
                if not recorder.rejected_only_at_end():
                    result = None
                elif not fetched:
                    # Nur ein Dialogende ist abgelehnt, die Daten fehlen aus einem anderen Grund. Ohne Daten sähe das
                    # für BB wie eine leere Kontenliste aus.
                    raise BankDialogFailed(recorder.codes()) from None
        return result, tan_required

    def _bank_parameters(self) -> RecordingPinTanClient:
        """Bankparameter aus einem anonymen Dialog, ohne Kennung und PIN. python-fints braucht sie vor dem Login, sonst
        kennt es das Verfahren 901 nicht. So lief es im Live-Befund; ob die Bank sie auch mit der Synchronisierung
        schickt, ist nicht gemessen.

        Der Dialog hat einen eigenen Recorder und wirft nie `BankTimeout`: er ist kein Anmeldeversuch, eine Ablehnung
        hier ist keine abgelehnte Anmeldung, und nach einem Timeout ist nichts offen.
        """
        recorder = FeedbackRecorder()
        client = self._client(RecordingPinTanClient, CUSTOMER_ID_ANONYMOUS, None, recorder)
        try:
            with client:
                pass
        except Exception as error:  # noqa: BLE001 - jede Ausnahme wird ohne Text übersetzt
            if is_transport_error(error):
                raise BankUnreachable() from None
            raise BankDialogFailed(recorder.codes()) from None
        if recorder.rejected_before_end():
            raise BankDialogFailed(recorder.codes())
        return client
