// Ported from vscode (src/vs/editor/common/textModelGuides.ts, commit b57d5c9e), MIT license.
// Differences from upstream:
//  - IActiveIndentGuideInfo and BracketGuideOptions are record structs (ActiveIndentGuideInfo, BracketGuideOptions);
//  - "-1" members are plain ints with -1 for none, as upstream's `number | -1`;
//  - the guides part (model/guidesTextModelPart.ts) is GuidesTextModelPart, which TextModel.GetGuides creates; the view
//    model lines take an IGuidesTextModelPart from whoever creates them.

namespace Yuri.Rider.Editor.Engine.Model;

/// <summary>The indent and bracket guides of a model (upstream's <c>ITextModel.guides</c>).</summary>
internal interface IGuidesTextModelPart
{
    ActiveIndentGuideInfo GetActiveIndentGuide(int lineNumber, int minLineNumber, int maxLineNumber);

    IReadOnlyList<int> GetLinesIndentGuides(int startLineNumber, int endLineNumber);
}

/// <summary>The indent guide that contains a line.</summary>
internal readonly record struct ActiveIndentGuideInfo(int StartLineNumber, int EndLineNumber, int Indent);
