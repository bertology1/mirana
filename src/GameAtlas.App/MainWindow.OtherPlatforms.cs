using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using GameAtlas.App.Services;
using GameAtlas.Core.Models;
using GameAtlas.Core.OtherPlatforms;
using GameAtlas.Core.Services;

namespace GameAtlas.App;

/// <summary>
/// Other platforms (#306–#308): Settings › Other platforms and Add launcher, launcher options, and starting games
/// with the program the user installed (the disc last played, a missing file explained).
/// </summary>
public sealed partial class MainWindow
{
    private void SetupOtherPlatforms()
    {
        Settings.AddLauncherRequested += (launcher, findProgram) =>
        {
            AddLauncherPage.Start(launcher, findProgram);
            Open(AddLauncherPage);
        };
        Settings.RescanLauncherRequested += launcher => _ = RescanAsync(launcher);
        Settings.LauncherOptionsRequested += launcher => _ = LauncherOptionsAsync(launcher);
        AddLauncherPage.BackRequested += GoBack;
        AddLauncherPage.Confirm = (title, text, primary) => ConfirmAsync(title, text, primary);
        AddLauncherPage.EditText = PromptTextAsync;
        ArtPicker.EditText = PromptTextAsync; // #332: Wrong game? › Description
        ArtPicker.SynopsisChanged += () => Home.RefreshSynopsis();
        AddLauncherPage.BringToFront = BringToFront;
        AddLauncherPage.Added += launcher => _ = SaveLauncherAsync(launcher);
        ChooseDisc.Sound += sound => _services.Sounds.Play(sound);
        GameOptions.ChooseDiscRequested += game => _ = ChooseDiscAsync(game);
    }

    /// <summary>
    /// Choose disc (#308): from Game options, and since #323 from A on a game with several discs. The last disc played is
    /// highlighted; A plays the disc picked (and remembers it), B closes.
    /// </summary>
    private async Task ChooseDiscAsync(Game game)
    {
        if (ChooseDisc.IsOpen || game.Other is not { HasSeveralDiscs: true }) return;
        var disc = await ChooseDisc.AskAsync(game, OtherPlatformsLibrary.DiscToPlay(game, _settings.LastDisc));
        if (disc is not { } d) return;
        CloseGameOptions();
        PlayDisc(game, d);
    }

    /// <summary>"Scan and add": the launcher is saved (only now, #306), then the Library sync scans its folder.</summary>
    private async Task SaveLauncherAsync(Launcher launcher)
    {
        var list = _settings.Launchers.ToList();
        var at = list.FindIndex(l => l.Id == launcher.Id);
        if (at >= 0) list[at] = launcher; else list.Add(launcher);
        CrashLog.Note("Other platforms", $"{(at >= 0 ? "Edited" : "Added")} launcher: {launcher.Platform}, {launcher.FileTypes.Count} file types");
        await ChangeSettingsAsync(_settings with { Launchers = list });
        GoBack();
        await RescanAsync(launcher);
    }

    /// <summary>Rescan (#306): the Library sync, which scans every launcher's folder; then the launcher's count.</summary>
    private async Task RescanAsync(Launcher launcher)
    {
        // A sync already running started before this launcher changed: wait for it, then scan again.
        for (var i = 0; _syncing && i < 240; i++) await Task.Delay(500);
        await SyncAsync(announce: false);
        var (count, missing) = OtherPlatformsLibrary.Counts(launcher.Id, _services.Library.Current.Games);
        ShowToast($"{launcher.Platform}: {(count == 1 ? "1 game" : $"{count} games")}{(missing > 0 ? $" · {missing} missing" : "")}");
    }

    /// <summary>X on a launcher (#306): Edit, Rescan or Remove. Removing asks first; the game files stay where they are.</summary>
    private async Task LauncherOptionsAsync(Launcher launcher)
    {
        if (_dialog is not null) return;
        var choice = "";
        var panel = new StackPanel { Spacing = 8, MinWidth = 380 };
        panel.Children.Add(new TextBlock { Text = launcher.Folder, TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var (key, label) in new[] { ("edit", "Edit"), ("rescan", "Rescan"), ("remove", "Remove") })
        {
            var button = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 10, 16, 10) };
            button.Click += (_, _) => { choice = key; _dialog?.Hide(); };
            panel.Children.Add(button);
        }
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = $"{launcher.Platform} · Opens with {launcher.ProgramName}",
            Content = panel,
            CloseButtonText = "Cancel",
        };
        panel.Loaded += (_, _) => (panel.Children[1] as Control)?.Focus(FocusState.Programmatic);
        try { await _dialog.ShowAsync(); }
        catch (Exception ex) { CrashLog.Write("Launcher options", ex); }
        finally
        {
            _dialog = null;
            Shell.Focus(FocusState.Programmatic);
        }
        switch (choice)
        {
            case "edit":
                AddLauncherPage.Start(launcher);
                Open(AddLauncherPage);
                break;
            case "rescan":
                await RescanAsync(launcher);
                break;
            case "remove":
                var (count, _) = OtherPlatformsLibrary.Counts(launcher.Id, _services.Library.Current.Games);
                if (!await ConfirmAsync("Remove this launcher?",
                        $"Its {(count == 1 ? "game leaves" : $"{count} games leave")} the Library. The program and the game files stay where they are.", "Remove"))
                    return;
                await ChangeSettingsAsync(_settings with
                {
                    Launchers = _settings.Launchers.Where(l => l.Id != launcher.Id).ToList(),
                    LastDisc = _settings.LastDisc.Where(kv => OtherPlatformsLibrary.LauncherIdOf(kv.Key) != launcher.Id).ToDictionary(kv => kv.Key, kv => kv.Value),
                });
                CrashLog.Note("Other platforms", "Removed a launcher");
                await SyncAsync(announce: false);
                ShowToast($"Removed {launcher.Platform} · Opens with {launcher.ProgramName}");
                break;
        }
    }

    /// <summary>A line of text with the keyboard (Add launcher › Launch options › Command line).</summary>
    private async Task<string?> PromptTextAsync(string title, string help, string value)
    {
        if (_dialog is not null) return null;
        var box = new TextBox { Text = value, Width = 520, AcceptsReturn = false };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, MaxWidth = 520 });
        panel.Children.Add(box);
        _dialog = new ContentDialog
        {
            XamlRoot = Shell.XamlRoot,
            Title = title,
            Content = panel,
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        box.Loaded += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectionStart = box.Text.Length; };
        try { return await _dialog.ShowAsync() == ContentDialogResult.Primary ? box.Text : null; }
        catch (Exception) { return null; }
        finally
        {
            _dialog = null;
            Shell.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>
    /// #307/#308: the game as it starts: the disc last played (Disc 1 the first time). Null when it can't start (its file
    /// or program is missing): A then says where the file was expected and offers Rescan.
    /// </summary>
    private Game? PrepareOtherLaunch(Game game)
    {
        if (game.Other is not { } o) return game;
        if (!o.CanStart)
        {
            _ = MissingGameAsync(game);
            return null;
        }
        // #323: a game with several discs is one tile; A asks which disc, with the last one played highlighted.
        var picked = _discPicked is { } p && p.Id == game.Id ? p.Disc : (int?)null;
        _discPicked = null;
        if (o.HasSeveralDiscs && picked is null)
        {
            _ = ChooseDiscAsync(game);
            return null;
        }
        return OtherPlatformsLibrary.WithDisc(game, picked ?? OtherPlatformsLibrary.DiscToPlay(game, _settings.LastDisc));
    }

    /// <summary>The disc just chosen in the Choose disc dialog, for the launch it starts (#323).</summary>
    private (string Id, int Disc)? _discPicked;

    /// <summary>
    /// #319: an Other platforms game starts its program directly, exactly as the Test launch does (the shell start that
    /// other games use didn't open them). The command goes in the log, and a program that closes straight away with an
    /// error says so instead of leaving the splash up.
    /// </summary>
    private async Task StartOtherAsync(Game game, ExeLaunch launch)
    {
        var command = TestLaunch.CommandLine(launch.Path, launch.Arguments);
        CrashLog.Note("Other platforms", $"Launch: {command} (in {launch.WorkingDirectory})");
        var process = await Task.Run(() => GameLauncher.StartDirect(launch));
        if (process is null)
        {
            CrashLog.Note("Other platforms", "Launch: started as administrator through Windows");
            return;
        }
        _launch?.AddStarted(process.Id); // #369
        _ = WatchOtherAsync(game, process);
    }

    private async Task WatchOtherAsync(Game game, System.Diagnostics.Process process)
    {
        using (process)
        {
            bool exited;
            int? code = null;
            try
            {
                using var settle = new CancellationTokenSource(TestLaunch.Settle);
                await process.WaitForExitAsync(settle.Token);
                exited = true;
                code = process.ExitCode;
            }
            catch (OperationCanceledException) { exited = false; }
            catch (Exception ex) { CrashLog.Write("Other platforms launch wait", ex); return; }
            CrashLog.Note("Other platforms", exited ? $"Launch: {game.Title}: the program closed after a moment (exit {code})" : $"Launch: {game.Title}: running");
            // #322: a program that closed by itself and isn't set up (no system files) says so, whatever its exit code.
            string? setup = null;
            if (exited && game.Other is { } o)
            {
                try { setup = ProgramSetup.FailureHint(o.ProgramName, ProgramSetup.Check(o.ProgramPath, ProgramSetup.Real()), fromLibrary: true); }
                catch (Exception) { }
            }
            if ((setup ?? OtherPlatformsLibrary.ClosedStraightAway(game, exited, code)) is not { } message) return;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (Splash.Visibility == Visibility.Visible) ShowLaunchError(message);
                else ShowToast(message);
            });
        }
    }

    /// <summary>A on a dimmed game (#307): where its file was expected; Rescan, or Find it for a missing program.</summary>
    private async Task MissingGameAsync(Game game)
    {
        _services.Sounds.Play(UiSound.Bump);
        var programGone = game.Other?.ProgramMissing == true;
        if (game.Other is { IsAdded: true }) // #339: Program not found · Find it
        {
            if (await ConfirmAsync("Program not found", OtherPlatformsLibrary.MissingMessage(game), "Find it", "Close"))
                EditAddedGame(game, findProgram: true);
            return;
        }
        var launcher = _settings.Launchers.FirstOrDefault(l => l.Id == game.Other?.LauncherId);
        if (!await ConfirmAsync(programGone ? "Program not found" : "Game files not found", OtherPlatformsLibrary.MissingMessage(game),
                programGone ? "Find it" : "Rescan", "Close"))
            return;
        if (programGone && launcher is not null)
        {
            AddLauncherPage.Start(launcher, findProgram: true);
            Open(AddLauncherPage);
        }
        else if (launcher is not null) await RescanAsync(launcher);
        else await SyncAsync(announce: true);
    }

    /// <summary>Game options › Choose disc (#308): A plays that disc and remembers it for next time.</summary>
    private async void PlayDisc(Game game, int disc)
    {
        if (game.Other is not { } o || disc < 0 || disc >= o.Discs.Count) return;
        var last = new Dictionary<string, int>(_settings.LastDisc) { [game.Id] = disc };
        await ChangeSettingsAsync(_settings with { LastDisc = last });
        _discPicked = (game.Id, disc);
        Launch(game);
    }
}
