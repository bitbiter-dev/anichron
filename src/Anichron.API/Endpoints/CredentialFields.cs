using Anichron.API.Infrastructure;
using Anichron.API.Settings;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Anichron.API.Endpoints;

/// <summary>Refuses a sign-in or password field longer than any credential before a service sees it.</summary>
internal static class CredentialFields
{
    internal static ValidationProblem? FirstTooLong(params ReadOnlySpan<(string Field, string Value)> fields)
    {
        foreach (var (field, value) in fields)
        {
            if (value.Length > AppDefaults.Credential.MaxLength)
            {
                return ApiProblems.InvalidField(
                    ErrorCodes.CredentialTooLong, field, $"{field} must be no longer than {AppDefaults.Credential.MaxLength} characters.");
            }
        }

        return null;
    }
}
