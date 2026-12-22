using GameAtlas.App.Services;
using GameAtlas.App.Views;
using GameAtlas.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace GameAtlas.App;

/// <summary>The yes/no dialog every page shares, and the swipe from the right edge that opens Game options.</summary>
public sealed partial class MainWindow
{
    private Game? _lastLaunched;

    private async Task<bool> ConfirmAsync(string title, string text, string primary, string close = "Cancel")
    {
        if (_dialog is not null) return false;
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            PrimaryButtonText = primary,
            CloseButtonText = close,
            DefaultButton = ContentDialogButton.Close,
        };
        try { return await _dialog.ShowAsync() == ContentDialogResult.Primary; }
        catch (Exception) { return false; }
        finally
        {
            _dialog = null;
            Shell.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>Touch: a swipe in from the right edge opens Game options for the highlighted game, as X does.</summary>
    private void Edge_ManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        if (_launching || e.Cumulative.Translation.X >= -40) return;
        if ((_current switch { HomeView => Home.Selected, LibraryView => Library.Selected, _ => null }) is not { } game) return;
        _services.Sounds.Play(UiSound.Open);
        OpenGameOptions(game);
    }
}
