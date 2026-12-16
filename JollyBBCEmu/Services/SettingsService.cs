using System.IO;
using System.Text.Json;

namespace JollyBBCEmu.Services
{
    public sealed class SettingsService<T> where T : class, new()
    {
        private readonly object _gate = new();
        private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JollyBBCEmu", typeof(T).Name + ".json");

        public T Load()
        {
            lock (_gate)
            {
                try
                {
                    return File.Exists(_path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(_path)) ?? new T() : new T();
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    return new T();
                }
            }
        }

        public void Save(T value)
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                string temp = _path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllText(temp, JsonSerializer.Serialize(value, new JsonSerializerOptions
                    {
                        WriteIndented = true
                    }));
                    File.Move(temp, _path, true);
                }
                finally
                {
                    File.Delete(temp);
                }
            }
        }
    }
}
