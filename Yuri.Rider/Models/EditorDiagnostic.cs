namespace Yuri.Rider.Models;

/// <summary>How serious a diagnostic is, numbered as the language server protocol numbers it (LSP 1–4).</summary>
public enum DiagnosticSeverity {
    /// <summary>The code is wrong: it does not compile or does not work (LSP 1).</summary>
    Error,

    /// <summary>The code works but is likely wrong (LSP 2).</summary>
    Warning,

    /// <summary>Something worth knowing about the code (LSP 3).</summary>
    Information,

    /// <summary>An idea for the code, the least serious kind (LSP 4).</summary>
    Hint
}

/// <summary>One problem the language server reports in a file: the line it is on and what it says.</summary>
/// <param name="Line">The line the problem is on, counting from 1 like the editor's line numbers.</param>
/// <param name="EndLine">The last line the problem covers, counting from 1.</param>
/// <param name="Severity">How serious the problem is.</param>
/// <param name="Message">What the server says about the problem.</param>
public sealed record EditorDiagnostic(int Line, int EndLine, DiagnosticSeverity Severity, string Message);
