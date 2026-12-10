using Microsoft.AspNetCore.Mvc;

namespace Anichron.API.Infrastructure;

/// <summary>A refused sign-in, as the OpenAPI document describes it.</summary>
public sealed class SignInProblemDetails : ProblemDetails
{
    /// <summary>Gets the wrong tries the typed name has left before a wait, present only once few are left.</summary>
    public int? TriesLeft { get; init; }
}
