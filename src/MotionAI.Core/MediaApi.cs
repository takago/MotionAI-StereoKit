using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Numerics;
using System.Text.RegularExpressions;

namespace MotionAI.Core;

public sealed partial class MotionApiClient
{
    public async Task<byte[]> VoiceAsync(byte[] wav, GenerationRequest options,CancellationToken ct=default)
    {
        if(wav.Length<44||wav.Length>16*1024*1024)throw new ArgumentException("Voice WAV size is invalid");
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,"/v1/motions/voice");
        var form=new MultipartFormDataContent();req.Content=form;
        var audio=new ByteArrayContent(wav);audio.Headers.ContentType=new MediaTypeHeaderValue("audio/wav");form.Add(audio,"file","command.wav");
        void Add(string k,string v)=>form.Add(new StringContent(v),k);
        Add("model",options.Model);Add("steps",options.Steps.ToString(System.Globalization.CultureInfo.InvariantCulture));Add("stream","false");Add("response_format","vrma");
        if(!string.IsNullOrWhiteSpace(options.Language))Add("language",options.Language);
        if(options.InitialPose!=null)Add("initialPose",JsonSerializer.Serialize(options.InitialPose));else if(options.SessionId!=null)Add("session_id",options.SessionId);
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token);Check(r);return ValidateVrma(await ReadBounded(r.Content,MaxVrmaBytes,deadline.Token));
    }
    static string CapturePath(string id)=>Regex.IsMatch(id,"^[0-9a-f]{32}$")?"/v1/motions/captures/"+id:throw new ArgumentException("Invalid capture ID");
    public Task<JsonElement> CaptureHealthAsync(CancellationToken ct=default)=>GetJsonAsync("/v1/motions/captures/health",ct);
    public async Task<JsonElement> CaptureCurrentAsync(CancellationToken ct=default)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Get,"/v1/motions/captures/current");using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token);Check(r);
        using var doc=JsonDocument.Parse(await ReadBounded(r.Content,MaxJsonBytes,deadline.Token));return doc.RootElement.Clone();
    }
    public Task<JsonElement> CapturePoseAsync(string id,CancellationToken ct=default)=>GetJsonAsync(CapturePath(id)+"/pose",ct);
    async Task<JsonElement> PostCapture(string path,object? data,CancellationToken ct)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,path);if(data!=null)req.Content=JsonContent.Create(data);
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token);Check(r);return ParseObject(await ReadBounded(r.Content,MaxJsonBytes,deadline.Token));
    }
    public Task<JsonElement> StartCaptureAsync(string source,int fps,object? initialPose,CancellationToken ct=default)
    {
        var data=new Dictionary<string,object>{{"source",source},{"fps",fps},{"record",true},{"max_duration",120},{"root_motion",false},{"preview",false}};
        if(initialPose!=null)data["initialPose"]=initialPose;return PostCapture("/v1/motions/captures",data,ct);
    }
    public Task<JsonElement> StopCaptureAsync(string id,CancellationToken ct=default)=>PostCapture(CapturePath(id)+"/stop",null,ct);
    public async Task<byte[]> CaptureFileAsync(string id,CancellationToken ct=default)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Get,CapturePath(id)+"/file");using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token);Check(r);return ValidateVrma(await ReadBounded(r.Content,MaxVrmaBytes,deadline.Token));
    }
}
