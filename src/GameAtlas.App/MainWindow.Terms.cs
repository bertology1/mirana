using GameAtlas.App.Services;
using GameAtlas.Core.Services;
using GameAtlas.Core.Terms;
using Microsoft.UI.Xaml;

namespace GameAtlas.App;

/// <summary>
/// #261: the Beta Terms, agreed to once on first launch, before Home. Until then nothing else takes input, and the
/// start-up work that changes things (Lossless Scaling, crash reports, sync) waits. B quits; it shows again next time.
/// </summary>
public sealed partial class MainWindow
{
    private TaskCompletionSource? _termsAgreed;
    private bool _termsDemo;

    private bool TermsOpen => Terms.Visibility == Visibility.Visible;

    private void InitTerms()
    {
        Terms.Sound += sound => _services.Sounds.Play(sound);
        Terms.Accepted += () => _ = AcceptTermsAsync();
        Terms.QuitRequested += () =>
        {
            CrashLog.Note("Terms", "Quit without agreeing; shown again next time");
            _services.Sounds.Play(UiSound.Back);
            Application.Current.Exit();
        };
    }

    /// <summary>
    /// #289: at start, before the screen is decided: notes where the agreement was found, and puts it back from the
    /// marker if the settings file lost it (the screen showed again after a restart).
    /// </summary>
    private void RestoreTermsConsent()
    {
        if (IsDemo) return;
        var markerAt = OnceMarker.ShownAt(_services.DataDir, OnceMarker.BetaTerms);
        var agreed = !BetaTerms.NeedsConsent(_settings);
        var (_, restore, why) = OnceMarker.Decide(agreed, markerAt);
        CrashLog.Note("Terms", $"Loaded: {(agreed ? $"agreed to {_settings.TermsAcceptedVersion}" : "not agreed in settings")}; {why}");
        if (agreed && markerAt is null) // agreed on a build without the marker: keep it now
            OnceMarker.Set(_services.DataDir, OnceMarker.BetaTerms, _settings.TermsAcceptedAt ?? DateTimeOffset.UtcNow);
        if (restore)
        {
            _settings = BetaTerms.Restore(_settings, markerAt);
            _ = _services.Settings.SaveAsync(_settings).ContinueWith(t => CrashLog.Write("Saving settings", t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        }
    }

    /// <summary>Shows the screen if the player hasn't agreed yet; the task ends when they agree.</summary>
    private Task AskForTermsAsync(bool demo = false)
    {
        if (!demo && !BetaTerms.NeedsConsent(_settings)) return Task.CompletedTask;
        _termsDemo = demo;
        _termsAgreed = new TaskCompletionSource();
        CloseDrawers();
        Terms.Visibility = Visibility.Visible;
        Terms.OnShown();
        TypeScale.Sync(Terms, force: true);
        CrashReporter.Add("view", "Terms");
        CrashLog.Note("Terms", demo ? "Shown (demo)" : "First run: Beta Terms shown");
        return _termsAgreed.Task;
    }

    private async Task AcceptTermsAsync()
    {
        _services.Sounds.Play(UiSound.Confirm);
        if (!_termsDemo)
        {
            var crash = Terms.CrashReportsAnswer;
            // #289: a marker beside settings.json first, so a settings file that later loses the answer gets it back.
            var marked = OnceMarker.Set(_services.DataDir, OnceMarker.BetaTerms, DateTimeOffset.UtcNow);
            if (!marked) CrashLog.Note("Terms", "The agreement marker couldn't be written");
            await ChangeSettingsAsync(BetaTerms.Accept(_settings, DateTimeOffset.UtcNow, SystemIntegration.FullVersion.ToString(), crash));
            CrashLog.Note("Terms", $"Agreed to {BetaTerms.Version}; crash reports {(crash is null ? "not asked" : crash.Value ? "on" : "off")}");
        }
        Terms.Visibility = Visibility.Collapsed;
        Shell.Focus(FocusState.Programmatic);
        _current.OnShown();
        _termsAgreed?.TrySetResult();
    }
}
