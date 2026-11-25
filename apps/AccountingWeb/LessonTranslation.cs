using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// <summary>
/// English for the lessons and pages, kept in <c>translations/en</c>: <c>glossary.json</c> for the terms the course
/// shares (account names, units, sections, options), one dictionary per lesson file (<c>lessons.json</c>,
/// <c>curriculum/*.json</c>) for the rest, and <c>ui.json</c> for the pages' own texts, each from a Japanese text to
/// its English. The lesson files stay in Japanese. The English curriculum is the same data with every Japanese string
/// replaced, so ids, amounts and formulas are the same in both languages.
/// </summary>
internal sealed partial class LessonTranslation
{
    private const string Glossary = "glossary.json";
    private const string Pages = "ui.json";
    private static readonly JsonSerializerOptions Strict = new() { AllowDuplicateProperties = false };
    private readonly Dictionary<string, Dictionary<string, string>> dictionaries = new(StringComparer.Ordinal);
    private readonly HashSet<(string File, string Text)> used = [];
    private readonly SortedSet<string> missing = new(StringComparer.Ordinal);

    public LessonTranslation(string root)
    {
        var directory = Path.Combine(root, "translations", "en");
        foreach (var path in Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories))
            dictionaries[Path.GetRelativePath(directory, path).Replace('\\', '/')] = Read(path);
        if (!dictionaries.Remove(Pages, out var pages) || !dictionaries.TryGetValue(Glossary, out var glossary))
            throw new InvalidDataException($"{directory} needs {Glossary} and {Pages}.");
        PageTexts = pages;
        var repeated = dictionaries.Where(pair => pair.Key != Glossary)
            .SelectMany(pair => pair.Value.Keys.Where(glossary.ContainsKey).Select(text => $"{pair.Key}: {text}")).ToArray();
        if (repeated.Length > 0)
            throw new InvalidDataException($"Texts in the glossary are translated again: {string.Join("; ", repeated.Take(5))}");
    }

    /// <summary>The pages' own texts, for the browser; the tests check them against the pages.</summary>
    public IReadOnlyDictionary<string, string> PageTexts { get; }

    /// <summary>The English of a Japanese text in a lesson file, from its dictionary or else the glossary.</summary>
    public string Translate(string file, string text)
    {
        foreach (var source in new[] { file, Glossary })
        {
            if (dictionaries.TryGetValue(source, out var dictionary) && dictionary.TryGetValue(text, out var english))
            {
                used.Add((source, text));
                return english;
            }
        }
        missing.Add($"{file}: {text}");
        return text;
    }

    /// <summary>The English of a term the host adds to lessons, such as the retained earnings account.</summary>
    public string Term(string text) => Translate(Glossary, text);

    /// <summary>A lesson file's data with every Japanese string translated; property names stay.</summary>
    public JsonNode? TranslateTree(string file, JsonNode? node) => node switch
    {
        JsonObject item => new JsonObject(item.Select(pair => KeyValuePair.Create(pair.Key, TranslateTree(file, pair.Value)))),
        JsonArray items => new JsonArray(items.Select(value => TranslateTree(file, value)).ToArray()),
        JsonValue value when value.GetValueKind() == JsonValueKind.String && value.GetValue<string>() is var text &&
            Japanese().IsMatch(text) => JsonValue.Create(Translate(file, text)),
        _ => node?.DeepClone(),
    };

    /// <summary>
    /// After the English curriculum is loaded: every Japanese text has English, and every English text is used, so the
    /// dictionaries stay in step with the lessons.
    /// </summary>
    public void Verify()
    {
        var unused = dictionaries.SelectMany(pair => pair.Value.Keys.Where(text => !used.Contains((pair.Key, text)))
            .Select(text => $"{pair.Key}: {text}")).Order(StringComparer.Ordinal).ToArray();
        var problems = new[]
        {
            missing.Count > 0 ? $"{missing.Count} texts have no English ({string.Join("; ", missing.Take(5))})" : null,
            unused.Length > 0 ? $"{unused.Length} English texts are not used ({string.Join("; ", unused.Take(5))})" : null
        }.OfType<string>().ToArray();
        if (problems.Length > 0)
            throw new InvalidDataException($"translations/en is out of step with the lessons: {string.Join(", and ", problems)}.");
    }

    // A JSON object from Japanese to English whose keys are distinct and whose values are nonempty and have no
    // Japanese characters.
    private static Dictionary<string, string> Read(string path)
    {
        var dictionary = JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(path), Strict)
            ?? throw new InvalidDataException($"Unable to read {path}.");
        if (dictionary.FirstOrDefault(pair => string.IsNullOrWhiteSpace(pair.Value) || Japanese().IsMatch(pair.Value))
            is { Key: { } bad })
            throw new InvalidDataException($"{path} has an empty English text, or one with Japanese characters, for: {bad}");
        return dictionary.ToDictionary(pair => pair.Key, pair => pair.Value!, StringComparer.Ordinal);
    }

    // CJK radicals, punctuation, kana and symbols, ideographs, compatibility ideographs and the full-width forms.
    [GeneratedRegex(@"[\u2e80-\u9fff\uf900-\ufaff\uff00-\uffef]", RegexOptions.CultureInvariant)]
    private static partial Regex Japanese();
}
