namespace Yuri.Rider.Models;

/// <summary>
/// The .gitignore rules that apply to a folder: those of the folder's own .gitignore, over those of the folders above
/// it (a rule of a deeper .gitignore wins). Git leaves what they match out of the repository; the Explorer's solution
/// view leaves it out too (see <see cref="ExplorerNode.LoadSolution" />).
/// </summary>
public sealed class GitIgnoreRules {
    /// <summary>
    /// Whether a rule matches the names of files and folders whatever their case: git does so where the file system
    /// does, on Windows and on macOS.
    /// </summary>
    private static readonly bool IgnoreCase = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    /// <summary>The rules of the folder above, which the rules of this folder win over; null at a repository's root.</summary>
    private readonly GitIgnoreRules? _parent;

    /// <summary>The folder the rules apply in: the paths asked about are read relative to it.</summary>
    private readonly string _folder;

    /// <summary>
    /// The folder's name, the way the rules of the folder above read it: they see a path of this folder with the
    /// name in front.
    /// </summary>
    private readonly string _name;

    /// <summary>The rules that apply in the folder itself, in the order they were read: the last one that matches decides.</summary>
    private readonly Rule[] _rules;

    private GitIgnoreRules(GitIgnoreRules? parent, string folder, Rule[] rules)
    {
        _parent = parent;
        _folder = folder;
        _name = Fold(Path.GetFileName(folder));
        _rules = rules;
    }

    /// <summary>
    /// The rules of <paramref name="folder" />: those of every .gitignore from the root of the repository it lies in
    /// down to it, and at that root those of the repository's <c>.git/info/exclude</c>, which its .gitignore wins
    /// over. A folder that lies in no repository has the rules of its own .gitignore alone: git reads none above it.
    /// A file that is not there, or cannot be read, has none.
    /// </summary>
    /// <param name="folder">The folder the rules are for.</param>
    public static GitIgnoreRules For(string folder)
    {
        folder = Path.GetFullPath(folder);
        // The folders from the repository's root down to this one, the root first.
        string root = RepositoryRoot(folder);
        var folders = new List<string>();
        for (string? current = folder; current is not null; current = Path.GetDirectoryName(current)) {
            folders.Add(current);
            if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase)) {
                break;
            }
        }

        folders.Reverse();
        GitIgnoreRules rules = new(null, folders[0], Read(folders[0], repositoryRoot: true));
        foreach (string current in folders.Skip(1)) {
            rules = rules.Into(current);
        }

        return rules;
    }

    /// <summary>
    /// The rules of <paramref name="folder" />, a folder under the one of these: these, under those of the folder's
    /// own .gitignore. A folder without one goes on with the rules of the folder above.
    /// </summary>
    /// <param name="folder">The folder under the one of these rules.</param>
    public GitIgnoreRules Into(string folder)
    {
        if (!File.Exists(Path.Combine(folder, ".gitignore"))) {
            return this;
        }

        return new GitIgnoreRules(this, folder, Read(folder, repositoryRoot: false));
    }

    /// <summary>
    /// Whether the rules ignore the file or folder at <paramref name="path" />, which lies in the folder of these
    /// rules or under it: the deepest .gitignore with a matching rule decides, and in it the last matching rule. A
    /// folder that is ignored takes everything under it, so none of that is asked about.
    /// </summary>
    /// <param name="path">The full path of the file or folder.</param>
    /// <param name="isDirectory">Whether it is a folder.</param>
    public bool IsIgnored(string path, bool isDirectory)
    {
        string relative = Path.GetRelativePath(_folder, path).Replace(Path.DirectorySeparatorChar, '/');
        if (IgnoreCase) {
            relative = relative.ToLowerInvariant();
        }

        for (GitIgnoreRules? level = this; level is not null; level = level._parent) {
            if (level.Decides(relative, isDirectory) is { } ignored) {
                return ignored;
            }

            // The folder above reads the path from there: with this folder's name in front of it.
            relative = $"{level._name}/{relative}";
        }

        return false;
    }

    /// <summary>
    /// What the rules of the folder itself say of a path given relative to it: ignored or not, once a rule matches;
    /// null when none does.
    /// </summary>
    private bool? Decides(string relative, bool isDirectory)
    {
        string[] segments = relative.Split('/');
        for (int i = _rules.Length - 1; i >= 0; i--) {
            if (_rules[i].Matches(segments, isDirectory)) {
                return !_rules[i].Negated;
            }
        }

        return null;
    }

    /// <summary>
    /// The root of the repository <paramref name="folder" /> lies in: the nearest folder from it up that has a
    /// <c>.git</c>, be it the folder of a repository or the file of a submodule or a work tree. The folder itself
    /// when there is none.
    /// </summary>
    private static string RepositoryRoot(string folder)
    {
        for (string? current = folder; current is not null; current = Path.GetDirectoryName(current)) {
            string git = Path.Combine(current, ".git");
            if (Directory.Exists(git) || File.Exists(git)) {
                return current;
            }
        }

        return folder;
    }

    /// <summary>
    /// The rules that apply in <paramref name="folder" /> itself: at the root of a repository those of its
    /// <c>.git/info/exclude</c> first, which its .gitignore wins over, then those of its .gitignore.
    /// </summary>
    private static Rule[] Read(string folder, bool repositoryRoot)
    {
        var lines = new List<string>();
        if (repositoryRoot) {
            lines.AddRange(Lines(Path.Combine(folder, ".git", "info", "exclude")));
        }

        lines.AddRange(Lines(Path.Combine(folder, ".gitignore")));
        return [.. lines.Select(Rule.Parse).OfType<Rule>()];
    }

    /// <summary>The lines of a file as its encoding reads them; none for a file that is not there or cannot be read.</summary>
    private static string[] Lines(string path)
    {
        try {
            return File.ReadAllLines(path);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    /// <summary>A rule's text, or a path's, as the rules are matched: in lower case where they ignore case.</summary>
    private static string Fold(string text)
    {
        return IgnoreCase ? text.ToLowerInvariant() : text;
    }

    /// <summary>One line of a .gitignore, ready to match a path given relative to the folder of its file.</summary>
    private sealed class Rule {
        /// <summary>The part of a rule that is this alone matches any number of folders.</summary>
        private const string AnyFolders = "**";

        private Rule(bool negated, bool directoriesOnly, string[]? segments, string pattern)
        {
            Negated = negated;
            DirectoriesOnly = directoriesOnly;
            Segments = segments;
            Pattern = pattern;
        }

        /// <summary>Whether the rule takes its matches back out of the ignored: the line began with <c>!</c>.</summary>
        public bool Negated { get; }

        /// <summary>Whether the rule matches folders only: the line ended with <c>/</c>.</summary>
        public bool DirectoriesOnly { get; }

        /// <summary>
        /// The rule between its slashes when it has one in it: the path is matched from the folder of its file, and
        /// a part that is <see cref="AnyFolders" /> matches any number of folders. Null otherwise.
        /// </summary>
        public string[]? Segments { get; }

        /// <summary>The rule as one glob for the name of a file or folder, which it matches at any depth: a rule without a slash in it.</summary>
        public string Pattern { get; }

        /// <summary>
        /// The rule of one line of a .gitignore, or null for a line that makes none: a blank one, a comment, or one
        /// that is nothing once read.
        /// </summary>
        /// <param name="line">The line.</param>
        public static Rule? Parse(string line)
        {
            // Trailing spaces are not part of a rule unless a backslash keeps each of them.
            int end = line.Length;
            while (end > 0 && line[end - 1] == ' ' && (end < 2 || line[end - 2] != '\\')) {
                end--;
            }

            // A blank line says nothing, and one that starts with a hash is a comment.
            if (end == 0 || line[0] == '#') {
                return null;
            }

            bool negated = line[0] == '!';
            // A backslash before a hash or an exclamation mark makes it the first character of a name.
            int start = negated || (end > 1 && line[0] == '\\' && line[1] is '#' or '!') ? 1 : 0;
            ReadOnlySpan<char> text = line.AsSpan(start..end);
            if (text.IsEmpty) {
                return null;
            }

            // A slash at the end makes the rule one for folders only.
            bool directoriesOnly = text.EndsWith('/');
            if (directoriesOnly) {
                text = text[..^1];
            }

            string pattern = Fold(text.ToString());
            // A rule with a slash in it belongs to the folder of its file; one without matches at any depth.
            if (!pattern.Contains('/')) {
                return pattern.Length == 0 ? null : new Rule(negated, directoriesOnly, null, pattern);
            }

            string[] segments = [.. pattern.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(part =>
                part.Length > 1 && part.All(character => character == '*') ? AnyFolders : part)];
            return segments.Length == 0 ? null : new Rule(negated, directoriesOnly, segments, "");
        }

        /// <summary>
        /// Whether the rule matches a path given as its folders and its name, from the folder of the rule's file on.
        /// </summary>
        /// <param name="segments">The folders of the path and then its name, the outermost first.</param>
        /// <param name="isDirectory">Whether the path is a folder's.</param>
        public bool Matches(string[] segments, bool isDirectory)
        {
            if (DirectoriesOnly && !isDirectory) {
                return false;
            }

            return Segments is { } parts ? MatchesFrom(parts, 0, segments, 0) : GlobMatch(Pattern, segments[^1]);
        }

        /// <summary>
        /// Whether the rest of a path matches the rest of a rule that belongs to the folder of its file, from
        /// <paramref name="part" /> and <paramref name="segment" /> on: a part that is <see cref="AnyFolders" />
        /// matches any number of folders, though at the end of the rule it leaves at least the name.
        /// </summary>
        private static bool MatchesFrom(string[] parts, int part, string[] segments, int segment)
        {
            while (part < parts.Length && parts[part] != AnyFolders) {
                if (segment == segments.Length || !GlobMatch(parts[part], segments[segment])) {
                    return false;
                }

                part++;
                segment++;
            }

            if (part == parts.Length) {
                return segment == segments.Length;
            }

            // A ** that ends the rule takes all that is left of the path, and at least its name: a/** is what lies
            // in a, not a itself.
            int least = part == parts.Length - 1 ? segment + 1 : segment;
            for (int skipped = least; skipped <= segments.Length; skipped++) {
                if (MatchesFrom(parts, part + 1, segments, skipped)) {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether <paramref name="name" /> matches <paramref name="pattern" />, a rule's text for one file or
        /// folder (<see cref="AnyFolders" /> out of the picture): <c>*</c> is any run of characters, <c>?</c> one,
        /// <c>[...]</c> one of a group, and a backslash takes the special meaning from the character after it.
        /// </summary>
        private static bool GlobMatch(string pattern, string name)
        {
            int p = 0, n = 0, star = -1, starName = 0;
            while (n < name.Length) {
                bool matched;
                if (p == pattern.Length) {
                    matched = false;
                } else {
                    switch (pattern[p]) {
                        case '*':
                            // Going on from here is tried first; a failure comes back to the star, which then takes one more character.
                            star = p++;
                            starName = n;
                            continue;
                        case '?':
                            matched = true;
                            p++;
                            break;
                        case '[':
                            matched = InGroup(pattern, ref p, name[n]);
                            p++;
                            break;
                        case '\\':
                            if (p + 1 < pattern.Length) {
                                p++;
                            }

                            matched = pattern[p] == name[n];
                            p++;
                            break;
                        default:
                            matched = pattern[p] == name[n];
                            p++;
                            break;
                    }
                }

                if (matched) {
                    n++;
                } else if (star >= 0) {
                    p = star + 1;
                    n = ++starName;
                } else {
                    return false;
                }
            }

            while (p < pattern.Length && pattern[p] == '*') {
                p++;
            }

            return p == pattern.Length;
        }

        /// <summary>
        /// Whether <paramref name="character" /> is one of the group that starts at the <c>[</c> of
        /// <paramref name="pattern" />[<paramref name="at" />]; <paramref name="at" /> is then the group's
        /// <c>]</c>. A group that never closes is not one: its bracket is an ordinary character.
        /// </summary>
        private static bool InGroup(string pattern, ref int at, char character)
        {
            int i = at + 1;
            bool negated = i < pattern.Length && pattern[i] is '!' or '^';
            if (negated) {
                i++;
            }

            // A closing bracket right at the start is one of the characters of the group.
            int first = i;
            bool found = false;
            while (i < pattern.Length && (i == first || pattern[i] != ']')) {
                char low = pattern[i++];
                if (low == '\\' && i < pattern.Length) {
                    low = pattern[i++];
                }

                char high = low;
                // a-b stands for every character from a to b.
                if (i + 1 < pattern.Length && pattern[i] == '-' && pattern[i + 1] != ']') {
                    i++;
                    high = pattern[i++];
                    if (high == '\\' && i < pattern.Length) {
                        high = pattern[i++];
                    }
                }

                if (low <= character && character <= high) {
                    found = true;
                }
            }

            if (i >= pattern.Length) {
                return pattern[at] == character;
            }

            at = i;
            return found != negated;
        }
    }
}
