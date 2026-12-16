using System.Windows;

namespace JollyBBCEmu.Services
{
    public static class ExceptionService
    {
        public static void Attach(Application app)
        {
            app.DispatcherUnhandledException += (_, e) => Report(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject.ToString()));
            TaskScheduler.UnobservedTaskException += (_, e) => Report(e.Exception);
        }

        private static void Report(Exception exception)
        {
            Logger.Fatal("Unhandled exception", exception);
        }
    }
}
