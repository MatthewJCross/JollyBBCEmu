using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;

namespace JollyBBCEmu.Services
{
    public static class LogViewer
    {
        public static void Show(Window owner)
        {
            var window = new Window
            {
                Owner = owner,
                Title = "Application log",
                Width = 800,
                Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.None,
                Background = owner.Background,
                Foreground = owner.Foreground
            };

            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = 34,
                GlassFrameThickness = new Thickness(0)
            });
            var panel = new DockPanel();
            var heading = new TextBlock
            {
                Text = "Application log",
                Height = 34,
                Padding = new Thickness(10)
            };

            DockPanel.SetDock(heading, Dock.Top);
            panel.Children.Add(heading);
            var close = new Button
            {
                Content = "Close",
                IsCancel = true
            };

            DockPanel.SetDock(close, Dock.Bottom);
            panel.Children.Add(close);
            var text = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };

            try
            {
                var path = Path.Combine(Logger.DirectoryPath, $"{DateTime.Today:yyyy-MM-dd}.log");
                text.Text = File.Exists(path) ? File.ReadAllText(path) : "No log entries today.";
            }
            catch (Exception ex)
            {
                text.Text = ex.Message;
            }

            panel.Children.Add(text);
            window.Content = panel;
            window.ShowDialog();
        }
    }
}

