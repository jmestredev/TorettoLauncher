using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace TorettoLauncher.Services;

public sealed class AppPreferences
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _path;

    public bool TutorialSeen { get; private set; }

    public AppPreferences()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TorettoLauncher");
        _path = Path.Combine(directory, "preferences.json");
        Load();
    }

    public void MarkTutorialSeen()
    {
        if (TutorialSeen)
        {
            return;
        }

        TutorialSeen = true;
        Save();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var values = JsonSerializer.Deserialize<Dictionary<string, bool>>(
                File.ReadAllText(_path),
                JsonOptions);
            TutorialSeen = values is not null &&
                           values.TryGetValue("tutorialSeen", out var seen) &&
                           seen;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron cargar las preferencias: {ex}");
        }
    }

    private void Save()
    {
        try
        {
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var values = new Dictionary<string, bool>
            {
                ["tutorialSeen"] = TutorialSeen,
            };
            File.WriteAllText(_path, JsonSerializer.Serialize(values, JsonOptions));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudieron guardar las preferencias: {ex}");
        }
    }
}
