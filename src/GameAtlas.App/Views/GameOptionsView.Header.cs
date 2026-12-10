using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// #279: Favourite, Change artwork and Reset artwork as round icon buttons (44 px) at the top right of the art header,
/// instead of rows. ▲ from the first row moves focus up to them; ◀ ▶ moves between them; ▼ goes back to the list; A
/// uses one; B closes the drawer as from any row. The focused one has the white ring and its label under it. Reset
/// only shows when the art was changed. Y toggles Favourite from anywhere in the drawer.
/// </summary>
public sealed partial class GameOptionsView
{
    private sealed record HeaderIcon(string Key, string Glyph, string Label, bool On, Action Activate);

    private readonly StackPanel _iconStrip = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 12,
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 20, 24, 0),
    };
    private readonly TextBlock _iconLabel = new()
    {
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 76, 24, 0), FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Foreground = new SolidColorBrush(IconWhite), Visibility = Visibility.Collapsed,
    };
    private List<HeaderIcon> _icons = [];
    /// <summary>The focused icon while focus is on the header; null while it's in the list.</summary>
    private int? _iconFocus;

    private void SetupHeaderIcons()
    {
        HeaderHost.Children.Add(_iconStrip);
        HeaderHost.Children.Add(_iconLabel);
    }

    private static readonly Color IconWhite = Color.FromArgb(255, 255, 255, 255);

    private void BuildHeaderIcons(Game game, bool favourite)
    {
        _icons =
        [
            new("favourite", favourite ? "" : "", favourite ? "Unpin from Home" : "Favourite", favourite, () => FavouriteToggled?.Invoke(game)),
            new("art", "", "Change artwork", false, () => ArtworkRequested?.Invoke(game)),
        ];
        if (_hasOverride) _icons.Add(new("resetArt", "", "Reset artwork", false, () => ResetArtworkRequested?.Invoke(game)));
        if (_iconFocus is { } f) _iconFocus = Math.Clamp(f, 0, _icons.Count - 1);
        RenderHeaderIcons();
    }

    private void HideHeaderIcons()
    {
        _icons = [];
        _iconFocus = null;
        RenderHeaderIcons();
    }

    private void RenderHeaderIcons()
    {
        _iconStrip.Children.Clear();
        for (var i = 0; i < _icons.Count; i++)
        {
            var icon = _icons[i];
            var focused = _iconFocus == i;
            var button = new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(22),
                Background = new SolidColorBrush(icon.On ? Accent.Fill : Color.FromArgb(0x99, 0x0B, 0x0F, 0x14)),
                BorderBrush = new SolidColorBrush(focused ? IconWhite : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(focused ? 3 : 1),
                Child = new FontIcon { Glyph = icon.Glyph, FontSize = 18, Foreground = new SolidColorBrush(IconWhite) },
            };
            AutomationProperties.SetName(button, icon.Label);
            var index = i;
            button.Tapped += (_, _) => { App.Services.Sounds.Play(UiSound.Confirm); _icons[index].Activate(); };
            _iconStrip.Children.Add(button);
        }
        _iconLabel.Visibility = _iconFocus is null || _icons.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_iconFocus is { } f && f < _icons.Count) _iconLabel.Text = _icons[f].Label;
        List.FocusVisible = _iconFocus is null;
    }

    /// <summary>Input while focus is on the header icons. True when used.</summary>
    private bool HandleIconAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        if (_iconFocus is not { } f)
        {
            // ▲ from the first row goes up to the icons.
            if (action == GameAction.Up && _page == Page.Main && _icons.Count > 0 && List.FocusedIndex == 0)
            {
                sounds.Play(UiSound.Move);
                _iconFocus = 0;
                RenderHeaderIcons();
                return true;
            }
            return false;
        }
        switch (action)
        {
            case GameAction.Left or GameAction.Right:
                var next = Math.Clamp(f + (action == GameAction.Left ? -1 : 1), 0, _icons.Count - 1);
                sounds.Play(next == f ? UiSound.Bump : UiSound.Move);
                _iconFocus = next;
                RenderHeaderIcons();
                return true;
            case GameAction.Down:
                sounds.Play(UiSound.Move);
                _iconFocus = null;
                RenderHeaderIcons();
                return true;
            case GameAction.Up:
                sounds.Play(UiSound.Bump);
                return true;
            case GameAction.A:
                sounds.Play(UiSound.Confirm);
                _icons[f].Activate();
                return true;
        }
        return false; // B and X close the drawer as from a row; Y toggles Favourite
    }
}
