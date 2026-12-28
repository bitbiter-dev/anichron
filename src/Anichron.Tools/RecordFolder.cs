using System.Text.Json;

namespace Anichron.Tools;

/// <summary>Records of one kind, a JSON file each.</summary>
/// <typeparam name="T">The record.</typeparam>
/// <param name="path">Their folder, made when the first is written.</param>
internal sealed class RecordFolder<T>(string path)
    where T : class
{
    private static JsonSerializerOptions Format => new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>Writes <paramref name="record"/> whole or not at all, over an earlier one of its name.</summary>
    /// <param name="name">Its file's name without the ending.</param>
    /// <param name="record">The record.</param>
    public void Save(string name, T record)
    {
        Directory.CreateDirectory(path);
        var file = Path.Combine(path, $"{name}.json");
        var written = $"{file}.tmp";
        File.WriteAllText(written, JsonSerializer.Serialize(record, Format));
        File.Move(written, file, overwrite: true);
    }

    /// <summary>Every record by its file's name, and how many files hold none this version reads.</summary>
    public (IReadOnlyList<T> Records, int Unreadable) Read()
    {
        if (!Directory.Exists(path))
            return ([], 0);
        var records = new List<T>();
        var unreadable = 0;
        foreach (var file in Directory.EnumerateFiles(path, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                records.Add(JsonSerializer.Deserialize<T>(File.ReadAllText(file), Format) ?? throw new JsonException());
            }
            catch (JsonException)
            {
                unreadable++;
            }
        }

        return (records, unreadable);
    }
}
