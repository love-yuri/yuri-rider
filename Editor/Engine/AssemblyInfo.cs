using System.Runtime.CompilerServices;

// The LSP client and the Avalonia controls are the engine's other halves: they work with what the engine keeps internal.
[assembly: InternalsVisibleTo("Yuri.Rider.Editor.Lsp")]
[assembly: InternalsVisibleTo("Yuri.Rider.Editor")]
