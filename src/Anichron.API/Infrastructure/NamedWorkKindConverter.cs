using Anichron.Core.Domain;
using System.Text.Json.Serialization;

namespace Anichron.API.Infrastructure;

/// <summary>Rejects integers for <see cref="WorkKind"/>; names it by its C# member name.</summary>
public sealed class NamedWorkKindConverter() : JsonStringEnumConverter<WorkKind>(null, allowIntegerValues: false);
