using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace JollyBBCEmu
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            VersionText.Text = $"Version {typeof(AboutWindow).Assembly.GetName().Version?.ToString(3)}";
            FrameworkText.Text = $"Framework: {RuntimeInformation.FrameworkDescription} / WPF";
            ArchitectureText.Text = $"Architecture: {RuntimeInformation.ProcessArchitecture}";
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
