using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed record CurriculumTopic(string Id, string Title, string Section, int Page);
internal sealed record CurriculumLesson(
    string Id, string Title, string Description, IReadOnlyList<string> TopicIds,
    IReadOnlyList<OpeningLine> Opening, IReadOnlyList<DraftEntry> Entries,
    LessonGuide Guide, IReadOnlyList<LessonQuestion> Questions, IReadOnlyList<string>? ExtraAccounts = null,
    IReadOnlyList<string>? AdjustmentEntryIds = null, BreakEvenChart? BreakEven = null,
    IReadOnlyList<LessonSourceTable>? SourceTables = null, AllowanceProfile? Allowance = null);
internal sealed record BreakEvenChart(string Price, string VariableCost, string FixedCost, int MaxQuantity);
internal sealed record CurriculumPack(
    int Grade, string Category, LessonSource Source, IReadOnlyList<CurriculumTopic> Topics,
    IReadOnlyList<LessonAccount> Accounts, IReadOnlyList<CurriculumLesson> Lessons);
internal sealed record TopicCoverage(
    string Id, int Grade, string Category, string Title, string Section, int Page,
    LessonSource Source, IReadOnlyList<string> LessonIds);

internal sealed record Curriculum(IReadOnlyList<Lesson> Lessons, IReadOnlyList<TopicCoverage> Topics)
{
    /// <summary>The lessons and topics in Japanese, or in English with a translation.</summary>
    public static Curriculum Load(string root, JsonSerializerOptions json, LessonTranslation? english = null)
    {
        T Read<T>(string file)
        {
            var path = Path.Combine(root, file);
            var data = english is null
                ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), json)
                : english.TranslateTree(file, JsonNode.Parse(File.ReadAllText(path))).Deserialize<T>(json);
            return data ?? throw new InvalidDataException($"Unable to read {file}.");
        }
        LessonSource SourcePage(LessonSource source, CurriculumTopic topic) => new(english is null
            ? $"{source.Label} p.{topic.Page}（{topic.Section}）"
            : $"{source.Label} p.{topic.Page} ({topic.Section})", $"{source.Url}#page={topic.Page}");

        var lessons = Read<Lesson[]>("lessons.json").ToList();
        var topics = new List<TopicCoverage>();
        var directory = Path.Combine(root, "curriculum");
        if (!Directory.Exists(directory))
            return new(lessons, topics);

        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            var file = $"curriculum/{Path.GetFileName(path)}";
            var pack = Read<CurriculumPack>(file);
            var packTopics = pack.Topics.ToDictionary(topic => topic.Id, StringComparer.Ordinal);
            var references = packTopics.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
            var accountIds = pack.Accounts.Select(account => account.Id).ToHashSet(StringComparer.Ordinal);
            if (accountIds.Count != pack.Accounts.Count)
                throw new InvalidDataException($"Duplicate account IDs in {file}.");

            foreach (var lesson in pack.Lessons)
            {
                if (lesson.TopicIds.Count == 0 || lesson.Questions.Count == 0 ||
                    lesson.TopicIds.Distinct(StringComparer.Ordinal).Count() != lesson.TopicIds.Count)
                    throw new InvalidDataException($"Lesson {lesson.Id} must have unique topics and at least one question.");
                if (lesson.AdjustmentEntryIds?.Any(id => !lesson.Entries.Any(entry => entry.Id == id)) == true)
                    throw new InvalidDataException($"Lesson {lesson.Id} has an unknown adjusting entry.");
                if (lesson.SourceTables?.Any(table => table.Headers.Count == 0 ||
                    table.Rows.Any(row => row.Count != table.Headers.Count)) == true)
                    throw new InvalidDataException($"Lesson {lesson.Id} has an invalid source table.");
                foreach (var id in lesson.TopicIds)
                {
                    if (!references.TryGetValue(id, out var owners))
                        throw new InvalidDataException($"Lesson {lesson.Id} references unknown topic {id}.");
                    owners.Add(lesson.Id);
                }

                var used = lesson.Opening.Select(line => line.Account)
                    .Concat(lesson.Entries.SelectMany(entry => entry.Lines.Select(line => line!.Account)))
                    .Concat(lesson.ExtraAccounts ?? [])
                    .ToHashSet(StringComparer.Ordinal);
                if (!used.IsSubsetOf(accountIds))
                    throw new InvalidDataException($"Lesson {lesson.Id} references unknown accounts.");
                if (lesson.Allowance is { } allowance)
                    AllowanceAdjustment.Validate(lesson.Id, allowance, pack.Accounts, used);
                var firstTopic = packTopics[lesson.TopicIds[0]];
                var entries = lesson.AdjustmentEntryIds is { } adjustments
                    ? lesson.Entries.Select(entry => adjustments.Contains(entry.Id) ? entry with { IsAdjustment = true } : entry).ToArray()
                    : lesson.Entries;
                lessons.Add(new(
                    lesson.Id, pack.Grade, pack.Category, lesson.Title, lesson.Description,
                    pack.Accounts.Where(account => used.Contains(account.Id)).ToArray(),
                    lesson.Opening, entries, lesson.Guide, SourcePage(pack.Source, firstTopic),
                    lesson.TopicIds, lesson.Questions, lesson.AdjustmentEntryIds, lesson.BreakEven, lesson.SourceTables, lesson.Allowance));
            }

            foreach (var topic in pack.Topics)
            {
                if (topic.Page <= 0 || references[topic.Id].Count == 0)
                    throw new InvalidDataException($"Topic {topic.Id} must have a source page and a lesson.");
                topics.Add(new(
                    topic.Id, pack.Grade, pack.Category, topic.Title, topic.Section, topic.Page,
                    SourcePage(pack.Source, topic), references[topic.Id]));
            }
        }
        if (topics.Select(topic => topic.Id).Distinct(StringComparer.Ordinal).Count() != topics.Count)
            throw new InvalidDataException("Duplicate curriculum topic IDs.");
        return new(lessons, topics);
    }
}
