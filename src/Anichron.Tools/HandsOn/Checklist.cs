namespace Anichron.Tools.HandsOn;

/// <summary>What <c>tools/hands-on/</c>'s index and area files hold (tools/hands-on/README.md).</summary>
/// <param name="Devices">The devices, in the index's order.</param>
/// <param name="Conditions">The device conditions, in the index's order.</param>
/// <param name="Areas">The areas, in the index's order.</param>
internal sealed record Checklist(IReadOnlyList<Device> Devices, IReadOnlyList<Condition> Conditions, IReadOnlyList<Area> Areas)
{
    public IEnumerable<Check> Checks => Areas.SelectMany(area => area.Checks);

    public Check? Find(string checkId) => Checks.FirstOrDefault(check => check.Id == checkId);
}

internal sealed record Device(string Id, string Name);

/// <summary>A state of the device that some checks need, beyond their area's start.</summary>
/// <param name="Id">What a check's <c>needs</c> names.</param>
/// <param name="Name">What the wizard calls it.</param>
/// <param name="Set">How to bring it about.</param>
/// <param name="Unset">How to end it.</param>
internal sealed record Condition(string Id, string Name, string Set, string Unset);

internal sealed record Area(string Id, string Name, string Summary, string StartIn, string TapAround)
{
    public IReadOnlyList<Step> Steps { get; init; } = [];

    public IReadOnlyList<IReadOnlyList<string>> Setup { get; init; } = [];

    public IReadOnlyList<IReadOnlyList<string>> Reset { get; init; } = [];

    public IEnumerable<Check> Checks => Steps.SelectMany(step => step.Checks);

    /// <summary>An area that answers name and the checks no longer have.</summary>
    /// <param name="id">Its id.</param>
    public static Area Gone(string id)
    {
        const string said = "The checks no longer have this area.";
        return new Area(id, id, said, "Where the finding was", said);
    }
}

/// <summary>An action done once, and the checks that look at what it does.</summary>
/// <param name="Do">The action.</param>
internal sealed record Step(string Do)
{
    public IReadOnlyList<Check> Checks { get; init; } = [];

    /// <summary>The commands the wizard runs before it shows the step.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Setup { get; init; } = [];

    /// <summary>The command the maintainer runs at the right moment.</summary>
    public IReadOnlyList<string>? Command { get; init; }

    /// <summary>The seconds its timer counts down; 0 without one.</summary>
    public int Wait { get; init; }
}

/// <summary>One expectation of a step, with its own answer.</summary>
/// <param name="Id">Its id, unique across the areas.</param>
/// <param name="Do">Its step's action.</param>
/// <param name="See">What shows when it passes.</param>
/// <param name="Blocking">Whether it must pass before the beta.</param>
internal sealed record Check(string Id, string Do, string See, bool Blocking)
{
    public IReadOnlyList<string> Devices { get; init; } = [];

    public IReadOnlyList<string> Refs { get; init; } = [];

    /// <summary>The id of the condition it holds under; <c>null</c> without one.</summary>
    public string? Needs { get; init; }

    /// <summary>The ids of the testbed cases its action and expectation name.</summary>
    public IReadOnlyList<string> Cases { get; init; } = [];

    /// <summary>It names why it can't be made fast, and is never asked.</summary>
    public bool NotCovered { get; init; }

    /// <summary>Whether a device is asked it.</summary>
    /// <param name="deviceId">The device.</param>
    public bool IsAskedOn(string deviceId) => !NotCovered && Devices.Contains(deviceId);

    /// <summary>Whether it must pass on a device before the beta.</summary>
    /// <param name="deviceId">The device.</param>
    public bool IsBlockingOn(string deviceId) => Blocking && IsAskedOn(deviceId);

    /// <summary>The finding it asks again; <c>null</c> on a run's own check.</summary>
    public SortedFinding? Verifies { get; init; }

    /// <summary>What its answer is found by, see <see cref="Result.Key"/>.</summary>
    public string Key => Verifies?.Finding.Key ?? Id;
}
