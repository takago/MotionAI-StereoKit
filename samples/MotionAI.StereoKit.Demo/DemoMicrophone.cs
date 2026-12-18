using global::StereoKit;
using MotionAI.DotNet;
using System.Diagnostics;

namespace MotionAI.StereoKit.Demo;

// Only called on the frame thread. No StereoKit calls on the transport worker.
internal sealed class DemoMicrophone
{
    readonly VoicePcm pcm; readonly Stopwatch clock=Stopwatch.StartNew(); readonly int seconds;
    readonly TaskCompletionSource<byte[]> done=new(TaskCreationOptions.RunContinuationsAsynchronously);
    float[] samples=new float[4096];
    public Task<byte[]> Completion=>done.Task;
    public DemoMicrophone(string device,int seconds,bool vad)
    {
        this.seconds=seconds;pcm=new VoicePcm(seconds,vad);
        if(!Microphone.Start(string.IsNullOrWhiteSpace(device)||device=="default"?null:device))throw new IOException("Microphone failed to start");
        // The persistent stream can contain unread data from a preceding recording.
        try{int left=Microphone.Sound.UnreadSamples;while(left>0){int n=Microphone.Sound.ReadSamples(ref samples);if(n==0)break;left-=n;}}
        catch{Microphone.Stop();throw;}
    }
    public void Poll()
    {
        if(done.Task.IsCompleted)return;
        try
        {
            if(!Microphone.IsRecording)throw new IOException("Microphone stopped");
            int left=Microphone.Sound.UnreadSamples;
            while(left>0&&!pcm.Complete){int n=Microphone.Sound.ReadSamples(ref samples);if(n==0)break;left-=n;pcm.Push(samples,n);}
            if(pcm.Complete||clock.Elapsed.TotalSeconds>=seconds){Microphone.Stop();done.TrySetResult(pcm.Finish());}
        }
        catch(Exception e){try{Microphone.Stop();}catch{}done.TrySetException(e);}
    }
    public void Cancel(){if(done.Task.IsCompleted)return;try{Microphone.Stop();}finally{done.TrySetCanceled();}}
}
