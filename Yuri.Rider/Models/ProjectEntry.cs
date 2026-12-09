using System.Globalization;
using System.Text.Json.Serialization;

namespace Yuri.Rider.Models;

/// <summary>A project of the Projects page: where it is and when it was opened last.</summary>
public sealed record ProjectEntry {
    /// <summary>The name shown for the project.</summary>
    public required string Name { get; set; }

    /// <summary>The solution or project file, or the folder.</summary>
    public required string Path { get; set; }

    /// <summary>When the project was opened last, in UTC; null before the first time.</summary>
    public DateTime? LastOpened { get; set; }

    /// <summary>
    /// When the project was opened last, in the local time and format of the person; null before the first time.
    /// </summary>
    [JsonIgnore]
    public string? LastOpenedText => LastOpened?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
}
