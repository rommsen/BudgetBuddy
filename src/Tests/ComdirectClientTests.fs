module Tests.ComdirectClientTests

open System
open Expecto
open Thoth.Json.Net
open Server.ComdirectClient
open Server.Api
open Shared.Domain

// ============================================
// Test Data
// ============================================

let sampleTransactionJson = """
{
    "reference": "REF123456",
    "bookingDate": "2025-11-29",
    "amount": {
        "value": -50.25,
        "unit": "EUR"
    },
    "remitter": {
        "holderName": "Amazon EU"
    },
    "remittanceInfo": "Order 123-456-789"
}
"""

let sampleTransactionsListJson = """
{
    "values": [
        {
            "reference": "REF001",
            "bookingDate": "2025-11-29",
            "amount": {
                "value": -25.50,
                "unit": "EUR"
            },
            "remitter": {
                "holderName": "Supermarket"
            },
            "remittanceInfo": "Weekly shopping"
        },
        {
            "reference": "REF002",
            "bookingDate": "2025-11-28",
            "amount": {
                "value": 1500.00,
                "unit": "EUR"
            },
            "creditor": {
                "holderName": "Employer Inc"
            },
            "remittanceInfo": "Salary November"
        }
    ]
}
"""

let sampleTokensJson = """
{
    "access_token": "abc123xyz",
    "refresh_token": "def456uvw",
    "expires_in": 600
}
"""

let sampleChallengeJson = """
{
    "id": "challenge-123",
    "typ": "P_TAN_PUSH"
}
"""

// ============================================
// Decoder Tests
// ============================================

[<Tests>]
let decoderTests =
    testList "Comdirect Decoder Tests" [
        // Der Header x-once-authentication-info trägt die Push-TAN-Challenge (`requestTanChallenge`).
        testCase "die Challenge aus dem Header wird mit Id und Typ gelesen" <| fun () ->
            let decoded = Decode.fromString challengeDecoder sampleChallengeJson
            Expect.equal decoded (Ok { Id = "challenge-123"; Type = "P_TAN_PUSH" }) "Challenge"
    ]

// ============================================
// RequestInfo Tests
// ============================================

[<Tests>]
let requestInfoTests =
    testList "RequestInfo Tests" [
        testCase "der Header x-http-request-info trägt Sitzung und Anfrage unter clientRequestId" <| fun () ->
            let requestInfo = {
                RequestId = "123456789"
                SessionId = "session-abc-123"
            }

            Expect.equal
                (requestInfo.Encode())
                """{"clientRequestId":{"requestId":"123456789","sessionId":"session-abc-123"}}"""
                "kodierter Header"
    ]
