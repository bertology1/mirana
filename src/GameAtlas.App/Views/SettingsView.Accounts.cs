using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using GameAtlas.App.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.Profile;
using Windows.UI;

namespace GameAtlas.App.Views;

/// <summary>
/// Settings › Accounts &amp; profile (#57): a Profile card (picture, where it comes from, show my name) and the store
/// accounts as a two-column grid of cards, each with its logo, account line and status, and one action row. Up/Down
/// go through the focusable rows in reading order; Left/Right change a value, or move between the two cards of a row.
/// </summary>
public sealed partial class SettingsView
{
    private static readonly Color Violet = Accent.Line; // #232
    private static readonly Color Muted = Color.FromArgb(255, 0xAE, 0xB8, 0xC4);
    private static readonly Color Amber = Color.FromArgb(255, 0xE8, 0xB9, 0x31);
    private static readonly Color Card = Color.FromArgb(255, 0x12, 0x1A, 0x23);
    private static readonly Color Focused = Color.FromArgb(255, 0x1B, 0x26, 0x33);
    private static readonly Color Row = Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF);

    /// <summary>The store cards' order, as in the mockup.</summary>
    private static readonly StoreId[] CardOrder = [StoreId.Steam, StoreId.Gog, StoreId.Epic, StoreId.Xbox];

    /// <summary>A focusable row in the Accounts pane. Column is 0 or 1 for a store card, null for a full-width row.</summary>
    private sealed record PaneItem(string Key, Border Element, Action? Activate, Action<int>? Adjust, int? Column, string? Hint, Color Rest);

    /// <summary>A store card's one action row.</summary>
    private sealed record CardAction(string Label, string Glyph, string? Value, Action? Activate, Action<int>? Adjust);

    private readonly List<PaneItem> _paneItems = [];
    private int _paneIndex;
    private string? _paneKey;

    private void BuildAccounts()
    {
        AccountsPane.Children.Clear();
        _paneItems.Clear();
        AccountsPane.Children.Add(ProfileSection());
        AccountsPane.Children.Add(StoreSection());
        var keep = _paneKey is null ? -1 : _paneItems.FindIndex(i => i.Key == _paneKey);
        SelectPaneItem(keep >= 0 ? keep : _paneIndex, scroll: false);
    }

    private bool AccountsAction(GameAction action)
    {
        var sounds = App.Services.Sounds;
        var item = _paneItems.ElementAtOrDefault(_paneIndex);
        switch (action)
        {
            case GameAction.Up or GameAction.Down:
                var next = Math.Clamp(_paneIndex + (action == GameAction.Up ? -1 : 1), 0, Math.Max(0, _paneItems.Count - 1));
                sounds.Play(next == _paneIndex ? UiSound.Bump : UiSound.Move);
                SelectPaneItem(next);
                return true;
            case GameAction.Left or GameAction.Right:
                if (item?.Adjust is { } adjust)
                {
                    sounds.Play(UiSound.Move);
                    adjust(action == GameAction.Left ? -1 : 1);
                    return true;
                }
                // Between the two cards of a row; Left from the left column goes back to the categories.
                var target = item?.Column switch
                {
                    1 when action == GameAction.Left => _paneIndex - 1,
                    0 when action == GameAction.Right && _paneItems.ElementAtOrDefault(_paneIndex + 1)?.Column == 1 => _paneIndex + 1,
                    _ => -1,
                };
                if (target >= 0) { sounds.Play(UiSound.Move); SelectPaneItem(target); }
                else if (action == GameAction.Left) { sounds.Play(UiSound.Move); LeavePane(); }
                else sounds.Play(UiSound.Bump);
                return true;
            case GameAction.A:
                if (item?.Activate is { } activate) { sounds.Play(UiSound.Confirm); activate(); }
                else if (item?.Adjust is { } step) { sounds.Play(UiSound.Move); step(1); }
                else sounds.Play(UiSound.Bump);
                return true;
        }
        return false;
    }

    private void SelectPaneItem(int index, bool scroll = true)
    {
        if (_paneItems.Count == 0) return;
        _paneIndex = Math.Clamp(index, 0, _paneItems.Count - 1);
        _paneKey = _paneItems[_paneIndex].Key;
        HighlightPane();
        UpdateHints();
        if (scroll && _inPane)
            _paneItems[_paneIndex].Element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = Motion.Allowed });
    }

    /// <summary>Focus: a 3 px white ring and a lighter fill, only while focus is in the pane.</summary>
    private void HighlightPane()
    {
        for (var i = 0; i < _paneItems.Count; i++)
        {
            var on = _inPane && i == _paneIndex;
            var item = _paneItems[i];
            item.Element.BorderThickness = new Thickness(on ? 3 : 0);
            item.Element.Background = new SolidColorBrush(on ? Focused : item.Rest);
        }
    }

    // ---------------------------------------------------------------- Profile

    private StackPanel ProfileSection()
    {
        var s = _settings;
        var p = s.Profile;
        var rows = new StackPanel();

        // Who you are: the picture, the name, and where the picture comes from.
        var identity = new Grid { MinHeight = 84, Padding = new Thickness(24, 12, 24, 12), ColumnSpacing = 18 };
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var avatar = OptionsList.Avatar(_profile?.ImagePath, null, 56, blank: true);
        avatar.VerticalAlignment = VerticalAlignment.Center;
        identity.Children.Add(avatar);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        who.Children.Add(Text(_profile?.DisplayName ?? "", 20, 600, TypeScale.Primary));
        who.Children.Add(PictureFrom());
        Grid.SetColumn(who, 1);
        identity.Children.Add(who);
        rows.Children.Add(identity);
        rows.Children.Add(Divider());

        // Profile picture ‹ Automatic ›: ◀▶ go through the pictures that are available; A chooses your own.
        var options = new List<ProfileSource?> { null };
        foreach (var c in App.Services.Profile.Candidates(p))
            if (c.Available && (c.Source != ProfileSource.Custom || c.Image is not null)) options.Add(c.Source);
        var current = Math.Max(0, options.IndexOf(p.Source));
        void Step(int d) => Change(s with { Profile = p with { Source = options[(current + Math.Sign(d) + options.Count) % options.Count] } });
        rows.Children.Add(Inset(PaneRow("profile-picture", "", "Profile picture", Choice(PictureName(options[current]), true),
            PickProfilePicture, Step, null, "Choose a picture", Color.FromArgb(0, 0, 0, 0),
            detail: "Automatic tries Windows, then Steam, then the standard user image.")));

        return Section("Profile", "", new Border { CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Card), Child = rows });
    }

    /// <summary>"Picture from: …", with the store's logo when the picture is a store profile picture.</summary>
    private FrameworkElement PictureFrom()
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (_profile?.ImagePath is null)
        {
            line.Children.Add(Text("No Windows or Steam picture found, so the standard user image is shown", 16, 400, Muted));
            return line;
        }
        line.Children.Add(Text("Picture from:", 16, 400, Muted));
        switch (_profile?.ImagePath is null ? null : _profile.Source)
        {
            case ProfileSource.Windows: line.Children.Add(Text("your Windows account", 16, 400, Muted)); break;
            case ProfileSource.Custom: line.Children.Add(Text("a picture you chose", 16, 400, Muted)); break;
            case ProfileSource.Steam:
                var logo = StoreIcons.Logo(StoreId.Steam, 22);
                logo.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(logo);
                line.Children.Add(Text("profile", 16, 400, Muted));
                break;
            default: line.Children.Add(Text("the standard user image", 16, 400, Muted)); break;
        }
        return line;
    }

    /// <summary>A choice's name; a store's picture is shown by its logo.</summary>
    private static FrameworkElement PictureName(ProfileSource? source) => source switch
    {
        null => Text("Automatic", 19, 600, TypeScale.Primary),
        ProfileSource.Windows => Text("Windows account", 19, 600, TypeScale.Primary),
        ProfileSource.Custom => Text("Your picture", 19, 600, TypeScale.Primary),
        ProfileSource.Steam => StoreIcons.Logo(StoreId.Steam, 28),
        ProfileSource.Gog => StoreIcons.Logo(StoreId.Gog, 28),
        ProfileSource.Epic => StoreIcons.Logo(StoreId.Epic, 28),
        ProfileSource.Xbox => StoreIcons.Logo(StoreId.Xbox, 28),
        _ => Text(source.ToString()!, 19, 600, TypeScale.Primary),
    };

    // ---------------------------------------------------------------- Store accounts

    private StackPanel StoreSection()
    {
        var grid = new Grid { ColumnSpacing = 20, RowSpacing = 20 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < CardOrder.Length; i++)
        {
            if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var card = StoreCard(CardOrder[i], i % 2);
            Grid.SetRow(card, i / 2);
            Grid.SetColumn(card, i % 2);
            grid.Children.Add(card);
        }
        return Section("Store accounts", "", grid);
    }

    private Border StoreCard(StoreId store, int column)
    {
        var s = _settings;
        var account = _library.Accounts.FirstOrDefault(a => a.Store == store)
            ?? new StoreAccount(store, store is StoreId.Steam or StoreId.Gog ? AccountState.Off : AccountState.ComingLater);
        var later = account.State == AccountState.ComingLater && s.IsEnabled(store);

        var header = new Grid { Padding = new Thickness(24, 20, 24, 16), ColumnSpacing = 16 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = StoreIcons.Logo(store, 52);
        logo.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(logo);

        var showing = s.ShowsOwned(store);
        void FlipOwned() => Change(s with { OwnedGames = new(s.OwnedGames) { [store] = !showing } });
        var owned = new CardAction("Show games you haven't installed", "\uE896", OnOff(showing), FlipOwned, _ => FlipOwned());

        string line;
        FrameworkElement status;
        CardAction? action;
        if (!s.IsEnabled(store))
        {
            line = "Turned off in Library";
            status = Text("Off", 16, 600, Muted);
            action = new("Turn on", "\uE7E8", null, () => Change(s with { EnabledStores = new(s.EnabledStores) { [store] = true } }), null);
        }
        else if (later)
        {
            line = "Installed games already show";
            status = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 5, 10, 5),
                Background = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
                Child = Text("Coming in an update", 15, 600, TypeScale.SecondaryColor),
            };
            action = null;
        }
        else
        {
            switch (account.State)
            {
                case AccountState.Connected:
                    line = $"{account.Name} · {account.Owned} {(account.Owned == 1 ? "game" : "games")} owned";
                    status = Connected();
                    action = owned;
                    break;
                case AccountState.NotSignedIn:
                    line = "Sign in to see games you own";
                    status = Text("Not connected", 16, 600, Muted);
                    action = new("Sign in", "\uE8FA", null, () => Open(store == StoreId.Steam ? "steam://open/main" : "goggalaxy://openGalaxy"), null);
                    break;
                case AccountState.AppNotInstalled:
                    line = "Install the app to see games you own";
                    status = Text("Not installed", 16, 600, Muted);
                    action = new("Get the app", "\uE896", null,
                        () => Open(store == StoreId.Steam ? "https://store.steampowered.com/about/" : "https://www.gog.com/galaxy"), null);
                    break;
                case AccountState.Error:
                    line = account.Detail ?? "Couldn't read your games";
                    status = Text("Problem", 16, 600, Amber);
                    action = new("Try again", "\uE72C", null, () => SyncRequested?.Invoke(), null);
                    break;
                default:
                    line = "Sync to check";
                    status = Text("Not synced yet", 16, 600, Muted);
                    action = owned;
                    break;
            }
            if (_syncing)
            {
                status = Text("Syncing…", 16, 600, Muted);
                if (action is not null) action = action with { Activate = null, Adjust = null };
            }
        }

        var text = Text(line, 18, 600, later ? TypeScale.SecondaryColor : TypeScale.Primary);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxLines = 2;
        if (XamlRoot?.Size.Width is > 0 and < 1500)
        {
            // #384: beside the sidebar on a handheld the cards are too narrow for one line: the status goes under the text.
            status.HorizontalAlignment = HorizontalAlignment.Left;
            var stack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(text);
            stack.Children.Add(status);
            Grid.SetColumn(stack, 1);
            Grid.SetColumnSpan(stack, 2);
            header.Children.Add(stack);
        }
        else
        {
            Grid.SetColumn(text, 1);
            header.Children.Add(text);
            status.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(status, 2);
            header.Children.Add(status);
        }

        var body = new StackPanel();
        body.Children.Add(header);
        if (action is not null)
        {
            var value = action.Value is { } v ? Choice(Text(v, 19, 600, v == "Off" ? TypeScale.SecondaryColor : TypeScale.Primary), action.Adjust is not null)
                : Text("›", 22, 400, TypeScale.SecondaryColor);
            var row = PaneRow($"account-{store}", action.Glyph, action.Label, value, action.Activate, action.Adjust, column,
                null, Row, store);
            row.Margin = new Thickness(12, 0, 12, 12);
            body.Children.Add(row);
        }
        else if (later)
        {
            var info = new Grid { ColumnSpacing = 10, Margin = new Thickness(24, 0, 24, 20) };
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            info.Children.Add(new FontIcon { Glyph = "\uE946", FontSize = 18, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0),
                Foreground = new SolidColorBrush(Color.FromArgb(255, 0x8F, 0xB8, 0xFF)) });
            var note = Text(store == StoreId.Xbox ? "Owned games and Game Pass will appear here later."
                : "Games you own but haven't installed will appear here later.", 16, 400, Muted);
            Grid.SetColumn(note, 1);
            info.Children.Add(note);
            body.Children.Add(info);
        }

        var card = new Border
        {
            CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(later ? Color.FromArgb(255, 0x0F, 0x15, 0x1C) : Card),
            BorderBrush = new SolidColorBrush(Color.FromArgb(later ? (byte)0x1F : (byte)0, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(later ? 1 : 0),
            Child = body,
        };
        AutomationProperties.SetName(card, $"{store.Display()}, {line}");
        return card;
    }

    private static StackPanel Connected()
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        p.Children.Add(new FontIcon { Glyph = "", FontSize = 16, Foreground = new SolidColorBrush(Violet), VerticalAlignment = VerticalAlignment.Center });
        p.Children.Add(Text("Connected", 16, 600, Violet));
        return p;
    }

    // ---------------------------------------------------------------- Building blocks

    /// <summary>A focusable row: an icon, the label, and a value or chevron on the right.</summary>
    private Border PaneRow(string key, string glyph, string label, FrameworkElement value, Action? activate, Action<int>? adjust,
        int? column, string? hint, Color rest, StoreId? store = null, string? detail = null)
    {
        var dim = activate is null && adjust is null;
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new FontIcon { Glyph = glyph, FontSize = 20, Foreground = new SolidColorBrush(TypeScale.SecondaryColor) };
        grid.Children.Add(column is null
            ? new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)), Child = icon }
            : icon);
        FrameworkElement text = Text(label, 19, 600, dim ? TypeScale.Disabled : TypeScale.Primary);
        if (detail is not null)
        {
            var both = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 10, 0, 10) };
            both.Children.Add(text);
            both.Children.Add(Text(detail, 16, 400, Muted));
            text = both;
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        value.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(value, 2);
        grid.Children.Add(value);

        var border = new Border
        {
            MinHeight = column is null ? 72 : 64,
            Padding = new Thickness(column is null ? 16 : 16, 0, 16, 0),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(rest),
            BorderBrush = new SolidColorBrush(TypeScale.Primary),
            Child = grid,
        };
        var index = _paneItems.Count;
        border.Tapped += (_, _) =>
        {
            _inPane = true;
            SelectPaneItem(index);
            UpdateFocus();
            if (activate is not null) activate();
            else adjust?.Invoke(1);
        };
        var name = store is { } st ? $"{st.Display()}, {label}" : label;
        AutomationProperties.SetName(border, value is TextBlock t ? $"{name}, {t.Text}" : name);
        _paneItems.Add(new PaneItem(key, border, activate, adjust, column, hint, rest));
        return border;
    }

    /// <summary>‹ value ›, the arrows only when ◀▶ change it.</summary>
    private static FrameworkElement Choice(string value, bool adjustable) =>
        Choice(Text(value, 19, 600, value == "Off" ? TypeScale.SecondaryColor : TypeScale.Primary), adjustable);

    private static FrameworkElement Choice(FrameworkElement value, bool adjustable)
    {
        if (!adjustable) return value;
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        p.Children.Add(Text("‹", 19, 600, TypeScale.SecondaryColor));
        value.VerticalAlignment = VerticalAlignment.Center;
        p.Children.Add(value);
        p.Children.Add(Text("›", 19, 600, TypeScale.SecondaryColor));
        return p;
    }

    /// <summary>A row inside the Profile card: inset so its focus ring sits inside the card's corners.</summary>
    private static Border Inset(Border row)
    {
        row.Margin = new Thickness(8, 6, 8, 6);
        return row;
    }

    private static Rectangle Divider() => new()
    {
        Height = 1,
        Margin = new Thickness(24, 0, 24, 0),
        Fill = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF)),
    };

    /// <summary>An overline label with a small icon, then the content.</summary>
    private static StackPanel Section(string title, string glyph, FrameworkElement content)
    {
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        label.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16, Foreground = new SolidColorBrush(TypeScale.OverlineColor) });
        label.Children.Add(TypeScale.Text(title, TypeScale.OverlineToken));
        var section = new StackPanel { Spacing = 10 };
        section.Children.Add(label);
        section.Children.Add(content);
        return section;
    }

    private static TextBlock Text(string text, double size, ushort weight, Color color) => new()
    {
        Text = text,
        FontFamily = TypeScale.UiFont,
        FontSize = TypeScale.Scaled(size),
        FontWeight = new Windows.UI.Text.FontWeight { Weight = weight },
        Foreground = new SolidColorBrush(color),
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
    };
}
