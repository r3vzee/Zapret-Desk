using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Collections.Generic;

namespace Desk {
static class Theme {
    internal static readonly Color Ink=Color.FromArgb(21,23,24), Mint=Color.FromArgb(163,236,206);
    internal static bool Night;
    internal static Color Paper {get{return Night?Color.FromArgb(15,17,18):Color.FromArgb(245,246,246);}}
    internal static Color Surface {get{return Night?Color.FromArgb(32,35,37):Color.White;}}
    internal static Color Field {get{return Night?Color.FromArgb(44,48,50):Paper;}}
    internal static Color Text {get{return Night?Color.FromArgb(242,245,245):Ink;}}
    internal static Color Muted {get{return Night?Color.FromArgb(181,189,192):Color.FromArgb(91,98,101);}}
    internal static Color Pine {get{return Night?Mint:Color.FromArgb(18,107,77);}}
    internal static Color Edge {get{return Night?Color.FromArgb(58,62,64):Color.FromArgb(224,227,227);}}
    internal static Color Banner {get{return Night?Color.FromArgb(24,30,29):Ink;}}
    internal static GraphicsPath Round(Rectangle r,int radius) {
        int d=radius*2; var p=new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    internal static void Fill(Graphics g,Rectangle bounds,Color c,int radius) {
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Round(bounds,radius))
        using(var brush=new SolidBrush(c)) g.FillPath(brush,path);
    }
}
// Event-driven transitions. No running timer when a control is still or hidden.
sealed class Motion {
    readonly Control host;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=25};
    readonly Stopwatch clock=new Stopwatch();
    readonly Action<double> paint;
    double from,to,current;
    int duration;
    internal Motion(Control host,Action<double> paint) {
        this.host=host;this.paint=paint;
        timer.Tick+=delegate {
            double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/duration);
            current=from+(to-from)*(1-Math.Pow(1-t,3));
            if(t>=1){timer.Stop();clock.Stop();}
            paint(current);
        };
        host.VisibleChanged+=delegate {if(!host.Visible)Reset(0);};
        host.Disposed+=delegate {timer.Dispose();};
    }
    internal void Reset(double value) {
        timer.Stop();clock.Reset();current=value;paint(value);
    }
    internal void Go(double target,int ms) {
        if(!host.Visible || !SystemInformation.IsMenuAnimationEnabled ||
            SystemInformation.HighContrast || SystemInformation.TerminalServerSession) {
            Reset(target);return;
        }
        from=current;to=target;duration=ms;clock.Restart();timer.Start();
    }
}
sealed class ActionButton:Button {
    internal Color Normal,Hover,Ink;
    internal int Kind;
    readonly Motion fade;
    double highlight;
    Color Background {
        get {
            if(highlight<=0)return Normal;
            if(highlight>=1)return Hover;
            return Color.FromArgb((int)(Normal.R+(Hover.R-Normal.R)*highlight),
                (int)(Normal.G+(Hover.G-Normal.G)*highlight),(int)(Normal.B+(Hover.B-Normal.B)*highlight));
        }
    }
    internal ActionButton() {
        fade=new Motion(this,value=>{highlight=value;Invalidate();});
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
        Cursor=Cursors.Hand; FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;
    }
    protected override void OnMouseEnter(EventArgs e){fade.Go(1,145);base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){fade.Go(0,170);base.OnMouseLeave(e);}
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
        Theme.Fill(e.Graphics,new Rectangle(0,0,Width-1,Height-1),Enabled?Background:Theme.Edge,Height/4);
        TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?Ink:Theme.Muted,
            TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);
        if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-6,-6),Ink,Normal);
    }
}
sealed class Card:Panel {
    internal bool Dark,Live;
    Motion wave;
    double phase;
    internal void Reveal() {
        if(!Visible || !Dark)return;
        if(wave==null)wave=new Motion(this,p=>{
            phase=p;
            Invalidate(new Rectangle(Width*42/100,0,Width*58/100,Height));
        });
        wave.Reset(1);wave.Go(0,480);
    }
    internal Card(){DoubleBuffered=true;}
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;
        Theme.Fill(g,new Rectangle(0,0,Width-1,Height-1),Dark?Theme.Banner:Theme.Surface,Math.Max(12,Width/48));
        if(!Dark) return;
        g.ScaleTransform(Width/844f,Height/212f);
        g.SetClip(new Rectangle(360,2,480,206));
        for(int i=0;i<27;i++) {
            var c=Live?Theme.Mint:Color.FromArgb(185,209,201);
            using(var pen=new Pen(Color.FromArgb(30+(int)(110*Math.Sin(i*Math.PI/28)),c),1.05f)) {
                var pts=new PointF[156];
                for(int j=0;j<pts.Length;j++) {
                    double t=j/155.0;
                    pts[j]=new PointF(382+j*2.9f,(float)(108+(i-13)*4.7*Math.Sin(t*5.7)+
                        (Live?56:42)*Math.Sin(t*8.9+i*.065+phase*1.35)*Math.Sin(t*Math.PI)));
                }
                g.DrawLines(pen,pts);
            }
        }
        g.ResetTransform();g.ResetClip();
    }
}
// Standard ToolStrip keyboard/mouse handling with a compact owner-drawn surface.
internal sealed class TrayPopup:ContextMenuStrip {
    readonly float scale;
    readonly Font heading,body,caption;
    readonly ToolStripLabel title;
    readonly ToolStripMenuItem open,quit;
    string status;
    bool live;
    int U(double n){return (int)Math.Round(n*scale);}
    internal TrayPopup(float dpi,Action show,Action exit) {
        scale=Math.Max(1f,dpi/96f);
        heading=new Font("Segoe UI Semibold",16*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        body=new Font("Segoe UI",14*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        caption=new Font("Segoe UI",12*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        ShowImageMargin=false;ShowCheckMargin=false;ShowItemToolTips=false;
        AutoSize=false;DoubleBuffered=true;DropShadowEnabled=true;
        Renderer=new SurfacePainter(this);
        SuspendLayout();
        Font=body;Padding=new Padding(U(7),U(6),U(7),U(7));
        title=new ToolStripLabel("Zapret Desk"){Name="status",IsLink=false,Enabled=false};
        open=new ToolStripMenuItem("Открыть Zapret Desk",null,delegate {show();}){Name="open"};
        quit=new ToolStripMenuItem("Выйти полностью",null,delegate {exit();}){Name="quit",ShortcutKeyDisplayString="Ctrl+Q"};
        foreach(ToolStripItem item in new ToolStripItem[]{title,open,quit}) {
            item.AutoSize=false;item.Padding=Padding.Empty;item.Margin=Padding.Empty;
            item.Size=new Size(U(250),item==title?U(63):U(41));
            Items.Add(item);
        }
        Size=new Size(U(264),Padding.Vertical+title.Height+open.Height+quit.Height);
        ResumeLayout(true);
        using(var path=Theme.Round(new Rectangle(0,0,Width,Height),U(14))) Region=new Region(path);
    }
    protected override void OnLayout(LayoutEventArgs e) {
        base.OnLayout(e);
        if(Items.Count!=3 || title==null || open==null || quit==null)return;
        int x=U(7), y=U(6);
        SetItemLocation(title,new Point(x,y));
        // ToolStripDropDownMenu subtracts its built-in image gutter for menu items.
        int commandX=x+8;
        SetItemLocation(open,new Point(commandX,y+title.Height));
        SetItemLocation(quit,new Point(commandX,y+title.Height+open.Height));
    }
    internal void UpdateState(bool running,bool picking,bool installed,string profile) {
        live=running||picking;
        status=picking?"Подбор стратегии":running?"Работает":installed?"Остановлено":"Нет ядра";
        if(!picking && installed && !String.IsNullOrEmpty(profile)) {
            string compact=profile.StartsWith("general (")?profile.Substring(9).TrimEnd(')'):profile;
            status+="  ·  "+compact;
        }
        title.AccessibleName="Zapret Desk — "+status;
        AccessibleName=title.AccessibleName;
        BackColor=Theme.Surface;ForeColor=Theme.Text;
        if(Visible)Invalidate();
    }
    protected override void Dispose(bool disposing) {
        base.Dispose(disposing);
        if(disposing){heading.Dispose();body.Dispose();caption.Dispose();}
    }
    sealed class SurfacePainter:ToolStripRenderer {
        readonly TrayPopup popup;
        internal SurfacePainter(TrayPopup menu){popup=menu;}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
            e.Graphics.Clear(Theme.Surface);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Theme.Round(new Rectangle(0,0,popup.Width-1,popup.Height-1),popup.U(14)))
            using(var p=new Pen(Theme.Edge,popup.scale))g.DrawPath(p,path);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
            if(e.Item.Selected || e.Item.Pressed) {
                Color tint=Theme.Night?Color.FromArgb(43,63,56):Color.FromArgb(221,246,236);
                if(e.Item==popup.quit)tint=Theme.Field;
                Theme.Fill(e.Graphics,new Rectangle(0,0,e.Item.Width-1,e.Item.Height-1),tint,popup.U(9));
            }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
            popup.DrawItem(e.Graphics,e.Item);
        }
    }
    void Write(Graphics g,string text,Font font,Color color,int x,int y,int w,int h) {
        TextRenderer.DrawText(g,text,font,new Rectangle(U(x),U(y),U(w),U(h)),color,
            TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
            TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
    }
    void DrawItem(Graphics g,ToolStripItem item) {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(scale,scale);
        if(item==title) {
            Theme.Fill(g,new Rectangle(10,9,36,36),Theme.Night?Color.FromArgb(15,21,20):Theme.Ink,10);
            using(var z=new Pen(Theme.Mint,3.0f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                g.DrawLines(z,new[]{new Point(20,21),new Point(35,21),new Point(21,33),new Point(36,33)});
            using(var dot=new SolidBrush(live?Theme.Pine:Theme.Muted))g.FillEllipse(dot,58,35,6,6);
            using(var line=new Pen(Theme.Edge,1))g.DrawLine(line,10,57,240,57);
            using(var wave=new Pen(Color.FromArgb(140,Theme.Pine),2.3f){StartCap=LineCap.Round,EndCap=LineCap.Round}) {
                int[] heights=live?new[]{3,8,5,12,8,4,7,3}:new[]{2,4,8,5,3,6,4,2};
                for(int i=0;i<heights.Length;i++)g.DrawLine(wave,203+5*i,26-heights[i],203+5*i,26+heights[i]);
            }
            g.Restore(state);
            Write(g,"Zapret Desk",heading,Theme.Text,57,5,140,24);
            Write(g,status,caption,live?Theme.Pine:Theme.Muted,70,28,128,19);
            return;
        }
        bool launch=item==open;
        var fg=launch && item.Selected?Theme.Pine:Theme.Text;
        using(var pen=new Pen(item.Selected?fg:Theme.Muted,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}) {
            if(launch) {
                using(var square=Theme.Round(new Rectangle(11,13,16,14),3))g.DrawPath(pen,square);
                g.DrawLine(pen,12,17,26,17);
                g.DrawLine(pen,16,18,16,26);
                g.DrawLines(pen,new[]{new Point(227,16),new Point(231,20),new Point(227,24)});
            } else {
                g.DrawArc(pen,12,14,14,14,-53,286);
                g.DrawLine(pen,19,12,19,20);
                Theme.Fill(g,new Rectangle(184,9,55,23),item.Selected?Theme.Surface:Theme.Field,6);
            }
        }
        g.Restore(state);
        Write(g,item.Text,body,fg,41,0,launch?178:141,40);
        if(!launch)Write(g,quit.ShortcutKeyDisplayString,caption,Theme.Muted,193,9,46,22);
    }
}
internal sealed class Window:Form {
    readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
    Vault vault;
    readonly Child core=new Child();
    int generation;
    Release latest;
    CancellationTokenSource pending;
    readonly Panel[] views=new Panel[3];
    readonly ActionButton[] nav=new ActionButton[3];
    Card hero;
    ActionButton themeSwitch;
    Panel header;
    readonly List<int> highlighted=new List<int>();
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int length);
    void ApplyTheme(bool night) {
        Theme.Night=night;
        BackColor=Theme.Paper;
        themeSwitch.Text=night?"☀   Светлая тема":"☾   Тёмная тема";
        Recolor(this);
        int startPos=report.SelectionStart,count=report.SelectionLength;
        report.SelectAll(); report.SelectionColor=Theme.Text;
        foreach(int pos in highlighted) {
            var end=report.Text.IndexOf('\n',pos);
            if(end>pos){report.Select(pos,end-pos);report.SelectionColor=Theme.Pine;}
        }
        report.Select(startPos,count);
        int value=night?1:0;
        try {if(DwmSetWindowAttribute(Handle,20,ref value,4)!=0)DwmSetWindowAttribute(Handle,19,ref value,4);}
        catch(DllNotFoundException){} catch(EntryPointNotFoundException){}
        Invalidate(true);
    }
    void Recolor(Control parent) {
        foreach(Control c in parent.Controls) {
            var button=c as ActionButton;
            if(button!=null) {
                button.BackColor=parent==hero?Theme.Banner:Theme.Surface;
                Style(button,button.Kind);
            } else if(c is Label) {
                if(parent!=hero)c.ForeColor=c==online?Theme.Pine:((bool)c.Tag?Theme.Muted:Theme.Text);
            } else if(c is Panel) {
                c.BackColor=c==header?Theme.Surface:Theme.Paper;
                Recolor(c);
            } else {
                c.BackColor=c==ws||c==report?Theme.Surface:Theme.Field;c.ForeColor=Theme.Text;
            }
        }
    }
    void ClearReport(){report.Clear();highlighted.Clear();}
    Label state,details,local,online,foot,diagHint,tag,backTag;
    ActionButton start,stop,check,apply,back,test,cancel,before,after;
    ComboBox profiles;
    CheckBox ws;
    TextBox addresses;
    RichTextBox report;
    ToolTip tips=new ToolTip();
    bool loading,baseline;
    ActionButton interrupt;
    Label validation;
    Dictionary<string,string> prior=new Dictionary<string,string>();
    string stamp="",saved;
    static Font Face(float size,bool bold) {return new Font(bold?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel);}
    static T Add<T>(Control parent,T c,int x,int y,int w,int h) where T:Control {
        c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
    }
    Label L(Control parent,string text,int x,int y,int w,int h,float size,bool bold=false,Color? color=null) {
        var l=new Label{Text=text,AutoSize=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,
          UseMnemonic=false,BackColor=Color.Transparent,ForeColor=color??Theme.Ink,Font=Face(size,bold)};
        l.Tag=color.HasValue && color.Value==Theme.Muted;
        return Add(parent,l,x,y,w,h);
    }
    Card Box(Control parent,int x,int y,int w,int h,bool black=false) {
        return Add(parent,new Card{Dark=black,BackColor=Theme.Paper},x,y,w,h);
    }
    ActionButton B(Control p,string name,string text,int x,int y,int w,int h,Action click,int style=0) {
        var b=new ActionButton {Name=name,Text=text,Font=Face(14,true),BackColor=p is Card?(((Card)p).Dark?Theme.Ink:Color.White):Theme.Paper};
        Style(b,style);
        b.Click+=delegate {try{click();}catch(Exception ex){Note(Checks.Error(ex));}};
        return Add(p,b,x,y,w,h);
    }
    void Style(ActionButton b,int style) {
        b.Kind=style;
        b.Normal=style==1?Theme.Text:style==2?Theme.Mint:style==3?Color.FromArgb(52,56,57):Theme.Field;
        b.Hover=style==1?(Theme.Night?Color.FromArgb(215,226,223):Color.FromArgb(48,53,54)):
            style==2?Color.FromArgb(189,246,222):style==3?Color.FromArgb(77,83,84):Theme.Edge;
        b.Ink=style==1?(Theme.Night?Theme.Ink:Color.White):style==2?Theme.Ink:style==3?Color.White:Theme.Text;
        b.Invalidate();
    }
    internal Window() {
        AutoScaleMode=AutoScaleMode.None; Font=Face(14,false);Text="Zapret Desk   /   Flowseal";
        StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false; BackColor=Theme.Paper;ClientSize=new Size(904,602);DoubleBuffered=true;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var head=Add(this,new Panel{BackColor=Color.White},0,0,904,78);
        head.Paint+=delegate(object sender,PaintEventArgs e) {
            var g=e.Graphics;g.ScaleTransform(head.Width/904f,head.Height/78f);
            Theme.Fill(g,new Rectangle(30,18,42,42),Theme.Ink,12);
            using(var pen=new Pen(Theme.Mint,3.8f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                g.DrawLines(pen,new[]{new Point(41,32),new Point(59,32),new Point(43,46),new Point(61,46)});
        };
        header=head;
        L(head,"Zapret Desk",82,15,175,45,23,true);
        themeSwitch=B(head,"theme","Тёмная тема",271,19,153,40,()=>{ApplyTheme(!Theme.Night);Save();});
        string[] names={"Обзор","Диагностика","Обновления"};
        for(int i=0;i<3;i++) {
            int k=i;views[i]=Add(this,new Panel{BackColor=Theme.Paper},30,101,844,433);
            nav[i]=B(head,"tab"+k,names[k],450+142*i,19,136,40,()=>ShowPage(k));
            nav[i].BackColor=Color.White;
        }
        foot=L(this,"",30,543,844,48,13,false,Theme.Muted);
        MakeHome(); MakeChecks(); MakeUpdate();
        vault=new Vault(Path.Combine(folder,"Flowseal"));
        saved=Path.Combine(folder,"settings.txt");
        var settings=File.Exists(saved)?File.ReadAllLines(saved):new string[0];
        ws.Checked=settings.Length<2||settings[1]=="on";
        Reload(settings.Length>0?settings[0]:"general");
        ShowPage(0);
        ApplyTheme(settings.Length<3 || settings[2]!="light");
        if(string.IsNullOrEmpty(foot.Text))Note(StartupText);
        float scale;
        using(var g=CreateGraphics()) scale=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Height-60)/602f,(Screen.PrimaryScreen.WorkingArea.Width-24)/904f));
        if(Math.Abs(scale-1)>0.01) {
            Scale(new SizeF(scale,scale));
            ScaleFonts(this,scale);
        }
        SetUpTray();
    }
    void ScaleFonts(Control parent,float s) {
        foreach(Control c in parent.Controls) {
            c.Font=new Font(c.Font.FontFamily,c.Font.Size*s,c.Font.Style,GraphicsUnit.Pixel);
            ScaleFonts(c,s);
        }
    }
    ComboBox goal;
    ActionButton pick;
    bool comparing;
    void MakePicker(Control parent) {
        var c=Box(parent,526,230,318,203);
        L(c,"Лучшая стратегия",22,13,276,34,21,true);
        L(c,"Только сайты, без проверки голоса",22,48,280,25,14,false,Theme.Muted);
        goal=Add(c,new ComboBox{Name="goal",AccessibleName="Цель подбора",
            DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
            BackColor=Theme.Paper,Font=Face(16,true)},23,84,270,33);
        goal.Items.AddRange(new[]{"Лучшее в целом","Для Discord","Для YouTube"});
        goal.SelectedIndex=0;
        pick=B(c,"best","Запустить лучшую",22,132,272,46,Pick,1);
    }
    static async Task<long> Measure(Uri url,CancellationToken ct) {
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)) {
            timeout.CancelAfter(6000);
            var watch=Stopwatch.StartNew();
            try {
                string result=await Checks.Probe(url,timeout.Token).ConfigureAwait(false);
                return Rating.Success(result)?watch.ElapsedMilliseconds:-1;
            } catch(OperationCanceledException){ct.ThrowIfCancellationRequested();return -1;}
        }
    }
    void Pick() {
        if(pending!=null || core.Running || vault.Active=="")return;
        if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) {
            MessageBox.Show(this,"Для подбора откройте программу от имени администратора. Без подтверждения ядро не запустится.","Подбор стратегии");
            return;
        }
        if(OtherCore()){Note("Остановите другой winws перед подбором.");return;}
        int mode=goal.SelectedIndex;
        Uri[] targets=Rating.Targets(mode);
        var names=profiles.Items.Cast<string>().Where(n=>!Vault.ManualOnly(n)).ToArray();
        if(!Ask(goal.Text+"  /  Flowseal "+vault.Version+"\r\n\r\nПеребрать "+names.Length+" профилей и проверить по два раза каждый адрес?\r\n"+
            string.Join("\r\n",targets.Select(u=>u.AbsoluteUri))+
            "\r\n\r\nБудут запущены winws2 и Lua с перехватом трафика. WinDivert может установить и загрузить драйвер. Проверка может занять несколько минут. Для запуска победителя потребуется отдельное подтверждение."))return;
        ShowPage(1);ClearReport();comparing=true;
        Work(async ct=>{
            string root=vault.Dir(vault.Active);
            bool yt=ws.Checked;
            var scores=new List<Rating>();
            await Task.Run(()=>vault.Verify(vault.Active),ct);
            Line(goal.Text+"   /   по два запроса на адрес, время в мс",true);
            for(int i=0;i<names.Length;i++) {
                ct.ThrowIfCancellationRequested();
                string name=names[i];
                if(OtherCore())throw new InvalidOperationException("Обнаружен сторонний winws. Подбор прерван.");
                string step=(i+1)+" / "+names.Length+"   •   "+name;
                Note(step+"   •   Нажмите «Отмена», чтобы прервать.");
                details.Text=step;
                var score=new Rating(name,targets.Length);
                using(var trial=new Child()) {
                    try {
                        trial.Start(Path.Combine(root,"bin/winws2.exe"),Vault.Arguments(root,name,yt),code=>{});
                        await Task.Delay(1050,ct);
                        for(int round=0;round<2 && trial.Running;round++) {
                            var times=await Task.WhenAll(targets.Select(url=>Measure(url,ct)));
                            if(trial.Running)score.Round(times);
                        }
                        ct.ThrowIfCancellationRequested();
                        if(!trial.Running){Line(step+"   •   процесс завершился",false);continue;}
                        if(OtherCore(trial))throw new InvalidOperationException("Обнаружен сторонний winws. Подбор прерван.");
                        scores.Add(score);
                        Line(step+"   •   "+score.Summary(),false);
                    } catch(InvalidDataException ex){Line(step+"   •   "+ex.Message,false);}
                }
            }
            ct.ThrowIfCancellationRequested();
            Rating winner=Rating.Best(scores);
            if(winner==null){Line("Нет профиля с успешным ответом каждого выбранного сервиса.",true);Note("Подбор окончен. Ядро остановлено.");return;}
            profiles.SelectedItem=winner.Name;
            Line("Лучшая стратегия   /   "+winner.Name+"   •   "+winner.Summary(),true);
            Note("Выбран профиль "+winner.Name+". Результаты доступны в диагностике.");
            BeginInvoke(new Action(delegate {
                try {if(!exiting && Visible && !IsDisposed && !Disposing && pending==null && !core.Running && Selected==winner.Name)Launch();}
                catch(Exception ex){Note(Checks.Error(ex));}
            }));
        });
    }
    void MakeHome() {
        var p=views[0];hero=Box(p,0,0,844,212,true);
        tag=L(hero,"",28,16,320,28,13,true,Theme.Mint);
        state=L(hero,"",25,43,350,55,36,true,Color.White);
        details=L(hero,"",28,99,350,28,14,false,Color.FromArgb(210,215,214));
        start=B(hero,"start","▶   Запустить",28,145,152,43,Launch,2);
        stop=B(hero,"stop","■   Остановить",191,145,150,43,Stop,3);
        var c=Box(p,0,230,508,203);
        L(c,"Профиль Flowseal",24,15,395,34,21,true);
        var hint=L(c,"Стратегия применяется при запуске ядра",24,51,450,23,14,false,Theme.Muted);
        profiles=Add(c,new ComboBox{Name="profiles",AccessibleName="Профиль",DropDownStyle=ComboBoxStyle.DropDownList,
            FlatStyle=FlatStyle.Flat,Font=Face(17,true),BackColor=Theme.Paper,MaxDropDownItems=10,IntegralHeight=false,DropDownHeight=260},25,89,456,34);
        ws=Add(c,new CheckBox{BackColor=Color.White,Text="YouTube WS    /    ws-disorder",Font=Face(14,false),ForeColor=Theme.Ink},26,141,435,36);
        profiles.SelectedIndexChanged+=delegate{
            hint.Text=Selected==Vault.MobileName?"ALT6   •   Экспериментальный режим голоса Discord":
                Selected==Vault.VoiceName?"Локальный профиль   •   ALT6 с голосовым режимом ALT12":"Стратегия применяется при запуске ядра";
            Save();
        };ws.CheckedChanged+=delegate{Save();};
        MakePicker(p); }     void MakeChecks() {
        var p=views[1];var c=Box(p,0,0,844,166);
        L(c,"Диагностика",22,11,220,35,22,true);
        L(c,"HTTPS  •  один адрес в строке, до 6. Пусто — только ядро и GitHub.",22,46,545,26,14,false,Theme.Muted);
        addresses=Add(c,new TextBox{Name="urls",AccessibleName="Адреса HTTPS",Multiline=true,MaxLength=1500,ScrollBars=ScrollBars.Vertical,
            BorderStyle=BorderStyle.FixedSingle,Font=Face(15,false),BackColor=Theme.Paper},24,80,540,65);
        before=B(c,"before","До запуска",581,18,112,35,()=>Mode(true));
        after=B(c,"after","После",699,18,121,35,()=>Mode(false));
        test=B(c,"test","Проверить",581,80,137,45,RunChecks,2);
        cancel=B(c,"cancel","Отмена",724,80,96,45,Cancel);
        diagHint=L(c,"",582,126,244,28,12,false,Theme.Muted);
        var a=Box(p,0,181,844,252);
        L(a,"Результаты",22,9,260,32,19,true);
        L(a,"Время по этапам в мс    /    лимит 6 с на этап сайта",430,10,395,30,13,false,Theme.Muted);
        report=Add(a,new RichTextBox{Name="report",AccessibleName="Результаты диагностики",BackColor=Color.White,
            BorderStyle=BorderStyle.None,Font=Face(14,false),ReadOnly=true,DetectUrls=false,ScrollBars=RichTextBoxScrollBars.Vertical},24,52,798,181);
        Line("Запустите проверку, чтобы увидеть версию, целостность файлов и состояние процесса.",false);
        Line("Для сравнения сохраните замер «До запуска», запустите профиль и выберите «После».",false);
        Mode(true);
    }
    void MakeUpdate() {
        var p=views[2]; var a=Box(p,0,0,844,268);
        L(a,"Обновления Flowseal",25,18,595,42,25,true);
        L(a,"GitHub    /    Flowseal / zapret-discord-youtube",26,61,650,26,15,false,Theme.Muted);
        L(a,"УСТАНОВЛЕНО",27,108,235,23,12,true,Theme.Muted);
        L(a,"ПОСЛЕДНИЙ РЕЛИЗ",398,108,315,23,12,true,Theme.Muted);
        local=L(a,"",25,130,350,47,28,true);online=L(a,"",396,130,416,47,28,true,Theme.Pine);
        check=B(a,"check","Проверить на GitHub",26,198,235,45,Check,1);
        apply=B(a,"apply","Обновить",271,198,193,45,ApplyUpdate,2);
        validation=L(a,"SHA-256 ZIP   •   подпись драйвера",511,197,305,46,14,false,Theme.Muted);
        interrupt=B(a,"interrupt","Отмена",596,198,200,45,Cancel);
        var b=Box(p,0,286,844,147);
        L(b,"Предыдущая версия",25,16,420,38,21,true);
        backTag=L(b,"",26,59,540,29,15,false,Theme.Muted);
        L(b,"После обновления ядро остаётся остановленным.",26,93,540,27,14,false,Theme.Muted);
        back=B(b,"rollback","Вернуть версию",613,49,202,45,Rollback);
    }
    void ShowPage(int k) {
        bool enter=k==0 && !views[0].Visible;
        for(int i=0;i<3;i++){views[i].Visible=i==k;Style(nav[i],i==k?1:0);}
        if(enter)hero.Reveal();
    }
    void Note(string text){foot.Text=text;tips.SetToolTip(foot,text);}
    string Selected {get {return profiles.Text;}}
    void Save() {
        if(loading || saved==null || Selected=="") return;
        try { File.WriteAllLines(saved,new[]{Selected,ws.Checked?"on":"off",Theme.Night?"dark":"light"}); }
        catch(Exception ex){Note("Настройки не сохранены. "+ex.Message);}
    }
    void Reload(string wanted) {
        loading=true;
        try {
            profiles.Items.Clear();
            if(vault.Active!="") {
                var names=Vault.MenuProfiles(vault.Dir(vault.Active));
                profiles.Items.AddRange(names);
                if(names.Length!=0) profiles.SelectedItem=names.Contains(wanted)?wanted:names[0];
            }
        } catch(Exception x){Note(Checks.Error(x));}
        finally{loading=false;RefreshState();}
    }
    void RefreshState() {
        bool on=core.Running,busy=pending!=null,installed=vault.Active!="";
        tag.Text="FLOWSEAL    /    "+(installed?vault.Version:"НЕТ ВЕРСИИ");
        pick.Enabled=goal.Enabled=installed&&!on&&!busy&&profiles.Items.Count>0; state.Text=comparing?"Подбор…":on?"Запущено":installed?"Остановлено":"Нет ядра";
        details.Text=on?"winws2.exe   •   PID "+core.Id:installed?"Можно выбрать профиль и запустить ядро":"Откройте «Обновления» для установки";
        start.Enabled=installed&&!on&&!busy&&profiles.SelectedIndex>=0;
        stop.Enabled=on;
        if(hero.Live!=on){hero.Live=on;hero.Reveal();hero.Invalidate();}
        if(trayMenu!=null && trayMenu.Visible)((TrayPopup)trayMenu).UpdateState(on,comparing,installed,Selected);
        if(tray!=null && !exiting)tray.Text="Zapret Desk • "+(comparing?"Подбор стратегии":on?"Ядро запущено":"Ядро остановлено");
        profiles.Enabled=ws.Enabled=installed&&!on&&!busy;
        check.Enabled=!busy;apply.Enabled=!on&&!busy&&latest!=null;
        apply.Text=!installed?"Установить":latest!=null&&latest.Tag==vault.Version?"Переустановить":"Обновить";
        back.Enabled=!on&&!busy&&vault.Previous!="";
        local.Text=installed?vault.Version:"Нет ядра"; online.Text=startup!=null?"Проверяю…":latest==null?"Не проверено":latest.Tag;
        nav[2].Text=latest!=null && latest.Tag!=vault.Version?"Обновления  •":"Обновления";
        backTag.Text=vault.Previous==""?"Пока нет сохранённой копии":"Доступна копия • "+vault.Previous.Split('_')[0];
        test.Enabled=addresses.Enabled=before.Enabled=after.Enabled=!busy;
        cancel.Enabled=busy; interrupt.Visible=busy;validation.Visible=!busy;
    }
    bool Ask(string text) {
        return MessageBox.Show(this,text,"Zapret Desk   /   Flowseal",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    bool OtherCore(Child trial=null) {return Child.HasExternal(core,trial);}
    void Launch() {
        if(core.Running || pending!=null)return;
        if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) {
            Note("Для запуска ядра откройте Zapret Desk от имени администратора. Для проверок права не нужны.");
            MessageBox.Show(this,"Запуск winws2 требует прав администратора. Закройте приложение и выберите для Zapret Desk.exe «Запуск от имени администратора». Затем снова нажмите «Запустить».","Ядро не запущено",MessageBoxButtons.OK,MessageBoxIcon.Information);
            return;
        }
        if(OtherCore()){Note("Другой процесс winws уже работает. Параллельный запуск отменён.");return;}
        if(!Ask("Запустить winws2.exe из Flowseal "+vault.Version+" с профилем "+Selected+"?\r\n\r\nЯдро выполнит Lua из сборки и начнёт перехват трафика. WinDivert может установить и загрузить драйвер. Остановка процесса не гарантирует удаление драйвера."))return;
        vault.Verify(vault.Active);
        string dest=vault.Dir(vault.Active);var args=Vault.Arguments(dest,Selected,ws.Checked);
        int id=++generation;
        core.Start(Path.Combine(dest,"bin/winws2.exe"),args,code=>{
            if(IsHandleCreated)BeginInvoke(new Action(delegate {
                if(id!=generation)return;
                core.Dispose();RefreshState();Note("Ядро завершило работу. Код "+code+".");
            }));
        });
        RefreshState();Note("Работает профиль "+Selected+". Доступность сайтов можно проверить во вкладке «Диагностика».");
    }
    void Stop() {
        generation++;Cancel();core.Dispose();RefreshState();Note("Собственный процесс остановлен.");
    }
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    bool exiting,notified,checkedOnOpen;
    CancellationTokenSource startup;
    const string StartupText="Проверяю обновления Flowseal на GitHub…";
    void SetUpTray() {
        float dpi;
        using(var graphics=CreateGraphics())dpi=graphics.DpiX;
        var popup=new TrayPopup(dpi,RestoreDesk,ExitDesk);
        trayMenu=popup;
        trayMenu.Opening+=delegate {popup.UpdateState(core.Running,comparing,vault.Active!="",Selected);};
        header.ContextMenuStrip=trayMenu;
        tray=new NotifyIcon {Icon=Icon,Text="Zapret Desk",ContextMenuStrip=trayMenu,Visible=true};
        tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)RestoreDesk();};
        tray.BalloonTipClicked+=delegate {RestoreDesk();};
        Shown+=delegate {hero.Reveal();CheckOnOpen();};
        FormClosing+=ClosingDesk;
        FormClosed+=delegate {
            exiting=true;
            header.ContextMenuStrip=null;
            tray.Visible=false;tray.Dispose();trayMenu.Dispose();tips.Dispose();
        };
    }
    internal void RestoreDesk() {
        if(exiting || IsDisposed || Disposing)return;
        bool hidden=!Visible || WindowState==FormWindowState.Minimized;
        if(!Visible)Show();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();
        if(hidden)hero.Reveal();
    }
    void ExitDesk() {
        if(exiting)return;
        exiting=true;
        if(startup!=null)startup.Cancel();
        if(pending!=null) {
            tray.Text="Zapret Desk • Завершение…";
            Cancel();
            return;
        }
        Close();
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key) {
        if(key==(Keys.Control|Keys.Q)){ExitDesk();return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    void ClosingDesk(object sender,FormClosingEventArgs e) {
        if(!exiting && e.CloseReason==CloseReason.UserClosing) {
            e.Cancel=true;Hide();
            if(!notified) {
                notified=true;
                tray.ShowBalloonTip(5000,"Zapret Desk свёрнут в трей",
                    "Программа продолжает работать. Нажмите на значок, чтобы вернуть окно. Для выхода нажмите правой кнопкой и выберите «Выйти полностью».",ToolTipIcon.Info);
            }
            return;
        }
        exiting=true;
        if(startup!=null)startup.Cancel();
        Cancel();
        generation++;
        try {core.Dispose();}
        catch(Exception ex) {
            if(e.CloseReason==CloseReason.UserClosing) {
                e.Cancel=true;exiting=false;RestoreDesk();Note(Checks.Error(ex));
            }
        }
    }
    async void CheckOnOpen() {
        if(checkedOnOpen || exiting)return;
        checkedOnOpen=true;
        var source=new CancellationTokenSource();
        startup=source;
        var token=source.Token;
        source.CancelAfter(15000);
        bool show=foot.Text==StartupText;
        RefreshState();
        try {
            var release=await Task.Run(()=>Release.Latest(token),token);
            if(exiting || IsDisposed || startup!=source)return;
            latest=release;
            if(show && foot.Text==StartupText)Note("Flowseal   •   "+UpdateStatus());
        } catch(Exception error) {
            if(!exiting && !IsDisposed && startup==source && foot.Text==StartupText)
                Note("Не удалось проверить обновления. "+(token.IsCancellationRequested?"GitHub не ответил за 15 секунд.":Checks.Error(error))+"   •   Повторите во вкладке «Обновления».");
        } finally {
            if(startup==source) {
                startup=null;
                if(!exiting && !IsDisposed)RefreshState();
            }
            source.Dispose();
        }
    }
    void Cancel(){if(pending!=null)pending.Cancel();}
    async void Work(Func<CancellationToken,Task> run) {
        if(pending!=null || exiting)return;
        if(startup!=null && !comparing){var prev=startup;startup=null;prev.Cancel();}
        pending=new CancellationTokenSource(); RefreshState();
        try {await run(pending.Token);}
        catch(OperationCanceledException){Note("Операция отменена.");if(comparing || views[1].Visible)Line("Проверка отменена.",true);}
        catch(Exception ex){Note("Ошибка • "+Checks.Error(ex));}
        finally {
            pending.Dispose();pending=null;comparing=false;
            if(!IsDisposed && !Disposing) {
                if(exiting)Close();else RefreshState();
            }
        }
    }
    string UpdateStatus() {
        return vault.Active==""?"Можно установить "+latest.Tag:latest.Tag==vault.Version?"Установлена последняя версия":"На GitHub доступна версия "+latest.Tag;
    }
    void Check() {
        Work(async ct=>{
            Note("Проверяю последний релиз на GitHub…");latest=null;RefreshState();
            latest=await Task.Run(()=>Release.Latest(ct));Note(UpdateStatus());
        });
    }
    void ApplyUpdate() {
        if(latest==null || core.Running || pending!=null)return;
        if(!Ask("Скачать Flowseal "+latest.Tag+" с GitHub и переключиться на эту копию?\r\n\r\nSHA-256\r\n"+latest.Zip.digest.Substring(7)+"\r\n\r\nЯдро не будет запущено."))return;
        Work(async ct=>{
            Note("Скачиваю архив и проверяю файлы…");var name=Selected;
            await Task.Run(()=>latest.Install(vault,ct)); Reload(name);Save();Note("Flowseal "+vault.Version+" готов к запуску.");
        });
    }
    void Rollback() {
        if(!Ask("Проверить и вернуть предыдущую копию Flowseal?"))return;
        Work(async ct=>{
            var name=Selected;await Task.Run(()=>vault.Rollback());Reload(name);Save();Note("Восстановлена версия "+vault.Version);
        });
    }
    void Mode(bool first) {
        baseline=first;Style(before,first?1:0);Style(after,first?0:1);
        diagHint.Text=first?"Замер при остановленном ядре":"Сравнение с первым замером";
    }
    void Line(string text,bool strong) {
        if(strong)highlighted.Add(report.TextLength);
        report.Select(report.TextLength,0);report.SelectionColor=strong?Theme.Pine:Theme.Text;
        report.AppendText(text+"\n");report.SelectionStart=report.TextLength;report.ScrollToCaret();
    }
    void RunChecks() {
        var lines=addresses.Lines.Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray();
        ClearReport();Note("Для сравнения используйте одни и те же HTTPS-адреса.");
        Uri[] targets;
        try {
            if(lines.Length>6)throw new ArgumentException("Оставьте до 6 адресов.");
            targets=lines.Select(Checks.Address).Distinct().ToArray();
        } catch(Exception x){Line(x.Message,true);Note("Проверьте адреса.");return;}
        bool on=core.Running; bool compare=targets.Length>0;
        if(compare && on==baseline) {
            Line(on?"Ядро уже работает. Выберите «После» или остановите его.":"Для замера «После» запустите ядро. Для первого замера нажмите «До запуска».",true);return;
        }
        string now=DateTime.Now.ToString("HH:mm:ss")+"   /   "+(on?Selected+(ws.Checked?" + WS":""):"ядро остановлено");
        var fresh=new Dictionary<string,string>();
        Work(async ct=>{
            Note("Проверяю компоненты и версию Flowseal…");
            Line(now+"   •   Flowseal "+(vault.Active==""?"не установлен":vault.Version),true);
            if(OtherCore())Line("Обнаружен сторонний winws. Он может повлиять на результат.",true);
            try {
                var name=Selected;var useWs=ws.Checked;
                await Task.Run(()=>{vault.Verify(vault.Active);Vault.Arguments(vault.Dir(vault.Active),name,useWs);});
                Line("Файлы и профиль в порядке   •   SHA-256 совпадает   •   подпись WinDivert подтверждена",false);
            } catch(Exception x){Line("Компоненты   /   "+Checks.Error(x),false);}
            ct.ThrowIfCancellationRequested();
            try {
                latest=null;latest=await Task.Run(()=>Release.Latest(ct));Line("GitHub   /   "+UpdateStatus(),false);
            }catch(OperationCanceledException){throw;}catch(Exception x){Line("GitHub   /   "+Checks.Error(x),false);}
            foreach(var u in targets) {
                ct.ThrowIfCancellationRequested();
                Note("Проверяю "+u.IdnHost+"…");
                Line(u.AbsoluteUri,true);
                string result=await Task.Run(()=>Checks.Probe(u,ct));
                if(!baseline)Line(prior.ContainsKey(u.AbsoluteUri)?"До   "+stamp+"   /   "+prior[u.AbsoluteUri]:"Нет первого замера для этого адреса.",false);
                Line((baseline?"До":"После")+"   /   "+result,false);
                fresh[u.AbsoluteUri]=result;
            }
            ct.ThrowIfCancellationRequested();
            if(on!=core.Running){Line("Состояние ядра изменилось. Повторите замер.",true);return;}
            if(baseline && compare){prior=fresh;stamp=now+" / "+vault.Version;}
            Note(compare && baseline?"Первый замер сохранён до выхода. Для сравнения запустите профиль и выберите «После».":"Проверка завершена. Время этапов указано в миллисекундах.");
        });
    }
}
internal sealed class Rating {
    internal readonly string Name;
    readonly int[] hits;
    readonly long[] total;
    int rounds;
    internal Rating(string name,int size) {
        Name=name;hits=new int[size];total=new long[size];
    }
    internal static Uri[] Targets(int mode) {
        var d=new Uri("https://discord.com/");
        var y=new Uri("https://www.youtube.com/");
        return mode==1?new[]{d}:mode==2?new[]{y}:new[]{d,y};
    }
    internal static bool Success(string value) {
        return System.Text.RegularExpressions.Regex.IsMatch(value,@"HTTP \d+ мс\s+/\s+[23]\d\d\s+•");
    }
    internal void Round(long[] elapsed) {
        if(elapsed.Length!=hits.Length)throw new ArgumentException();
        rounds++;
        for(int i=0;i<hits.Length;i++)if(elapsed[i]>=0){hits[i]++;total[i]+=elapsed[i];}
    }
    double Mean {get {return hits.Select((h,i)=>(double)total[i]/Math.Max(1,h)).Average();}}
    internal string Summary() {
        return hits.Sum()+"/"+(hits.Length*rounds)+" ответов"+(hits.Sum()==0?"":"   •   "+Mean.ToString("0")+" мс");
    }
    internal static Rating Best(IEnumerable<Rating> list) {
        return list.Where(x=>x.rounds==2 && x.hits.All(n=>n>0))
            .OrderByDescending(x=>x.hits.Min()).ThenByDescending(x=>x.hits.Sum())
            .ThenBy(x=>x.Mean).FirstOrDefault();
    }
}
static class Program {
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [STAThread] static void Main() {
        using(var mutex=new Mutex(true,@"Local\ZapretDesk_Flowseal_1",out created)) {
            if(!created) {
                try {using(var show=EventWaitHandle.OpenExisting(@"Local\ZapretDesk_Show_1",System.Security.AccessControl.EventWaitHandleRights.Modify))show.Set();}
                catch(Exception){MessageBox.Show("Zapret Desk уже запущен. Нажмите на значок в трее.");}
                return;
            }
            SetProcessDPIAware();
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            try {
                using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ZapretDesk_Show_1"))
                using(var app=new Window()) {
                    var registration=ThreadPool.RegisterWaitForSingleObject(show,delegate {
                        try {if(app.IsHandleCreated)app.BeginInvoke(new Action(app.RestoreDesk));}
                        catch(InvalidOperationException){}
                    },null,Timeout.Infinite,false);
                    try {Application.Run(app);} finally {registration.Unregister(null);}
                }
            } catch(Exception e){MessageBox.Show(Checks.Error(e),"Zapret Desk");}
        }
    }
    static bool created;
}
}
