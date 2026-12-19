using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Barcraft.Core;

/// <summary>
/// Loads sharp icons through the shell (IShellItemImageFactory): the shell picks the best image
/// from the icon file for the exact pixel size, for programs, files, folders and Store apps.
/// Must be used on the UI thread. Results are cached.
/// </summary>
public static class IconLoader
{
    static readonly Dictionary<string, ImageSource?> cache = new(StringComparer.OrdinalIgnoreCase);

    public static void ClearCache() => cache.Clear();

    /// <param name="parsingName">File path, folder, "shell:AppsFolder\&lt;AppID&gt;", …</param>
    /// <param name="pixelSize">Size in physical pixels (icon size × display scale).</param>
    public static ImageSource? Get(string parsingName, int pixelSize)
    {
        if (string.IsNullOrWhiteSpace(parsingName)) return null;
        string key = parsingName + "|" + pixelSize;
        if (cache.TryGetValue(key, out ImageSource? hit)) return hit;
        ImageSource? img = null;
        try { img = Load(parsingName, pixelSize); } catch { }
        cache[key] = img;
        return img;
    }

    /// <summary>Icon for a pinned entry: resolves bare program names like "explorer.exe".</summary>
    public static ImageSource? ForTarget(string target, int pixelSize)
    {
        if (target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
            return Get(@"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", pixelSize);
        return Get(Launcher.ResolvePath(target) ?? target, pixelSize);
    }

    static ImageSource? Load(string name, int size)
    {
        Guid iid = Native.IID_IShellItemImageFactory;
        Native.SHCreateItemFromParsingName(name, IntPtr.Zero, ref iid, out Native.IShellItemImageFactory factory);
        try
        {
            if (factory.GetImage(new Native.SIZE(size, size), Native.SIIGBF_ICONONLY | Native.SIIGBF_BIGGERSIZEOK, out IntPtr hbm) != 0 || hbm == IntPtr.Zero)
                return null;
            try { return ToBitmap(hbm, size); }
            finally { Native.DeleteObject(hbm); }
        }
        finally { Marshal.ReleaseComObject(factory); }
    }

    static WriteableBitmap? ToBitmap(IntPtr hbm, int size)
    {
        if (Native.GetObject(hbm, Marshal.SizeOf<Native.BITMAP>(), out Native.BITMAP info) == 0) return null;
        int w = info.bmWidth, h = Math.Abs(info.bmHeight);
        if (w <= 0 || h <= 0) return null;

        var bmi = new Native.BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<Native.BITMAPINFOHEADER>(),
            biWidth = w,
            biHeight = -h, // top-down
            biPlanes = 1,
            biBitCount = 32,
        };
        byte[] px = new byte[w * h * 4];
        IntPtr dc = Native.GetDC(IntPtr.Zero);
        try { if (Native.GetDIBits(dc, hbm, 0, (uint)h, px, ref bmi, 0) == 0) return null; }
        finally { Native.ReleaseDC(IntPtr.Zero, dc); }

        // The shell sometimes hands out straight (not premultiplied) alpha, and old icons without
        // any alpha. WriteableBitmap wants premultiplied BGRA.
        bool anyAlpha = false, straight = false;
        for (int i = 0; i < px.Length; i += 4)
        {
            byte a = px[i + 3];
            if (a != 0) anyAlpha = true;
            if (px[i] > a || px[i + 1] > a || px[i + 2] > a) straight = true;
        }
        for (int i = 0; i < px.Length; i += 4)
        {
            if (!anyAlpha) { px[i + 3] = 255; continue; }
            if (!straight) continue;
            int a = px[i + 3];
            px[i] = (byte)(px[i] * a / 255);
            px[i + 1] = (byte)(px[i + 1] * a / 255);
            px[i + 2] = (byte)(px[i + 2] * a / 255);
        }

        var bmp = new WriteableBitmap(w, h);
        using (Stream s = bmp.PixelBuffer.AsStream()) s.Write(px, 0, px.Length);
        bmp.Invalidate();
        return bmp;
    }
}
