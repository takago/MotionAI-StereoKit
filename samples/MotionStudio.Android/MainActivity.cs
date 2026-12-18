using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using StereoKit;

[Activity(Name="jp.takagolab.motionstudio.MainActivity", Label="MotionAI Studio", MainLauncher=true,
    Exported=true, LaunchMode=LaunchMode.SingleTask, ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.KeyboardHidden,
    Theme="@android:style/Theme.Material.NoActionBar.Fullscreen")]
[IntentFilter(new[]{Intent.ActionMain}, Categories=new[]{Intent.CategoryLauncher,"com.oculus.intent.category.VR"})]
public sealed class MainActivity : Activity
{
    Thread? renderThread; int stopping;
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        if(CheckSelfPermission(Android.Manifest.Permission.RecordAudio)!=Permission.Granted)RequestPermissions(new[]{Android.Manifest.Permission.RecordAudio},1);
        else LaunchStudio();
    }
    public override void OnRequestPermissionsResult(int requestCode,string[] permissions,Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode,permissions,grantResults);
        if(requestCode==1)LaunchStudio(); // Denying microphone must not prevent offline playback.
    }
    void LaunchStudio()
    {
        if(renderThread!=null||IsFinishing)return;
        string dir=FilesDir!.AbsolutePath;
        foreach(string file in new[]{"milo.vrm","wave.vrma"})
        {
            string dest=Path.Combine(dir,file);using var source=Assets!.Open(file);using var output=File.Create(dest);source.CopyTo(output);
        }
        Directory.SetCurrentDirectory(dir);
        SK.AndroidActivity=this;
        renderThread=new Thread(()=>
        {
            try{StudioApp.Run(new[]{Path.Combine(dir,"milo.vrm"),Path.Combine(dir,"wave.vrma"),"--xr","--config",Path.Combine(dir,"engine.json")},()=>CheckSelfPermission(Android.Manifest.Permission.RecordAudio)==Permission.Granted,()=>Volatile.Read(ref stopping)!=0);}
            catch(Exception e){Android.Util.Log.Error("MotionAI",e.ToString());}
            finally{RunOnUiThread(()=>Finish());}
        });renderThread.Start();
    }
    protected override void OnDestroy(){Interlocked.Exchange(ref stopping,1);base.OnDestroy();}
}
