using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

namespace GameAtlas.App.Controls;

/// <summary>
/// #355: a soft shadow under a line of text (the top bar's battery and time), cast from the text's own shape so it
/// stays readable over bright art. The shadow lives on an empty canvas behind the text in the same grid cell.
/// Cosmetic only: if it can't be made, the text shows without it.
/// </summary>
public static class TextShadow
{
    public static void Attach(TextBlock text, Canvas host, float blur = 8, float opacity = 0.7f)
    {
        try
        {
            var c = ElementCompositionPreview.GetElementVisual(host).Compositor;
            var sprite = c.CreateSpriteVisual();
            var shadow = c.CreateDropShadow();
            shadow.BlurRadius = blur;
            shadow.Opacity = opacity;
            shadow.Color = Colors.Black;
            shadow.Offset = new Vector3(0, 1, 0);
            sprite.Shadow = shadow;
            ElementCompositionPreview.SetElementChildVisual(host, sprite);
            void Update()
            {
                shadow.Mask = text.GetAlphaMask(); // follows the text as it changes
                sprite.Size = new Vector2((float)text.ActualWidth, (float)text.ActualHeight);
                sprite.Offset = new Vector3((float)text.ActualOffset.X, (float)text.ActualOffset.Y, 0);
            }
            text.SizeChanged += (_, _) => Update();
            text.Loaded += (_, _) => Update();
        }
        catch (Exception ex) { Services.CrashLog.Write("Text shadow", ex); }
    }
}
