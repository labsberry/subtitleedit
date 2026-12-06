# Subtitle Edit JSON Engine

This small loopback-only ASP.NET adapter uses the original MIT-licensed
`src/libse` library from Subtitle Edit. The desktop application is unchanged.

Build from this fork with .NET 10:

```sh
dotnet publish integrations/berry-subtitle-engine/Berry.SubtitleEngine.csproj -c Release
```

Bind to loopback with `ASPNETCORE_URLS=http://127.0.0.1:7847`.
`POST /document` accepts `format` (`ass`, `ssa`, `srt`, `vtt`), `text`, and an
optional `rows` array containing `originalIndex`, `startMs`, `endMs`, and `text`.
Existing paragraphs are cloned to retain their ASS metadata and styles.
Serialized edits are parsed again and checked for timing and text equivalence.

This adapter has no account, project, media publication, or authentication API.
Do not expose it directly to the Internet. The integrating application must
enforce access control, resource limits, versioning, CSRF checks, and auditing.
No subtitle data is sent to an external service.

Original project: <https://github.com/SubtitleEdit/subtitleedit>.
Original copyright and MIT license remain in the repository's LICENSE file.
