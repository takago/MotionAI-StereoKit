using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace MotionAI.Core;

public sealed record GenerationRequest(string Input, string Model="ardy", float Duration=4, int Steps=4,
    long? Seed=null, string? Language=null, bool LowLatency=false, object? InitialPose=null, string? SessionId=null);
public sealed record MotionStreamProgress(string Type, int Chunks);
public sealed record MotionDescription(string Text, JsonElement Raw);
public sealed class MotionHttpException(HttpStatusCode status) : IOException($"Engine HTTP {(int)status} ({status})")
{
    public HttpStatusCode StatusCode { get; }=status;
}

/// <summary>REST/SSE client for VRM-Motion-Engine. Owns its HTTP transport. Never call blocking waits on an XR frame thread.</summary>
public sealed partial class MotionApiClient : IDisposable
{
    public const int MaxVrmaBytes=32*1024*1024;
    public const int MaxRecognitionBytes=16*1024*1024;
    const int MaxJsonBytes=4*1024*1024;
    readonly HttpClient http;
    readonly string? key;
    readonly TimeSpan timeout;
    public string BaseUrl { get; }

    public static string NormalizeBaseUrl(string value)
    {
        if(!Uri.TryCreate(value.Trim(),UriKind.Absolute,out var u) || (u.Scheme!="http" && u.Scheme!="https") ||
            string.IsNullOrEmpty(u.Host) || u.UserInfo.Length!=0 || u.Query.Length!=0 || u.Fragment.Length!=0)
            throw new ArgumentException("Use an HTTP(S) Engine URL without credentials, query or fragment.");
        string path=u.AbsolutePath.TrimEnd('/');
        foreach(var suffix in new[]{"/v1/motions/generations","/v1/motions/descriptions","/v1/motions/defaults","/v1/models","/health","/v1"})
            if(path.EndsWith(suffix,StringComparison.Ordinal)){path=path[..^suffix.Length];break;}
        return u.GetLeftPart(UriPartial.Authority)+path;
    }

    // A custom handler is for tests/embedding; its redirect and TLS policy is the caller's responsibility.
    public MotionApiClient(string baseUrl, string? apiKey, bool allowInsecureRemoteHttp=false,
        TimeSpan? requestTimeout=null, HttpMessageHandler? handler=null, bool skipTlsVerification=false)
    {
        BaseUrl=NormalizeBaseUrl(baseUrl);
        var uri=new Uri(BaseUrl);
        if(uri.Scheme=="http" && !uri.IsLoopback && !allowInsecureRemoteHttp)
            throw new ArgumentException("Remote HTTP disabled. Use HTTPS or explicitly opt in for a trusted LAN.");
        key=string.IsNullOrWhiteSpace(apiKey)?null:apiKey.Trim();
        timeout=requestTimeout??TimeSpan.FromMinutes(10);
        if(timeout<=TimeSpan.Zero || timeout>TimeSpan.FromHours(1))throw new ArgumentOutOfRangeException(nameof(requestTimeout));
        if(skipTlsVerification && handler!=null)
            throw new ArgumentException("TLS verification policy is owned by the custom handler; do not combine it with skipTlsVerification.",nameof(handler));
        if(handler==null)
        {
            var transport=new HttpClientHandler{AllowAutoRedirect=false};
            if(skipTlsVerification && uri.Scheme=="https")
                transport.ServerCertificateCustomValidationCallback=HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
            handler=transport;
        }
        http=new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan};
    }
    HttpRequestMessage Request(HttpMethod method,string path)
    {
        var r=new HttpRequestMessage(method,BaseUrl+path);
        if(key!=null)r.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
        return r;
    }
    CancellationTokenSource Deadline(CancellationToken ct)
    {var c=CancellationTokenSource.CreateLinkedTokenSource(ct);c.CancelAfter(timeout);return c;}
    static void Check(HttpResponseMessage r)
    {if(!r.IsSuccessStatusCode)throw new MotionHttpException(r.StatusCode);}
    static async Task<byte[]> ReadBounded(HttpContent content,int max,CancellationToken ct)
    {
        if(content.Headers.ContentLength>max)throw new IOException("Engine response exceeds size limit.");
        using var stream=await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var output=new MemoryStream();var buffer=new byte[81920];int n;
        while((n=await stream.ReadAsync(buffer.AsMemory(),ct).ConfigureAwait(false))!=0)
        {if(output.Length+n>max)throw new IOException("Engine response exceeds size limit.");output.Write(buffer,0,n);}
        return output.ToArray();
    }
    static JsonElement ParseObject(byte[] bytes)
    {using var doc=JsonDocument.Parse(bytes);if(doc.RootElement.ValueKind!=JsonValueKind.Object)throw new IOException("Expected Engine JSON object.");return doc.RootElement.Clone();}
    static string? String(JsonElement e,string k)=>e.ValueKind==JsonValueKind.Object && e.TryGetProperty(k,out var v) && v.ValueKind==JsonValueKind.String?v.GetString():null;
    async Task<JsonElement> GetJsonAsync(string path,CancellationToken ct)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Get,path);
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        return ParseObject(await ReadBounded(r.Content,MaxJsonBytes,deadline.Token).ConfigureAwait(false));
    }
    public Task<JsonElement> HealthAsync(CancellationToken ct=default)=>GetJsonAsync("/health",ct);
    public Task<JsonElement> ModelsAsync(CancellationToken ct=default)=>GetJsonAsync("/v1/models",ct);
    public Task<JsonElement> DefaultsAsync(CancellationToken ct=default)=>GetJsonAsync("/v1/motions/defaults",ct);
    static Dictionary<string,object> Payload(GenerationRequest request,bool stream)
    {
        if(string.IsNullOrWhiteSpace(request.Input)||request.Input.Length>4000||string.IsNullOrWhiteSpace(request.Model)||
           !float.IsFinite(request.Duration)||request.Duration<.2f||request.Duration>60||request.Steps<1||request.Steps>10||
           request.Seed is <0 or >4294967295L)throw new ArgumentException("Invalid generation options.");
        var data=new Dictionary<string,object>{{"input",request.Input},{"model",request.Model},{"duration",request.Duration},
            {"steps",request.Steps},{"stream",stream},{"response_format","vrma"},{"low_latency",request.LowLatency}};
        if(request.InitialPose!=null)data["initialPose"]=request.InitialPose;
        else if(!string.IsNullOrEmpty(request.SessionId))data["session_id"]=request.SessionId;
        if(request.Seed.HasValue)data["seed"]=request.Seed.Value;
        if(!string.IsNullOrWhiteSpace(request.Language))data["language"]=request.Language;
        return data;
    }
    static byte[] ValidateVrma(byte[] data)
    {if(data.Length<20 || data.Length>MaxVrmaBytes || !data.AsSpan(0,4).SequenceEqual("glTF"u8))throw new IOException("Invalid VRMA binary response.");return data;}
    public async Task<byte[]> GenerateAsync(GenerationRequest request,CancellationToken ct=default)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,"/v1/motions/generations");
        req.Content=JsonContent.Create(Payload(request,false));
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        return ValidateVrma(await ReadBounded(r.Content,MaxVrmaBytes,deadline.Token).ConfigureAwait(false));
    }
    /// <summary>Receives progress events, then returns the complete VRMA after final and DONE. Does not play partial chunks.</summary>
    public async Task<byte[]> GenerateStreamAsync(GenerationRequest request,Action<MotionStreamProgress>? progress=null,CancellationToken ct=default)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,"/v1/motions/generations");
        req.Content=JsonContent.Create(Payload(request,true));req.Headers.Accept.ParseAdd("text/event-stream");
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        if(!string.Equals(r.Content.Headers.ContentType?.MediaType,"text/event-stream",StringComparison.OrdinalIgnoreCase))throw new IOException("Expected Engine SSE response.");
        using var stream=await r.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        byte[]? result=null;int chunks=0;bool done=false;
        await foreach(var data in SseEvents.ReadAsync(stream,deadline.Token).ConfigureAwait(false))
        {
            if(data=="[DONE]"){done=true;break;}
            using var doc=JsonDocument.Parse(data);var j=doc.RootElement;
            var type=String(j,"type");
            switch(type)
            {
                case "error":throw new IOException("Engine reported a generation stream error.");
                case "meta":case "chunk":
                    if(result!=null)throw new IOException("Unexpected event after final VRMA.");
                    if(type=="chunk")chunks++;break;
                case "final":
                    if(result!=null)throw new IOException("Duplicate final VRMA.");
                    var encoded=String(j,"vrma_base64")??throw new IOException("Missing final VRMA.");
                    if(encoded.Length>((MaxVrmaBytes+2L)/3)*4)throw new IOException("Final VRMA exceeds size limit.");
                    result=ValidateVrma(Convert.FromBase64String(encoded));break;
                default:throw new IOException("Unknown Engine generation event.");
            }
            progress?.Invoke(new MotionStreamProgress(type!,chunks));
        }
        if(!done||result==null)throw new IOException("Incomplete Engine stream (final or DONE missing).");
        return result;
    }
    public async Task<MotionDescription> DescribeAsync(byte[] vrma,string model="mg-motionllm-m2t",string? outputLanguage=null,CancellationToken ct=default)
    {
        ValidateVrma(vrma);if(vrma.Length>MaxRecognitionBytes)throw new ArgumentException("Recognition accepts at most 16 MiB.");
        if(model is not ("mg-motionllm-m2t" or "mg-motionllm-m2dt"))throw new ArgumentException("Unknown recognition model.");
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,"/v1/motions/descriptions");
        var form=new MultipartFormDataContent();req.Content=form;
        var file=new ByteArrayContent(vrma);file.Headers.ContentType=new MediaTypeHeaderValue("model/gltf-binary");
        form.Add(file,"file","motion.vrma");form.Add(new StringContent(model),"model");
        if(!string.IsNullOrWhiteSpace(outputLanguage))form.Add(new StringContent(outputLanguage),"output_language");
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        var j=ParseObject(await ReadBounded(r.Content,MaxJsonBytes,deadline.Token).ConfigureAwait(false));
        return new MotionDescription(String(j,"text")??throw new IOException("Missing recognition text."),j);
    }
    public void Dispose()=>http.Dispose();
}

/// <summary>Bounded SSE reader; handles split UTF-8, CRLF, comments and multiline data.</summary>
public static class SseEvents
{
    const int MaxEvent=48*1024*1024, MaxStream=128*1024*1024;
    public static async IAsyncEnumerable<string> ReadAsync(Stream stream,[EnumeratorCancellation] CancellationToken ct=default)
    {
        var buffer=new byte[16384];using var line=new MemoryStream();var data=new StringBuilder();int n,total=0;bool hasData=false;
        while((n=await stream.ReadAsync(buffer.AsMemory(),ct).ConfigureAwait(false))!=0)
        {
            total+=n;if(total>MaxStream)throw new IOException("SSE stream exceeds size limit.");
            int offset=0;
            while(offset<n)
            {
                int lf=Array.IndexOf(buffer,(byte)10,offset,n-offset);int end=lf<0?n:lf;
                if(line.Length+end-offset>MaxEvent)throw new IOException("SSE line exceeds size limit.");
                line.Write(buffer,offset,end-offset);offset=end+(lf<0?0:1);
                if(lf<0)break;
                string text=Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length).TrimEnd('\r');line.SetLength(0);line.Position=0;
                if(text.Length==0)
                {
                    if(hasData){string value=data.ToString();data.Clear();hasData=false;yield return value;}
                }
                else if(text=="data" || text.StartsWith("data:",StringComparison.Ordinal))
                {
                    string value=text.Length==4?"":text[5..];if(value.StartsWith(' '))value=value[1..];
                    if(data.Length+value.Length+1>MaxEvent)throw new IOException("SSE event exceeds size limit.");
                    if(hasData)data.Append('\n');data.Append(value);hasData=true;
                }
            }
        }
        // Per SSE framing, EOF does not dispatch an unterminated event. Client also requires DONE.
    }
}
