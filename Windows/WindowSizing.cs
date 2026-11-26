using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace GlucoseTaskbarWidget.Windows;

internal static class WindowSizing
{
    public static Rect WorkingArea(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return SystemParameters.WorkArea;
        var area = Forms.Screen.FromHandle(handle).WorkingArea;
        var transform = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        return new Rect(transform.Transform(new Point(area.Left, area.Top)),
            transform.Transform(new Point(area.Right, area.Bottom)));
    }
}
