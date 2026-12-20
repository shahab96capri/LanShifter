using System;
using System.Windows;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace LanShifter
{
    /// <summary>Screen geometry for the floating widgets, per monitor and in WPF units, so they stay visible with any scaling.</summary>
    internal static class WidgetPlacement
    {
        /// <summary>The work area (screen minus taskbar) of the monitor at a point, in the window's device-independent units.</summary>
        public static Rect WorkAreaAt(Visual window, Point dip)
        {
            double sx = 1, sy = 1;
            try
            {
                var dpi = VisualTreeHelper.GetDpi(window);
                sx = dpi.DpiScaleX;
                sy = dpi.DpiScaleY;
            }
            catch (Exception)
            {
                // Not yet shown: assume 100 %.
            }
            var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)(dip.X * sx), (int)(dip.Y * sy)));
            var wa = screen.WorkingArea;
            return new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy);
        }

        /// <summary>Moves a rectangle the least distance needed to lie inside an area.</summary>
        public static Point Clamp(Rect r, Rect area)
        {
            double x = Math.Max(area.Left, Math.Min(r.Left, area.Right - r.Width));
            double y = Math.Max(area.Top, Math.Min(r.Top, area.Bottom - r.Height));
            return new Point(x, y);
        }
    }
}
