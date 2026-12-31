using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>
/// #332/#357: a short description under Your sessions, at most two lines of whole sentences (three in Stage Left).
/// Its source is on the game page, under About this game (#471). A game is looked up the first time it's focused: two grey bars hold the space meanwhile (Home never
/// waits), the text fades in over 150 ms, and a game with no description shows nothing and leaves no gap.
/// </summary>
public sealed partial class HomeView
{
    private string? _synopsisFor;

    private void UpdateSynopsis(Game? game)
    {
        _synopsisFor = game?.Id;
        DetailsPanel.Spacing = _detailsSpacing; // #342: a new game starts with the usual gaps and logo; AnchorDetails
        if (_logoBox.Height != _logoFull.Height) SizeLogo(1); // makes room again if the description needs it

        var cached = game is null ? null : App.Services.Synopses.For(game);
        var needs = game is not null && App.Services.Synopses.Needs(game, DateTimeOffset.UtcNow);
        if (cached is null && needs) ShowLoading();
        else Show(cached, fade: false);
        if (needs) _ = LookUpAsync(game!);
    }

    private async Task LookUpAsync(Game game)
    {
        var changed = false;
        try { changed = await App.Services.Synopses.LookupAsync(game); }
        catch (Exception ex) { CrashLog.Write("Synopsis", ex); }
        if (_synopsisFor != game.Id) return;
        // Offline or nothing found: the cached text, or nothing (the bars go, the space closes).
        var wasLoading = SynopsisLoading.Visibility == Visibility.Visible;
        Show(App.Services.Synopses.For(game), fade: changed || wasLoading);
        if (!changed) return;
        RenderFacts(); // #349: the genre came with it
        if (Selected is { } focused) UpdateWallStrip(focused);
    }

    /// <summary>#357: the two placeholder bars, as wide as the text would be.</summary>
    private void ShowLoading()
    {
        var width = SessionsBlock.MaxWidth is > 0 and < double.PositiveInfinity ? SessionsBlock.MaxWidth : 820;
        SynopsisBar1.Width = Math.Round(width * 0.92);
        SynopsisBar2.Width = Math.Round(width * 0.6);
        SynopsisLoading.Height = TypeScale.Scaled(96);
        SynopsisBlock.Visibility = Visibility.Collapsed;
        SynopsisLoading.Visibility = Visibility.Visible;
    }

    /// <summary>The player changed the game's own description (Game options › Description): show it at once.</summary>
    public void RefreshSynopsis() => UpdateSynopsis(Selected);

    private void Show(Synopsis? synopsis, bool fade = false)
    {
        SynopsisLoading.Visibility = Visibility.Collapsed;
        if (synopsis is null)
        {
            SynopsisBlock.Visibility = Visibility.Collapsed;
            return;
        }
        SynopsisLine.FontFamily = TypeScale.UiFont;
        SynopsisLine.FontSize = IsStage ? InfoSize : TypeScale.Scaled(22); // #357; #475: Stage Left has one size
        SynopsisLine.Margin = IsStage ? LetterTrim(SynopsisLine.FontFamily, SynopsisLine.FontSize) : new Thickness(0); // #475: the gaps are measured from the letters
        SynopsisLine.Foreground = new SolidColorBrush(DescriptionColor);
        var width = SessionsBlock.MaxWidth is > 0 and < double.PositiveInfinity ? SessionsBlock.MaxWidth : 820;
        SynopsisLine.MaxWidth = width;
        // #348, #469: Stage Left's narrow column takes up to four lines; the others two.
        var lines = IsStage ? 4 : 2;
        SynopsisLine.MaxLines = lines;
        // #357: whole sentences only, never cut and never "…": a first sentence too long for the lines shows nothing.
        var fitted = FitLines(synopsis.Text, width, lines);
        SynopsisLine.TextTrimming = TextTrimming.None;
        SynopsisLine.Text = fitted;
        SynopsisBlock.Visibility = fitted.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (fitted.Length == 0) return;
        // #357: arriving text fades in over 150 ms (at once with Reduce motion).
        if (fade && Motion.Allowed)
        {
            SynopsisBlock.Opacity = 0;
            var animation = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { To = 1, Duration = new Duration(Motion.Focus) };
            var story = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animation, SynopsisBlock);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animation, "Opacity");
            story.Children.Add(animation);
            story.Begin();
        }
        else SynopsisBlock.Opacity = 1;
    }

    /// <summary>
    /// The empty room above the first line's capitals and under the last line's letters, as a negative margin. Tight line bounds
    /// would take it from every line, and the lines would run into each other.
    /// </summary>
    private static Thickness LetterTrim(FontFamily font, double size)
    {
        (double Height, double Baseline) Of(TextLineBounds bounds)
        {
            var probe = new TextBlock { Text = "M", FontFamily = font, FontSize = size, TextLineBounds = bounds };
            probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            return (probe.DesiredSize.Height, probe.BaselineOffset);
        }
        var (full, tight) = (Of(TextLineBounds.Full), Of(TextLineBounds.Tight));
        var top = Math.Clamp(full.Baseline - tight.Baseline, 0, size);
        return new Thickness(0, -top, 0, -Math.Clamp(full.Height - tight.Height - top, 0, size));
    }

    /// <summary>#475: whole sentences in fewer lines until it takes less room; none left: no description.</summary>
    private void ShortenSynopsis(double room)
    {
        for (var lines = SynopsisLine.MaxLines - 1; lines > 0; lines--)
        {
            if (FitLines(SynopsisLine.Text, SynopsisLine.MaxWidth, lines) is not { Length: > 0 } less) break;
            if (less == SynopsisLine.Text) continue;
            (SynopsisLine.MaxLines, SynopsisLine.Text) = (lines, less);
            return; // AnchorDetails looks again at the new size
        }
        SynopsisBlock.Visibility = Visibility.Collapsed;
        CrashLog.Note("Synopsis", $"hidden: no room (details {DetailsPanel.ActualHeight:0} px, room {room:0} px)");
    }

    /// <summary>
    /// The text if it fits in <paramref name="lines"/> lines at this width; otherwise up to the last whole sentence that does, with no "…".
    /// Empty when even the first sentence doesn't fit (#357: then nothing is shown).
    /// </summary>
    private string FitLines(string text, double width, int lines)
    {
        var sentences = GameAtlas.Core.Details.SynopsisText.SplitSentences(text);
        if (sentences.Count == 0) sentences = [text];
        var probe = new TextBlock
        {
            FontFamily = SynopsisLine.FontFamily, FontSize = SynopsisLine.FontSize,
            TextWrapping = TextWrapping.WrapWholeWords, Width = width,
        };
        probe.Text = "M";
        probe.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
        var line = Math.Max(1, probe.DesiredSize.Height);
        for (var n = sentences.Count; n > 0; n--)
        {
            var candidate = string.Join(" ", sentences.Take(n));
            probe.Text = candidate;
            probe.Measure(new Windows.Foundation.Size(width, double.PositiveInfinity));
            if (probe.DesiredSize.Height <= line * (lines + 0.2)) return candidate;
        }
        return "";
    }
}
