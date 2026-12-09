namespace Yuri.Rider.Models;

/// <summary>What the Explorer shows of an open project.</summary>
public enum ExplorerViewKind {
    /// <summary>The projects the solution lists, each with the files of its folder that git does not ignore.</summary>
    Solution,

    /// <summary>Every file and folder under the root folder, as far as the Explorer goes into it.</summary>
    Files
}
