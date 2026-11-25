internal static class ConfigurationList
{
    /// <summary>A configuration list (<c>Key:0</c>, <c>Key:1</c>, ...) or one comma-separated value.</summary>
    public static string?[] Read(IConfiguration configuration, string key)
    {
        var section = configuration.GetSection(key);
        var children = section.GetChildren().ToArray();
        return children.Length > 0 ? children.Select(child => child.Value).ToArray()
            : section.Value?.Split(',', StringSplitOptions.TrimEntries) ?? [];
    }
}
