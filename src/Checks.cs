using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.ComponentModel;

namespace Desk {
internal static class Checks {
    internal static Uri Address(string value) {
        Uri u;
        value=value.Trim();
        if(!value.Contains("://")) value="https://"+value;
        if(!Uri.TryCreate(value,UriKind.Absolute,out u) || u.Scheme!="https" || !u.IsDefaultPort ||
          u.UserInfo!="" || u.Fragment!="" || u.Host=="" || value.Any(c=>Char.IsWhiteSpace(c) || Char.IsControl(c)))
            throw new ArgumentException("Введите HTTPS-адрес без логина и фрагмента, порт 443.");
        return u;
    }
    static void IgnoreFault(Task task) {
        task.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);
    }
    static async Task Limit(Task work,CancellationToken cancel) {
        using(var timer=CancellationTokenSource.CreateLinkedTokenSource(cancel)) {
            var end=Task.Delay(6000,timer.Token);
            if(await Task.WhenAny(work,end)!=work) {
                IgnoreFault(work); cancel.ThrowIfCancellationRequested();
                throw new TimeoutException("нет ответа за 6 с");
            }
            timer.Cancel();
            await work;
        }
    }
    static async Task<string> Status(SslStream ssl,Uri u) {
        string host=u.HostNameType==UriHostNameType.IPv6?u.Host:u.IdnHost;
        var q=Encoding.ASCII.GetBytes("HEAD "+u.PathAndQuery+" HTTP/1.1\r\nHost: "+host+
            "\r\nUser-Agent: ZapretDesk/1.0\r\nConnection: close\r\n\r\n");
        await ssl.WriteAsync(q,0,q.Length);
        byte[] buf=new byte[2048]; int pos=0;
        while(pos<buf.Length) {
            var n=await ssl.ReadAsync(buf,pos,buf.Length-pos);
            if(n==0) break;
            pos+=n;
            int stop=Array.IndexOf(buf,(byte)10,0,pos);
            if(stop<0) continue;
            var m=Regex.Match(Encoding.ASCII.GetString(buf,0,stop),@"^HTTP/1\.[01] ([1-5]\d\d)\b");
            if(!m.Success) break;
            int status=int.Parse(m.Groups[1].Value);
            return status+(status<300?" • доступен":status<400?" • перенаправление":status==405?" • HEAD не поддержан":
                status==403?" • доступ запрещён":status==404?" • нет страницы":status<500?" • запрос отклонён":" • ошибка сервера");
        }
        throw new IOException("нет строки ответа HTTP");
    }
    internal static string Error(Exception x) {
        while(x.InnerException!=null && !(x is System.Security.Authentication.AuthenticationException)) x=x.InnerException;
        var sock=x as SocketException;
        if(sock!=null) {
            switch(sock.SocketErrorCode) {
                case SocketError.HostNotFound: return "имя не найдено";
                case SocketError.ConnectionRefused: return "сервер отклонил соединение";
                case SocketError.NetworkUnreachable: return "сеть недоступна";
                case SocketError.ConnectionReset: return "соединение сброшено";
                case SocketError.TimedOut: return "время ожидания истекло";
            }
        }
        if(x is System.Security.Authentication.AuthenticationException) return "не подтверждён сертификат или не согласована версия TLS • "+x.Message;
        return x.Message;
    }
    internal static async Task<string> Probe(Uri uri,CancellationToken cancel) {
        cancel.ThrowIfCancellationRequested();
        string stage="DNS"; var parts=new System.Collections.Generic.List<string>();
        var sw=Stopwatch.StartNew();
        try {
            var dns=Dns.GetHostAddressesAsync(uri.IdnHost);
            await Limit(dns,cancel);
            var addresses=await dns;
            parts.Add("DNS "+sw.ElapsedMilliseconds);
            stage="TCP"; sw.Restart();
            using(var tcp=new TcpClient(AddressFamily.InterNetworkV6)) {
                tcp.Client.DualMode=true;
                await Limit(tcp.ConnectAsync(addresses,443),cancel);
                parts.Add("TCP "+sw.ElapsedMilliseconds);
                stage="TLS"; sw.Restart();
                using(var ssl=new SslStream(tcp.GetStream(),false)) {
                    await Limit(ssl.AuthenticateAsClientAsync(uri.IdnHost,null,System.Security.Authentication.SslProtocols.Tls12,false),cancel);
                    parts.Add("TLS "+sw.ElapsedMilliseconds);
                    stage="HTTP"; sw.Restart();
                    var status=Status(ssl,uri);
                    await Limit(status,cancel);
                    parts.Add("HTTP "+sw.ElapsedMilliseconds+" мс   /   "+await status);
                }
            }
        } catch(OperationCanceledException) {throw;}
          catch(Exception x) {parts.Add(stage+" — "+Error(x));}
        cancel.ThrowIfCancellationRequested();
        return string.Join("   ·   ",parts);
    }
}

// One owned process, never search or terminate another instance by name.
internal sealed class Child : IDisposable {
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr attr,string name);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr job,int kind,IntPtr data,int size);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    IntPtr job;
    Process proc;
    internal bool Running {get {return proc!=null && !proc.HasExited;}}
    internal int Id {get {return proc.Id;}}
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool IsProcessInJob(IntPtr process,IntPtr job,out bool member);
    bool Owns(Process candidate) {
        if(job==IntPtr.Zero || proc==null)return false;
        if(candidate.Id==Id && Running)return true;
        // A subprocess created by the owned core also belongs to this job.
        bool member;
        try {return IsProcessInJob(candidate.Handle,job,out member) && member;}
        catch(Win32Exception){return false;}
        catch(InvalidOperationException){return false;}
    }
    internal static bool HasExternal(Child main,Child trial) {
        bool found=false;
        foreach(string name in new[]{"winws","winws2"}) {
            foreach(var p in Process.GetProcessesByName(name))using(p) {
                if(main.Owns(p) || (trial!=null && trial.Owns(p)))continue;
                try {if(!p.HasExited)found=true;}
                catch(InvalidOperationException){} // Process exited while enumerating.
                catch(Win32Exception){found=true;}
            }
        }
        return found;
    }
    internal void Start(string path,string args,Action<int> onExit) {
        if(Running) throw new InvalidOperationException("Уже запущено");
        Dispose();
        job=CreateJobObject(IntPtr.Zero,null);
        if(job==IntPtr.Zero) throw new Win32Exception();
        try {
            // JOBOBJECT_EXTENDED_LIMIT_INFORMATION (x64), LimitFlags = KILL_ON_JOB_CLOSE.
            var raw=new byte[144]; BitConverter.GetBytes(0x2000).CopyTo(raw,16);
            IntPtr mem=Marshal.AllocHGlobal(raw.Length);
            try {
                Marshal.Copy(raw,0,mem,raw.Length);
                if(!SetInformationJobObject(job,9,mem,raw.Length)) throw new Win32Exception();
            } finally {Marshal.FreeHGlobal(mem);}
            var p=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)});
            proc=p;
            if(!AssignProcessToJobObject(job,p.Handle)) {
                var error=new Win32Exception();
                if(!p.HasExited) p.Kill();
                throw error;
            }
            p.Exited+=delegate {try {onExit(p.ExitCode);} catch(InvalidOperationException) {}};
            p.EnableRaisingEvents=true;
        } catch {Dispose();throw;}
    }
    public void Dispose() {
        if(job!=IntPtr.Zero) {CloseHandle(job);job=IntPtr.Zero;}
        if(proc!=null) {
            if(!proc.WaitForExit(2500)) throw new TimeoutException("Процесс не подтвердил остановку");
            proc.Dispose(); proc=null;
        }
    }
}
}
