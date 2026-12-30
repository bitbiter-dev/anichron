using System.Globalization;
using System.Text.Json;

namespace Anichron.Tools.Processes;

/// <summary>A place in a queue.</summary>
/// <param name="Number">Its name; lower ones go first.</param>
/// <param name="Owner">The process it names (<see cref="IProcessTable"/>).</param>
internal sealed record Ticket(long Number, string Owner)
{
    public int ProcessId => IdOf(Owner);

    /// <summary>The process id in <paramref name="owner"/>, or 0 when it holds none.</summary>
    /// <param name="owner">A ticket's owner.</param>
    public static int IdOf(string owner)
        => int.TryParse(owner.Split('@')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;

    /// <summary>Whether <paramref name="owner"/> still runs: a process that only has its id is another one.</summary>
    /// <param name="owner">A ticket's owner.</param>
    /// <param name="running">The processes that run, by id (<see cref="IProcessTable.RunningAsync"/>).</param>
    public static bool Runs(string owner, IReadOnlyDictionary<int, string> running) => running.GetValueOrDefault(IdOf(owner)) == owner;
}

/// <summary>
/// The files of one lock's queue. Its tickets and <c>&lt;pid&gt;.command</c> files are those of
/// <c>scripts/with-lock.sh</c>, which callers from older worktrees still use and which ignores the
/// <c>&lt;pid&gt;.turn</c> and <c>&lt;pid&gt;.expects</c> files. What reads or changes the queue does so between
/// <see cref="EnterAsync"/> and its end.
/// </summary>
/// <param name="locks">The directory of every lock's queue.</param>
/// <param name="name">The lock.</param>
internal sealed class LockDirectory(string locks, string name)
{
    /// <summary>How many numbers a run tries for its ticket.</summary>
    private const int numbersTried = 100;

    private readonly string queue = QueueIn(locks, name);

    /// <summary>The directory of a lock's tickets.</summary>
    /// <param name="locks">The directory of every lock's queue.</param>
    /// <param name="name">The lock.</param>
    public static string QueueIn(string locks, string name) => Path.Combine(locks, $"{name}.queue");

    private static TimeSpan Retry => TimeSpan.FromMilliseconds(50);

    /// <summary>Waits until no other process is in the queue's critical section, which the kernel ends with its process.</summary>
    /// <param name="clock">Every wait.</param>
    /// <param name="ct">A signal.</param>
    /// <returns>The section; disposing it ends it.</returns>
    public async Task<IDisposable> EnterAsync(TimeProvider clock, CancellationToken ct)
    {
        Directory.CreateDirectory(queue);
        while (true)
        {
            try
            {
                return new FileStream(Path.Combine(locks, $"{name}.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException e) when (IsHeld(e))
            {
                await Task.Delay(Retry, clock, ct);
            }
        }
    }

    /// <summary>The queue's tickets, first to last.</summary>
    public IReadOnlyList<Ticket> Tickets()
        => [.. from entry in Numbered()
               let owner = entry.File.LinkTarget
               where owner is not null
               orderby entry.Number
               select new Ticket(entry.Number, owner)];

    /// <summary>Takes the ticket after the last one, or a later one when an older caller takes that first.</summary>
    /// <param name="owner">Its owner.</param>
    /// <exception cref="ToolStopException">None of the next <see cref="numbersTried"/> numbers is free.</exception>
    public void Take(string owner)
    {
        var first = Numbered().Select(entry => entry.Number).DefaultIfEmpty().Max() + 1;
        for (var number = first; number < first + numbersTried; number++)
        {
            if (TryTake(number, owner))
                return;
        }

        throw new ToolStopException($"no ticket is free in {queue}: tried {numbersTried} numbers from {first}");
    }

    /// <summary>Gives <paramref name="ticket"/> to <paramref name="owner"/> in one step.</summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="owner">Its new owner.</param>
    public void Give(Ticket ticket, string owner)
    {
        var link = Path.Combine(locks, $"{name}.trade");
        File.Delete(link);
        File.CreateSymbolicLink(link, owner);
        File.Move(link, PathOf(ticket.Number), overwrite: true);
    }

    public void Remove(Ticket ticket) => File.Delete(PathOf(ticket.Number));

    /// <summary>What <paramref name="owner"/> said about itself, or <c>null</c> when it said nothing that can be read.</summary>
    /// <param name="owner">A ticket's owner.</param>
    public Turn? TurnOf(string owner) => Read(Text(owner, "turn")) is { } turn && turn.Owner == owner ? turn : null;

    /// <summary>The runs that will ask for the lock again (<see cref="LockQueue.ExpectAsync"/>).</summary>
    public IReadOnlyList<Turn> Expecting()
        => [.. Directory.EnumerateFiles(queue, "*.expects").Select(file => Read(File.ReadAllText(file))).OfType<Turn>()];

    /// <summary>Says that <paramref name="run"/> will ask for the lock again.</summary>
    /// <param name="run">The run.</param>
    public void Expect(Turn run) => File.WriteAllText(FileOf(run.Owner, "expects"), JsonSerializer.Serialize(run));

    /// <summary>Takes back what <see cref="Expect"/> said.</summary>
    /// <param name="owner">The run's process.</param>
    public void EndExpecting(string owner) => File.Delete(FileOf(owner, "expects"));

    private static Turn? Read(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<Turn>(text);
        }
        // Stryker disable once Block
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The command <paramref name="owner"/> runs, or nothing.</summary>
    /// <param name="owner">A ticket's owner.</param>
    public string CommandOf(string owner) => Text(owner, "command").TrimEnd('\n');

    /// <summary>Says what a run is.</summary>
    /// <param name="turn">The run.</param>
    /// <param name="command">Its command.</param>
    public void Write(Turn turn, string command)
    {
        File.WriteAllText(FileOf(turn.Owner, "command"), $"{command}\n");
        File.WriteAllText(FileOf(turn.Owner, "turn"), JsonSerializer.Serialize(turn));
    }

    /// <summary>Removes what the process of <paramref name="owner"/> said about itself.</summary>
    /// <param name="owner">A ticket's owner.</param>
    public void Forget(string owner)
    {
        File.Delete(FileOf(owner, "turn"));
        File.Delete(FileOf(owner, "command"));
    }

    /// <summary>Whether another process has the file: <c>EWOULDBLOCK</c>, on Linux or macOS.</summary>
    /// <param name="error">Why it did not open.</param>
    private static bool IsHeld(IOException error) => error.HResult is 11 or 35;

    private bool TryTake(long number, string owner)
    {
        const int exists = 17;
        try
        {
            File.CreateSymbolicLink(PathOf(number), owner);
            return true;
        }
        catch (IOException e) when (e.HResult == exists)
        {
            return false;
        }
    }

    private IEnumerable<(long Number, FileInfo File)> Numbered()
        => new DirectoryInfo(queue).EnumerateFiles()
            .Where(file => file.Name.All(char.IsAsciiDigit))
            .Select(file => (long.Parse(file.Name, CultureInfo.InvariantCulture), file));

    private string PathOf(long number) => Path.Combine(queue, number.ToString("D10", CultureInfo.InvariantCulture));

    private string FileOf(string owner, string kind) => Path.Combine(queue, $"{Ticket.IdOf(owner).ToString(CultureInfo.InvariantCulture)}.{kind}");

    /// <summary>What a file says, or nothing once it is gone: <c>scripts/with-lock.sh</c> removes its own at any moment.</summary>
    /// <param name="owner">A ticket's owner.</param>
    /// <param name="kind">Which of its files.</param>
    private string Text(string owner, string kind)
    {
        try
        {
            return File.ReadAllText(FileOf(owner, kind));
        }
        catch (FileNotFoundException)
        {
            return "";
        }
    }
}
