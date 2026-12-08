using System;
using System.IO;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Logging;

namespace HandThirty;

internal static class HandSettings
{
    internal const int DefaultLimit = 30;
    internal const int MinLimit = 10;
    internal const int MaxLimit = 60;

    private static string FilePath => ProjectSettings.GlobalizePath("user://HandThirty/settings.json");

    internal static int Read()
    {
        string path = FilePath;
        if (!File.Exists(path))
            return DefaultLimit;

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("maxCardsInHand", out JsonElement value) &&
                value.TryGetInt32(out int limit) && limit >= MinLimit && limit <= MaxLimit)
                return limit;

            Log.Warn($"[HandThirty] Invalid hand limit in settings; using {DefaultLimit}.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Log.Warn($"[HandThirty] Could not read settings; using {DefaultLimit}. {exception.Message}");
        }

        return DefaultLimit;
    }

    internal static void Save(int limit)
    {
        if (limit < MinLimit || limit > MaxLimit)
            throw new ArgumentOutOfRangeException(nameof(limit));

        string path = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new { maxCardsInHand = limit }));
        File.Move(temporary, path, overwrite: true);
    }
}
