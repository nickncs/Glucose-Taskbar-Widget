using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GlucoseTaskbarWidget.Windows;

internal static class NativeWindowTheme
{
    public static void ApplyDarkTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        var enabled = 1;
        // Windows 10 used attribute 19 on earlier builds; supported newer builds
        // use 20. Unsupported attributes return an HRESULT and leave native chrome.
        if (DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int)) < 0)
            DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));

        // Windows 11 supports explicit caption/text colours. COLORREF is 0x00BBGGRR.
        var caption = 35 | (42 << 8) | (55 << 16);
        var text = 255 | (255 << 8) | (255 << 16);
        DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);
}
