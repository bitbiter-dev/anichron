namespace Anichron.Core.Domain;

public class SignInFailure
{
    public required byte[] NameHash { get; set; }
    public int Failures { get; set; }
    public Instant ExpiresAt { get; set; }
}
