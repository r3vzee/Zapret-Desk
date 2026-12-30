using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Desk;
class PopupTest {
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr wnd,IntPtr dc,int flags);
 [STAThread] static void Main(){
    SetProcessDPIAware();Application.EnableVisualStyles();
    int opened=0,exited=0;
    foreach(int dpi in new[]{96,120,144})using(var menu=new TrayPopup(dpi,()=>opened++,()=>exited++)){
        foreach(bool night in new[]{true,false}){
           Theme.Night=night;
           menu.UpdateState(!night,false,true,"general (ALT4)");
           var work=Screen.PrimaryScreen.WorkingArea;
           menu.Show(new Point(work.Right-2,work.Bottom-2),ToolStripDropDownDirection.AboveLeft);
           Application.DoEvents();
           menu.Items[night?"open":"quit"].Select();
           menu.Refresh();Application.DoEvents();
           System.Threading.Thread.Sleep(140);Application.DoEvents();
           Console.WriteLine("Menu "+menu.Bounds+" inside screen="+work.Contains(menu.Bounds));
           foreach(ToolStripItem item in menu.Items)Console.WriteLine(item.Name+" "+item.Bounds);
           using(var bmp=new Bitmap(menu.Width,menu.Height)){
               using(var g=Graphics.FromImage(bmp)) {
                  var dc=g.GetHdc();PrintWindow(menu.Handle,dc,2);g.ReleaseHdc(dc);
               }
               if(bmp.GetPixel(menu.Width/2,4).ToArgb()!=Theme.Surface.ToArgb())throw new Exception("Popup not painted");
               bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tray-"+dpi+"-"+(night?"dark":"light")+".png"),System.Drawing.Imaging.ImageFormat.Png);
           }
           if(!work.Contains(menu.Bounds) || !menu.ClientRectangle.Contains(menu.Items["quit"].Bounds))throw new Exception("Clipped menu");
           if(menu.Items["status"].Bounds.X!=menu.Items["open"].Bounds.X||menu.Items["open"].Bounds.X!=menu.Items["quit"].Bounds.X)throw new Exception("Misaligned commands");
           menu.Items[night?"open":"quit"].PerformClick();
           menu.Close();
        }
    }
    if(opened!=3||exited!=3)throw new Exception("Menu action failed");
    Console.WriteLine("OK open and exit");
 }
}
