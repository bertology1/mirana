using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GameAtlas.App.Services;
using GameAtlas.Core.Diagnostics;
using GameAtlas.Core.Models;
using GameAtlas.Core.Navigation;

namespace GameAtlas.App;

/// <summary>
/// #227: --demo --font-check (CI). For Famicom, Bitcount and Easy-read text in turn, opens Home, Library, Apps, For You,
/// Settings, both drawers, Game options and a toast, and lists every visible text not drawn in the style's own fonts
/// (icon fonts aside). The list goes to LocalState\font-check.txt, ending "RESULT: n"; then Game Atlas closes.
/// Nothing is saved: the style is applied for the check only. #235: first, before any switch, the style saved in
/// settings.json (CI writes Famicom there) must be the one drawn on Home, Library, Apps and Settings at start.
/// </summary>
public sealed partial class MainWindow
{
    private static bool IsFontCheck =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--font-check", StringComparison.OrdinalIgnoreCase));

    private static readonly string[] IconFonts = ["Segoe Fluent Icons", "Segoe MDL2 Assets", "Segoe UI Symbol", "Segoe UI Emoji"];

    private async Task RunFontCheckAsync()
    {
        var report = new StringBuilder();
        var misses = 0;
        try
        {
            // #235: the saved style, as start-up applied it. Home is checked as it opened, before Show restyles it.
            var saved = FontStyles.Effective(_settings.FontStyle, _settings.EasyReadText);
            await Task.Delay(1500);
            if (TypeScale.Current != saved)
            {
                report.AppendLine($"At start | Settings | font style | \"{saved.Name} was saved\" | {TypeScale.Current.Name} is drawn");
                misses++;
            }
            misses += Check(report, $"At start ({saved.Name})", "Home");
            foreach (var (screen, view) in new (string, IInputView)[] { ("Library", Library), ("Apps", Apps), ("Settings", Settings) })
            {
                Show(view);
                await Task.Delay(900);
                misses += Check(report, $"At start ({saved.Name})", screen);
            }
            foreach (var (id, easyRead, name) in new[] { (FontStyleId.Famicom, false, "Famicom"), (FontStyleId.Bitcount, false, "Bitcount"), (FontStyleId.Atlas, true, "Easy-read text") })
            {
                TypeScale.SetStyle(id, easyRead);
                await Task.Delay(500);
                foreach (var (screen, view) in new (string, IInputView)[] { ("Home", Home), ("Library", Library), ("Apps", Apps), ("For You", Analytics), ("Settings", Settings) })
                {
                    Show(view);
                    await Task.Delay(900);
                    misses += Check(report, name, screen);
                }
                Show(Home);
                await Task.Delay(500);
                foreach (var (screen, side) in new[] { ("Device drawer", DrawerSide.Left), ("Game drawer", DrawerSide.Right) })
                {
                    _drawers.Toggle(side);
                    await Task.Delay(900);
                    misses += Check(report, name, screen);
                    CloseDrawers();
                    await Task.Delay(400);
                }
                if (AllGames.FirstOrDefault() is { } game)
                {
                    OpenGameOptions(game);
                    await Task.Delay(900);
                    misses += Check(report, name, "Game options");
                    CloseGameOptions();
                    await Task.Delay(400);
                }
                ShowToast("Font check");
                await Task.Delay(700);
                misses += Check(report, name, "Toast");
            }
        }
        catch (Exception ex)
        {
            report.AppendLine($"ERROR: the check stopped: {ex.GetType().Name}: {ex.Message}");
            misses++;
        }
        report.AppendLine($"RESULT: {misses}");
        try { File.WriteAllText(Path.Combine(_services.DataDir, "font-check.txt"), report.ToString()); }
        catch (Exception ex) { CrashLog.Note("Font check", ex.Message); }
        Close();
    }

    /// <summary>Every visible text in the window and its popups not in the current style's fonts; one line each.</summary>
    private int Check(StringBuilder report, string style, string screen)
    {
        var allowed = new[] { TypeScale.UiFont.Source, TypeScale.TitleFont.Source };
        var found = 0;
        void Visit(DependencyObject node, string path)
        {
            if (node is UIElement { Visibility: Visibility.Collapsed } or UIElement { Opacity: 0 }) return;
            var (text, family) = node switch
            {
                TextBlock t => (t.Text, t.FontFamily?.Source),
                RichTextBlock r => (string.Concat(r.Blocks.OfType<Microsoft.UI.Xaml.Documents.Paragraph>().SelectMany(p => p.Inlines)
                    .OfType<Microsoft.UI.Xaml.Documents.Run>().Select(x => x.Text)), r.FontFamily?.Source),
                TextBox b => (b.Text, b.FontFamily?.Source),
                _ => (null, null),
            };
            if (!string.IsNullOrWhiteSpace(text) && family is not null && !allowed.Contains(family)
                && !IconFonts.Any(f => family.Contains(f, StringComparison.OrdinalIgnoreCase)))
            {
                found++;
                var shown = text.Length > 40 ? text[..40] + "…" : text;
                report.AppendLine($"{style} | {screen} | {path} | \"{shown.ReplaceLineEndings(" ")}\" | {family}");
            }
            var name = node is FrameworkElement { Name: { Length: > 0 } n } ? n : node.GetType().Name;
            var here = path.Length == 0 ? name : node is FrameworkElement { Name.Length: > 0 } || node is UserControl ? $"{path} › {name}" : path;
            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++) Visit(VisualTreeHelper.GetChild(node, i), here);
        }
        Visit(Shell, "");
        if (Shell.XamlRoot is { } root)
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root))
                if (popup.Child is { } child) Visit(child, "Popup");
        return found;
    }
}
