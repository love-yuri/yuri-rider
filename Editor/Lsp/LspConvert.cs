// Conversions between the Language Server Protocol's structures and the engine's: positions (LSP: 0-based line and
// UTF-16 character; the engine: 1-based line and UTF-16 column), ranges, URIs, markup, diagnostics and edits.
// Written for this package; the mapping follows the specification and the shapes of the engine's
// languages.ts port. The feature results are in LspConvert.Features.cs.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.Protocol;
using Yuri.Rider.Editor.Engine.Model;
using Yuri.Rider.Editor.Engine.Platform.Markers;

namespace Yuri.Rider.Editor.Lsp;

internal static partial class LspConvert
{
    private static readonly LspJsonContext s_json = LspJsonContext.Default;

    /// <summary>JSON null (an immutable element of its own document).</summary>
    public static JsonElement NullElement { get; } = JsonDocument.Parse("null").RootElement.Clone();

    // ---- positions and ranges ----

    /// <summary>An LSP position (0-based) as an engine position (1-based); negative values clamp to the start.</summary>
    public static TextPosition ToPosition(LspPosition position) =>
        new(Math.Max(0, position.Line) + 1, Math.Max(0, position.Character) + 1);

    public static TextRange ToRange(LspRange range) => new(ToPosition(range.Start), ToPosition(range.End));

    public static LspPosition FromPosition(TextPosition position) => new(position.LineNumber - 1, position.Column - 1);

    public static LspRange FromRange(TextRange range) =>
        new(new LspPosition(range.StartLineNumber - 1, range.StartColumn - 1), new LspPosition(range.EndLineNumber - 1, range.EndColumn - 1));

    // ---- URIs ----

    /// <summary>The text a URI has in the protocol (percent-encoded, as <see cref="Uri.AbsoluteUri"/>).</summary>
    public static string FromUri(Uri uri) => uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.OriginalString;

    /// <summary>A protocol URI; a text that is no absolute URI stays relative instead of failing.</summary>
    public static Uri ToUri(string uri) =>
        Uri.TryCreate(WithDriveColon(uri), UriKind.Absolute, out var absolute) ? absolute : new Uri(uri, UriKind.RelativeOrAbsolute);

    /// <summary>
    /// A file URI with the drive's colon as a server encoded it (Roslyn's writes file:///c%3A/Users/…): the framework
    /// does not see the drive in that, and makes "/c:/Users/…" of its local path. The colon is written plainly, as
    /// in a URI of ours.
    /// </summary>
    private static string WithDriveColon(string uri) =>
        uri.Length > 12 && uri.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) && char.IsAsciiLetter(uri[8])
            && uri[9..12].Equals("%3A", StringComparison.OrdinalIgnoreCase) && uri[12] == '/'
            ? uri[..9] + ":" + uri[12..]
            : uri;

    /// <summary>
    /// The key two spellings of one document share: servers differ in what they percent-encode (a drive colon, a
    /// space), so the key is the unescaped text, with a file URI's drive letter in lower case.
    /// </summary>
    public static string UriKey(string uri)
    {
        var text = Uri.UnescapeDataString(uri);
        if (text.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) && text.Length > 9 && text[9] == ':' && char.IsAsciiLetter(text[8]))
        {
            text = "file:///" + char.ToLowerInvariant(text[8]) + text[9..];
        }
        return text;
    }

    public static string UriKey(Uri uri) => UriKey(FromUri(uri));

    // ---- markup ----

    /// <summary>string | MarkupContent (documentation): plain text stays a string, Markdown becomes a MarkdownString.</summary>
    public static StringOrMarkdown? ToDocumentation(LspStringOrMarkup? value) => value switch
    {
        string text => text,
        LspMarkupContent markup => markup.Kind == "markdown" ? new MarkdownString(markup.Value) : markup.Value,
        _ => null,
    };

    // ---- commands, edits ----

    public static LanguageCommand? ToCommand(LspCommand? command)
    {
        if (command is null)
        {
            return null;
        }
        return new LanguageCommand(command.Command, command.Title)
        {
            Arguments = command.Arguments?.Select(static argument => (object?)argument).ToList(),
        };
    }

    public static Languages.TextEdit ToTextEdit(LspTextEdit edit) => new(ToRange(edit.Range), edit.NewText);

    public static IReadOnlyList<Languages.TextEdit> ToTextEdits(LspTextEdit[]? edits) =>
        edits is null ? [] : edits.Select(ToTextEdit).ToList();

    // ---- diagnostics ----

    public static MarkerSeverity ToSeverity(int? severity) => severity switch
    {
        1 => MarkerSeverity.Error,
        2 => MarkerSeverity.Warning,
        3 => MarkerSeverity.Info,
        4 => MarkerSeverity.Hint,
        // The specification leaves a missing severity to the client; upstream's language client shows an error.
        _ => MarkerSeverity.Error,
    };

    public static MarkerData ToMarkerData(LspDiagnostic diagnostic)
    {
        var range = ToRange(diagnostic.Range);
        var code = diagnostic.Code switch
        {
            string text => text,
            long number => number.ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
        List<MarkerTag>? tags = null;
        if (diagnostic.Tags is { Length: > 0 })
        {
            tags = new List<MarkerTag>();
            foreach (var tag in diagnostic.Tags)
            {
                if (tag is 1 or 2)
                {
                    tags.Add((MarkerTag)tag);
                }
            }
        }
        return new MarkerData
        {
            Severity = ToSeverity(diagnostic.Severity),
            Message = diagnostic.Message,
            Source = diagnostic.Source,
            Code = code,
            CodeTarget = diagnostic.CodeDescription?.Href is { } href && Uri.TryCreate(href, UriKind.Absolute, out var target) ? target : null,
            StartLineNumber = range.StartLineNumber,
            StartColumn = range.StartColumn,
            EndLineNumber = range.EndLineNumber,
            EndColumn = range.EndColumn,
            Tags = tags,
            RelatedInformation = diagnostic.RelatedInformation?.Select(static info =>
            {
                var infoRange = ToRange(info.Location.Range);
                return new RelatedInformation(ToUri(info.Location.Uri), info.Message, infoRange.StartLineNumber, infoRange.StartColumn, infoRange.EndLineNumber, infoRange.EndColumn);
            }).ToList(),
        };
    }

    // ---- JSON helpers ----

    /// <summary>A result that is absent or JSON null.</summary>
    public static bool IsNull(JsonElement element) => element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;

    /// <summary>Text with the line breaks the model uses (servers may send \r\n or \n).</summary>
    public static string NormalizeEol(string text, string eol)
    {
        if (text.IndexOf('\r') < 0 && eol == "\n")
        {
            return text;
        }
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                builder.Append(eol);
            }
            else if (c == '\n')
            {
                builder.Append(eol);
            }
            else
            {
                builder.Append(c);
            }
        }
        return builder.ToString();
    }
}
