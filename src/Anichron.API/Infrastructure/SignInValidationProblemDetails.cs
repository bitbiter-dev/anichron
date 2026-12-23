namespace Anichron.API.Infrastructure;

/// <summary>A refused current password, as the OpenAPI document describes it.</summary>
public sealed class SignInValidationProblemDetails : HttpValidationProblemDetails
{
    /// <summary>Gets the wrong tries the username has left before a wait, present only once few are left.</summary>
    public int? TriesLeft { get; init; }
}
