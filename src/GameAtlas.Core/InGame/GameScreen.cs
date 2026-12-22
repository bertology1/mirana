namespace GameAtlas.Core.InGame;

public enum GameScreenMode { Borderless, Windowed, Exclusive }

/// <summary>
/// #367: how the game has the screen when the drawer opens. Only over a borderless game does everything behind the drawer
/// stay as it is. A game in exclusive full screen minimises itself when it loses the front, and beside a windowed game
/// there are other windows (and Lossless Scaling stops scaling it). Those get a plain cover behind the drawer.
/// </summary>
public static class GameScreen
{
    public static GameScreenMode Mode(bool exclusive, int width, int height, int screenWidth, int screenHeight) =>
        exclusive ? GameScreenMode.Exclusive
        : width >= screenWidth && height >= screenHeight ? GameScreenMode.Borderless : GameScreenMode.Windowed;

    /// <param name="minimisedBefore">This game minimised itself under the drawer earlier: some games in exclusive full screen
    /// look borderless to Windows.</param>
    public static bool NeedsCover(GameScreenMode mode, bool minimisedBefore) => minimisedBefore || mode != GameScreenMode.Borderless;
}
