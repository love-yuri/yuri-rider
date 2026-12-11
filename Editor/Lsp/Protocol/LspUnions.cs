// C# 15 union types for the Language Server Protocol's untagged unions (specification 3.17): System.Text.Json
// serializes and deserializes these natively through the source generator (token-based classification for disjoint
// JSON kinds, and a zero-allocation Utf8JsonReader classifier factory for object-vs-object unions).

namespace Yuri.Rider.Editor.Lsp.Protocol
{
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>string | MarkupContent (an inlay hint's tooltip).</summary>
    internal union LspStringOrMarkup(string, LspMarkupContent);

    /// <summary>integer | string (Diagnostic.code).</summary>
    internal union LspDiagnosticCode(long, string);

    /// <summary>string | InlayHintLabelPart[] (InlayHint.label).</summary>
    internal union LspInlayHintLabel(string, LspInlayHintLabelPart[]);

    // ---- object-vs-object unions ----

    /// <summary>SemanticTokens | SemanticTokensDelta (textDocument/semanticTokens/full/delta).</summary>
    [JsonUnion(TypeClassifier = typeof(LspUnionClassifier))]
    internal union LspSemanticTokensResult(LspSemanticTokens, LspSemanticTokensDelta);

    /// <summary>
    /// The zero-allocation <see cref="Utf8JsonReader"/> classifier factory of the object-vs-object LSP union types.
    /// <see cref="CreateJsonClassifier"/> is called once per union type when the contract metadata is built.
    /// </summary>
    internal sealed class LspUnionClassifier : JsonTypeClassifierFactory
    {
        public override bool CanClassify(JsonTypeClassifierContext context) =>
            context.DeclaringType == typeof(LspSemanticTokensResult);

        public override JsonTypeClassifier CreateJsonClassifier(JsonTypeClassifierContext context, JsonSerializerOptions options) =>
            context.DeclaringType == typeof(LspSemanticTokensResult)
                ? ClassifySemanticTokens
                : throw new NotSupportedException($"Unsupported union type: {context.DeclaringType}");

        /// <summary>Whether the object the reader is at has a property of the given name (the reader is left on the object's end).</summary>
        private static bool HasProperty(ref Utf8JsonReader reader, ReadOnlySpan<byte> propertyName)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName)
                {
                    continue;
                }
                if (reader.ValueTextEquals(propertyName))
                {
                    return true;
                }
                if (!reader.Read())
                {
                    break;
                }
                reader.Skip();
            }
            return false;
        }

        private static Type? ClassifySemanticTokens(ref Utf8JsonReader reader) =>
            reader.TokenType == JsonTokenType.StartObject
                ? (HasProperty(ref reader, "edits"u8) ? typeof(LspSemanticTokensDelta) : typeof(LspSemanticTokens))
                : null;
    }
}
