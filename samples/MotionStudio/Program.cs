using System.Diagnostics;
using System.Text.Json;
using MotionAI.Core;
using MotionAI.StereoKit;
using StereoKit;

if(args.Contains("--help"))
{
    Console.WriteLine("Usage: MotionStudio [avatar.vrm motion.vrma] [--simulator|--xr] [--yaw DEGREES] [--config FILE] [--prompt TEXT]");
    return;
}
string? Option(string key){int i=Array.IndexOf(args,key);return i<0?null:i+1<args.Length?args[i+1]:throw new ArgumentException("Missing value for "+key);}
var positional=new List<string>();
for(int i=0;i<args.Length;i++)
{
    if(args[i] is "--yaw" or "--config" or "--prompt"){if(++i>=args.Length)throw new ArgumentException("Missing option value");}
    else if(args[i] is "--xr" or "--simulator"){}
    else if(args[i].StartsWith("--"))throw new ArgumentException("Unknown option: "+args[i]);
    else positional.Add(args[i]);
}
if(positional.Count is not (0 or 2))throw new ArgumentException("Provide both VRM and VRMA paths, or neither for bundled samples.");
var avatarPath=Path.GetFullPath(positional.Count==0?"assets/milo.vrm":positional[0]);
var motionPath=Path.GetFullPath(positional.Count==0?"assets/wave.vrma":positional[1]);
if(new FileInfo(motionPath).Length>MotionApiClient.MaxVrmaBytes)throw new IOException("Motion file exceeds 32 MiB.");
var motionBytes=File.ReadAllBytes(motionPath);var clip=MotionClip.Read(motionBytes,Path.GetFileName(motionPath));
var engine=EngineSettings.Load(Option("--config"));
if(engine.SkipTlsVerification)
    Console.Error.WriteLine("WARNING: Engine TLS certificate verification disabled. Development use only.");
var settings=new SKSettings { appName="MotionAI Motion Studio",mode=args.Contains("--xr")?AppMode.XR:AppMode.Simulator };
if(!SK.Initialize(settings)){Console.Error.WriteLine("StereoKit initialization failed");Environment.ExitCode=1;return;}
CancellationTokenSource? cancellation=null;
Task<JobResult>? job=null;
try
{
    var avatar=new VrmAvatar(avatarPath);
    if(Option("--yaw") is string yawArg)avatar.YawDegrees=float.Parse(yawArg,System.Globalization.CultureInfo.InvariantCulture);
    var player=new MotionPlayer(); player.Play(clip,0);
    Console.WriteLine($"VRM {(avatar.Rig.IsVrm0?"0.x":"1.0")} | {avatar.BoneCount} bones | hip height {avatar.Rig.HipHeight:F3}m");
    Console.WriteLine($"VRMA {clip.Name} | {clip.Rotations.Count} rotation tracks | {clip.Duration:F3}s");
    var panel=new StereoKit.Pose(new Vec3(.45f,-.15f,-.85f),Quat.Identity);
    var enginePanel=new StereoKit.Pose(new Vec3(-.05f,.28f,-.85f),Quat.Identity);
    bool loop=true, root=false; float speed=1,scale=1, distance=2.5f, height=-1.4f, yaw=avatar.YawDegrees;
    bool showEngine=true, stream=engine.Stream, lowLatency=false, detailed=engine.RecognitionModel=="mg-motionllm-m2dt";
    float duration=4,steps=4;
    string prompt=Option("--prompt")??"Wave the right hand";
    string url=engine.BaseUrl, model=engine.GenerationModel, language=engine.Language, outputLanguage=engine.OutputLanguage;
    string status="Ready",engineStatus="Not checked",progress="",description="";
    var clock=Stopwatch.StartNew(); double last=clock.Elapsed.TotalSeconds;
    void StartJob(string operation)
    {
        if(job!=null)return;
        // Snapshot inputs and original file bytes on frame thread. Workers never touch StereoKit objects.
        string endpoint=url, key=engine.ApiKey, recModel=detailed?"mg-motionllm-m2dt":"mg-motionllm-m2t",output=outputLanguage;
        bool useStream=stream, allowHttp=engine.AllowInsecureRemoteHttp, skipTls=engine.SkipTlsVerification;
        var request=new GenerationRequest(prompt,model,duration,(int)MathF.Round(steps),Language:language,LowLatency:lowLatency);
        byte[] input=motionBytes;
        cancellation=new CancellationTokenSource();var ct=cancellation.Token;
        Interlocked.Exchange(ref progress,"");engineStatus=operation+"...";description="";
        job=Task.Run(async ()=>
        {
            using var client=new MotionApiClient(endpoint,key,allowHttp,skipTlsVerification:skipTls);
            if(operation=="Check")
            {
                var health=await client.HealthAsync(ct);var models=await client.ModelsAsync(ct);
                string state=health.TryGetProperty("status",out var h)?h.GetString()??"unknown":"unknown";
                string ids=models.TryGetProperty("data",out var a)&&a.ValueKind==JsonValueKind.Array?string.Join(", ",a.EnumerateArray().Select(x=>x.GetProperty("id").GetString())):"";
                return new JobResult($"Engine: {state}",ids);
            }
            if(operation=="Recognize")
            {
                var result=await client.DescribeAsync(input,recModel,output,ct);
                return new JobResult("Recognition complete",result.Text);
            }
            byte[] bytes=useStream?await client.GenerateStreamAsync(request,e=>Interlocked.Exchange(ref progress,$"{e.Type}: {e.Chunks} chunks"),ct):await client.GenerateAsync(request,ct);
            ct.ThrowIfCancellationRequested();var generated=MotionClip.Read(bytes,"generated.vrma");ct.ThrowIfCancellationRequested();
            return new JobResult("Generation complete",Clip:generated,Bytes:bytes);
        },ct);
    }
    void PollJob()
    {
        if(job==null||!job.IsCompleted)return;
        try
        {
            var result=job.GetAwaiter().GetResult();
            if(cancellation!.IsCancellationRequested){engineStatus="Canceled";return;}
            engineStatus=result.Status;description=result.Text??"";
            if(result.Clip!=null&&result.Bytes!=null)
            {clip=result.Clip;motionBytes=result.Bytes;player.Play(clip);status="Generated motion loaded";}
            Console.WriteLine(engineStatus);if(description.Length>0)Console.WriteLine(description);
        }
        catch(OperationCanceledException){engineStatus=cancellation!.IsCancellationRequested?"Canceled":"Engine request timed out";Console.WriteLine(engineStatus);}
        catch(Exception e){engineStatus=$"{e.GetType().Name}: {e.Message}";Console.Error.WriteLine(e.ToString());}
        finally{job=null;cancellation?.Dispose();cancellation=null;Interlocked.Exchange(ref progress,"");}
    }
    SK.Run(()=>
    {
        double now=clock.Elapsed.TotalSeconds; float dt=(float)Math.Clamp(now-last,0,.1);last=now;
        PollJob();
        UI.WindowBegin("MotionAI Studio",ref panel,new Vec2(.35f,0));
        UI.Label(clip.Name); UI.Label($"{player.Time:F2} / {clip.Duration:F2} s");
        if(UI.Button("Play / restart"))player.Play(clip);
        if(UI.Button(player.Playing?"Pause":"Resume")){if(player.Playing)player.Pause();else player.Resume();}
        if(UI.Button("Stop / reset")){player.Stop();avatar.Reset();}
        UI.Toggle("Loop",ref loop);player.Loop=loop;
        UI.Toggle("Root motion",ref root);player.RootMotion=root;
        UI.Label("Speed");UI.HSlider("speed",ref speed,.1f,2f,.1f);player.Speed=speed;
        float position=player.Time; UI.Label("Seek");if(UI.HSlider("seek",ref position,0,Math.Max(.01f,clip.Duration)))player.Seek(position);
        UI.Label("Scale");UI.HSlider("scale",ref scale,.4f,1.5f,.05f);
        UI.Label("Distance");UI.HSlider("distance",ref distance,.8f,4f,.1f);
        UI.Label("Vertical position");UI.HSlider("height",ref height,-2f,.2f,.05f);
        UI.Label("Yaw");UI.HSlider("yaw",ref yaw,0,360,5);avatar.YawDegrees=yaw;
        if(UI.Button("Capture pose"))
        {
            var p=avatar.CapturePose();status=$"Captured {p.Rotations.Count} bones";
            Console.WriteLine(status+"; hip offset="+p.HipsOffset);
        }
        if(UI.Button("Save current VRMA"))
        {
            try{Directory.CreateDirectory("generated");string p=Path.Combine("generated",$"motion-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.vrma");File.WriteAllBytes(p,motionBytes);status="VRMA saved";Console.WriteLine(Path.GetFullPath(p));}
            catch(Exception e){status="Save failed";Console.Error.WriteLine(e.Message);}
        }
        UI.Toggle("Engine panel",ref showEngine);
        if(UI.Button("Quit"))SK.Quit();
        UI.Label(status); UI.WindowEnd();
        if(showEngine)
        {
            UI.WindowBegin("MotionAI Engine",ref enginePanel,new Vec2(.43f,0));
            UI.Label("Engine base URL");UI.Text(url,TextAlign.TopLeft);
            UI.Label(string.IsNullOrWhiteSpace(engine.ApiKey)?"API key: not configured":"API key: configured");
            if(engine.SkipTlsVerification)UI.Text("WARNING: TLS certificate verification disabled",TextAlign.TopLeft);
            UI.PushEnabled(job==null);
            if(UI.Button("Check connection"))StartJob("Check");
            UI.Label("Motion prompt");UI.Input("prompt",ref prompt);
            UI.Label("Model / input language");UI.Input("model",ref model);UI.Input("language",ref language);
            UI.Label($"Duration: {duration:F1}s");UI.HSlider("duration",ref duration,.5f,20f,.5f);
            UI.Label($"Steps: {steps:F0}");UI.HSlider("steps",ref steps,1,10,1);
            UI.Toggle("SSE progress",ref stream);UI.Toggle("Low latency",ref lowLatency);
            if(UI.Button("Generate & play"))StartJob("Generate");
            UI.Label("Recognition output language");UI.Input("output-language",ref outputLanguage);
            UI.Toggle("Detailed recognition",ref detailed);
            if(UI.Button("Recognize current VRMA"))StartJob("Recognize");
            UI.PopEnabled();
            if(job!=null && UI.Button("Cancel request")){cancellation!.Cancel();engineStatus="Canceling...";}
            UI.Text(engineStatus,TextAlign.TopLeft);
            string p=Volatile.Read(ref progress);if(p.Length>0)UI.Label(p);
            if(description.Length>0)UI.Text(description.Length>600?description[..600]+" ... (see console)":description,TextAlign.TopLeft);
            UI.WindowEnd();
        }
        player.Update(dt);avatar.Apply(player.Current);
        avatar.Draw(new Vec3(-.35f,height,-distance),player.Travel,scale);
    });
}
catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;SK.Shutdown();}
finally
{
    cancellation?.Cancel();
    // Do not wait for transport or decoding during shutdown. Observe fault and release the token after worker exits.
    if(job!=null){var tokenSource=cancellation;_=job.ContinueWith(t=>{_=t.Exception;tokenSource?.Dispose();},TaskScheduler.Default);}
    else cancellation?.Dispose();
}
internal sealed record JobResult(string Status,string? Text=null,MotionClip? Clip=null,byte[]? Bytes=null);
