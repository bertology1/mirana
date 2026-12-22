namespace GameAtlas.Core.InGame;

/// <summary>How asking a game to close ended (#369).</summary>
public enum QuitResult
{
    /// <summary>Every process the launch started has ended. Only this one may say "closed".</summary>
    Closed,
    /// <summary>Asked, and still running.</summary>
    StillRunning,
    /// <summary>It runs as administrator: Windows doesn't let Game Atlas ask it or end it.</summary>
    Elevated,
    /// <summary>It was running before Play, so it isn't Game Atlas's to close.</summary>
    NotOurs,
}

public enum QuitAnswer { Keep, Force, Minimise }

/// <summary>One button. <paramref name="Hold"/>: A must be held for a second.</summary>
public sealed record QuitButton(string Label, QuitAnswer Answer, bool Hold = false);

/// <summary>A message after Quit (#369): one title, one line, two buttons, the safe one focused.</summary>
public sealed class QuitMessage
{
    public static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(1);

    private QuitMessage(string title, string body, params QuitButton[] buttons) => (Title, Body, Buttons) = (title, body, buttons);

    public string Title { get; }
    public string Body { get; }
    public IReadOnlyList<QuitButton> Buttons { get; }
    public int Focus { get; private set; }
    public double? Progress { get; private set; }
    public QuitButton Focused => Buttons[Focus];

    /// <summary>The message for a result, or null when none is needed (closed) or a line says it (not ours).</summary>
    public static QuitMessage? For(QuitResult result, string title) => result switch
    {
        QuitResult.StillRunning => new($"{title} didn’t close", "Force quit loses anything you haven’t saved.",
            new QuitButton("Keep playing", QuitAnswer.Keep), new QuitButton("Force quit", QuitAnswer.Force, Hold: true)),
        QuitResult.Elevated => new("Can’t close this program", "It runs as administrator. Close it from the game, or turn that off for the program.",
            new QuitButton("Back to game", QuitAnswer.Keep), new QuitButton("Minimise", QuitAnswer.Minimise)),
        _ => null,
    };

    /// <summary>The line shown when no message is: what really happened.</summary>
    public static string Line(QuitResult result, string title) => result switch
    {
        QuitResult.Closed => $"{title} closed",
        QuitResult.NotOurs => $"{title} was already running before you pressed Play, so Game Atlas leaves it open. Close it from the game.",
        QuitResult.Elevated => $"{title} runs as administrator, so Game Atlas can’t close it",
        _ => $"{title} is still running. Close it from the game.",
    };

    public bool Move(int by)
    {
        var next = Math.Clamp(Focus + by, 0, Buttons.Count - 1);
        if (next == Focus) return false;
        (Focus, Progress) = (next, null);
        return true;
    }

    /// <summary>A: the answer, or null when the button has to be held (the hold starts).</summary>
    public QuitAnswer? Press()
    {
        if (!Focused.Hold) return Focused.Answer;
        Progress = 0;
        return null;
    }

    /// <summary>While A is held. The answer once it's been a second; letting go early empties the bar.</summary>
    public QuitAnswer? Tick(TimeSpan held, bool down)
    {
        if (Progress is null) return null;
        if (!down) { Progress = null; return null; }
        Progress = Math.Clamp(held / HoldFor, 0, 1);
        if (Progress < 1) return null;
        Progress = null;
        return Focused.Answer;
    }
}
