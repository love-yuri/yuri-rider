namespace Yuri.Rider.Models;

/// <summary>Where a jump goes: the file to open and the place in it to show.</summary>
/// <param name="FullPath">The file's full path: a file of the project, or the file the metadata cache keeps a decompiled
/// library source in (see <c>Yuri.Rider/Lsp/MetadataSource.cs</c>).</param>
/// <param name="Line">The line to show, counting from 1.</param>
/// <param name="Column">The column to show, counting from 1.</param>
/// <param name="ServerUri">What the language server knows the document by when that is not its file URI: the
/// <c>csharp:</c> metadata URI of a decompiled library source, which the server holds in its workspace, so the
/// language features work in the document and a jump from there goes on under the same URI. Null for a file of the
/// project, which the server knows by its file URI.</param>
public sealed record NavigationTarget(string FullPath, int Line, int Column, Uri? ServerUri = null);
