using Anichron.API.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;

namespace Anichron.API.Endpoints;

/// <summary>Refuses a sign-in or password field longer than its <see cref="MaxLengthAttribute"/> before a service sees it.</summary>
internal static class CredentialFields
{
    /// <summary>The refusal of the first field over its declared limit, by its JSON name, or <see langword="null"/>.</summary>
    /// <typeparam name="T">The request, whose limits the OpenAPI document publishes.</typeparam>
    /// <param name="request">The request.</param>
    internal static ValidationProblem? FirstTooLong<T>(T request)
    {
        foreach (var property in typeof(T).GetProperties())
        {
            if (property.GetCustomAttribute<MaxLengthAttribute>() is { } limit && !limit.IsValid(property.GetValue(request)))
            {
                var field = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                return ApiProblems.InvalidField(
                    ErrorCodes.CredentialTooLong, field, $"{field} must be no longer than {limit.Length} characters.");
            }
        }

        return null;
    }
}
