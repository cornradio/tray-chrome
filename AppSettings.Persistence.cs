using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace TrayChrome
{
    public partial class AppSettings
    {
        private static readonly JsonSerializerOptions SettingsJsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private double windowOpacity = 1;

        public double WindowOpacity
        {
            get => windowOpacity;
            set => windowOpacity = NormalizeOpacity(value);
        }

        internal static double NormalizeOpacity(double value) =>
            double.IsFinite(value) && value > 0 ? Math.Clamp(value, 0.01, 1) : 1;

        internal static AppSettings LoadFromFile(string path)
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonSerializer.Deserialize<AppSettings>(stream);
        }

        internal void SaveToFile(string path, double? opacity = null, bool opacityOnly = false)
        {
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
            using var mutex = new Mutex(false, @"Local\TrayChrome.Settings." + key);
            bool acquired;
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(3)); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("访问设置文件超时。");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                JsonObject saved = null;
                if (File.Exists(path))
                {
                    try { saved = JsonNode.Parse(File.ReadAllText(path)) as JsonObject; }
                    catch (JsonException) when (!opacityOnly) { }
                }

                JsonObject data = opacityOnly && saved != null
                    ? saved
                    : JsonSerializer.SerializeToNode(this, SettingsJsonOptions).AsObject();
                if (opacity.HasValue)
                    data[nameof(WindowOpacity)] = NormalizeOpacity(opacity.Value);
                else if (saved?[nameof(WindowOpacity)] is JsonValue savedValue && savedValue.TryGetValue(out double value))
                    data[nameof(WindowOpacity)] = NormalizeOpacity(value);

                string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temporary, data.ToJsonString(SettingsJsonOptions));
                    File.Move(temporary, path, true);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            finally { mutex.ReleaseMutex(); }
        }
    }
}
