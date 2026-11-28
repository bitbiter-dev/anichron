using Anichron.API.Infrastructure;
using Anichron.Core.Data.Repository;
using Microsoft.AspNetCore.Http.HttpResults;
using NodaTime.Text;
using System.Buffers.Text;
using System.Text;

namespace Anichron.API.Endpoints;

internal static class KeysetCursors
{
    private const char separator = ' ';

    internal static ValidationProblem InvalidAfter()
        => ApiProblems.InvalidField(ErrorCodes.InvalidCursor, "after", "after must be the next cursor of an earlier page.");

    internal static string FormatInstant(Instant at) => InstantPattern.ExtendedIso.Format(at);

    internal static string Format(KeysetCursor last)
        => Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{FormatInstant(last.At)}{separator}{last.Id:N}"));

    internal static KeysetCursor? Parse(string text)
    {
        if (!Base64Url.IsValid(text))
            return null;

        var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split(separator);
        return parts is [var at, var id]
            && InstantPattern.ExtendedIso.Parse(at) is { Success: true } parsed
            && Guid.TryParseExact(id, "N", out var assetId)
                ? new KeysetCursor(parsed.Value, assetId)
                : null;
    }
}
