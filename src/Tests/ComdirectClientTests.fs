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
