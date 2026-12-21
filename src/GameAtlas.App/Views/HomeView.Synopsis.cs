using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Details;
using GameAtlas.Core.Models;

namespace GameAtlas.App.Views;

/// <summary>
/// #332: a short, spoiler-free synopsis under Your sessions: how the story starts, from Wikipedia's plot section (or the
/// player's own words from Wrong game? › Description), at most two lines, with "From Wikipedia" under it. A game is
/// looked up the first time it's focused and remembered for good; games with no plot section show nothing.
/// </summary>
public sealed partial class HomeView
{
    private string? _synopsisFor;

    private void UpdateSynopsis(Game? game)
    {
        _synopsisFor = game?.Id;
        DetailsPanel.Spacing = _detailsSpacing; // #342: a new game starts with the usual gaps and logo; AnchorDetails
        if (_logoBox.Height != _logoFull.Height) SizeLogo(1); // makes room again if the description needs it

        Show(game is null ? null : App.Services.Synopses.For(game));
        if (game is null || !App.Services.Synopses.Needs(game, DateTimeOffset.UtcNow)) return;
        _ = LookUpAsync(game);
    }

    private async Task LookUpAsync(Game game)
    {
        try
        {
            if (!await App.Services.Synopses.LookupAsync(game)) return;
            if (_synopsisFor != game.Id) return;
            Show(App.Services.Synopses.For(game));
            RenderFacts(); // #349: the genre came with it
            if (Selected is { } focused) UpdateWallStrip(focused);
        }
        catch (Exception ex) { CrashLog.Write("Synopsis", ex); }
    }

    /// <summary>The player changed the game's own description (Wrong game? › Description): show it at once.</summary>
    public void RefreshSynopsis() => UpdateSynopsis(Selected);

    private void Show(Synopsis? synopsis)
    {
        if (synopsis is null)
        {
            SynopsisBlock.Visibility = Visibility.Collapsed;
            return;
        }
        SynopsisLine.FontFamily = TypeScale.UiFont;
        SynopsisLine.FontSize = TypeScale.Scaled(18);
        SynopsisLine.Foreground = new SolidColorBrush(DescriptionColor);
        SynopsisCredit.FontFamily = TypeScale.UiFont;
        SynopsisCredit.FontSize = TypeScale.Scaled(14);
        SynopsisCredit.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(0x99, 0xC9, 0xD2, 0xDC));
        // #356: credit where the text came from (Steam, IGDB or Wikipedia); the player's own words carry none.
        SynopsisCredit.Text = synopsis.Credit ?? "";
        SynopsisCredit.Visibility = synopsis.Credit is null ? Visibility.Collapsed : Visibility.Visible;
        var width = SessionsBlock.MaxWidth is > 0 and < double.PositiveInfinity ? SessionsBlock.MaxWidth : 820;
        SynopsisLine.MaxWidth = width;
        // #348: Stage Left's narrow column takes up to three lines, so Play and Options stay put; the others two.
        var lines = IsStage ? 3 : 2;
        SynopsisLine.MaxLines = lines;
        var fitted = FitLines(synopsis.Text, width, lines);
        // #342: a first sentence too long for two lines is cut at a word with "…" rather than not shown at all.
        SynopsisLine.TextTrimming = fitted.Length > 0 ? TextTrimming.None : TextTrimming.WordEllipsis;
        SynopsisLine.Text = fitted.Length > 0 ? fitted : synopsis.Text;
        SynopsisBlock.Visibility = SynopsisLine.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The text if it fits in <paramref name="lines"/> lines at this width; otherwise up to the last whole sentence that does, with no "…".
    /// Empty when even the first sentence doesn't fit (Show then cuts it with "…", #342).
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
