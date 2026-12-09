using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.Worker.Work;

internal sealed partial class EnabledStorageConfigs(
    IUserStorageConfigRepository configs,
    ILogger<EnabledStorageConfigs> logger)
{
    /// <summary>The config, or null (logged) when it is missing or disabled and the item is skipped.</summary>
    /// <param name="kind">The kind of the item asking.</param>
    /// <param name="storageConfigId">The item's storage config.</param>
    /// <param name="ct">Cancels the lookup.</param>
    public async Task<UserStorageConfig?> FindAsync(WorkKind kind, Guid storageConfigId, CancellationToken ct)
    {
        if (await configs.FindByIdAsync(storageConfigId, ct) is { IsDisabled: false } config)
            return config;

        Log.Skipped(logger, kind, storageConfigId);
        return null;
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Information, Message = "Skipping {Kind} of storage config {Id}: it is missing or disabled.")]
        public static partial void Skipped(ILogger logger, WorkKind kind, Guid id);
    }
}
