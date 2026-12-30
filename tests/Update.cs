using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Threading;
using Desk;
class Update {
    static void Reject(Action a) {
        try {a();} catch(InvalidDataException e) {Console.WriteLine("OK blocked: "+e.Message); return;}
        throw new Exception("Test failed: not blocked");
    }
    static void Main(string[] args) {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var ct=CancellationToken.None;
        var v=new Vault(Path.GetFullPath("tests/sandbox-"+Guid.NewGuid().ToString("N")));
        var r=Release.Latest(ct);
        Console.WriteLine(r.Tag+" "+r.Zip.digest);
        var b=Release.Checked(r.Zip,40000000,ct);
        var first=r.Extract(v,b,ct);
        var profiles=Vault.Profiles(v.Dir(first));
        if(r.Tag=="2.0.0" && profiles.Length!=24)throw new Exception("Unexpected profile count");
        foreach(var name in profiles) {
            if(!name.StartsWith("general",StringComparison.Ordinal))throw new Exception("Unexpected profile");
            Vault.Arguments(v.Dir(first),name,false);
            Vault.Arguments(v.Dir(first),name,true);
        }
        Console.WriteLine("OK "+profiles.Length+" upstream profiles, WS off/on");
        Console.WriteLine("Verified "+first);
        var next=r.Extract(v,b,ct);
        if(next==first || v.Active!=next || v.Previous!=first) throw new Exception("Switch");
        v.Rollback();
        if(v.Active!=first || v.Previous!=next) throw new Exception("Rollback");
        Console.WriteLine("OK switch + rollback (same release, two slots)");
        b[0]^=1; Reject(()=>r.Extract(v,b,ct));
        Reject(()=>Release.SafePath("base/","base/../../escape"));
        Reject(()=>Release.SafePath("base/","base/bin/winws.exe:stream"));
        Reject(()=>v.Dir("../escape"));
        File.AppendAllText(Path.Combine(v.Dir(next),"profiles/general.txt"),"test");
        Reject(()=>v.Rollback());
        v.Verify(first);
        if(v.Active!=first || Release.Trusted(new Uri("https://github.com.invalid/"))) throw new Exception("Unsafe");
        Console.WriteLine("OK active unchanged and invalid host rejected");
    }
}
