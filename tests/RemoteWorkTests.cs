using System;
using System.Collections.Generic;
using System.Diagnostics;
using CodexHalo;
using JarvisHalo;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
internal static class RemoteWorkTests
{
    static int count;
    static void Check(bool ok, string test)
    {
        if (!ok) throw new Exception(test);
        count++;
    }
    static HostProcessRecord Row(int id,int parent,string name) {
        return new HostProcessRecord {ProcessId=id, ParentProcessId=parent, Name=name};
    }
    // Only synthetic inputs. No account, log directory or running desktop is needed.
    static void OrbitChecks()
    {
        var now=DateTime.UtcNow;
        var s=new SessionSnapshot();
        var request=new Dictionary<string,object>{{"call_id","sample"},{"name","request_user_input_async"}};
        Questions.Observe(s,"function_call",request,now);
        Questions.Observe(s,"function_call_output",new Dictionary<string,object>{{"call_id","sample"},{"output","{\"accepted\":true}"}},now);
        var copy=new SessionSnapshot();
        Questions.Project(copy,s);
        Check(Questions.Confirmed(copy),"unanswered question");
        Check(RemoteWork.Merge(new AggregateSnapshot{State=copy.State},true).State==HaloState.Attention,"purple first");
        Questions.Observe(s,"task_complete",new Dictionary<string,object>(),now);
        copy=new SessionSnapshot();
        Questions.Project(copy,s);
        Check(!Questions.Confirmed(copy),"completed question cleared");
        Check(Link.Red(Link.Mode(0,false,false)),"offline red");
        Check(!Link.Red(Link.Mode(0,true,false)),"pause suppresses red");
        var flags=BindingFlags.Static | BindingFlags.NonPublic;
        var parse=typeof(Quota).GetMethod("Parse",flags);
        var remaining=typeof(Quota).GetMethod("Remaining",flags);
        var latest=typeof(Quota).GetField("latest",flags);
        long reset=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+3600;
        var sample=new {type="event_msg", timestamp=now.ToString("o"), payload=new {
            type="token_count", rate_limits=new {limit_id="codex",
            primary=new {window_minutes=300, used_percent=20,resets_at=reset},
            secondary=new {window_minutes=10080,used_percent=65,resets_at=reset}}}};
        string json=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(sample);
        object entry=parse.Invoke(null,new object[]{json,now});
        Check(entry!=null,"local rate limit sample");
        latest.SetValue(null,entry);
        Check(Math.Abs((double)remaining.Invoke(null,new object[]{now})-0.35)<0.0001,"lower allowance");
        Check((double)remaining.Invoke(null,new object[]{now.AddHours(2)})<0,"expired sample");
        latest.SetValue(null,null);
    }

    static void Preview()
    {
        var panel=new Canvas{Width=720, Height=164, Background=new SolidColorBrush(Color.FromRgb(14,21,35))};
        var states=new[]{HaloState.Thinking,HaloState.Working,HaloState.Attention,HaloState.Done,HaloState.Error};
        var labels=new[]{"思考中","执行中","等你回应","待命","中断"};
        for(int i=0;i<states.Length;i++){
            var halo=new HaloVisual{Width=112,Height=112};
            halo.SetState(states[i],labels[i],1);
            halo.SetSteadyDone(i==3);
            halo.SetTestTime(i==2 ? 3.074 : 1.1);
            Canvas.SetLeft(halo,i*144+16); Canvas.SetTop(halo,10); panel.Children.Add(halo);
            var label=new TextBlock{Text=labels[i],Width=144,TextAlignment=TextAlignment.Center,
                FontSize=15,FontFamily=new FontFamily("Microsoft YaHei UI"),Foreground=Brushes.White};
            Canvas.SetLeft(label,i*144); Canvas.SetTop(label,121); panel.Children.Add(label);
        }
        panel.Measure(new Size(720,164)); panel.Arrange(new Rect(0,0,720,164)); panel.UpdateLayout();
        var bitmap=new RenderTargetBitmap(1440,328,192,192,PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var f=System.IO.File.Create("bin/preview.png")) encoder.Save(f);
    }

    [STAThread]
    static int Main(string[] args)
    {
        var t = new Dictionary<int, HostProcessRecord>();
        var now = DateTime.UtcNow;
        var servers = new Dictionary<int, DateTime> {{1,now}};
        Func<int,DateTime> start = id => now.AddSeconds(id-1);
        Func<bool> active = () => RemoteWork.HasCommand(t, servers, start);
        t[1] = Row(1,0,"codex.exe");
        t[2] = Row(2,1,"node_repl.exe");
        t[3] = Row(3,1,"conhost.exe");
        t[4] = Row(4,0,"codex.exe");
        t[5] = Row(5,4,"pwsh.exe");
        Check(!active(),"connected idle, local Codex busy");
        t[6] = Row(6,1,"pwsh.exe");
        Check(active(),"remote command");
        t[7] = Row(7,2,"powershell.exe");
        t.Remove(6);
        Check(active(),"overlap");
        t.Remove(7);
        Check(!active(),"last command exits");
        t[8] = Row(8,1,"codex.exe");
        t[9] = Row(9,8,"cmd.exe");
        Check(active(),"sandbox");
        servers[1] = now.AddSeconds(-1);
        Check(!active(),"server pid reused");
        servers[1] = now;
        Check(!RemoteWork.HasCommand(t,servers,id=>id==9?DateTime.MinValue:start(id)),"exit race");
        Check(!RemoteWork.HasCommand(t,servers,id=>id==8?now.AddMinutes(1):start(id)),"bridge pid reused");
        t.Remove(1);
        Check(!active(),"server exits");
        foreach (HaloState state in Enum.GetValues(typeof(HaloState))) {
            var local = new AggregateSnapshot { State=state };
            Check(RemoteWork.Merge(local,false)==local,"unchanged local");
            var merged = RemoteWork.Merge(local,true);
            if (state==HaloState.Attention || state==HaloState.Error)
                Check(merged==local,"alert precedence");
            else {
                Check(merged.State==HaloState.Working && local.State==state,"non-mutating merge");
                Check(merged.Label.Contains("+")==(state==HaloState.Working || state==HaloState.Thinking),"source");
            }
        }
        var paused=new AggregateSnapshot {Label="PAUSED"};
        Check(RemoteWork.Merge(paused,true)==paused,"paused");
        // Private fixture only. No changes to the installed monitor or its state.
        OrbitChecks();
        if (args.Length>0 && args[0]=="preview") { Preview(); return 0; }
        if (args.Length>0) using (var self = Process.GetCurrentProcess()) {
            DateTime epoch;
            Check(WindowsProcessProbe.TryGetLiveStartTime(self.Id, out epoch),"live root");
            var fixture = new Dictionary<int,DateTime>{{self.Id,epoch}};
            Func<bool> probe = delegate {
                var snapshot=HostProcessTable.Live(false);
                snapshot[self.Id].Name="codex.exe";
                return RemoteWork.HasCommand(snapshot,fixture,delegate(int pid) {
                    DateTime created;
                    return WindowsProcessProbe.TryGetLiveStartTime(pid,out created) ? created : DateTime.MinValue;
                });
            };
            Check(!probe(),"live idle");
            var psi = new ProcessStartInfo(Environment.SystemDirectory + @"\WindowsPowerShell\v1.0\powershell.exe",
                "-NoProfile -NonInteractive -Command Get-Date | Out-Null; Start-Sleep -Milliseconds 900");
            psi.UseShellExecute=false;
            psi.CreateNoWindow=true;
            using (var shell=Process.Start(psi)) {
                System.Threading.Thread.Sleep(250);
                Check(probe(),"live PowerShell");
                Check(shell.WaitForExit(8000) && shell.ExitCode==0,"shell ended");
                Check(!probe(),"live idle after exit");
            }
        }
        Console.WriteLine("PASS {0} assertions",count);
        if (args.Length>0) using(var remote=new RemoteWork()) {
            bool? previous=null;
            int prevCount=-1;
            for (int i=0;i<Int32.Parse(args[0]);i++) {
                var activeNow=remote.Sample();
                if (previous!=activeNow || prevCount!=remote.ServerCount)
                    Console.WriteLine("{0:HH:mm:ss.fff} remote servers={1} running command={2}", DateTime.Now,remote.ServerCount,activeNow);
                previous=activeNow;
                prevCount=remote.ServerCount;
                System.Threading.Thread.Sleep(300);
            }
            if (remote.ServerCount==0) return 2;
        }
        return 0;
    }
}
