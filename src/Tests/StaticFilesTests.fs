module StaticFilesTests

// ledger-fkbqw: wie der Server die gebaute App ausliefert (`Server.StaticFiles`), auf einem Wegwerf-Verzeichnis.

open System.IO
open Expecto
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.TestHost
open Microsoft.Extensions.FileProviders

[<Tests>]
let tests =
    testCase "Service Worker und Zusatzdatei gehen mit no-cache hinaus, andere Dateien ohne diese Angabe" <| fun () ->
        let folder = Directory.CreateTempSubdirectory "bb-static-"
        try
            for name in [ "sw.js"; "push-sw.js"; "app.js"; "manifest.webmanifest" ] do
                File.WriteAllText (Path.Combine (folder.FullName, name), "x")
            use files = new PhysicalFileProvider (folder.FullName)
            let builder = WebApplication.CreateBuilder ()
            builder.WebHost.UseTestServer () |> ignore
            use app = builder.Build ()
            app.UseStaticFiles (Server.StaticFiles.optionsFor files) |> ignore
            app.StartAsync().GetAwaiter().GetResult ()
            use client = app.GetTestClient ()
            let headersOf (path: string) =
                let answer = client.GetAsync(path).Result
                (int answer.StatusCode, string answer.Headers.CacheControl, string answer.Content.Headers.ContentType)
            for path in [ "/sw.js"; "/push-sw.js" ] do
                Expect.equal (headersOf path) (200, "no-cache", "text/javascript") path
            Expect.equal (headersOf "/app.js") (200, "", "text/javascript") "App"
            Expect.equal (headersOf "/manifest.webmanifest") (200, "", "application/manifest+json") "Manifest"
        finally
            folder.Delete true
