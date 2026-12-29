using Anichron.Tools.Processes;
using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace Anichron.Tools;

/// <summary>
/// Runs <c>gh</c> in <paramref name="workingDirectory"/>'s repository and reads its answers; each tool's adapter owns
/// its calls, their JSON and the mapping to its types. A call that fails, or answers what cannot be read, throws
/// <see cref="GitHubException"/>.
/// </summary>
/// <param name="runner">Starts <c>gh</c>.</param>
/// <param name="workingDirectory">A directory in the checkout.</param>
/// <param name="limit">How long a call may take before it is ended and counts as unreachable; <c>null</c> for as long as it takes.</param>
internal sealed partial class GhCli(IProcessRunner runner, string workingDirectory, CallLimit? limit = null)
{
    /// <summary>Reads the camelCase JSON of <c>gh</c>'s own commands.</summary>
    public static JsonSerializerOptions CamelCase => Strict(JsonNamingPolicy.CamelCase);

    /// <summary>Reads the snake_case JSON of the REST API.</summary>
    public static JsonSerializerOptions SnakeCase => Strict(JsonNamingPolicy.SnakeCaseLower);

    /// <summary><paramref name="number"/> as an argument.</summary>
    /// <param name="number">A PR, issue, run or other id.</param>
    public static string Argument(long number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>An app's login as <c>gh</c>'s own commands print it, which no user's can equal.</summary>
    /// <param name="login">Its login in the GraphQL API.</param>
    public static string AppLogin(string login) => $"app/{login}";

    /// <summary>What the call printed.</summary>
    /// <param name="arguments">The call.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed.</exception>
    public async Task<string> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await LimitedAsync(arguments, ct);
        if (result.ExitCode == 0)
            return result.StandardOutput;
        var error = result.StandardError.TrimEnd();
        throw new GitHubException(Command(arguments), error, IsUnreachable(error));
    }

    /// <summary>Whether the call succeeded. Never throws.</summary>
    /// <param name="arguments">The call.</param>
    /// <param name="ct">A signal.</param>
    public async Task<bool> SucceedsAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => (await runner.RunAsync("gh", arguments, workingDirectory, ct)).ExitCode == 0;

    /// <summary>What the call printed, with <c>--body-file</c> and a file holding <paramref name="body"/>, removed afterwards.</summary>
    /// <param name="arguments">The call, before the body file.</param>
    /// <param name="body">The text.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed.</exception>
    public Task<string> RunWithBodyAsync(IReadOnlyList<string> arguments, string body, CancellationToken ct)
        => RunWithFileAsync(arguments, "--body-file", body, ct);

    /// <summary>What the call printed, with <paramref name="flag"/> and a file holding <paramref name="body"/>, removed afterwards.</summary>
    /// <param name="arguments">The call, before the file.</param>
    /// <param name="flag">The option that takes the file.</param>
    /// <param name="body">The text.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed.</exception>
    public async Task<string> RunWithFileAsync(IReadOnlyList<string> arguments, string flag, string body, CancellationToken ct)
    {
        using var scratch = new ScratchDirectory();
        var file = Path.Combine(scratch.Path, "body.md");
        await File.WriteAllTextAsync(file, body, ct);
        return await RunAsync([.. arguments, flag, file], ct);
    }

    /// <summary>The call's answer, one JSON value read as <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">What is read.</typeparam>
    /// <param name="arguments">The call.</param>
    /// <param name="options">How it is read.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed, or its answer cannot be read.</exception>
    public async Task<T> JsonAsync<T>(IReadOnlyList<string> arguments, JsonSerializerOptions options, CancellationToken ct)
    {
        var answer = await RunAsync(arguments, ct);
        try
        {
            return JsonSerializer.Deserialize<T>(answer, options) ?? throw new JsonException("null");
        }
        catch (JsonException e)
        {
            throw Unreadable(arguments, e);
        }
    }

    /// <summary>
    /// Each JSON value <c>gh --paginate</c> printed, one a page, with nothing or anything blank between them.
    /// </summary>
    /// <typeparam name="T">A page.</typeparam>
    /// <param name="arguments">The call.</param>
    /// <param name="options">How a page is read.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed, or a page cannot be read.</exception>
    public async Task<List<T>> PagesAsync<T>(IReadOnlyList<string> arguments, JsonSerializerOptions options, CancellationToken ct)
    {
        var answer = await RunAsync(arguments, ct);
        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(answer), new JsonReaderOptions { AllowMultipleValues = true });
            var pages = new List<T>();
            while (reader.Read())
                pages.Add(JsonSerializer.Deserialize<T>(ref reader, options) ?? throw new JsonException("null"));
            return pages;
        }
        catch (JsonException e)
        {
            throw Unreadable(arguments, e);
        }
    }

    internal static bool IsUnreachable(string error) => Unreachable().IsMatch(error);

    /// <summary>Options that refuse an answer lacking a field its record has no default for, or holding a <c>null</c> it does not allow.</summary>
    /// <param name="naming">How the answer names its fields.</param>
    private static JsonSerializerOptions Strict(JsonNamingPolicy naming) => new()
    {
        PropertyNamingPolicy = naming,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RefuseNullItems } },
    };

    private async Task<ProcessResult> LimitedAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        if (limit is null)
            return await runner.RunAsync("gh", arguments, workingDirectory, ct);

        using var ended = new CancellationTokenSource(limit.Time, limit.Clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, ended.Token);
        try
        {
            return await runner.RunAsync("gh", arguments, workingDirectory, either.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new GitHubException(Command(arguments), $"no answer within {limit.Time.TotalSeconds:0}s", unreachable: true);
        }
    }

    private static void RefuseNullItems(JsonTypeInfo type)
    {
        if (type.Kind == JsonTypeInfoKind.Enumerable)
        {
            type.OnDeserialized = list =>
            {
                if (((IEnumerable)list).Cast<object?>().Contains(null))
                    throw new JsonException("null in a list");
            };
        }
    }

    private static string Command(IReadOnlyList<string> arguments) => $"{arguments[0]} {arguments[1]}";

    private static GitHubException Unreadable(IReadOnlyList<string> arguments, JsonException e)
        => new(Command(arguments), $"an answer it cannot read: {e.Message}", unreachable: false);

    [GeneratedRegex(
        @"error connecting to|dial tcp|no such host|i/o timeout|TLS handshake timeout|connection (refused|reset)|network is unreachable|context deadline exceeded|unexpected EOF|HTTP 5[0-9]{2}|GraphQL: Something went wrong while executing your query",
        RegexOptions.IgnoreCase)]
    private static partial Regex Unreachable();
}

/// <summary>How long one <c>gh</c> call may take.</summary>
/// <param name="Time">The time.</param>
/// <param name="Clock">Measures it.</param>
internal sealed record CallLimit(TimeSpan Time, TimeProvider Clock);

/// <summary>A failed <c>gh</c> call; it stops the tool unless the tool handles it.</summary>
/// <param name="command">Its first two arguments, as messages name it.</param>
/// <param name="error">What <c>gh</c> printed, or why its answer could not be read.</param>
/// <param name="unreachable">Whether GitHub could not be reached or answered with a 5xx.</param>
public sealed class GitHubException(string command, string error, bool unreachable) : ToolStopException($"gh {command} failed: {error}")
{
    public string Command { get; } = command;

    public string Error { get; } = error;

    public bool Unreachable { get; } = unreachable;
}
