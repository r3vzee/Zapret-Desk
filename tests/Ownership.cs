using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using Desk;

// The fixture copy is named winws2.exe only inside a temporary test directory.
// It does nothing but wait. No drivers, traffic, or actual Flowseal executables.
class Ownership {
    static void Expect(bool condition,string label) {
        if(!condition)throw new Exception(label);
        Console.WriteLine("OK "+label);
    }
    static void Main(string[] args) {
        if(args.Length>0){Thread.Sleep(40000);return;}
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-"+Guid.NewGuid().ToString("N"));
        string stub=Path.Combine(folder,"winws2.exe");
        Directory.CreateDirectory(folder);
        try {
            File.Copy(Process.GetCurrentProcess().MainModule.FileName,stub);
            using(var normal=new Child())
            using(var trial=new Child())
            using(var external=new Child()) {
                Expect(!Child.HasExternal(normal,null),"no core initially");
                trial.Start(stub,"idle",c=>{});
                Expect(Child.HasExternal(normal,null),"reproduced old false positive without trial identity");
                Expect(!Child.HasExternal(normal,trial),"active trial belongs to picker");
                external.Start(stub,"idle",c=>{});
                Expect(Child.HasExternal(normal,trial),"second independently owned process detected");
                trial.Dispose();
                Expect(external.Running,"trial shutdown leaves external untouched");
                external.Dispose();
                normal.Start(stub,"idle",c=>{});
                Expect(!Child.HasExternal(normal,null),"normal launch recognized");
                normal.Dispose();
                for(int i=0;i<24;i++) {
                    if(Child.HasExternal(normal,null))throw new Exception("Stale trial at "+i);
                    trial.Start(stub,"idle",c=>{});
                    if(Child.HasExternal(normal,trial))throw new Exception("False positive at "+i);
                    trial.Dispose();
                }
                Expect(!Child.HasExternal(normal,null),"24 trial switches with no stale processes");
            }
        } finally {
            if(File.Exists(stub))File.Delete(stub);
            Directory.Delete(folder,false);
        }
    }
}
