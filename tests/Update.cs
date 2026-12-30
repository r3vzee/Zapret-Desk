using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Threading;
using System.Linq;
using System.Text.RegularExpressions;
using Desk;
class Update {
    static void CheckVoiceProfiles(string folder) {
        var menu=Vault.MenuProfiles(folder);
        var local=new[]{Vault.VoiceName,Vault.MobileName};
        if(!menu.Where(Vault.ManualOnly).OrderBy(n=>n).SequenceEqual(local.OrderBy(n=>n)))
            throw new Exception("Unexpected manual profiles");
        var block=new Regex(@"--name=""Discord Voice""\s+.*?(?=\s+--new\b)");
        foreach(bool ws in new[]{false,true}) {
            string baseline=Vault.Arguments(folder,"general (ALT6)",ws);
            var rules=new System.Collections.Generic.HashSet<string>();
            foreach(string name in local) {
                string args=Vault.Arguments(folder,name,ws);
                if(block.Matches(args).Count!=1 || !rules.Add(block.Match(args).Value) ||
                   block.Replace(args,"")!=block.Replace(baseline,""))
                    throw new Exception("Voice profile mismatch: "+name+" WS="+ws);
            }
        }
        Console.WriteLine("OK distinct manual voice rules, unchanged ALT6 outside voice (WS on/off)");
    }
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
        if(r.Tag=="2.0.0")CheckVoiceProfiles(v.Dir(first));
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
