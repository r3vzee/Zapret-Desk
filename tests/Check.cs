using System;
using System.IO;
using Desk;
using System.Threading;
using System.Diagnostics;
class Check {
 static void Main(string[] args) {
    if(args.Length>0){Thread.Sleep(60000);return;}
    string file=Process.GetCurrentProcess().MainModule.FileName;
    using(var other=new Child())
    using(var self=new Child()) {
        other.Start(file,"dummy",i=>{});
        self.Start(file,"dummy",i=>{});
        var p=Process.GetProcessById(self.Id);
        self.Dispose();
        if(!p.HasExited || !other.Running) throw new Exception("Stop failed");
        Console.WriteLine("OK stopped only owned dummy, second process intact");
    }
    foreach(string s in new[]{"http://example.org","https://user@example.org","a b","https://example.org:1234"}){
        try{Checks.Address(s);throw new Exception("URL accepted");}catch(ArgumentException){}
    }
    var url=Checks.Address("https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest");
    try{Checks.Probe(url,new CancellationToken(true)).GetAwaiter().GetResult();throw new Exception("Cancel failed");}
    catch(OperationCanceledException){Console.WriteLine("OK URL validation and cancellation");}
 }
}
