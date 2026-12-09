using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.API.Services;

public interface IBootstrapResetService
{
    Task ResetIfRequestedAsync(CancellationToken ct);
}

public sealed partial class BootstrapResetService(
    IUserRepository users,
    IPasswordResetService passwordReset,
    IConfiguration configuration,
    ILogger<BootstrapResetService> logger) : IBootstrapResetService
{
    public async Task ResetIfRequestedAsync(CancellationToken ct)
    {
        if (!configuration.GetValue<bool>("ADMIN_RESET"))
            return;

        var targetUsername = configuration["ADMIN_RESET_USERNAME"];
        User? admin;

        if (!string.IsNullOrWhiteSpace(targetUsername))
        {
            admin = await users.FindAdminByUsernameAsync(targetUsername, ct);
            if (admin is null)
            {
                Log.AdminNotFoundByUsername(logger, targetUsername);
                return;
            }
        }
        else
        {
            var admins = await users.FindAdminsAsync(take: 2, ct);
            switch (admins.Count)
            {
                case 0:
                    Log.NoAdminFound(logger);
                    return;
                case > 1:
                    Log.MultipleAdminsFound(logger);
                    return;
                default:
                    admin = admins[0];
                    break;
            }
        }

        var temporaryPassword = await passwordReset.ResetAsync(admin.Id, ct);
        if (temporaryPassword is null)
            Log.AdminRemovedBeforeReset(logger, admin.Username);
        else
            TemporaryPasswordLog.Issued(logger, admin.Username, temporaryPassword);
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Error, Message = "ADMIN_RESET is true but no admin with username '{Username}' was found.")]
        public static partial void AdminNotFoundByUsername(ILogger logger, string username);

        [LoggerMessage(Level = LogLevel.Warning, Message = "ADMIN_RESET is true but no admin user was found.")]
        public static partial void NoAdminFound(ILogger logger);

        [LoggerMessage(Level = LogLevel.Error, Message = "ADMIN_RESET is true but multiple admins exist. Set ADMIN_RESET_USERNAME to specify which admin to reset.")]
        public static partial void MultipleAdminsFound(ILogger logger);

        [LoggerMessage(Level = LogLevel.Error, Message = "ADMIN_RESET is true but admin '{Username}' was removed before the reset.")]
        public static partial void AdminRemovedBeforeReset(ILogger logger, string username);
    }
}
