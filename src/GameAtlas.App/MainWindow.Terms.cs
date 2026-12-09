using GameAtlas.App.Services;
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
            await ChangeSettingsAsync(BetaTerms.Accept(_settings, DateTimeOffset.UtcNow, SystemIntegration.FullVersion.ToString(), crash));
            CrashLog.Note("Terms", $"Agreed to {BetaTerms.Version}; crash reports {(crash is null ? "not asked" : crash.Value ? "on" : "off")}");
        }
        Terms.Visibility = Visibility.Collapsed;
        Shell.Focus(FocusState.Programmatic);
        _current.OnShown();
        _termsAgreed?.TrySetResult();
    }
}
