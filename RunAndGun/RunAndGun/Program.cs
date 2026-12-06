using System;
using System.IO;
using System.Text.Json;

namespace RunAndGun
{
#if WINDOWS || XBOX
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            using (Game game = new Game())
            {
                LoadSettings(game);
                RomData.Prepare(game.LaunchParameters);
                game.Run();                
            }
        }

        private static void LoadSettings(Game game)
        {
            LoadSettingsFile(game, Path.Combine(AppContext.BaseDirectory, "appsettings.json"));

            string localSettingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.local.json");
            if (File.Exists(localSettingsPath))
                LoadSettingsFile(game, localSettingsPath);
        }

        private static void LoadSettingsFile(Game game, string settingsPath)
        {
            using JsonDocument settingsDocument = JsonDocument.Parse(File.ReadAllText(settingsPath));
            JsonElement gameSettings = settingsDocument.RootElement.GetProperty("Game");

            foreach (JsonProperty setting in gameSettings.EnumerateObject())
            {
                string value = setting.Value.ValueKind switch
                {
                    JsonValueKind.String => setting.Value.GetString() ?? string.Empty,
                    JsonValueKind.Number => setting.Value.GetRawText(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => throw new InvalidDataException($"Game setting '{setting.Name}' must be a string, number, or boolean.")
                };

                game.LaunchParameters.Remove(setting.Name);
                if (setting.Value.ValueKind == JsonValueKind.False && setting.Name != "WindowedMode")
                    continue;

                game.LaunchParameters.Add(setting.Name, value);
            }
        }
    }
#endif
}

