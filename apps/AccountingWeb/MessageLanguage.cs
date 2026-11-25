/// <summary>
/// A message for the learner in each language the host writes: Japanese and English. It is written in a request's
/// language only when the response is sent (<see cref="ApiError"/>), so the code that rejects a request does not
/// need to know the language.
/// </summary>
internal readonly record struct Text(string Ja, string En)
{
    public string In(MessageLanguage language) => language == MessageLanguage.English ? En : Ja;
}

/// <summary>A language the host writes its messages in, with its name in that language.</summary>
internal sealed record MessageLanguage(string Name, string DisplayName)
{
    public static MessageLanguage Japanese { get; } = new("ja", "日本語");
    public static MessageLanguage English { get; } = new("en", "English");
}

/// <summary>
/// The message languages a learner can choose, from <c>Accounting:MessageLanguages</c> (<c>ja</c> and <c>en</c>);
/// the first is the default. As with number cultures, a page gets its language from the <c>message-language</c>
/// cookie when it loads and sends it back in the <c>Message-Language</c> header, so the host's messages are in the
/// page's language. Labels, headings and lessons stay in Japanese.
/// </summary>
internal sealed class MessageLanguages
{
    public const string Cookie = "message-language";
    public const string Header = "Message-Language";
    private static readonly MessageLanguage[] Offered = [MessageLanguage.Japanese, MessageLanguage.English];
    private readonly MessageLanguage[] all;

    public MessageLanguages(IConfiguration configuration)
    {
        static InvalidOperationException Invalid() =>
            new("Accounting:MessageLanguages must list distinct languages from ja and en.");
        var names = ConfigurationList.Read(configuration, "Accounting:MessageLanguages");
        all = names.Length == 0 ? Offered : names.Select(name => Find(Offered, name) ?? throw Invalid()).ToArray();
        if (all.Distinct().Count() != all.Length)
            throw Invalid();
    }

    /// <summary>
    /// The language in the request's header, else the cookie's, else the default. An unknown name is ignored: unlike
    /// a number culture, a message in another language changes nothing that is calculated.
    /// </summary>
    public MessageLanguage For(HttpRequest request) =>
        Find(all, request.Headers[Header]) ?? Find(all, request.Cookies[Cookie]) ?? all[0];

    /// <summary>The language of a request and the languages offered, for the browser.</summary>
    public object Describe(HttpRequest request) => new { For(request).Name, Supported = all };

    private static MessageLanguage? Find(IEnumerable<MessageLanguage> languages, string? name) =>
        languages.FirstOrDefault(language => language.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// An error response <c>{code, message, entryId?, eventId?, coreCode?}</c>. The code is for programs; the message is
/// for the learner, in the request's message language.
/// </summary>
internal sealed record ApiError(
    int Status, string Code, Text Message, string? EntryId = null, string? EventId = null, string? CoreCode = null) : IResult
{
    public Task ExecuteAsync(HttpContext context)
    {
        var language = context.RequestServices.GetRequiredService<MessageLanguages>().For(context.Request);
        return Results.Json(new { Code, Message = Message.In(language), EntryId, EventId, CoreCode }, statusCode: Status)
            .ExecuteAsync(context);
    }
}
