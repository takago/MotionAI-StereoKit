using System.Text.Json;

internal sealed class EngineSettings
{
    public string BaseUrl {get;set;}="http://127.0.0.1:28003";
    public string ApiKey {get;set;}="";
    public bool AllowInsecureRemoteHttp {get;set;}
    public bool SkipTlsVerification {get;set;}
    public string GenerationModel {get;set;}="ardy";
    public string RecognitionModel {get;set;}="mg-motionllm-m2t";
    public string Language {get;set;}="auto";
    public string OutputLanguage {get;set;}="en";
    public bool Stream {get;set;}=true;
    public static EngineSettings Load(string? path)
    {
        var settings=path==null && !File.Exists("engine.json")?new EngineSettings():
            JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(path??"engine.json"),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new FormatException("Invalid Engine config.");
        settings.BaseUrl=Environment.GetEnvironmentVariable("MOTION_API_BASE_URL")??settings.BaseUrl;
        settings.ApiKey=Environment.GetEnvironmentVariable("MOTION_API_KEY")??settings.ApiKey;
        return settings;
    }
}
