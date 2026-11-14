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
        static void Main()
        {
            using (Game game = new Game())
            {
                LoadSettings(game);
                game.Run();                
            }
        }

        private static void LoadSettings(Game game)
        {
            string settingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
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

                if (setting.Value.ValueKind == JsonValueKind.False && setting.Name != "WindowedMode")
                    continue;

                game.LaunchParameters.Add(setting.Name, value);
            }
        }
    }
#endif
}

