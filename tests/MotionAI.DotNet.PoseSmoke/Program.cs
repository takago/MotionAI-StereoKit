using System.Numerics;
using System.Net;
using System.Text.Json;
using MotionAI.DotNet;

void Assert(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);Console.WriteLine("OK: "+name);}
var fixture=File.ReadAllBytes(args.FirstOrDefault()??"assets/wave.vrma");
var clip=MotionClip.Read(fixture);var pose=clip.Sample(clip.Duration);var points=PoseWire.Body.ToDictionary(x=>x,x=>new Vector3(0,.9f,0));
using var doc=JsonDocument.Parse(JsonSerializer.Serialize(PoseWire.Frame(pose,points,1,.05)));
var frame=doc.RootElement;
Assert(frame.EnumerateObject().Count()==6&&frame.GetProperty("rotations").EnumerateObject().Count()==22&&frame.GetProperty("positions").EnumerateObject().Count()==22,"22-bone pose wire shape");
Assert(frame.GetProperty("hipsOffset")[0].GetSingle()==0&&frame.GetProperty("hipsOffset")[2].GetSingle()==0,"horizontal offset cleared");
foreach(var q in frame.GetProperty("rotations").EnumerateObject())Assert(Math.Abs(q.Value.EnumerateArray().Sum(x=>x.GetSingle()*x.GetSingle())-1)<.001,"unit quaternion "+q.Name);
foreach(var b in new[]{"chest","neck","upperChest","leftShoulder","rightShoulder","leftToes","rightToes"})points.Remove(b);
PoseWire.CompletePoints(points);Assert(points.Count==22,"optional body joints synthesized");
Assert(EngineSocket.Address("https://example.test/prefix/v1","/v1/motions/poses/realtime",false).AbsoluteUri=="wss://example.test/prefix/v1/motions/poses/realtime","WSS path prefix");
try{EngineSocket.Address("http://example.test","/v1/motions/poses/realtime",false);throw new Exception("HTTP allowed");}catch(ArgumentException){Console.WriteLine("OK: remote HTTP blocked");}
var initial=PoseWire.Initial(pose);
using var api=new MotionApiClient("https://example.test","key",handler:new Mock(async(req,ct)=>{
    if(req.RequestUri!.AbsolutePath.EndsWith("/generations")){using var body=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));Assert(body.RootElement.TryGetProperty("initialPose",out _),"conditioned payload");}
    else if(req.RequestUri.AbsolutePath.EndsWith("/voice")){var parts=(MultipartFormDataContent)req.Content!;Assert(parts.Any(p=>p.Headers.ContentDisposition?.Name=="initialPose"||p.Headers.ContentDisposition?.Name=="\"initialPose\""),"voice pose field");}
    else throw new Exception("Unexpected request");return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(fixture)};
}));
await api.GenerateAsync(new GenerationRequest("wave",InitialPose:initial));await api.VoiceAsync(new byte[44],new GenerationRequest("",InitialPose:initial));
Console.WriteLine("Pose and media payload smoke checks passed.");
sealed class Mock(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
{protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)=>send(request,cancellationToken);}
