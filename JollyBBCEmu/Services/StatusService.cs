using System.Windows;

namespace JollyBBCEmu.Services
{
    public static class StatusService
    {
        public static event Action<string, double?>? Changed;

        public static void SetStatus(string message, double? progress = null)
        {
            var dispatcher = Application.Current.Dispatcher;
            void Publish() => Changed?.Invoke(message, progress is double value ? Math.Clamp(value, 0, 100) : null);
            if (dispatcher.CheckAccess())
            {
                Publish();
            }
            else
            {
                dispatcher.BeginInvoke((Action)Publish);
            }
        }
    }
}
