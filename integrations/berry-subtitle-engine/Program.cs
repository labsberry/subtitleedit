using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(server => server.Limits.MaxRequestBodySize = 6 * 1024 * 1024);
builder.Logging.ClearProviders();
var app = builder.Build();
var gate = new SemaphoreSlim(2);
app.MapGet("/health", () => new { ok = true, engine = "Subtitle Edit / libse", contract = 1 });
app.MapPost("/document", async (DocumentRequest input) =>
{
    if (!await gate.WaitAsync(TimeSpan.FromSeconds(2))) return Results.StatusCode(429);
    try
    {
        if (input.Text is null || Encoding.UTF8.GetByteCount(input.Text) > 2 * 1024 * 1024 || input.Text.Contains('\0'))
            return Results.BadRequest(new { error = "INVALID_DOCUMENT" });
        SubtitleFormat format = input.Format switch
        {
            "ass" => new AdvancedSubStationAlpha(), "ssa" => new SubStationAlpha(),
            "srt" => new SubRip(), "vtt" => new WebVTT(), _ => throw new ArgumentException("UNSUPPORTED_FORMAT")
        };
        var subtitle = new Subtitle();
        if (!string.IsNullOrWhiteSpace(input.Text))
        {
            format.LoadSubtitle(subtitle, input.Text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF').Split('\n').ToList(), "");
            if (subtitle.Paragraphs.Count == 0) return Results.BadRequest(new { error = "INVALID_DOCUMENT" });
        }
        if (subtitle.Paragraphs.Count > 20000) return Results.BadRequest(new { error = "TOO_MANY_CUES" });
        string text = input.Text;
        if (input.Rows is not null)
        {
            if (input.Rows.Count > 20000) return Results.BadRequest(new { error = "TOO_MANY_CUES" });
            var original = subtitle.Paragraphs.ToArray();
            var edited = new List<Paragraph>();
            foreach (var row in input.Rows)
            {
                if (!double.IsFinite(row.StartMs) || !double.IsFinite(row.EndMs) || row.StartMs < 0 || row.EndMs < row.StartMs
                    || row.EndMs > 86400000 || row.Text is null || row.Text.Length > 12000 || row.Text.Contains('\0')
                    || row.OriginalIndex < -1 || row.OriginalIndex >= original.Length)
                    return Results.BadRequest(new { error = "INVALID_CUE" });
                var paragraph = row.OriginalIndex >= 0 ? new Paragraph(original[row.OriginalIndex]) : new Paragraph();
                if (row.OriginalIndex < 0 && original.Length > 0) paragraph.Extra = original[0].Extra;
                paragraph.StartTime = new TimeCode(row.StartMs); paragraph.EndTime = new TimeCode(row.EndMs);
                paragraph.Text = row.Text.Replace("\r\n", "\n").Replace('\r', '\n');
                paragraph.Number = edited.Count + 1; edited.Add(paragraph);
            }
            subtitle.Paragraphs.Clear(); subtitle.Paragraphs.AddRange(edited);
            text = edited.Count == 0 ? "" : format.ToText(subtitle, "Berry subtitle project");
            if (Encoding.UTF8.GetByteCount(text) > 2 * 1024 * 1024) return Results.BadRequest(new { error = "DOCUMENT_TOO_LARGE" });
            // Reparse the serialized file. A successful write alone is not a format check.
            if (edited.Count > 0)
            {
                var verified = new Subtitle(); format.LoadSubtitle(verified, text.Replace("\r\n", "\n").Split('\n').ToList(), "");
                if (verified.Paragraphs.Count != edited.Count) return Results.BadRequest(new { error = "ROUNDTRIP_CHANGED_CUES" });
                for (var i = 0; i < edited.Count; i++)
                {
                    var a = edited[i]; var b = verified.Paragraphs[i];
                    if (Math.Abs(a.StartTime.TotalMilliseconds - b.StartTime.TotalMilliseconds) > 11
                        || Math.Abs(a.EndTime.TotalMilliseconds - b.EndTime.TotalMilliseconds) > 11
                        || a.Text.Replace("\r\n", "\n") != b.Text.Replace("\r\n", "\n"))
                        return Results.BadRequest(new { error = "ROUNDTRIP_CHANGED_CUE" });
                }
                subtitle = verified;
            }
        }
        return Results.Ok(new { text, engine = "Subtitle Edit / libse", rows = subtitle.Paragraphs.Select((p, index) => new
        {
            index, startMs = p.StartTime.TotalMilliseconds, endMs = p.EndTime.TotalMilliseconds,
            text = p.Text.Replace("\r\n", "\n"), style = p.Extra, actor = p.Actor, comment = p.IsComment
        }) });
    }
    catch (ArgumentException) { return Results.BadRequest(new { error = "UNSUPPORTED_FORMAT" }); }
    catch { return Results.BadRequest(new { error = "DOCUMENT_REJECTED" }); }
    finally { gate.Release(); }
});
app.Run();

record DocumentRequest(string Format, string Text, List<CueRequest>? Rows);
record CueRequest(int OriginalIndex, double StartMs, double EndMs, string Text);
