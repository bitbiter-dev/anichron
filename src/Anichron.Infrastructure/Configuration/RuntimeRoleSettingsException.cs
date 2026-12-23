using Anichron.Infrastructure.Data;

namespace Anichron.Infrastructure.Configuration;

/// <summary><see cref="RuntimeRoleSettings"/> that cannot make the runtime role.</summary>
/// <param name="message">What the operator reads.</param>
public sealed class RuntimeRoleSettingsException(string message) : PermanentStartupException(message);
