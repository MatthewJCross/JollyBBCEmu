using System.Windows;

namespace JollyBBCEmu.Services
{
    public sealed class WindowSettings
    {
        public double Width { get; set; } = 1100;
        public double Height { get; set; } = 860;
        public double Left { get; set; }
        public double Top { get; set; }
        public bool Maximized { get; set; }
        public bool Saved { get; set; }
    }

    public static class WindowStateService
    {
        public static void Attach(Window window)
        {
            var service = new SettingsService<WindowSettings>();
            var state = service.Load();
            if (state.Saved && double.IsFinite(state.Width) && double.IsFinite(state.Height) && double.IsFinite(state.Left) && double.IsFinite(state.Top))
            {
                var area = SystemParameters.WorkArea;
                window.Width = Math.Clamp(state.Width, window.MinWidth, Math.Max(window.MinWidth, area.Width));
                window.Height = Math.Clamp(state.Height, window.MinHeight, Math.Max(window.MinHeight, area.Height));
                window.Left = Math.Clamp(state.Left, area.Left, Math.Max(area.Left, area.Right - window.Width));
                window.Top = Math.Clamp(state.Top, area.Top, Math.Max(area.Top, area.Bottom - window.Height));
                window.WindowState = state.Maximized ? WindowState.Maximized : WindowState.Normal;
            }

            window.Closing += (_, _) =>
            {
                var bounds = window.RestoreBounds;
                try
                {
                    service.Save(new WindowSettings
                    {
                        Width = bounds.Width,
                        Height = bounds.Height,
                        Left = bounds.Left,
                        Top = bounds.Top,
                        Maximized = window.WindowState == WindowState.Maximized,
                        Saved = true
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            };
        }
    }
}
