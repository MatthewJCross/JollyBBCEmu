using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Media;

namespace JollyBBCEmu.Services
{
    public static class DialogService
    {
        public static bool Show(string title, string message, bool confirm = false)
        {
            return Application.Current.Dispatcher.Invoke(() =>
            {
                var window = new Window
                {
                    Title = title,
                    Width = 480,
                    SizeToContent = SizeToContent.Height,
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    Background = new SolidColorBrush(Color.FromRgb(16, 21, 28)),
                    Foreground = Brushes.White,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    ShowInTaskbar = false
                };

                if (Application.Current.MainWindow is Window owner && owner.IsVisible)
                {
                    window.Owner = owner;
                }

                WindowChrome.SetWindowChrome(window, new WindowChrome
                {
                    CaptionHeight = 34,
                    GlassFrameThickness = new Thickness(0)
                });
                var panel = new StackPanel();
                panel.Children.Add(new TextBlock
                {
                    Text = title,
                    Height = 34,
                    Padding = new Thickness(12, 6, 0, 0),
                    Background = (Brush)Application.Current.FindResource("PanelBrush")
                });
                panel.Children.Add(new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(16)
                });
                var buttons = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(12)
                };

                var ok = new Button
                {
                    Content = confirm ? "Yes" : "OK",
                    IsDefault = true,
                    MinWidth = 80
                };

                ok.Click += (_, _) => window.DialogResult = true;
                buttons.Children.Add(ok);
                var cancel = new Button
                {
                    Content = confirm ? "No" : "Close",
                    IsCancel = true,
                    MinWidth = 80
                };

                buttons.Children.Add(cancel);
                panel.Children.Add(buttons);
                window.Content = panel;
                return window.ShowDialog() == true;
            });
        }

        public static bool Confirm(string message) => Show("Confirmation", message, true);

        public static void ShowInformation(string message) => Show("Information", message);

        public static void ShowWarning(string message) => Show("Warning", message);

        public static void ShowError(string message) => Show("Error", message);
    }
}
