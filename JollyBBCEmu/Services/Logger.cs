using System.IO;

namespace JollyBBCEmu.Services
{
    public enum LogLevel { Debug, Information, Warning, Error, Fatal }

    public static class Logger
    {
        private static readonly object Gate = new();
        public static LogLevel MinimumLevel { get; set; } = LogLevel.Information;
        public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JollyBBCEmu", "Logs");

        public static void Write(LogLevel level, string message, Exception? exception = null)
        {
            if ((int)level < (int)MinimumLevel)
            {
                return;
            }

            string line = $"{DateTimeOffset.Now:O} [{level}] {message} {exception}";
            System.Diagnostics.Debug.WriteLine(line);
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(DirectoryPath);
                    string path = Path.Combine(DirectoryPath, $"{DateTime.Today:yyyy-MM-dd}.log");
                    if (File.Exists(path) && new FileInfo(path).Length > 5_000_000)
                    {
                        File.Move(path, path + "." + Guid.NewGuid().ToString("N"));
                    }

                    File.AppendAllText(path, line + Environment.NewLine);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            }
        }

        public static void Debug(string message) => Write(LogLevel.Debug, message);

        public static void Info(string message) => Write(LogLevel.Information, message);

        public static void Warning(string message) => Write(LogLevel.Warning, message);

        public static void Error(string message, Exception? ex = null) => Write(LogLevel.Error, message, ex);

        public static void Fatal(string message, Exception? ex = null) => Write(LogLevel.Fatal, message, ex);
    }
}
