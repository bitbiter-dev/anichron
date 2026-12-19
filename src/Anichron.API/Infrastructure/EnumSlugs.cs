using System.Text.Json;

namespace Anichron.API.Infrastructure;

/// <summary>An enum's values by their kebab-case slugs, as a route segment names them.</summary>
internal static class EnumSlugs
{
    public static IReadOnlyDictionary<string, TEnum> Of<TEnum>()
        where TEnum : struct, Enum
        => Enum.GetValues<TEnum>().ToDictionary(value => JsonNamingPolicy.KebabCaseLower.ConvertName(value.ToString()));

    public static TEnum? Parse<TEnum>(string slug)
        where TEnum : struct, Enum
        => Of<TEnum>().TryGetValue(slug, out var value) ? value : null;
}
