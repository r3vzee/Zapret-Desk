using System;
using System.IO;
using System.Reflection;
using System.Net;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Desk;
class TrayTests {
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    static T Field<T>(object target,string key){return (T)target.GetType().GetField(key,Flags).GetValue(target);}
    static void Check(bool state,string text){if(!state)throw new Exception(text);Console.WriteLine("OK "+text);}
    static void NoTimers(Control parent) {
        foreach(Control c in parent.Controls) {
            var m=c is ActionButton? Field<Motion>(c,"fade") : c is Card ? Field<Motion>(c,"wave") : null;
            if(m!=null && Field<System.Windows.Forms.Timer>(m,"timer").Enabled) throw new Exception("Active animation: "+c.Name);
            NoTimers(c);
        }
    }
    [STAThread] static int Main(string[] args) {
        if(args.Length>0){Thread.Sleep(30000);return 0;}
        Application.EnableVisualStyles();
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var app=new Window();
        var tray=Field<NotifyIcon>(app,"tray");
        var menu=tray.ContextMenuStrip;
        var owned=Field<Child>(app,"core");
        int seen=0;
        tray.BalloonTipShown+=delegate {seen++;};
        Exception failure=null;
        Process dummy=null;
        app.Shown+=async delegate {
            try {
                await Task.Delay(900);
                Check(Field<bool>(app,"checkedOnOpen"),"startup request");
                NoTimers(app);
                Check(!Field<bool>(app,"notified"),"no hint before hiding");
                owned.Start(Application.ExecutablePath,"--dummy",code=>{});
                dummy=Process.GetProcessById(owned.Id);
                app.Close();await Task.Delay(350);
                Check(!app.Visible && !app.IsDisposed && tray.Visible && owned.Running,"close keeps owned process + icon");
                Check(Field<bool>(app,"notified"),"first hide requests notification");
                menu.Items["open"].PerformClick();
                await Task.Delay(700);Check(app.Visible,"menu restore");
                NoTimers(app);
                app.Close();await Task.Delay(250);
                Check(!app.Visible && Field<bool>(app,"notified") && seen<=1,"second hide, no duplicate hint");
                Console.WriteLine("BalloonTipShown count from Windows: "+seen);
                NoTimers(app);
                var click=typeof(NotifyIcon).GetMethod("OnMouseClick",Flags);
                click.Invoke(tray,new object[]{new MouseEventArgs(MouseButtons.Left,1,1,1,0)});
                Check(app.Visible,"left-click restore");
                var work=typeof(Window).GetMethod("Work",Flags);
                Func<CancellationToken,Task> wait=ct=>Task.Delay(30000,ct);
                work.Invoke(app,new object[]{wait});
                app.Close();
                menu.Items["quit"].PerformClick();
            } catch(Exception ex){failure=ex;typeof(Window).GetMethod("ExitDesk",Flags).Invoke(app,null);}
        };
        Application.Run(app);
        if(failure!=null)throw failure;
        Check(!tray.Visible && menu.IsDisposed && dummy.WaitForExit(2000),"exit from tray cancels task, removes icon, stops owned process");
        return 0;
    }
}
