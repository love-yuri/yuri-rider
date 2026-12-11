// The messages a language server sends the client: diagnostics, window messages, configuration, registrations and
// refresh requests (specification 3.17).

using System.Text.Json;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.JsonRpc;
using Yuri.Rider.Editor.Lsp.Protocol;
using Yuri.Rider.Editor.Engine.Model;
using Yuri.Rider.Editor.Engine.Platform.Markers;

namespace Yuri.Rider.Editor.Lsp;

/// <summary>A diagnostic the server gave: the marker it shows and the protocol value it came as.</summary>
internal sealed record LspPublishedDiagnostic(MarkerData Marker, JsonElement Raw);

/// <summary>The diagnostics a server last published for one document.</summary>
internal sealed record LspPublishedDiagnostics(string Uri, int? Version, IReadOnlyList<LspPublishedDiagnostic> Items);

public sealed partial class LanguageClient
{
    private void RegisterHandlers(JsonRpcConnection connection)
    {
        connection.OnNotification("textDocument/publishDiagnostics", OnPublishDiagnostics);
        connection.OnNotification("window/showMessage", parameters => OnMessage(parameters, show: true));
        connection.OnNotification("window/logMessage", parameters => OnMessage(parameters, show: false));
        connection.OnRequest("window/showMessageRequest", OnShowMessageRequest);
        connection.OnRequest("workspace/configuration", OnConfiguration);
        connection.OnRequest("workspace/workspaceFolders", OnWorkspaceFolders);
        connection.OnRequest("client/registerCapability", static (_, _) => Task.FromResult<JsonValueWriter?>(null));
        connection.OnRequest("client/unregisterCapability", static (_, _) => Task.FromResult<JsonValueWriter?>(null));
        connection.OnRequest("window/workDoneProgress/create", static (_, _) => Task.FromResult<JsonValueWriter?>(null));
        connection.OnRequest("workspace/semanticTokens/refresh", (_, _) => Refresh(static registration => registration.Providers.RefreshSemanticTokens()));
        connection.OnRequest("workspace/inlayHint/refresh", (_, _) => Refresh(static registration => registration.Providers.RefreshInlayHints()));
        connection.OnRequest("workspace/foldingRange/refresh", (_, _) => Refresh(static registration => registration.Providers.RefreshFoldingRanges()));
        connection.OnRequest("workspace/diagnostic/refresh", (_, _) => RefreshDiagnostics());
        // Roslyn's server says so when it loaded the projects it was given. Until then a document is not opened on it
        // (LanguageClientOptions.WaitForProjectInitialization): asked about one before that, the server takes it for a
        // file of its own, with nothing to complete from or to navigate to, for the rest of the session.
        connection.OnNotification("workspace/projectInitializationComplete", _ => OnProjectInitializationComplete());
    }

    private void OnProjectInitializationComplete()
    {
        if (_projectInitialization is null)
        {
            // It came late (the wait ended before it), or the client does not wait: the diagnostics may be new.
            RefreshDiagnostics();
            return;
        }
        _projectInitialization.TrySetResult();
        OpenPendingDocuments();
    }

    private void OnPublishDiagnostics(JsonElement parameters)
    {
        var published = parameters.Deserialize(s_json.PublishDiagnosticsParams);
        if (published is null)
        {
            return;
        }
        var items = new List<LspPublishedDiagnostic>(published.Diagnostics.Length);
        if (parameters.TryGetProperty("diagnostics", out var raw) && raw.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var element in raw.EnumerateArray())
            {
                if (index < published.Diagnostics.Length)
                {
                    items.Add(new LspPublishedDiagnostic(LspConvert.ToMarkerData(published.Diagnostics[index]), element.Clone()));
                }
                index++;
            }
        }
        ShowDiagnostics(published.Uri, new LspPublishedDiagnostics(published.Uri, published.Version, items));
    }

    /// <summary>
    /// Keeps a document's diagnostics for the models attached to its document later, and shows them on the document
    /// that is open; null or none clears them.
    /// </summary>
    private void ShowDiagnostics(string uri, LspPublishedDiagnostics? diagnostics)
    {
        var key = LspConvert.UriKey(uri);
        if (diagnostics is null || diagnostics.Items.Count == 0)
        {
            _diagnostics.Remove(key);
        }
        else
        {
            _diagnostics[key] = diagnostics;
        }

        if (FindDocument(uri) is { IsOpen: true } document)
        {
            document.ApplyDiagnostics(diagnostics ?? new LspPublishedDiagnostics(uri, null, []));
        }
    }

    private void OnMessage(JsonElement parameters, bool show)
    {
        var message = parameters.Deserialize(s_json.ShowMessageParams);
        if (message is null)
        {
            return;
        }
        var args = new LanguageClientMessageEventArgs(ToMessageType(message.Type), message.Message);
        (show ? ShowMessage : LogMessage)?.Invoke(this, args);
    }

    private async Task<JsonValueWriter?> OnShowMessageRequest(JsonElement parameters, CancellationToken cancellationToken)
    {
        var request = parameters.Deserialize(s_json.ShowMessageRequestParams);
        if (request is null || _options.ShowMessageRequest is not { } handler)
        {
            return null;
        }
        var titles = request.Actions?.Select(static action => action.Title).ToList() ?? [];
        var chosen = await handler(new LanguageClientMessageEventArgs(ToMessageType(request.Type), request.Message), titles, cancellationToken);
        if (chosen is null)
        {
            return null;
        }
        var item = new MessageActionItem(chosen);
        return writer => JsonSerializer.Serialize(writer, item, s_json.MessageActionItem);
    }

    private static Task<JsonValueWriter?> OnConfiguration(JsonElement parameters, CancellationToken cancellationToken)
    {
        // No settings: one null per item, which servers read as "use your defaults".
        var count = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.GetArrayLength()
            : 0;
        return Task.FromResult<JsonValueWriter?>(writer =>
        {
            writer.WriteStartArray();
            for (var i = 0; i < count; i++)
            {
                writer.WriteNullValue();
            }
            writer.WriteEndArray();
        });
    }

    private Task<JsonValueWriter?> OnWorkspaceFolders(JsonElement parameters, CancellationToken cancellationToken)
    {
        if (_options.RootUri is not { } root)
        {
            return Task.FromResult<JsonValueWriter?>(null);
        }
        var folder = new WorkspaceFolder(LspConvert.FromUri(root), WorkspaceName(root));
        return Task.FromResult<JsonValueWriter?>(writer =>
        {
            writer.WriteStartArray();
            writer.WriteStartObject();
            writer.WriteString("uri", folder.Uri);
            writer.WriteString("name", folder.Name);
            writer.WriteEndObject();
            writer.WriteEndArray();
        });
    }

    private Task<JsonValueWriter?> Refresh(Action<LspFeatureRegistration> refresh)
    {
        foreach (var registration in _registrations.ToList())
        {
            refresh(registration);
        }
        return Task.FromResult<JsonValueWriter?>(null);
    }

    private static LanguageClientMessageType ToMessageType(int type) =>
        type is >= 1 and <= 5 ? (LanguageClientMessageType)type : LanguageClientMessageType.Info;
}
