using System.Text;
using System.Text.RegularExpressions;

namespace ChipDocs.Contracts.Notes;

public sealed record ParsedNoteTemplate(string Name, string? Description, IReadOnlyList<NoteTemplateSectionItem> Sections);

/// <summary>
/// Templates are written as Markdown:
/// <code>
/// # Microcontroller
/// Optional description.
///
/// ## Power &amp; supply {#power}
/// Guidance: what belongs in this section.
/// </code>
/// The <c># heading</c> names the template, each <c>## heading</c> is a section, and the text under it is
/// the guidance. <c>{#key}</c> is the section's stable key; it's generated from the heading when missing
/// and always written out afterwards, so renaming a heading later doesn't detach existing notes.
/// </summary>
public static partial class NoteTemplateMarkdown
{
    public const int MaxNameLength = 200;
    public const int MaxHeadingLength = 200;
    public const int MaxKeyLength = 50;

    public static ParsedNoteTemplate? Parse(string markdown, out IReadOnlyList<string> errors)
    {
        var problems = new List<string>();
        string? name = null;
        var description = new StringBuilder();
        var sections = new List<(string Heading, string? Key, StringBuilder Guidance, int Line)>();

        var lines = (markdown ?? "").Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                if (name is not null)
                {
                    problems.Add($"Line {i + 1}: only one '# name' line is allowed. Use '## ' for sections.");
                    continue;
                }

                name = line[2..].Trim();
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                var heading = line[3..].Trim();
                string? key = null;
                var keyMatch = HeadingKey().Match(heading);
                if (keyMatch.Success)
                {
                    heading = keyMatch.Groups["heading"].Value.Trim();
                    key = keyMatch.Groups["key"].Value.Trim();
                }

                sections.Add((heading, key, new StringBuilder(), i + 1));
            }
            else if (name is null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    problems.Add($"Line {i + 1}: start the template with a '# name' line.");
                    name = "";
                }
            }
            else if (sections.Count == 0)
            {
                description.Append(line).Append('\n');
            }
            else
            {
                sections[^1].Guidance.Append(line).Append('\n');
            }
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            if (problems.Count == 0)
                problems.Add("Give the template a name with a '# name' line.");
        }
        else if (name.Length > MaxNameLength)
        {
            problems.Add($"The template name is longer than {MaxNameLength} characters.");
        }

        if (sections.Count == 0)
            problems.Add("Add at least one section with a '## heading' line.");

        var usedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in sections.Where(s => s.Key is not null))
        {
            if (!KeyPattern().IsMatch(s.Key!))
                problems.Add($"Line {s.Line}: '{{#{s.Key}}}' isn't a valid key. Use lower-case letters, digits and dashes.");
            else if (!usedKeys.Add(s.Key!))
                problems.Add($"Line {s.Line}: the key '{s.Key}' is used twice.");
        }

        var result = new List<NoteTemplateSectionItem>();
        foreach (var s in sections)
        {
            if (s.Heading.Length == 0)
                problems.Add($"Line {s.Line}: the section heading is empty.");
            else if (s.Heading.Length > MaxHeadingLength)
                problems.Add($"Line {s.Line}: the heading is longer than {MaxHeadingLength} characters.");

            var key = s.Key ?? UniqueKey(Slugify(s.Heading), usedKeys);
            result.Add(new NoteTemplateSectionItem(key, s.Heading, NullIfBlank(s.Guidance.ToString())));
        }

        errors = problems;
        return problems.Count == 0 ? new ParsedNoteTemplate(name!, NullIfBlank(description.ToString()), result) : null;
    }

    /// <summary>Writes a template out in the canonical form, with every section key explicit.</summary>
    public static string Format(string name, string? description, IEnumerable<NoteTemplateSectionItem> sections)
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append(name).Append('\n');
        if (!string.IsNullOrWhiteSpace(description))
        {
            sb.Append(description.Trim()).Append('\n');
        }

        foreach (var s in sections)
        {
            sb.Append('\n').Append("## ").Append(s.Heading).Append(" {#").Append(s.Key).Append("}\n");
            if (!string.IsNullOrWhiteSpace(s.Guidance))
            {
                sb.Append(s.Guidance.Trim()).Append('\n');
            }
        }

        return sb.ToString();
    }

    public static bool IsValidKey(string key) => KeyPattern().IsMatch(key);

    private static string UniqueKey(string baseKey, HashSet<string> used)
    {
        var key = baseKey;
        for (var n = 2; !used.Add(key); n++)
        {
            var suffix = $"-{n}";
            key = (baseKey.Length + suffix.Length > MaxKeyLength ? baseKey[..(MaxKeyLength - suffix.Length)] : baseKey) + suffix;
        }

        return key;
    }

    private static string Slugify(string heading)
    {
        var slug = NonSlug().Replace(heading.ToLowerInvariant(), "-").Trim('-');
        if (slug.Length > MaxKeyLength)
            slug = slug[..MaxKeyLength].TrimEnd('-');
        return slug.Length == 0 ? "section" : slug;
    }

    private static string? NullIfBlank(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [GeneratedRegex(@"^(?<heading>.*?)\s*\{#(?<key>[^}]*)\}\s*$")]
    private static partial Regex HeadingKey();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,49}$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlug();
}
