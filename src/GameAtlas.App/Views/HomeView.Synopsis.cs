using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>
/// #332/#357: a short description under Your sessions, at most two lines of whole sentences (three in Stage Left), then
/// its source ("From Steam", "Data from IGDB", "From Wikipedia"); the player's own words from Wrong game? › Description
/// carry no credit. A game is looked up the first time it's focused: two grey bars hold the space meanwhile (Home never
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

    /// <summary>The player changed the game's own description (Wrong game? › Description): show it at once.</summary>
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
        SynopsisLine.FontSize = TypeScale.Scaled(22); // #357
        SynopsisLine.Foreground = new SolidColorBrush(DescriptionColor);
        SynopsisCredit.FontFamily = TypeScale.UiFont;
        SynopsisCredit.FontSize = TypeScale.Scaled(16); // #357
        // #357: 4.5:1 or better on the darkened backdrop (this grey on near-black is about 9:1).
        SynopsisCredit.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xA8, 0xB2, 0xBE));
        // #356: credit where the text came from (Steam, IGDB or Wikipedia); the player's own words carry none.
        SynopsisCredit.Text = synopsis.Credit ?? "";
        SynopsisCredit.Visibility = synopsis.Credit is null ? Visibility.Collapsed : Visibility.Visible;
        var width = SessionsBlock.MaxWidth is > 0 and < double.PositiveInfinity ? SessionsBlock.MaxWidth : 820;
        SynopsisLine.MaxWidth = width;
        // #348: Stage Left's narrow column takes up to three lines, so Play and Options stay put; the others two.
        var lines = IsStage ? 3 : 2;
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
