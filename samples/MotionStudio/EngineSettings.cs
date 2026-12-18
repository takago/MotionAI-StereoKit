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
    public void Save(string? path)
    {
        string file=Path.GetFullPath(path??"engine.json");
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            var options=new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write};
            if(!OperatingSystem.IsWindows()&&!OperatingSystem.IsAndroid())options.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite;
            using(var output=new FileStream(tmp,options)) JsonSerializer.Serialize(output,this,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true});
            File.Move(tmp,file,true);
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static EngineSettings Load(string? path)
    {
        var settings=!File.Exists(path??"engine.json")?new EngineSettings():
            JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(path??"engine.json"),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new FormatException("Invalid Engine config.");
        settings.BaseUrl=Environment.GetEnvironmentVariable("MOTION_API_BASE_URL")??settings.BaseUrl;
        settings.ApiKey=Environment.GetEnvironmentVariable("MOTION_API_KEY")??settings.ApiKey;
        return settings;
    }
}
