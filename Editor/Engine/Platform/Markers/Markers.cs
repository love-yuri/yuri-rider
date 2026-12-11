// Ported from vscode (src/vs/platform/markers/common/markers.ts, commit b57d5c9e), MIT license.
// Differences from upstream:
//  - IMarkerData is the record MarkerData; IMarker is the class Marker (not a record: the marker decorations compare
//    markers by reference, as upstream does with its object instances); IResourceMarker, IMarkerReadOptions,
//    IMarkerChangeOptions and IRelatedInformation are records without the I;
//  - a marker's code (string | { value, target }) is Code plus an optional CodeTarget;
//  - MarkerSeverity.compare / toString / toStringPlural are the static class MarkerSeverities, with the English texts of
//    upstream's nls strings; fromSeverity / toSeverity (base/common/severity.ts) are not ported;
//  - IMarkerService is not an interface: MarkerService is the one implementation.

using System.Globalization;
using System.Text;

namespace Yuri.Rider.Editor.Engine.Platform.Markers;

/// <summary>How bad a marker is; a flag each, so that a read can ask for several.</summary>
[Flags]
internal enum MarkerSeverity
{
    Hint = 1,
    Info = 2,
    Warning = 4,
    Error = 8,
}

/// <summary>A marker's extra meaning.</summary>
internal enum MarkerTag
{
    /// <summary>Unused or unnecessary code: rendered faded.</summary>
    Unnecessary = 1,

    /// <summary>Deprecated code: rendered struck through.</summary>
    Deprecated = 2,
}

/// <summary>A location related to a marker (upstream's IRelatedInformation).</summary>
internal sealed record RelatedInformation(Uri Resource, string Message, int StartLineNumber, int StartColumn, int EndLineNumber, int EndColumn);

/// <summary>
/// A problem reported for a range of a document (upstream's IMarkerData): what a language service or linter hands to
/// <see cref="MarkerService.ChangeOne"/>.
/// </summary>
internal sealed record MarkerData
{
    public string? Code { get; init; }

    /// <summary>Where the code links to (upstream's <c>code: { value, target }</c>).</summary>
    public Uri? CodeTarget { get; init; }

    public MarkerSeverity Severity { get; init; }

    public string? Message { get; init; }

    public string? Source { get; init; }

    public int StartLineNumber { get; init; }

    public int StartColumn { get; init; }

    public int EndLineNumber { get; init; }

    public int EndColumn { get; init; }

    /// <summary>The model version the marker was computed for.</summary>
    public int? ModelVersionId { get; init; }

    public IReadOnlyList<RelatedInformation>? RelatedInformation { get; init; }

    public IReadOnlyList<MarkerTag>? Tags { get; init; }

    public string? Origin { get; init; }
}

/// <summary>A marker of a resource, for <see cref="MarkerService.ChangeAll"/> (upstream's IResourceMarker).</summary>
internal sealed record ResourceMarker(Uri Resource, MarkerData Marker);

/// <summary>
/// A marker the service holds (upstream's IMarker): the data with its owner and resource, the range made valid.
/// Instances are kept until their owner changes the markers of the resource, so they can be compared by reference.
/// </summary>
internal sealed class Marker
{
    public required string Owner { get; init; }

    public required Uri Resource { get; init; }

    public MarkerSeverity Severity { get; init; }

    public string? Code { get; init; }

    public Uri? CodeTarget { get; init; }

    public required string Message { get; init; }

    public string? Source { get; init; }

    public int StartLineNumber { get; init; }

    /// <summary>The start column; the decorations widen a whole-line marker to the first non-whitespace column.</summary>
    public int StartColumn { get; set; }

    public int EndLineNumber { get; init; }

    public int EndColumn { get; init; }

    public int? ModelVersionId { get; init; }

    public IReadOnlyList<RelatedInformation>? RelatedInformation { get; init; }

    public IReadOnlyList<MarkerTag>? Tags { get; init; }

    public string? Origin { get; init; }

    /// <summary>The marker's range.</summary>
    public TextRange Range => new(StartLineNumber, StartColumn, EndLineNumber, EndColumn);

    /// <summary>Whether the marker has <paramref name="tag"/>.</summary>
    public bool HasTag(MarkerTag tag) => Tags is not null && Tags.Contains(tag);

    /// <inheritdoc />
    public override string ToString() =>
        $"{Owner} {Resource} [{StartLineNumber},{StartColumn} -> {EndLineNumber},{EndColumn}] {Severity}: {Message}";
}

/// <summary>Which markers <see cref="MarkerService.Read"/> returns (upstream's IMarkerReadOptions).</summary>
internal sealed record MarkerReadOptions
{
    public string? Owner { get; init; }

    public Uri? Resource { get; init; }

    /// <summary>The severities to return, as flags; null for all.</summary>
    public MarkerSeverity? Severities { get; init; }

    /// <summary>The most markers to return; 0 or less for all.</summary>
    public int Take { get; init; }

    public bool IgnoreResourceFilters { get; init; }
}

/// <summary>Options of <see cref="MarkerService.ChangeOne"/> (upstream's IMarkerChangeOptions).</summary>
internal sealed record MarkerChangeOptions
{
    /// <summary>The source reported only part of its markers.</summary>
    public bool IsTruncated { get; init; }
}
