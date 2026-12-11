using ClassTetris.Core;

namespace ClassTetris.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        string? directory = Environment.GetEnvironmentVariable("CLASSTETRIS_SAVE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClassTetris");
        using var form = new GameForm(new HighScoreStore(directory), new ProgressStore(directory));
        Application.Run(form);
    }
}
