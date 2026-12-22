using System.Windows.Forms;

namespace RunAndGun
{
    /// <summary>
    /// The few Windows dialogs shown before the game window exists.
    /// </summary>
    static class RomDialogs
    {
        /// <summary>Explains why the ROM is needed, then lets the player pick it. Returns null when cancelled.</summary>
        public static string AskForRom(string explanation, string title)
        {
            Application.EnableVisualStyles();
            if (MessageBox.Show(explanation, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                return null;

            using (OpenFileDialog dialog = new OpenFileDialog
            {
                Title = title,
                Filter = "NES ROMs (*.nes)|*.nes|All files (*.*)|*.*",
                CheckFileExists = true
            })
            {
                return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
            }
        }

        /// <summary>Shows an error with Yes/No buttons.</summary>
        public static bool ShowRetryError(string message)
        {
            Application.EnableVisualStyles();
            return MessageBox.Show(message, "Contravania", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }
    }
}
