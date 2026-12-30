using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Net;
using System.Net.Http;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;

namespace Desk {
internal sealed class Release {
    internal const string Api="https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest";
    internal const string Base="https://github.com/Flowseal/zapret-discord-youtube/releases/download/";
    internal string Tag;
    internal Asset Zip;
    public class Asset { public string name, digest, browser_download_url; public int size; }
    public class Info { public string tag_name; public bool draft,prerelease; public Asset[] assets; }

    internal static void Require(bool good,string reason) {
        if(!good) throw new InvalidDataException(reason);
    }
    internal static bool Valid(string s) {
        return s!=null && Regex.IsMatch(s,@"\A[0-9]{1,6}(\.[0-9]{1,6}){1,3}\z");
    }
    internal static string Hash(Stream stream) {
        using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    internal static string Hash(string path) {
        using(var file=File.OpenRead(path)) return Hash(file);
    }
    internal static bool Trusted(Uri u) {
        return u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" &&
            (u.Host=="github.com" || u.Host=="release-assets.githubusercontent.com" || u.Host=="objects.githubusercontent.com");
    }
    static byte[] Fetch(string url,int limit,CancellationToken cancel) {
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        using(var client=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false})) {
            timeout.CancelAfter(45000);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretDesk/1.0");
            var u=new Uri(url);
            try {
                for(int hop=0;hop<4;hop++) {
                    Require((hop==0 && url==Api) || (url!=Api && Trusted(u)), "Недопустимый адрес загрузки");
                    using(var r=client.GetAsync(u,HttpCompletionOption.ResponseHeadersRead,timeout.Token).GetAwaiter().GetResult()) {
                        int code=(int)r.StatusCode;
                        if(code>=300 && code<400 && r.Headers.Location!=null) {
                            u=new Uri(u,r.Headers.Location); continue;
                        }
                        Require(code==200, "GitHub • HTTP "+code+(code==403?" • проверьте лимит запросов":""));
                        Require((r.Content.Headers.ContentLength??0)<=limit,"Слишком большой файл");
                        using(var source=r.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using(timeout.Token.Register(source.Dispose))
                        using(var result=new MemoryStream()) {
                            var b=new byte[32768]; int n;
                            while((n=source.Read(b,0,b.Length))>0) {
                                timeout.Token.ThrowIfCancellationRequested();
                                Require(result.Length+n<=limit,"Загрузка превысила лимит");
                                result.Write(b,0,n);
                            }
                            return result.ToArray();
                        }
                    }
                }
                throw new IOException("Слишком много перенаправлений GitHub");
            } catch(Exception) {
                cancel.ThrowIfCancellationRequested();
                if(timeout.IsCancellationRequested) throw new TimeoutException("GitHub не ответил за 45 секунд");
                throw;
            }
        }
    }
    internal static Release Latest(CancellationToken cancel) {
        string json=Encoding.UTF8.GetString(Fetch(Api,1024*1024,cancel));
        var info=new JavaScriptSerializer().Deserialize<Info>(json);
        Require(Valid(info.tag_name) && !info.draft && !info.prerelease,"Неподдерживаемый тег GitHub");
        string zip="zapret-discord-youtube-"+info.tag_name+".zip";
        var release=new Release {Tag=info.tag_name,Zip=info.assets.SingleOrDefault(x=>x.name==zip)};
        foreach(var a in new[]{release.Zip}) {
            Require(a!=null && a.browser_download_url==Base+release.Tag+"/"+a.name,"Не найден официальный ZIP или SHA-256");
            Require(Regex.IsMatch(a.digest??"",@"\Asha256:[a-f0-9]{64}\z"),"Нет SHA-256 в метаданных GitHub");
        }
        if(release.Tag=="2.0.0") Require(release.Zip.digest=="sha256:d684dd566ff286a4c4fc5615e06455058859f01e98142e2853468a9509ac3d70","Неизвестный архив 2.0.0");
        return release;
    }
    internal static byte[] Checked(Asset a,int max,CancellationToken ct) {
        var b=Fetch(a.browser_download_url,max,ct);
        using(var s=new MemoryStream(b))
            Require(b.Length==a.size && "sha256:"+Hash(s)==a.digest,"Неверный SHA-256 • "+a.name);
        return b;
    }
    internal string Install(Vault v,CancellationToken ct) {
        var zip=Checked(Zip,40*1024*1024,ct);
        return Extract(v,zip,ct);
    }
    const string Allowed=@"\A(bin/(winws2\.exe|cygwin1\.dll|WinDivert\.dll|WinDivert64\.sys|[a-zA-Z0-9_-]+\.bin)|lists/[a-zA-Z0-9_-]+\.txt|lua/[a-zA-Z0-9_-]+\.lua|general( \([A-Z0-9 ]+\))?\.bat|service\.bat)\z";
    internal static void SafePath(string root,string p) {
        Require(p.StartsWith(root,StringComparison.Ordinal) && p.IndexOfAny(new[]{'\\',':','\0'})<0 &&
            !p.TrimEnd('/').Split('/').Any(s=>s.Length==0 || s==".." || s=="." || s.EndsWith(" ") || s.EndsWith(".") ||
            Regex.IsMatch(s,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase)),
            "Недопустимый путь ZIP");
    }
    internal string Extract(Vault v,byte[] zip,CancellationToken ct) {
        Require(Valid(Tag),"Некорректная версия");
        using(var m=new MemoryStream(zip)) Require("sha256:"+Hash(m)==Zip.digest,"SHA-256 архива не совпал");
        string root="zapret-discord-youtube-"+Tag+"/", slot=Tag+"_"+Guid.NewGuid().ToString("N");
        string dest=v.Dir(slot);
        using(var archive=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read)) {
            Require(archive.Entries.Count<600,"Превышен лимит записей ZIP");
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var needed=new Dictionary<string,ZipArchiveEntry>();
            long bytes=0;
            foreach(var e in archive.Entries) {
                string p=e.FullName; SafePath(root,p);
                string rel=p.Substring(root.Length);
                if(!Regex.IsMatch(rel,Allowed)) continue;
                if(rel.EndsWith(".bat")) rel="profiles/"+Path.GetFileNameWithoutExtension(rel)+".txt";
                Require(seen.Add(rel) && e.Length<=16000000 && (bytes+=e.Length)<=50000000,"Повтор или неверный размер файла");
                needed.Add(rel,e);
            }
            Require(Vault.Required.All(n=>seen.Contains(n)),"Неполный комплект Flowseal 2.x");
            Directory.CreateDirectory(dest);
            foreach(string d in Vault.Folders) Directory.CreateDirectory(Path.Combine(dest,d));
            foreach(var pair in needed) {
                ct.ThrowIfCancellationRequested();
                string path=Path.Combine(dest,pair.Key);
                var e=pair.Value;
                using(var input=e.Open())
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)) {
                    byte[] buf=new byte[32768]; int n;
                    while((n=input.Read(buf,0,buf.Length))>0) {
                        Require(output.Length+n<=e.Length,"Превышен размер файла ZIP"); output.Write(buf,0,n);
                    }
                    Require(output.Length==e.Length,"Неполный файл ZIP");
                }
            }
            foreach(string n in new[]{"ipset-exclude-user","list-general-user","list-exclude-user"}) {
                string p=Path.Combine(dest,"lists/"+n+".txt");
                if(!File.Exists(p)) File.WriteAllText(p,n.StartsWith("ipset")?"203.0.113.113/32\r\n":"domain.example.abc\r\n",Encoding.ASCII);
            }
            File.WriteAllLines(Path.Combine(dest,"hashes.txt"),Vault.Snapshot(dest));
        }
        v.Verify(slot);
        foreach(var p in Vault.Profiles(dest)) Vault.Arguments(dest,p,true);
        ct.ThrowIfCancellationRequested();
        v.Switch(slot);
        return slot;
    }
}

internal class Vault {
    internal static readonly string[] Required={"bin/winws2.exe","bin/cygwin1.dll","bin/WinDivert.dll","bin/WinDivert64.sys",
        "profiles/general.txt","profiles/service.txt","lua/zapret-lib.lua","lua/zapret-antidpi.lua","lua/blobs.lua",
        "lists/list-general.txt","lists/list-google.txt","lists/ipset-all.txt","lists/list-exclude.txt","lists/ipset-exclude.txt"};
    internal static readonly string[] Folders={"bin","lists","profiles","lua"};
    internal static string[] Profiles(string dest) {
        return Directory.GetFiles(Path.Combine(dest,"profiles"),"general*.txt").Select(p=>Path.GetFileNameWithoutExtension(p))
            .OrderBy(n=>Regex.Replace(n,@"\d+",m=>m.Value.PadLeft(3,'0')),StringComparer.Ordinal).ToArray();
    }
    internal const string VoiceName="Discord Voice";
    internal const string MobileName="МегаФон • Discord";
    // Flowseal 2.0.0 registers these small templates in blobs.lua.
    // Match only the initial Discord discovery, not generic STUN or ongoing media.
    const string MobileVoice="--name=\"Discord Voice\" --filter-udp=19294-19344,50000-50100 "+
        "--filter-l7=discord --out-range=-n3 --payload=discord_ip_discovery "+
        "--lua-desync=fake:blob=stun:repeats=1 --lua-desync=fake:blob=stun2:repeats=1";
    internal static bool ManualOnly(string name) {return name==VoiceName || name==MobileName;}
    const string VoiceBase="general (ALT6)", VoiceSource="general (ALT12)";
    internal static string[] MenuProfiles(string dest) {
        var names=Profiles(dest);
        if(!Path.GetFileName(dest).StartsWith("2.0.0_",StringComparison.Ordinal))return names;
        var local=new List<string>();
        if(names.Contains(VoiceBase) && File.Exists(Path.Combine(dest,"bin/stun.bin")) &&
            File.Exists(Path.Combine(dest,"bin/stun2.bin")))local.Add(MobileName);
        if(names.Contains(VoiceBase) && names.Contains(VoiceSource))local.Add(VoiceName);
        return names.Take(1).Concat(local).Concat(names.Skip(1)).ToArray();
    }
    static Match VoiceSection(string args) {
        var sections=Regex.Matches(args,@"(?<!\S)--name=""Discord Voice""\s+.*?(?=\s+--new(?:\s|$))");
        Release.Require(sections.Count==1 && sections[0].Value.Contains("--filter-udp=19294-19344,50000-50100 ") &&
            sections[0].Value.Contains("--filter-l7=discord,stun ") && !sections[0].Value.Contains("--name=\"Discord Media\""),
            "Несовместимый блок Discord Voice.");
        return sections[0];
    }
    internal static string Arguments(string dest,string name,bool youtube) {
        if(ManualOnly(name)) {
            Release.Require(MenuProfiles(dest).Contains(name),"Нет компонентов для профиля "+name+" в Flowseal 2.0.0.");
            bool mobile=name==MobileName;
            // Both local profiles must use identical rules outside Discord Voice.
            string original=Arguments(dest,VoiceBase,youtube);
            var old=VoiceSection(original);
            string voice=mobile?MobileVoice:VoiceSection(Arguments(dest,VoiceSource,youtube)).Value;
            string mixed=original.Remove(old.Index,old.Length).Insert(old.Index,voice);
            Release.Require(mixed.Length<30000,"Слишком длинный профиль "+name+".");
            return mixed;
        }
        Release.Require(Profiles(dest).Contains(name),"Профиль не найден");
        var data=File.ReadAllText(Path.Combine(dest,"profiles/"+name+".txt"));
        var m=Regex.Match(data,@"(?im)^start [^\r\n]*?""%BIN%winws2\.exe""\s+");
        Release.Require(m.Success,"Неверный формат профиля "+name);
        string options="", profile="";
        if(youtube) {
            var service=File.ReadAllText(Path.Combine(dest,"profiles/service.txt"));
            options=Regex.Match(service,@"(?im)^set ""YoutubeWSOptions=(--wf-[^\r\n]+)""").Groups[1].Value;
            string act=Regex.Match(service,@"(?im)^call :youtube_ws_mode ws-disorder ""([^""\r\n]+)""").Groups[1].Value;
            profile=Regex.Match(service,@"(?im)^set ""YoutubeWSProfile=(--name=[^\r\n]+)""").Groups[1].Value.Replace("%YoutubeWSActions%",act);
            Release.Require(options!="" && profile!="" && act!="","Неизвестный формат YouTube WS");
        }
        string args=Regex.Replace(data.Substring(m.Index+m.Length),@"\^\s*\r?\n"," ").Trim()
            .Replace("%YoutubeWSOptions%",options).Replace("%YoutubeWSProfile%",profile)
            .Replace("%GameFilterTCP%","12").Replace("%GameFilterUDP%","12").Replace("%GameFilter%","12")
            .Replace("%LUA%",@"..\lua\").Replace("%LISTS%",@"..\lists\").Replace("%BIN%",@".\");
        Release.Require(args.Length<30000 && args.StartsWith("--wf-") && !Regex.IsMatch(args,@"[%\r\n&|<>^]"),"Неизвестные параметры "+name);
        foreach(Match file in Regex.Matches(args,@"""(\.\.\\(?:lua|lists)\\[A-Za-z0-9._-]+)"""))
            Release.Require(File.Exists(Path.Combine(dest,"bin",file.Groups[1].Value)),"Нет файла "+file.Groups[1].Value);
        return args;
    }
    internal static string[] Snapshot(string dest) {
        var lines=new List<string>();
        foreach(var d in Folders) {
            var folder=Path.Combine(dest,d); NoLink(folder);
            foreach(string f in Directory.GetFileSystemEntries(folder).OrderBy(n=>n,StringComparer.Ordinal)) {
                NoLink(f); Release.Require(File.Exists(f),"Лишняя папка");
                lines.Add(Release.Hash(f)+" "+d+"/"+Path.GetFileName(f));
            }
        }
        return lines.ToArray();
    }
    readonly string root, state;
    internal string Active="", Previous="";
    internal string Version { get {return Active.Split('_')[0];} }
    internal Vault(string root) {
        this.root=root; state=Path.Combine(root,"versions.txt");
        if(File.Exists(state)) {
            var a=File.ReadAllLines(state);
            Release.Require(a.Length==2,"Повреждён versions.txt"); Dir(a[0]); if(a[1]!="") Dir(a[1]);
            Active=a[0]; Previous=a[1];
        }
    }
    internal static void NoLink(string path) {
        if(Directory.Exists(path)||File.Exists(path))
            Release.Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Ссылка вместо компонента");
    }
    internal string Dir(string slot) {
        var parts=slot.Split('_');
        Release.Require(parts.Length==2 && Release.Valid(parts[0]) && Regex.IsMatch(parts[1],@"\A[a-f0-9]{32}\z"),"Неверный каталог версии");
        string path=Path.Combine(root,slot); NoLink(root); NoLink(path);
        return path;
    }
    internal void Switch(string slot) {
        string tmp=state+"."+Guid.NewGuid().ToString("N");
        File.WriteAllLines(tmp,new[]{slot,Active});
        if(File.Exists(state)) File.Replace(tmp,state,null); else File.Move(tmp,state);
        Previous=Active; Active=slot;
    }
    internal void Rollback() {Verify(Previous); Switch(Previous);}
    internal void Verify(string slot) {
        Release.Require(slot!="","Ядро не установлено");
        string path=Dir(slot);
        string manifest=Path.Combine(path,"hashes.txt"); NoLink(manifest);
        foreach(var n in Required) Release.Require(File.Exists(Path.Combine(path,n)),"Нет "+n);
        Release.Require(Snapshot(path).SequenceEqual(File.ReadAllLines(manifest)),"Состав файлов или SHA-256 изменился");
        Signature.Check(Path.Combine(path,"bin/WinDivert64.sys"));
    }
}
internal static class Signature {
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct FileInfoW { public uint Size; [MarshalAs(UnmanagedType.LPWStr)] public string Path; public IntPtr Handle,Subject; }
    [StructLayout(LayoutKind.Sequential)]
    struct Data { public uint Size; public IntPtr Policy,Sip; public uint Ui,Revocation,Choice; public IntPtr File; public uint Action; public IntPtr State,Url; public uint Flags,Context; }
    [DllImport("wintrust.dll",ExactSpelling=true)]
    static extern uint WinVerifyTrust(IntPtr hwnd,ref Guid id,ref Data data);
    internal static void Check(string path) {
        var id=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var f=new FileInfoW {Size=(uint)Marshal.SizeOf(typeof(FileInfoW)),Path=path};
        var d=new Data {Size=(uint)Marshal.SizeOf(typeof(Data)),Ui=2,Choice=1,Flags=0x1000,File=Marshal.AllocHGlobal((int)f.Size)};
        Marshal.StructureToPtr(f,d.File,false);
        try {
            uint result=WinVerifyTrust(new IntPtr(-1),ref id,ref d);
            Release.Require(result==0,"Подпись WinDivert64.sys не подтверждена • 0x"+result.ToString("X8"));
        } finally {Marshal.DestroyStructure(d.File,typeof(FileInfoW)); Marshal.FreeHGlobal(d.File);}
    }
}
}
