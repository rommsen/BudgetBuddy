/// Wie der Server die gebaute App aus `dist/public` ausliefert.
module Server.StaticFiles

open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.StaticFiles
open Microsoft.Extensions.FileProviders

/// Content-type provider that knows the PWA-specific extensions the .NET default
/// map omits. Without this, .webmanifest is served as application/octet-stream and
/// browsers reject the manifest (infra-002): SW + manifest must be served at the
/// root with correct MIME. sw.js is plain .js (already mapped) — listed here only
/// for clarity of intent.
let private pwaContentTypeProvider () =
    let provider = FileExtensionContentTypeProvider()
    provider.Mappings[".webmanifest"] <- "application/manifest+json"
    provider

/// Der Service Worker und seine Zusatzdatei (ledger-fkbqw). Ihr Name bleibt bei jedem Deploy gleich.
let private workerFiles = set [ "sw.js"; "push-sw.js" ]

/// Die Dateien der App. Service Worker und Zusatzdatei fragt der Browser immer nach, sonst liefe nach einem Deploy bis zu
/// einen Tag lang die alte Zusatzdatei aus dem HTTP-Cache.
let optionsFor (files: IFileProvider) : StaticFileOptions =
    StaticFileOptions(
        FileProvider = files,
        ContentTypeProvider = pwaContentTypeProvider (),
        OnPrepareResponse = fun served ->
            if workerFiles.Contains served.File.Name then
                served.Context.Response.Headers.CacheControl <- "no-cache"
    )
