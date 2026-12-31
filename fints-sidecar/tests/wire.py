"""Nachgestellte Banken auf der Leitung: python-fints läuft echt, nur die HTTP-Verbindung ist ersetzt.

Kein Test spricht mit einer echten Bank. Konten, Namen und Beträge sind erfunden. Die Bankparameter der ING sind
erfunden, die der Consorsbank (`fixtures/consors-bpd.txt`) sind die öffentlichen aus dem anonymen Dialog.
"""

import base64
import datetime
import os
import re
from dataclasses import dataclass
from types import SimpleNamespace
from unittest import mock

import requests
from fints.message import FinTSInstituteMessage
from fints.types import SegmentSequence

import bank
from tests.helpers import (
    HERE, MT535_PART_1, MT535_PART_2, OTHER_DEPOT, SECOND_IBAN, TEST_DEPOT, TEST_IBAN, camt_document,
)

SYSTEM_ID = "TESTSYSTEMKENNUNG99"


class WireBank:
    """Nimmt jede Nachricht als Bytes entgegen, merkt sie sich und antwortet mit den Segmenten aus `answer(request)`.

    In einem Segment steht `%d` für die eigene Segmentnummer. `answer` kann auch eine Ausnahme werfen, das ist dann ein
    Fehler der Verbindung.
    """

    def __init__(self, answer):
        self._answer = answer
        self.sent: list[bytes] = []
        self.urls: list[str] = []

    def connected(self):
        """Solange der Kontext gilt, landet jede HTTPS-Anfrage der python-fints-Clients hier."""
        wire = self

        class WiredSession(bank._TimeoutSession):
            def __init__(self):
                super().__init__()
                self.mount("https://", _Adapter(wire))

        return mock.patch.object(bank, "_TimeoutSession", WiredSession)

    def handle(self, url: str, body: bytes) -> bytes:
        raw = base64.b64decode(body)
        self.sent.append(raw)
        self.urls.append(url)
        request = SegmentSequence(raw)
        number = request.segments[0].message_number
        segments = [part.replace(b"%d", str(index + 2).encode(), 1) for index, part in enumerate(self._answer(request))]
        head = b"HNHBK:1:3+000000000999+300+TESTDIALOG+%d+TESTDIALOG:%d'" % (number, number)
        end = b"HNHBS:%d:1+%d'" % (len(segments) + 2, number)
        answer = head + b"".join(segments) + end
        FinTSInstituteMessage(segments=answer)  # eine unlesbare Vorlage soll hier auffallen, nicht im Sidecar
        return base64.b64encode(answer)

    def requests(self) -> list[SegmentSequence]:
        return [SegmentSequence(raw) for raw in self.sent]


class _Adapter(requests.adapters.BaseAdapter):
    def __init__(self, wire: WireBank):
        super().__init__()
        self._wire = wire

    def send(self, request, **kwargs):
        response = requests.Response()
        response.status_code = 200
        response.url = request.url
        response.request = request
        response._content = self._wire.handle(request.url, request.body)
        return response

    def close(self):
        pass


def frozen_signature():
    """Uhr und Zufall der Signatur fest, damit zwei Läufe dieselben Bytes senden."""
    clock = SimpleNamespace(datetime=SimpleNamespace(now=lambda: datetime.datetime(2026, 12, 31, 12, 0, 0)))
    dice = SimpleNamespace(SystemRandom=lambda: SimpleNamespace(randint=lambda low, high: 1234567))
    return mock.patch.multiple("fints.security", datetime=clock, random=dice)


def readable(raw: bytes) -> str:
    """Eine gesendete Nachricht mit einem Segment je Zeile, Nullbytes als `\\0`."""
    text = raw.decode("iso-8859-1").replace("\x00", "\\0")
    return re.sub(r"'(?=[A-Z]{5}:\d+:\d+['+:])", "'\n", text)


def reference(request, name: str) -> bytes:
    return str(request.find_segment_first(name).header.number).encode()


# Rückmeldetexte der nachgestellten Consorsbank, frei formuliert.
CONSORS_TEXTS = {
    "0030": "Bitte die TAN aus der App eingeben.",
    "3076": "Keine starke Authentifizierung erforderlich.",
    "3955": "Bitte in der App freigeben.",
    "9941": "Die TAN ist falsch.",
    "9942": "Die PIN ist falsch.",
}


def feedback(ref: bytes, code: str) -> bytes:
    text = CONSORS_TEXTS.get(code, "Erfundener Testtext.")
    return b"HIRMS:%d:2:" + ref + b"+" + code.encode() + b"::" + text.encode("iso-8859-1") + b"'"


OK = b"HIRMG:%d:2+0010::Nachricht entgegengenommen.'"
END = b"HIRMG:%d:2+0100::Dialog beendet.'"


def holdings_segment(request, content: bytes) -> bytes:
    return b"HIWPD:%d:6:" + reference(request, "HKWPD") + b"+@" + str(len(content)).encode() + b"@" + content + b"'"


ING_BPD = (
    b"HIBPA:%d:3+5+280:50010517+Testbank+0+1+300'",
    b"HISPAS:%d:1+1+1+0+J:J:N:urn?:iso?:std?:iso?:20022?:tech?:xsd?:pain.001.001.03'",
    b"HICAZS:%d:1+1+1+0+90:N:N:urn?:iso?:std?:iso?:20022?:tech?:xsd?:camt.052.001.02'",
    b"HISALS:%d:7+1+1+0'",
    b"HIWPDS:%d:5+1+1+J:N:N'",
    b"HIWPDS:%d:6+1+1+0+J:N:N'",
    b"HITANS:%d:7+1+1+0+N:N:1:920:2:MS1.0.0:photoTAN::Testverfahren:9:1:TAN:999:J:1:N:0:0:N:J:00:0:J:1'",
    b"HIPINS:%d:1+1+1+0+5:64:6:::HKSPA:N:HKCAZ:N:HKSAL:N:HKWPD:N'",
)
ING_UPD = (
    b"HIUPA:%d:4+testkennung-4711+1+0'",
    b"HIUPD:%d:6+0000202051::280:50010517+" + TEST_IBAN.encode() + b"+testkennung-4711+1+EUR+Test Person++Girokonto++HKCAZ:1+HKSAL:1'",
    b"HIUPD:%d:6+" + TEST_DEPOT.encode() + b"::280:50010517+" + SECOND_IBAN.encode()
    + b"+testkennung-4711+30+EUR+Test Person++Direkt-Depot++HKWPD:1'",
)


# Das Depot steht zwischen zwei Konten, ohne IBAN, Kontoart und Unterkontomerkmal; die Reihenfolge wechselt bei der Bank.
CONSORS_UPD = (
    b"HIUPA:%d:4+testkennung-4711+1+0'",
    b"HIUPD:%d:6+0000202051::280:76030080+" + TEST_IBAN.encode() + b"+testkennung-4711++EUR+Test Person++Verrechnungskonto++HKKAZ:1+HKSAL:1'",
    b"HIUPD:%d:6+" + TEST_DEPOT.encode() + b"::280:76030080++testkennung-4711++EUR+Test Person++Depot++HKWPD:1'",
    b"HIUPD:%d:6+" + OTHER_DEPOT.encode() + b"::280:76030080++testkennung-4711++EUR+Test Person++Tagesgeld++HKSAL:1'",
)


def ing_answer(request):
    """Eine erfundene ING im Einschritt-Verfahren: Konten, ein CAMT-Dokument, ein Saldo, ein Bestand in zwei Teilen."""
    first = request.find_segment_first
    if first("HKSYN"):
        return [OK, b"HIRMS:%d:2:4+3920::Zugelassene Verfahren:920'", *ING_BPD, b"HISYN:%d:4:5+" + SYSTEM_ID.encode() + b"'"]
    if first("HKIDN"):
        return [OK, b"HIRMS:%d:2:3+0020::Dialoginitialisierung erfolgreich.'", *ING_UPD]
    if first("HKSPA"):
        accounts = (b"J:" + TEST_IBAN.encode() + b":TESTDEXXXXX:0000202051::280:50010517",
                    b"J:" + SECOND_IBAN.encode() + b":TESTDEXXXXX:" + TEST_DEPOT.encode() + b"::280:50010517")
        return [OK, b"HISPA:%d:1:" + reference(request, "HKSPA") + b"+" + b"+".join(accounts) + b"'"]
    if first("HKCAZ"):
        document = camt_document()
        return [OK, b"HICAZ:%d:1:" + reference(request, "HKCAZ") + b"+" + TEST_IBAN.encode()
                + b":TESTDEXXXXX+camt.052.001.02+@" + str(len(document)).encode() + b"@" + document + b"'"]
    if first("HKSAL"):
        return [OK, b"HISAL:%d:7:" + reference(request, "HKSAL") + b"+" + TEST_IBAN.encode()
                + b":TESTDEXXXXX+Girokonto+EUR+D:87,65:EUR:20261130'"]
    if first("HKWPD"):
        ref = reference(request, "HKWPD")
        if first("HKWPD").touchdown_point is None:
            return [OK, b"HIRMS:%d:2:" + ref + b"+3040::Weitere Informationen:TEIL2'", holdings_segment(request, MT535_PART_1)]
        return [OK, holdings_segment(request, MT535_PART_2)]
    return [END]


@dataclass(frozen=True)
class Consors:
    """Eine nachgestellte Consorsbank. Codes und Reihenfolge wie im Live-Befund (README `banking-import`), Konten
    erfunden. `login` ist der Code auf den Login, `at` das Segment, an dem er hängt, `tan` der Ausgang der TAN.
    `sync_end` ist ein Code auf das Ende der Synchronisierung statt der 0100; beobachtet wurde das nie. `data_end`
    dasselbe für das Ende des Dialogs mit den Daten. `holdings` ist ein Code auf den Depotabruf anstelle des Bestands.

    `fail` nennt Nachrichten (`message_name`), auf die statt einer Antwort ein Zeitlimit abläuft.
    """

    login: str = "3076"
    at: str = "HKIDN"
    tan: str = "ok"
    pin_ok: bool = True
    methods: str = "900:901"
    anonymous_ok: bool = True
    sync_end: str = ""
    data_end: str = ""
    holdings: str = ""
    fail: tuple[str, ...] = ()

    def __call__(self, request):
        name = message_name(request)
        if name in self.fail:
            raise requests.ReadTimeout("read timed out")
        first = request.find_segment_first
        if name == "anonym":
            return [OK, *CONSORS_BPD] if self.anonymous_ok else [b"HIRMG:%d:2+9800::Dialog abgebrochen.'"]
        if name == "HKSYN":
            if not self.pin_ok:
                return [b"HIRMG:%d:2+9800::Dialog abgebrochen.'", feedback(b"3", "9942")]
            return [OK, b"HIRMS:%d:2:4+3920::Zugelassene Verfahren:" + self.methods.encode() + b"'",
                    b"HISYN:%d:4:5+" + SYSTEM_ID.encode() + b"'"]
        if name == "HKIDN":
            answer = feedback(reference(request, self.at), self.login)
            if self.login.startswith("9"):
                return [b"HIRMG:%d:2+9800::Dialog abgebrochen.'", answer]
            challenge = b"HITAN:%d:7:" + reference(request, "HKTAN") + b"+4++TESTREFERENZ+TAN eingeben'"
            return [OK, answer, challenge, *(CONSORS_UPD if self.login == "3076" else ())]
        if name == "HKTAN:2":
            ref = reference(request, "HKTAN")
            if self.tan == "ok":
                return [OK, b"HIRMS:%d:2:" + ref + b"+0020::Angemeldet.'", *CONSORS_UPD]
            head = b"HIRMG:%d:2+9050::Nachricht teilweise fehlerhaft.'" if self.tan.startswith("9") else OK
            return [head, feedback(ref, self.tan)]
        if name == "HKWPD":
            assert first("HKWPD").header.version == 6
            if self.holdings:
                return [OK, feedback(reference(request, "HKWPD"), self.holdings)]
            return [OK, b"HIRMS:%d:2:" + reference(request, "HKWPD") + b"+0020::Auftrag ausgefuehrt.'",
                    holdings_segment(request, MT535_PART_1)]
        assert name == "HKEND", f"unerwartete Nachricht: {name}"
        # Die Synchronisierung trägt das Einschritt-Verfahren, der Dialog mit den Daten 901, der anonyme keine Signatur.
        signature = first("HNSHK")
        ends = {"999": self.sync_end, "901": self.data_end}
        code = ends.get(signature.security_function) if signature is not None else None
        return [b"HIRMG:%d:2+" + code.encode() + b"::Erfundener Testtext.'"] if code else [END]


def message_name(request) -> str:
    """Die Nachricht nach ihrem Auftrag: `anonym` ist der Dialogaufbau ohne Signatur, `HKTAN:2` trägt eine TAN."""
    first = request.find_segment_first
    if first("HKIDN"):
        if first("HNSHK") is None:
            return "anonym"
        return "HKSYN" if first("HKSYN") else "HKIDN"
    tan = first("HKTAN")
    if tan is not None and tan.tan_process == "2":
        return "HKTAN:2"
    return next(s.header.type for s in request.find_segments() if s.header.type.startswith("HK"))


def fixture_text(name: str) -> str:
    with open(os.path.join(HERE, "fixtures", name), encoding="utf-8") as handle:
        return handle.read()


CONSORS_BPD = tuple(line.encode("iso-8859-1") for line in fixture_text("consors-bpd.txt").splitlines())
