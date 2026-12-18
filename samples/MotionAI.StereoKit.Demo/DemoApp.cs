using System.Diagnostics;
using System.Text.Json;
using MotionAI.DotNet;
using MotionAI.StereoKit;
using global::StereoKit;

namespace MotionAI.StereoKit.Demo;

internal static class DemoApp
{
public static void Run(string[] args, Func<bool>? micAllowed=null, Func<bool>? exitRequested=null,
    Func<EngineConnectionSettings>? loadSettings=null, Action<EngineConnectionSettings>? saveSettings=null,
    Func<Task<EngineConnectionSettings?>>? importSettings=null, Func<Task<EngineConnectionSettings?>>? importStagedSettings=null)
{
if(args.Contains("--help"))
{
    Console.WriteLine("Usage: MotionAI.StereoKit.Demo [avatar.vrm motion.vrma] [--simulator|--xr] [--yaw DEGREES] [--config FILE] [--prompt TEXT]");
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
EngineConnectionSettings engine;
string loadStatus="Not checked";
try { engine=loadSettings!=null?loadSettings():EngineSettings.Load(Option("--config")); }
catch(Exception) when(loadSettings!=null) { engine=new EngineConnectionSettings(); loadStatus="Saved settings unavailable. Import or enter new settings."; }
void SaveSettings(EngineConnectionSettings value)
{
    if(saveSettings!=null)saveSettings(value);else EngineSettings.Save(value,Option("--config"));
}
if(engine.SkipTlsVerification)
    Console.Error.WriteLine("WARNING: Engine TLS certificate verification disabled. Development use only.");
var settings=new SKSettings { appName="MotionAI StereoKit Demo",mode=args.Contains("--xr")?AppMode.XR:AppMode.Simulator };
if(!SK.Initialize(settings)){Console.Error.WriteLine("StereoKit initialization failed");Environment.ExitCode=1;return;}
CancellationTokenSource? cancellation=null;
Task<JobResult>? job=null;
DemoMicrophone? microphone=null;
RecoveringSession? session=null; LiveCapture? capture=null;
try
{
    var avatar=new VrmAvatar(avatarPath);
    if(Option("--yaw") is string yawArg)avatar.YawDegrees=float.Parse(yawArg,System.Globalization.CultureInfo.InvariantCulture);
    var player=new MotionPlayer(); player.Play(clip,0);
    Console.WriteLine($"VRM {(avatar.Rig.IsVrm0?"0.x":"1.0")} | {avatar.BoneCount} bones | hip height {avatar.Rig.HipHeight:F3}m");
    Console.WriteLine($"VRM extensions (detected only): {avatar.Features}");
    Console.WriteLine($"VRMA {clip.Name} | {clip.Rotations.Count} rotation tracks | {clip.Duration:F3}s");
    var panel=new global::StereoKit.Pose(new Vec3(.45f,-.15f,-.85f),Quat.Identity);
    var enginePanel=new global::StereoKit.Pose(new Vec3(-.05f,.28f,-.85f),Quat.Identity);
    bool loop=true, root=false; float speed=1,scale=1, distance=2.5f, height=-1.4f, yaw=avatar.YawDegrees;
    bool showEngine=true, stream=engine.Stream, lowLatency=false, detailed=engine.RecognitionModel=="mg-motionllm-m2dt";
    float duration=4,steps=4;
    string prompt=Option("--prompt")??"Wave the right hand";
    string url=engine.BaseUrl, model=engine.GenerationModel, language=engine.Language, outputLanguage=engine.OutputLanguage;
    string status="Ready",engineStatus=loadStatus,progress="",description="";
    var clock=Stopwatch.StartNew(); double last=clock.Elapsed.TotalSeconds;
    var sessionPanel=new global::StereoKit.Pose(new Vec3(.65f,.35f,-1.2f),Quat.Identity);
    var mediaPanel=new global::StereoKit.Pose(new Vec3(-.65f,.35f,-1.2f),Quat.Identity);
    var handle=new global::StereoKit.Pose(new Vec3(-.35f,height,-distance),Quat.Identity);
    bool showSession=false,showMedia=false,condition=false,recognize=true,continuous=false,grab=false,voiceVad=true;
    float prefetchSeconds=2,voiceSeconds=5,captureFps=15;
    string policy="Walk around naturally",micDevice="default",cameraDevice="/dev/video0",captureSource=OperatingSystem.IsLinux()&&!OperatingSystem.IsAndroid()?"browser-camera":"camera";
    string sessionStatus="Disconnected",mediaStatus="Idle";
    JobResult? queued=null; bool prefetchJob=false,discardCapture=false;
    HumanoidPose? livePose=null;
    Task<EngineConnectionSettings?>? importTask=null;
    EngineConnectionSettings? importPreview=null;
    bool ImportBusy()=>importTask!=null||importPreview!=null;
    void BeginImport(Func<Task<EngineConnectionSettings?>> importer)
    {
        if(ImportBusy()||job!=null||capture!=null||session!=null)return;
        Interrupt();
        try { importTask=importer();engineStatus="Select an Engine settings file..."; }
        catch(Exception) { engineStatus="Could not open settings importer."; }
    }
    void PollImport()
    {
        if(importTask?.IsCompleted!=true)return;
        try { importPreview=importTask.GetAwaiter().GetResult();engineStatus=importPreview==null?"Import canceled":"Review imported settings before applying."; }
        catch(Exception) { engineStatus="Import failed: invalid or unavailable settings file. Existing settings unchanged."; }
        finally { importTask=null; }
    }
    void ApplyImport()
    {
        if(importPreview==null)return;
        try
        {
            var value=importPreview;
            SaveSettings(value); // Commit first; do not replace active settings if persistence fails.
            engine=value;url=value.BaseUrl;model=value.GenerationModel;language=value.Language;
            outputLanguage=value.OutputLanguage;stream=value.Stream;detailed=value.RecognitionModel=="mg-motionllm-m2dt";
            description="";Interlocked.Exchange(ref progress,"");engineStatus="Settings imported and saved. Check connection to connect.";
        }
        catch(Exception) { engineStatus="Could not save imported settings. Existing settings unchanged."; }
        finally { importPreview=null; }
    }
    void Interrupt()
    {
        continuous=false;queued=null;if(prefetchJob)cancellation?.Cancel();
        if(session?.Active!=null)player.Pause();session?.Interrupt();
    }
    void Disconnect()
    {
        if(session?.Active!=null)player.Pause();session?.Dispose();session=null;sessionStatus="Disconnected";
    }
    void Connect()
    {
        if(ImportBusy())return;
        try{Disconnect();
            string endpoint=url,key=engine.ApiKey,recModel=detailed?"mg-motionllm-m2dt":"mg-motionllm-m2t",output=outputLanguage;
            bool rec=recognize,allowHttp=engine.AllowInsecureRemoteHttp,skipTls=engine.SkipTlsVerification;
            session=new RecoveringSession(()=>new EngineSocket(endpoint,key,allowHttp,skipTls,rec,recModel,output),rec);
            sessionStatus=session.ConnectionStatus;}
        catch(Exception e){sessionStatus=e.Message;Console.Error.WriteLine(e);}
    }
    void Mode(string mode)
    {
        if(session==null||session.Socket?.Ready!=true||!recognize){sessionStatus="Connect with recognition enabled first";return;}
        if(ImportBusy()||job!=null||capture!=null)return;
        try{Interrupt();player.Pause();loop=false;session.SetMode(mode,policy);}
        catch(Exception e){sessionStatus=e.Message;}
    }
    void StartCapture()
    {
        if(ImportBusy()||job!=null||capture!=null)return;
        if(captureSource=="browser-camera"&&(!OperatingSystem.IsLinux()||OperatingSystem.IsAndroid())){mediaStatus="Local camera is Linux-only; select an Engine registered source";return;}
        Interrupt();player.Pause();livePose=null;discardCapture=false;
        try{capture=new LiveCapture(url,engine.ApiKey,engine.AllowInsecureRemoteHttp,engine.SkipTlsVerification,captureSource,cameraDevice,(int)captureFps,condition?PoseWire.Initial(avatar.CapturePose()):null);mediaStatus="Starting capture";}
        catch(Exception e){mediaStatus=e.Message;}
    }
    void PollCapture(float dt)
    {
        if(capture==null)return;
        mediaStatus=capture.Status;var target=capture.Latest;
        if(target!=null){livePose=livePose==null?target:HumanoidPose.Mix(livePose,target,1-MathF.Exp(-20*dt));}
        if(!capture.Completion.IsCompleted)return;
        try{var bytes=capture.Completion.GetAwaiter().GetResult();if(bytes!=null&&!discardCapture){clip=MotionClip.Read(bytes,"capture.vrma");motionBytes=bytes;player.Play(clip);loop=false;mediaStatus="Capture recording loaded";}else mediaStatus="Capture ended";}
        catch(Exception e){mediaStatus=e.Message;Console.Error.WriteLine(e);}
        finally{capture.Dispose();capture=null;livePose=null;}
    }
    void PollSession()
    {
        if(session==null)return;
        try
        {
            var result=session.Poll(job!=null||capture!=null||player.Playing,session.Active!=null&&!player.Playing);
            if(session.TakePlaybackInterrupted())player.Pause();
            if(result!=null){clip=result.Clip;motionBytes=result.Bytes;loop=false;player.Loop=false;player.Play(clip);status=result.Prompt;}
            sessionStatus=session.ConnectionStatus;
        }
        catch(Exception e){Disconnect();sessionStatus=e.Message;Console.Error.WriteLine(e);}
    }
    void PublishSession()
    {
        if(session==null)return;
        session.Publish((seq,t)=>avatar.CaptureFrame(seq,t,player.Travel),job!=null||capture!=null||player.Playing);
        if(session.TakePlaybackInterrupted())player.Pause();
    }
    void StartJob(string operation,bool prefetch=false)
    {
        if(ImportBusy()||job!=null||capture!=null)return;
        bool wasMoving=player.Playing;
        if(!prefetch){Interrupt();if(condition&&(operation is "Generate" or "Voice"))player.Pause();}
        prefetchJob=prefetch;
        // Snapshot inputs and original file bytes on frame thread. Workers never touch StereoKit objects.
        string endpoint=url, key=engine.ApiKey, recModel=detailed?"mg-motionllm-m2dt":"mg-motionllm-m2t",output=outputLanguage;
        bool useStream=stream, allowHttp=engine.AllowInsecureRemoteHttp, skipTls=engine.SkipTlsVerification;
        object? initial=prefetch?PoseWire.Initial(player.Playing?clip.Sample(clip.Duration):avatar.CapturePose()):condition?PoseWire.Initial(avatar.CapturePose()):null;
        // Prefer a fresh shared session only for a paused/static pose; explicit pose avoids session races.
        string? sessionId=operation=="Generate"&&!prefetch&&condition&&!wasMoving&&!player.Playing&&session?.Socket?.Fresh==true?session.Socket?.SessionId:null;
        if(sessionId!=null)initial=null;
        var request=new GenerationRequest(prompt,model,duration,(int)MathF.Round(steps),Language:language,LowLatency:lowLatency,InitialPose:initial,SessionId:sessionId);
        Task<byte[]>? recorded=null;
        if(operation=="Voice")
        {
            try { if(micAllowed?.Invoke()==false) throw new IOException("Microphone permission denied; enable it in Android settings");
                microphone=new DemoMicrophone(micDevice,(int)voiceSeconds,voiceVad); recorded=microphone.Completion; }
            catch(Exception e){engineStatus=e.Message;return;}
        }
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
            byte[] bytes=operation=="Voice"?await client.VoiceAsync(await recorded!.WaitAsync(ct),request,ct):useStream?await client.GenerateStreamAsync(request,e=>Interlocked.Exchange(ref progress,$"{e.Type}: {e.Chunks} chunks"),ct):await client.GenerateAsync(request,ct);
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
            if(cancellation!.IsCancellationRequested){continuous=false;engineStatus="Canceled";return;}
            engineStatus=result.Status;description=result.Text??"";
            if(result.Clip!=null&&result.Bytes!=null)
            {if(prefetchJob&&player.Playing){queued=result;status="Next motion ready";}else{clip=result.Clip;motionBytes=result.Bytes;player.Play(clip);status="Generated motion loaded";}}
            Console.WriteLine(engineStatus);if(description.Length>0)Console.WriteLine(description);
        }
        catch(OperationCanceledException){continuous=false;engineStatus=cancellation!.IsCancellationRequested?"Canceled":"Engine request timed out";Console.WriteLine(engineStatus);}
        catch(Exception e){continuous=false;engineStatus=$"{e.GetType().Name}: {e.Message}";Console.Error.WriteLine(e.ToString());}
        finally{job=null;prefetchJob=false;cancellation?.Dispose();cancellation=null;Interlocked.Exchange(ref progress,"");}
    }
    SK.Run(()=>
    {
        double now=clock.Elapsed.TotalSeconds; float dt=(float)Math.Clamp(now-last,0,.1);last=now;
        if(exitRequested?.Invoke()==true){microphone?.Cancel();SK.Quit();return;}
        if(microphone!=null){if(cancellation?.IsCancellationRequested==true)microphone.Cancel();else microphone.Poll();if(microphone.Completion.IsCompleted)microphone=null;}
        PollImport();PollJob();PollCapture(dt);PollSession();
        if(continuous&&capture==null&&(session?.Mode is not ("autonomous" or "recovery")))
        {
            loop=false;
            if(queued!=null&&!player.Playing){clip=queued.Clip!;motionBytes=queued.Bytes!;queued=null;player.Play(clip);}
            if(job==null&&queued==null&&(!player.Playing||clip.Duration-player.Time<=prefetchSeconds*Math.Max(.1f,speed)))StartJob("Generate",true);
        }
        UI.WindowBegin("MotionAI StereoKit Demo",ref panel,new Vec2(.35f,0));
        UI.Label(clip.Name); UI.Label($"{player.Time:F2} / {clip.Duration:F2} s");
        if(UI.Button("Play / restart")&&capture==null){Interrupt();player.Play(clip);}
        if(UI.Button(player.Playing?"Pause":"Resume")&&capture==null){bool wasPlaying=player.Playing;Interrupt();if(wasPlaying)player.Pause();else player.Resume();}
        if(UI.Button("Stop / reset")){Interrupt();cancellation?.Cancel();discardCapture=true;capture?.Stop();player.Stop();avatar.Reset();}
        UI.Toggle("Loop",ref loop);if(continuous||(session?.Mode is "autonomous" or "recovery"))loop=false;player.Loop=loop;
        UI.Toggle("Root motion",ref root);player.RootMotion=root;
        UI.Label("Speed");UI.HSlider("speed",ref speed,.1f,2f,.1f);player.Speed=speed;
        float position=player.Time; UI.Label("Seek");if(UI.HSlider("seek",ref position,0,Math.Max(.01f,clip.Duration))&&capture==null){Interrupt();player.Seek(position);}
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
        UI.Toggle("Engine panel",ref showEngine);UI.Toggle("Pose / behavior panel",ref showSession);UI.Toggle("Voice / capture panel",ref showMedia);UI.Toggle("Grab avatar",ref grab);
        if(UI.Button("Quit")){microphone?.Cancel();SK.Quit();}
        UI.Label(status); UI.WindowEnd();
        if(showEngine)
        {
            UI.WindowBegin("MotionAI Engine",ref enginePanel,new Vec2(.43f,0));
            UI.Label("Engine base URL");
            UI.PushEnabled(!ImportBusy()&&job==null&&capture==null&&session==null);
            UI.Input("engine-url",ref url);
            string keyInput=engine.ApiKey;
            UI.Label("API key");if(UI.Input("engine-key",ref keyInput,new Vec2(0,0),TextContext.Password))engine.ApiKey=keyInput;
            bool skip=engine.SkipTlsVerification;UI.Toggle("Skip TLS verification (development only)",ref skip);engine.SkipTlsVerification=skip;
            if(UI.Button("Save connection settings"))
            {
                try{engine.BaseUrl=url;engine.GenerationModel=model;engine.Language=language;engine.OutputLanguage=outputLanguage;engine.Stream=stream;engine.RecognitionModel=detailed?"mg-motionllm-m2dt":"mg-motionllm-m2t";SaveSettings(engine);engineStatus="Connection settings saved";}
                catch(Exception e){engineStatus="Save failed: "+e.GetType().Name;}
            }
            if(importSettings!=null&&UI.Button("Import settings"))BeginImport(importSettings);
            if(importStagedSettings!=null&&UI.Button("Import ADB settings"))BeginImport(importStagedSettings);
            UI.PopEnabled();
            if(importPreview!=null)
            {
                UI.Text("Import Engine: "+importPreview.BaseUrl,TextAlign.TopLeft);
                UI.Label(string.IsNullOrWhiteSpace(importPreview.ApiKey)?"Imported API key: empty":"Imported API key: configured");
                if(importPreview.SkipTlsVerification)UI.Text("WARNING: imported settings disable TLS verification",TextAlign.TopLeft);
                if(UI.Button("Apply imported settings"))ApplyImport();
                if(UI.Button("Discard imported settings")){importPreview=null;engineStatus="Import discarded";}
            }
            UI.Label(string.IsNullOrWhiteSpace(engine.ApiKey)?"API key: not configured":"API key: configured");
            if(engine.SkipTlsVerification)UI.Text("WARNING: TLS certificate verification disabled",TextAlign.TopLeft);
            UI.PushEnabled(!ImportBusy()&&job==null);
            if(UI.Button("Check connection"))StartJob("Check");
            UI.Label("Motion prompt");UI.Input("prompt",ref prompt);
            UI.Label("Model / input language");UI.Input("model",ref model);UI.Input("language",ref language);
            UI.Label($"Duration: {duration:F1}s");UI.HSlider("duration",ref duration,.5f,20f,.5f);
            UI.Label($"Steps: {steps:F0}");UI.HSlider("steps",ref steps,1,10,1);
            UI.Toggle("SSE progress",ref stream);UI.Toggle("Low latency",ref lowLatency);UI.Toggle("Pose conditioned",ref condition);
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
        if(showSession)
        {
            UI.WindowBegin("Pose and behavior",ref sessionPanel,new Vec2(.38f,0));
            UI.PushEnabled(!ImportBusy()&&session==null);UI.Toggle("Realtime recognition",ref recognize);if(UI.Button("Connect pose session"))Connect();UI.PopEnabled();
            if(session!=null&&UI.Button("Disconnect pose session"))Disconnect();
            UI.Label(sessionStatus);if(session!=null){
                var socket=session.Socket;
                UI.Label(socket?.Fresh==true?$"Pose ACK {socket.AckAge:F2}s":"Waiting for fresh pose ACK");
                UI.Label($"Pose TX: {socket?.SentHz??0:F1} Hz | retries: {session.ReconnectCount}");
                UI.Label(double.IsInfinity(session.CaptionAge)?"Caption age: --":$"Caption age: {session.CaptionAge:F1}s");
                UI.Text("Recognition: "+session.RecognitionStatus,TextAlign.TopLeft);
                if(session.LastFailure.Length>0)UI.Text("Last reconnect: "+session.LastFailure,TextAlign.TopLeft);
                UI.Text(session.Caption.Length>300?session.Caption[..300]:session.Caption,TextAlign.TopLeft);UI.Label("Behavior: "+session.Mode);UI.Text(session.Status,TextAlign.TopLeft);UI.Text(session.NextPrompt,TextAlign.TopLeft);}

            UI.Label("Behavior policy");UI.Input("policy",ref policy);
            if(UI.Button("Autonomous / apply policy"))Mode("autonomous");if(UI.Button("Standing recovery"))Mode("recovery");if(UI.Button("Behavior off"))Interrupt();
            if(UI.Button(continuous?"Stop continuous":"Start continuous"))
            {if(continuous)Interrupt();else if(job==null&&capture==null){Interrupt();continuous=true;loop=false;player.Loop=false;}}
            UI.Label($"Prefetch lead: {prefetchSeconds:F1}s");UI.HSlider("prefetch",ref prefetchSeconds,.5f,10f,.5f);
            UI.WindowEnd();
        }
        if(showMedia)
        {
            UI.WindowBegin("Voice and capture",ref mediaPanel,new Vec2(.38f,0));
            UI.Label("StereoKit microphone (default or device name)");UI.Input("mic",ref micDevice);if(microphone!=null)UI.Label("Recording microphone...");
            UI.Toggle("Voice activity detection",ref voiceVad);UI.Label($"Record up to {voiceSeconds:F0} seconds");UI.HSlider("voiceSeconds",ref voiceSeconds,1,15,1);
            UI.PushEnabled(!ImportBusy()&&job==null&&capture==null);if(UI.Button("Record voice & generate"))StartJob("Voice");
            UI.Label("Capture source (browser-camera or Engine source)");UI.Input("captureSource",ref captureSource);if(OperatingSystem.IsLinux()&&!OperatingSystem.IsAndroid()){UI.Label("V4L2 camera device");UI.Input("cameraDevice",ref cameraDevice);}else UI.Label("Use an Engine registered source; local camera unavailable");
            UI.Label($"Capture FPS {captureFps:F0}");UI.HSlider("captureFps",ref captureFps,5,30,1);if(UI.Button("Start video capture"))StartCapture();UI.PopEnabled();
            if(capture!=null&&UI.Button("Stop capture / load VRMA"))capture.Stop();UI.Text(mediaStatus,TextAlign.TopLeft);UI.WindowEnd();
        }
        if(capture==null)player.Update(dt);avatar.Apply(livePose??player.Current);PublishSession();
        if(grab){UI.HandleBegin("avatar-handle",ref handle,avatar.Model.Bounds*scale);avatar.Draw(Vec3.Zero,player.Travel,scale);UI.HandleEnd();}
        else{handle.position=new Vec3(-.35f,height,-distance);avatar.Draw(handle.position,player.Travel,scale);}
    });
}
catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;SK.Shutdown();}
finally
{
    session?.Dispose();capture?.Dispose();cancellation?.Cancel();
    // Do not wait for transport or decoding during shutdown. Observe fault and release the token after worker exits.
    if(job!=null){var tokenSource=cancellation;_=job.ContinueWith(t=>{_=t.Exception;tokenSource?.Dispose();},TaskScheduler.Default);}
    else cancellation?.Dispose();
}
}
}
internal sealed record JobResult(string Status,string? Text=null,MotionClip? Clip=null,byte[]? Bytes=null);
