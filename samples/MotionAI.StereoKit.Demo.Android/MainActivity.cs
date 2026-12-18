using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using global::StereoKit;
using MotionAI.DotNet;

namespace MotionAI.StereoKit.Demo;

[Activity(Name="jp.takagolab.motionstudio.MainActivity", Label="MotionAI StereoKit Demo", MainLauncher=true,
    Exported=true, LaunchMode=LaunchMode.SingleTask, ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.KeyboardHidden,
    Theme="@android:style/Theme.Material.NoActionBar.Fullscreen")]
[IntentFilter(new[]{Intent.ActionMain}, Categories=new[]{Intent.CategoryLauncher,"com.oculus.intent.category.VR"})]
public sealed class MainActivity : Activity
{
    Thread? renderThread; int stopping;
    const int ImportRequest = 42;
    TaskCompletionSource<EngineConnectionSettings?>? picker;
    readonly object pickerGate = new();

    Task<EngineConnectionSettings?> PickSettings()
    {
        var pending = new TaskCompletionSource<EngineConnectionSettings?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(pickerGate) { if(picker!=null)throw new InvalidOperationException("Picker already open."); picker=pending; }
        RunOnUiThread(()=>
        {
            try
            {
                if(IsFinishing||IsDestroyed)throw new InvalidOperationException();
                using var intent=new Intent(Intent.ActionOpenDocument);
                intent.AddCategory(Intent.CategoryOpenable);
                // Some providers label JSON as text/plain or application/octet-stream.
                intent.SetType("*/*"); intent.AddFlags(ActivityFlags.GrantReadUriPermission);
                StartActivityForResult(intent,ImportRequest);
            }
            catch(Exception) { lock(pickerGate){if(picker==pending)picker=null;} pending.TrySetException(new IOException("File picker unavailable.")); }
        });
        return pending.Task;
    }
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode,resultCode,data);
        if(requestCode!=ImportRequest)return;
        TaskCompletionSource<EngineConnectionSettings?>? pending;
        lock(pickerGate){pending=picker;picker=null;}
        if(pending==null)return;
        var uri=data?.Data;
        if(resultCode!=Result.Ok||uri==null){pending.TrySetResult(null);return;}
        if(uri.Scheme!="content"){pending.TrySetException(new IOException("Invalid settings source."));return;}
        _=Task.Run(()=>
        {
            try { using var stream=ContentResolver!.OpenInputStream(uri)??throw new IOException(); pending.TrySetResult(EngineConnectionSettings.Read(stream,httpsOnly:true)); }
            catch(Exception) { pending.TrySetException(new IOException("Cannot read Engine settings.")); }
            finally { uri.Dispose(); }
        });
    }
    Task<EngineConnectionSettings?> ReadStagedSettings()=>Task.Run<EngineConnectionSettings?>(()=>
    {
        var folder=GetExternalFilesDir(null)??throw new IOException("External files directory unavailable.");
        using var stream=File.OpenRead(Path.Combine(folder.AbsolutePath,"engine.json"));
        return EngineConnectionSettings.Read(stream,httpsOnly:true);
    });
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        if(CheckSelfPermission(global::Android.Manifest.Permission.RecordAudio)!=Permission.Granted)RequestPermissions(new[]{global::Android.Manifest.Permission.RecordAudio},1);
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
        var store=new AndroidSettingsStore(dir);
        _=GetExternalFilesDir(null); // Ensure the optional ADB staging directory exists.
        SK.AndroidActivity=this;
        renderThread=new Thread(()=>
        {
            try{DemoApp.Run(new[]{Path.Combine(dir,"milo.vrm"),Path.Combine(dir,"wave.vrma"),"--xr","--config",Path.Combine(dir,"engine.json")},()=>CheckSelfPermission(global::Android.Manifest.Permission.RecordAudio)==Permission.Granted,()=>Volatile.Read(ref stopping)!=0,store.Load,store.Save,PickSettings,ReadStagedSettings);}
            catch(Exception e){global::Android.Util.Log.Error("MotionAI",e.ToString());}
            finally{RunOnUiThread(()=>Finish());}
        });renderThread.Start();
    }
    protected override void OnDestroy(){Interlocked.Exchange(ref stopping,1);lock(pickerGate){picker?.TrySetCanceled();picker=null;}base.OnDestroy();}
}
