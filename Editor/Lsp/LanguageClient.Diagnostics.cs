// The diagnostics a server gives only to whom asks (textDocument/diagnostic, the pulling of specification 3.17):
// they are asked for when a document opens, once typing stops, and whenever the server says its diagnostics changed
// (workspace/diagnostic/refresh). A server that publishes its diagnostics instead (textDocument/publishDiagnostics,
// LanguageClient.Handlers.cs) is not asked again once it has said it does not know the request.

using System.Text.Json;
using Yuri.Rider.Editor.Lsp.JsonRpc;
using Yuri.Rider.Editor.Lsp.Protocol;

namespace Yuri.Rider.Editor.Lsp;

public sealed partial class LanguageClient
{
    /// <summary>How long typing has to stop before a document's diagnostics are asked for; typing again restarts the wait.</summary>
    private static readonly TimeSpan DiagnosticPullDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long the answer may take. A server answers once its workspace is loaded, which can take a while for a large
    /// solution; one that is not loaded at all never answers, and the wait ends.
    /// </summary>
    private static readonly TimeSpan DiagnosticPullTimeout = TimeSpan.FromSeconds(30);

    /// <summary>What stops each document's wait for its diagnostics: a newer request, the document closing, the session ending.</summary>
    private readonly Dictionary<LspDocument, CancellationTokenSource> _diagnosticWaits = new();

    /// <summary>Whether the server is asked for diagnostics: false once it answered that it does not know the request.</summary>
    private bool _pullDiagnostics = true;

    /// <summary>
    /// Asks for the diagnostics of <paramref name="document" /> (<c>textDocument/diagnostic</c>): now, or once typing
    /// stopped for <see cref="DiagnosticPullDelay" />. An earlier request that is still waiting is replaced.
    /// </summary>
    internal void PullDiagnostics(LspDocument document, bool immediately)
    {
        if (!_pullDiagnostics)
        {
            return;
        }
        if (_diagnosticWaits.Remove(document, out var older))
        {
            older.Cancel();
            older.Dispose();
        }

        var wait = new CancellationTokenSource();
        _diagnosticWaits[document] = wait;
        _ = PullDiagnosticsAsync(document, wait, immediately);
    }

    /// <summary>Takes a closing document's wait for its diagnostics back.</summary>
    internal void ForgetDiagnostics(LspDocument document)
    {
        if (_diagnosticWaits.Remove(document, out var wait))
        {
            wait.Cancel();
            wait.Dispose();
        }
    }

    private async Task PullDiagnosticsAsync(LspDocument document, CancellationTokenSource wait, bool immediately)
    {
        try
        {
            if (!immediately)
            {
                await Task.Delay(DiagnosticPullDelay, wait.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer request took over, or the document closed.
            return;
        }

        // A newer request may have come in while this one waited: it asks, not this one.
        if (wait.IsCancellationRequested)
        {
            return;
        }

        _diagnosticWaits.Remove(document);
        wait.Dispose();
        await PullDiagnosticsAsync(document);
    }

    private async Task PullDiagnosticsAsync(LspDocument document)
    {
        if (!_pullDiagnostics || _state != State.Running || _connection is not { } connection || !document.IsOpen)
        {
            return;
        }

        var parameters = new DocumentDiagnosticParams(document.Identifier) { PreviousResultId = document.DiagnosticResultId };
        var request = ++document.DiagnosticRequest;
        JsonElement report;
        try
        {
            using var timeout = new CancellationTokenSource(DiagnosticPullTimeout);
            report = await connection.SendRequest("textDocument/diagnostic", parameters, s_json.DocumentDiagnosticParams, timeout.Token);
        }
        catch (JsonRpcException e) when (e.Code == JsonRpcErrorCodes.MethodNotFound)
        {
            // This server publishes its diagnostics instead: it is not asked again.
            _pullDiagnostics = false;
            return;
        }
        catch (Exception e) when (e is OperationCanceledException or JsonRpcException or IOException)
        {
            // No answer: the server is busy with its workspace or went away. The next change or refresh asks again.
            return;
        }

        // A request made before another one may be answered after it: only the latest answer is shown.
        if (request == document.DiagnosticRequest && document.IsOpen)
        {
            ShowPulledDiagnostics(document, report);
        }
    }

    /// <summary>Shows what the server answered for <paramref name="document" />: a full report replaces what there was, an unchanged one leaves it.</summary>
    private void ShowPulledDiagnostics(LspDocument document, JsonElement report)
    {
        if (report.ValueKind != JsonValueKind.Object)
        {
            return;
        }
        string? kind = report.TryGetProperty("kind", out var kindValue) && kindValue.ValueKind == JsonValueKind.String
            ? kindValue.GetString()
            : null;
        if (kind == "unchanged")
        {
            return;
        }

        var items = new List<LspPublishedDiagnostic>();
        if (report.TryGetProperty("items", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in array.EnumerateArray())
            {
                if (element.Deserialize(s_json.LspDiagnostic) is { } diagnostic)
                {
                    items.Add(new LspPublishedDiagnostic(LspConvert.ToMarkerData(diagnostic), element.Clone()));
                }
            }
        }

        document.DiagnosticResultId = report.TryGetProperty("resultId", out var id) && id.ValueKind == JsonValueKind.String
            ? id.GetString()
            : null;
        ShowDiagnostics(document.Uri, items.Count == 0 ? null : new LspPublishedDiagnostics(document.Uri, null, items));
    }

    /// <summary>The server says its diagnostics changed: every open document's are asked for now.</summary>
    private Task<JsonValueWriter?> RefreshDiagnostics()
    {
        foreach (var document in _documents.ToList())
        {
            PullDiagnostics(document, immediately: true);
        }

        return Task.FromResult<JsonValueWriter?>(null);
    }

    private void CancelDiagnosticPulls()
    {
        foreach (var wait in _diagnosticWaits.Values)
        {
            wait.Cancel();
        }

        _diagnosticWaits.Clear();
    }
}
