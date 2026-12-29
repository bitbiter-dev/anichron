using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Terminal;

/// <summary>A key a prompt takes, and what its label says it does.</summary>
/// <param name="Key">The key.</param>
/// <param name="Label">What it does.</param>
internal sealed record Choice(char Key, string Label)
{
    private const char enter = '\n';

    /// <summary>Stops the wizard; <see cref="Prompts"/> does so itself.</summary>
    public static Choice Stop => new('q', "stop");

    /// <summary>What a timer counts down, in seconds; 0 on a choice that is none.</summary>
    public int Seconds { get; private init; }

    public bool IsEnter => Key == enter;

    public static Choice Enter(string label) => new(enter, label);

    /// <summary>Counts down at the prompt, which <see cref="Prompts"/> does itself.</summary>
    /// <param name="seconds">From how many.</param>
    public static Choice Timer(int seconds) => new('t', "timer") { Seconds = seconds };

    /// <summary>Whether Esc chooses it too.</summary>
    public bool TakesEscape { get; init; }

    public bool Takes(Keystroke key) => (IsEnter ? key.IsEnter : key.Key == Key) || (TakesEscape && key.IsEscape);

    public string Drawn(Ink ink) => $"{ink.Strong(IsEnter ? "Enter" : Key.ToString())} {Label}";
}

/// <summary>What the wizard says and asks. A prompt that reads past the input's end quits.</summary>
/// <param name="keys">The maintainer's keys and lines.</param>
/// <param name="output">What the maintainer reads.</param>
/// <param name="tick">How long a timer's second takes.</param>
/// <param name="display">How it shows views and keys; <see cref="Display.Log"/> when <c>null</c>.</param>
internal sealed partial class Prompts(IKeys keys, TextWriter output, TimeSpan tick, Display? display = null)
{
    private readonly Display display = display ?? Display.Log;

    public Task SayAsync(string text) => output.WriteAsync(text.AsMemory(), CancellationToken.None);

    public Task ShowAsync(IEnumerable<Row> view) => SayAsync(display.Draw(view));

    public Task<string> AskAsync(string prompt, CancellationToken ct) => AskAsync(prompt, "", ct);

    /// <summary>Asks for a line that starts with <paramref name="preset"/>, to confirm or edit.</summary>
    /// <param name="prompt">The question.</param>
    /// <param name="preset">The text it starts with.</param>
    /// <param name="ct">A signal.</param>
    public async Task<string> AskAsync(string prompt, string preset, CancellationToken ct) => (await LineAsync(prompt, preset, false, ct)).Text;

    /// <summary>Asks for a line, and returns the lines a paste made of it.</summary>
    /// <param name="prompt">The question.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyList<string>> AskLinesAsync(string prompt, CancellationToken ct) => (await TypedAsync(prompt, "", false, ct)).Text.Split('\n');

    /// <summary>Asks for a line that starts with <paramref name="text"/> and that Esc leaves.</summary>
    /// <param name="prompt">The question.</param>
    /// <param name="text">The text to edit.</param>
    /// <param name="ct">A signal.</param>
    public Task<Line> EditAsync(string prompt, string text, CancellationToken ct) => LineAsync(prompt, text, true, ct);

    /// <summary>Asks for a line; <c>null</c> when it was left empty or with Esc.</summary>
    /// <param name="prompt">The question.</param>
    /// <param name="ct">A signal.</param>
    public async Task<string?> LineAsync(string prompt, CancellationToken ct)
        => await EditAsync(prompt, "", ct) is { WentBack: false, Text: { Length: > 0 } text } ? text : null;

    /// <summary>The number a line is; <c>null</c> when it is none.</summary>
    /// <param name="line">The line.</param>
    public static int? NumberOf(string line) => int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Asks for one of the options, by its number.</summary>
    /// <typeparam name="T">An option.</typeparam>
    /// <param name="prompt">The question.</param>
    /// <param name="options">The options.</param>
    /// <param name="label">What an option is called.</param>
    /// <param name="ct">A signal.</param>
    public async Task<T> PickAsync<T>(string prompt, IReadOnlyList<T> options, Func<T, string> label, CancellationToken ct)
        => (await NumberedAsync(prompt, options, label, line => [line], ct))[0];

    /// <summary>Asks for one of the options, by its number; Enter alone takes <paramref name="preselected"/>, when there is one.</summary>
    /// <typeparam name="T">An option.</typeparam>
    /// <param name="prompt">The question.</param>
    /// <param name="options">The options.</param>
    /// <param name="preselected">The index of the option Enter takes, or -1.</param>
    /// <param name="label">What an option is called.</param>
    /// <param name="ct">A signal.</param>
    public async Task<T> PickAsync<T>(string prompt, IReadOnlyList<T> options, int preselected, Func<T, string> label, CancellationToken ct)
    {
        if (preselected < 0)
            return await PickAsync(prompt, options, label, ct);
        var number = $"{preselected + 1}";
        return (await NumberedAsync($"{prompt} [{number}]", options, label, line => [line.Length == 0 ? number : line], ct))[0];
    }

    /// <summary>Asks for any of the options, by their numbers; returns them in their own order.</summary>
    /// <typeparam name="T">An option.</typeparam>
    /// <param name="prompt">The question.</param>
    /// <param name="options">The options.</param>
    /// <param name="label">What an option is called.</param>
    /// <param name="ct">A signal.</param>
    public Task<IReadOnlyList<T>> PickAnyAsync<T>(string prompt, IReadOnlyList<T> options, Func<T, string> label, CancellationToken ct)
        => NumberedAsync(prompt, options, label, line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries), ct);

    /// <summary>Asks for a key one of the choices takes.</summary>
    /// <param name="question">What the prompt opens with.</param>
    /// <param name="choices">The choices, in the order the prompt lists them.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="QuitException"><see cref="Choice.Stop"/> was chosen.</exception>
    public async Task<Choice> ChooseAsync(string question, IReadOnlyList<Choice> choices, CancellationToken ct)
    {
        var prompt = $"{display.Wrapped(question, choices.Select(choice => choice.Drawn(display.Ink)), "  ")}> ";
        await SayAsync(prompt);
        Choice? chosen = null;
        while (chosen is null)
        {
            chosen = Taken(choices, await ReadAsync(null, ct));
            if (chosen is { Seconds: > 0 })
                chosen = await CountDownAsync(prompt, choices, chosen, ct);
        }

        await SayAsync(chosen.IsEnter ? "\n" : $"{chosen.Key}\n");
        return chosen == Choice.Stop ? throw new QuitException() : chosen;
    }

    public Task<Choice> ChooseAsync(IReadOnlyList<Choice> choices, CancellationToken ct) => ChooseAsync("", choices, ct);

    /// <summary>Asks for files, line by line until an empty one. A line that names one not there or already given counts for nothing.</summary>
    /// <remarks>A line that is itself a file's path, blanks and all, is that one file; so is each line of a paste.</remarks>
    /// <param name="prompt">The question.</param>
    /// <param name="given">What each line starts with until one is taken.</param>
    /// <param name="home">The home folder a leading <c>~</c> stands for.</param>
    /// <param name="ct">A signal.</param>
    /// <returns>The files; and, when Esc left it, the line that gives all of it again.</returns>
    public async Task<(IReadOnlyList<string> Files, string? Left)> FilesAsync(string prompt, string given, string home, CancellationToken ct)
    {
        var picked = new List<string>();
        while (true)
        {
            var (answer, wentBack) = await TypedAsync(prompt, given, true, ct);
            var lines = answer.Split('\n');
            if (wentBack)
                return (picked, $"{DraggedPaths.Join(picked)} {string.Join(' ', lines.Select(line => File.Exists(line.Trim()) ? DraggedPaths.Join([line.Trim()]) : line))}".Trim());
            var paths = lines.SelectMany(line => File.Exists(line.Trim()) ? [line.Trim()] : DraggedPaths.Split(line, home)).ToList();
            if (paths.Count == 0)
                return (picked, null);
            var taken = new List<string>();
            var bad = new List<string>();
            foreach (var path in paths)
            {
                if (File.Exists(path) && !picked.Contains(path) && !taken.Contains(path))
                    taken.Add(path);
                else
                    bad.Add(path);
            }

            if (bad.Count > 0)
            {
                await SayAsync($"  not a file, or given twice; nothing on that line taken: {string.Join(' ', bad.Select(path => $"'{path}'"))}\n");
            }
            else
            {
                picked.AddRange(taken);
                given = "";
            }
        }
    }

    private async Task<Line> LineAsync(string prompt, string text, bool canGoBack, CancellationToken ct)
    {
        var line = await TypedAsync(prompt, text, canGoBack, ct);
        return line.Text.Contains('\n')
            ? line with { Text = string.Join(' ', line.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) }
            : line;
    }

    private async Task<Line> TypedAsync(string prompt, string text, bool canGoBack, CancellationToken ct)
    {
        await SayAsync($"{prompt} ");
        return await keys.ReadLineAsync($"{prompt[(prompt.LastIndexOf('\n') + 1)..]} ", text, canGoBack, ct) ?? throw new QuitException();
    }

    private static Choice? Taken(IReadOnlyList<Choice> choices, Keystroke key) => choices.FirstOrDefault(choice => choice.Takes(key));

    /// <summary>Counts down on a row of its own; then rings and asks again.</summary>
    /// <param name="prompt">The prompt it was started at.</param>
    /// <param name="choices">The choices.</param>
    /// <param name="timer">The one that started it, and starts it again.</param>
    /// <param name="ct">A signal.</param>
    /// <returns>The choice that ended it early; <c>null</c> when it ran out.</returns>
    private async Task<Choice?> CountDownAsync(string prompt, IReadOnlyList<Choice> choices, Choice timer, CancellationToken ct)
    {
        await SayAsync($"{timer.Key}\n");
        var left = timer.Seconds;
        while (left > 0)
        {
            await SayAsync($"\r\u001b[K{left}s left> ");
            var key = await ReadAsync(tick, ct);
            var chosen = Taken(choices, key);
            if (key.TimedOut)
                left--;
            else if (chosen == timer)
                left = timer.Seconds;
            else if (chosen is not null)
                return chosen;
        }

        await SayAsync($"\r\u001b[K\a{prompt}");
        return null;
    }

    private async Task<Keystroke> ReadAsync(TimeSpan? timeout, CancellationToken ct)
    {
        var key = await keys.ReadKeyAsync(timeout, ct);
        return key.Ended ? throw new QuitException() : key;
    }

    private async Task<IReadOnlyList<T>> NumberedAsync<T>(
        string prompt, IReadOnlyList<T> options, Func<T, string> label, Func<string, IReadOnlyList<string>> words, CancellationToken ct)
    {
        for (var i = 0; i < options.Count; i++)
            await SayAsync($"  {i + 1} {label(options[i])}\n");
        while (true)
        {
            var picked = words(await AskAsync(prompt, ct)).Select(word => IndexOf(word, options.Count)).ToList();
            if (!picked.Contains(null))
                return [.. options.Where((_, i) => picked.Contains(i))];
        }
    }

    private static int? IndexOf(string word, int count)
        => Digits().IsMatch(word) && int.TryParse(word, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= count ? n - 1 : null;

    [GeneratedRegex(@"\A[0-9]+\z")]
    private static partial Regex Digits();
}
