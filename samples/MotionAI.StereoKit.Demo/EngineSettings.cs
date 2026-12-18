using MotionAI.DotNet;

namespace MotionAI.StereoKit.Demo;

internal static class EngineSettings
{
    public static void Save(EngineConnectionSettings settings, string? path)
    {
        string file = Path.GetFullPath(path ?? "engine.json");
        string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = settings.Encode();
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows() && !OperatingSystem.IsAndroid()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var output = new FileStream(tmp, options)) { output.Write(bytes); output.Flush(true); }
            File.Move(tmp, file, true);
        }
        finally { Array.Clear(bytes); if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public static EngineConnectionSettings Load(string? path)
    {
        var file = path ?? "engine.json";
        var settings = new EngineConnectionSettings();
        if (File.Exists(file)) { using var input = File.OpenRead(file); settings = EngineConnectionSettings.Read(input, requireBaseUrl: false); }
        settings.BaseUrl = Environment.GetEnvironmentVariable("MOTION_API_BASE_URL") ?? settings.BaseUrl;
        settings.ApiKey = Environment.GetEnvironmentVariable("MOTION_API_KEY") ?? settings.ApiKey;
        settings.Validate();
        return settings;
    }
}
