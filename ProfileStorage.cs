using System.Text.Json;

namespace ClickMacroStudio;

static class ProfileStorage
{
    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string LocalPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClickMacroStudio", "profiles.json");

    public static List<Profile> Read(string path)
    {
        var profiles = JsonSerializer.Deserialize<List<Profile>>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidDataException("This file does not contain a profile list.");

        foreach (Profile profile in profiles)
        {
            if (profile is null || profile.Name is null || profile.Shortcut is null ||
                profile.Steps is null || !Enum.IsDefined(profile.Restore))
                throw new InvalidDataException("This file contains an invalid profile.");

            if (profile.Steps.Any(step => step is null || step.Key is null ||
                !Enum.IsDefined(step.Action) || !Enum.IsDefined(step.Target) ||
                !Enum.IsDefined(step.ReturnPointer)))
                throw new InvalidDataException($"The profile {profile.Name} contains an invalid step.");
        }
        return profiles;
    }

    public static string Serialize(List<Profile> profiles) => JsonSerializer.Serialize(profiles, JsonOptions);

    public static void Write(string path, List<Profile> profiles, string? previousPath = null) =>
        Write(path, Serialize(profiles), previousPath);

    public static void Write(string path, string contents, string? previousPath = null)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, contents);
            if (previousPath != null && File.Exists(path))
                File.Replace(temporary, path, previousPath);
            else
                File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
