namespace GameAtlas.App.Services;

/// <summary>
/// The top bar's focusable buttons (#164): the settings cog and the profile picture. A page calls <see cref="Request"/>
/// when Up is pressed on its first row; MainWindow then moves focus to the cog. Left/Right move between the cog and
/// the picture, A opens, B or Down returns to the page where it was.
/// </summary>
public static class TopBarFocus
{
    /// <summary>MainWindow's handler. Without one (no top bar), the press bumps.</summary>
    public static event Action? Requested;

    public static void Request()
    {
        if (Requested is null) { App.Services.Sounds.Play(UiSound.Bump); return; }
        Requested();
    }
}
