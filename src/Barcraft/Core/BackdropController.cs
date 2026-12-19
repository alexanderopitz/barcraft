using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using WinRT;

namespace Barcraft.Core;

/// <summary>
/// Acrylic or Mica behind a window that stays "active" even when the window has no focus.
/// The built-in backdrops turn flat when their window is inactive, and a bar is almost never
/// the active window.
/// </summary>
public sealed class BackdropController : IDisposable
{
    readonly Window window;
    readonly SystemBackdropConfiguration config = new() { IsInputActive = true };
    DesktopAcrylicController? acrylic;
    MicaController? mica;

    public BackdropController(Window window) => this.window = window;

    /// <returns>False if the backdrop is not supported (then the caller shows a solid color).</returns>
    public bool Apply(BarBackdrop kind, ElementTheme theme)
    {
        config.Theme = theme switch
        {
            ElementTheme.Dark => SystemBackdropTheme.Dark,
            ElementTheme.Light => SystemBackdropTheme.Light,
            _ => SystemBackdropTheme.Default,
        };
        if (kind == BarBackdrop.Acrylic && acrylic != null) return true;
        if (kind == BarBackdrop.Mica && mica != null) return true;

        Release();
        var target = window.As<ICompositionSupportsSystemBackdrop>();
        switch (kind)
        {
            case BarBackdrop.Acrylic when DesktopAcrylicController.IsSupported():
                acrylic = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Base };
                acrylic.AddSystemBackdropTarget(target);
                acrylic.SetSystemBackdropConfiguration(config);
                return true;
            case BarBackdrop.Mica when MicaController.IsSupported():
                mica = new MicaController { Kind = MicaKind.BaseAlt };
                mica.AddSystemBackdropTarget(target);
                mica.SetSystemBackdropConfiguration(config);
                return true;
            default:
                return false;
        }
    }

    void Release()
    {
        acrylic?.Dispose();
        acrylic = null;
        mica?.Dispose();
        mica = null;
    }

    public void Dispose() => Release();
}
