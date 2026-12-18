using System.Net;
using System.Text;
using System.Text.Json;
using MotionAI.DotNet;

var path=args.FirstOrDefault(x=>!x.StartsWith("--"))??"assets/wave.vrma";
var fixture=File.ReadAllBytes(path);
var original=MotionClip.Read(fixture);
if(args.Contains("--live"))
{
    string endpoint=Environment.GetEnvironmentVariable("MOTION_API_BASE_URL")??"http://127.0.0.1:28003";
    string key=Environment.GetEnvironmentVariable("MOTION_API_KEY")??throw new Exception("Set MOTION_API_KEY for live tests.");
    bool skipTls=Environment.GetEnvironmentVariable("MOTION_SKIP_TLS_VERIFICATION")=="1";
    if(skipTls)Console.Error.WriteLine("WARNING: Engine TLS certificate verification disabled.");
    using var live=new MotionApiClient(endpoint,key,Environment.GetEnvironmentVariable("MOTION_ALLOW_INSECURE_HTTP")=="1",skipTlsVerification:skipTls);
    Console.WriteLine(await live.HealthAsync());Console.WriteLine(await live.ModelsAsync());
    var bytes=await live.GenerateStreamAsync(new("Wave the right hand",Duration:3,Language:"en"),p=>Console.WriteLine($"{p.Type}: {p.Chunks}"));
    Console.WriteLine($"Generated: {MotionClip.Read(bytes).Duration:F2} s");
    Console.WriteLine((await live.DescribeAsync(bytes,outputLanguage:"en")).Text);
    return;
}
void Assert(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);Console.WriteLine("OK: "+name);}
async Task Throws<T>(Func<Task> action,string name) where T:Exception
{try{await action();}catch(T){Console.WriteLine("OK: "+name);return;}throw new Exception("FAIL: "+name);}
Assert(MotionApiClient.NormalizeBaseUrl("https://example.test/prefix/v1/motions/generations")=="https://example.test/prefix","URL prefix");
await Throws<ArgumentException>(()=>{using var bad=new MotionApiClient("http://example.test","key");return Task.CompletedTask;},"remote HTTP blocked");
await Throws<ArgumentException>(()=>{using var bad=new MotionApiClient("http://example.test","key",skipTlsVerification:true);return Task.CompletedTask;},"TLS opt-out does not allow remote HTTP");
using(var custom=new HttpClientHandler())
    await Throws<ArgumentException>(()=>{using var bad=new MotionApiClient("https://example.test","key",handler:custom,skipTlsVerification:true);return Task.CompletedTask;},"custom handler owns TLS policy");
using(var optIn=new MotionApiClient("https://example.test","key",skipTlsVerification:true))
    Assert(optIn.BaseUrl=="https://example.test","explicit TLS opt-out accepted");
var request=new GenerationRequest("Wave the right hand",Duration:3,Steps:4,Seed:42,Language:"en");
var events=new List<MotionStreamProgress>();
string Sse(string data)=>"data: "+data+"\r\n\r\n";
string final=JsonSerializer.Serialize(new{type="final",vrma_base64=Convert.ToBase64String(fixture)});
string complete=": comment\r\n\r\n"+Sse("{\"type\":\"meta\"}")+Sse("{\"type\":\"chunk\"}")+Sse(final)+Sse("[DONE]");
using var client=new MotionApiClient("https://example.test/prefix/v1","secret",handler:new Mock(async (req,ct)=>
{
    Assert(req.Headers.Authorization?.Scheme=="Bearer"&&req.Headers.Authorization?.Parameter=="secret","Bearer header");
    string route=req.RequestUri!.AbsolutePath;
    if(route=="/prefix/health")return Json("{\"status\":\"ok\"}");
    if(route=="/prefix/v1/models")return Json("{\"data\":[{\"id\":\"ardy\"}]}");
    if(route=="/prefix/v1/motions/defaults")return Json("{\"steps\":4}");
    if(route=="/prefix/v1/motions/generations")
    {
        using var body=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));var j=body.RootElement;
        Assert(j.GetProperty("input").GetString()==request.Input&&j.GetProperty("duration").GetSingle()==3&&j.GetProperty("seed").GetInt64()==42&&j.GetProperty("response_format").GetString()=="vrma","generation payload");
        return j.GetProperty("stream").GetBoolean()?EventResponse(complete):new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(fixture)};
    }
    if(route=="/prefix/v1/motions/descriptions")
    {
        var parts=((MultipartFormDataContent)req.Content!).ToArray();
        Assert(parts.Any(p=>p.Headers.ContentDisposition?.Name?.Trim('"')=="file"&&p.Headers.ContentDisposition?.FileName?.Trim('"')=="motion.vrma"),"multipart VRMA file");
        Assert(parts.Length==3,"multipart model and language");return Json("{\"text\":\"A person waves.\",\"model\":\"mg-motionllm-m2t\"}");
    }
    throw new Exception("Unknown route: "+route);
}));
Assert((await client.HealthAsync()).GetProperty("status").GetString()=="ok","health");
Assert((await client.ModelsAsync()).GetProperty("data").GetArrayLength()==1,"models");
Assert((await client.DefaultsAsync()).GetProperty("steps").GetInt32()==4,"defaults");
Assert((await client.GenerateAsync(request)).SequenceEqual(fixture),"REST binary");
var result=await client.GenerateStreamAsync(request,events.Add);
Assert(result.SequenceEqual(fixture)&&events.Select(e=>e.Type).SequenceEqual(new[]{"meta","chunk","final"})&&events[^1].Chunks==1,"fragmented SSE and final");
Assert(Math.Abs(MotionClip.Read(result).Duration-original.Duration)<.0001f,"in-memory VRMA decoding");
Assert((await client.DescribeAsync(result,outputLanguage:"en")).Text=="A person waves.","recognition");
foreach(var broken in new[]{Sse(final),Sse("[DONE]"),Sse("{\"type\":\"error\"}"),Sse(final)+Sse(final)+Sse("[DONE]")})
{
    using var bad=new MotionApiClient("https://example.test","secret",handler:new Mock((r,c)=>Task.FromResult(EventResponse(broken))));
    await Throws<IOException>(async()=>{await bad.GenerateStreamAsync(request);},"reject invalid/incomplete SSE");
}
using(var bad=new MotionApiClient("https://example.test","secret",handler:new Mock((r,c)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)))))
    await Throws<MotionHttpException>(async()=>{await bad.HealthAsync();},"HTTP error");
using(var slow=new MotionApiClient("https://example.test","secret",handler:new Mock(async(r,c)=>{await Task.Delay(Timeout.Infinite,c);return Json("{}");})))
using(var cancel=new CancellationTokenSource(50))
    await Throws<OperationCanceledException>(async()=>{await slow.HealthAsync(cancel.Token);},"cancel pending request");
using(var fragments=new FragmentedStream(Encoding.UTF8.GetBytes("data: 日本\r\ndata: 語\r\n\r\n")))
{
    var lines=new List<string>();await foreach(var line in SseEvents.ReadAsync(fragments))lines.Add(line);
    Assert(lines.SequenceEqual(new[]{"日本\n語"}),"multiline UTF-8 SSE");
}
Console.WriteLine("All API mock checks passed.");
static HttpResponseMessage Json(string json)=>new(HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")};
static HttpResponseMessage EventResponse(string data)
{
    var content=new StreamContent(new FragmentedStream(Encoding.UTF8.GetBytes(data)));
    content.Headers.ContentType=new("text/event-stream");return new(HttpStatusCode.OK){Content=content};
}
sealed class Mock(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>send(request,cancellationToken);
}
sealed class FragmentedStream(byte[] bytes):MemoryStream(bytes)
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default)=>base.ReadAsync(buffer[..Math.Min(buffer.Length,7)],cancellationToken);
}
