using System.Diagnostics;
using MotionAI.Core;
using MotionAI.StereoKit;
using StereoKit;

if(args.Length<2 || args.Contains("--help"))
{
    Console.WriteLine("Usage: MotionStudio avatar.vrm motion.vrma [--simulator|--xr] [--yaw DEGREES]");
    return;
}
var avatarPath=Path.GetFullPath(args[0]); var motionPath=Path.GetFullPath(args[1]);
var clip=MotionClip.Read(motionPath);
var settings=new SKSettings { appName="MotionAI Motion Studio",mode=args.Contains("--xr")?AppMode.XR:AppMode.Simulator };
if(!SK.Initialize(settings)){Console.Error.WriteLine("StereoKit initialization failed");Environment.ExitCode=1;return;}
try
{
    var avatar=new VrmAvatar(avatarPath);
    int yawIndex=Array.IndexOf(args,"--yaw");
    if(yawIndex>=0)avatar.YawDegrees=float.Parse(args[yawIndex+1],System.Globalization.CultureInfo.InvariantCulture);
    var player=new MotionPlayer(); player.Play(clip,0);
    Console.WriteLine($"VRM {(avatar.Rig.IsVrm0?"0.x":"1.0")} | {avatar.BoneCount} bones | hip height {avatar.Rig.HipHeight:F3}m");
    Console.WriteLine($"VRMA {clip.Name} | {clip.Rotations.Count} rotation tracks | {clip.Duration:F3}s");
    var panel=new StereoKit.Pose(new Vec3(.45f,-.15f,-.85f),Quat.Identity);
    bool loop=true, root=false; float speed=1,scale=1, distance=2.5f, height=-1.4f, yaw=avatar.YawDegrees;
    string status="Ready"; var clock=Stopwatch.StartNew(); double last=clock.Elapsed.TotalSeconds;
    SK.Run(()=>
    {
        double now=clock.Elapsed.TotalSeconds; float dt=(float)Math.Clamp(now-last,0,.1);last=now;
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
        if(UI.Button("Quit"))SK.Quit();
        UI.Label(status); UI.WindowEnd();
        player.Update(dt);avatar.Apply(player.Current);
        avatar.Draw(new Vec3(-.35f,height,-distance),player.Travel,scale);
    });
}
catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;SK.Shutdown();}
