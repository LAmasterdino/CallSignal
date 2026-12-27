using System;
using System.Drawing;
using System.Windows.Forms;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Drawing.Drawing2D;
using System.Reflection;

namespace CallSignal {
 static class Program {
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [STAThread] static void Main(string[] args) {
   try { SetProcessDPIAware(); } catch { }
   int port=80; bool autoStart=true;
   foreach(string arg in args) {
    if(arg=="--no-autostart") { autoStart=false; continue; }
    if(!Int32.TryParse(arg,out port) || port<1 || port>65535) { MessageBox.Show("Bitte einen Port von 1 bis 65535 angeben."); return; }
   }
   bool created;
   using(var mutex=new Mutex(true,"Local\\CallSignal-Desktop",out created)) {
    if(!created) { MessageBox.Show("CallSignal läuft bereits."); return; }
    Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    using(var splash=new StartupProgress()) {
     splash.Show(); splash.Report(5,"Programm wird gestartet …");
     using(var app=new SignalContext(port,autoStart,splash.Report)) {
      splash.Report(100,"Start abgeschlossen"); splash.Finish(); Application.Run(app);
     }
    }
   }
  }
 }
 class StartupProgress : Form {
  readonly Label status=new Label(); readonly ProgressBar bar=new ProgressBar();
  readonly System.Diagnostics.Stopwatch elapsed=System.Diagnostics.Stopwatch.StartNew();
  public StartupProgress() {
   Text="CallSignal"; ClientSize=new Size(390,125); StartPosition=FormStartPosition.CenterScreen;
   FormBorderStyle=FormBorderStyle.FixedDialog; ControlBox=false; ShowInTaskbar=false; TopMost=true; BackColor=Color.White;
   Controls.Add(new Label{Text="CallSignal startet",Font=new Font("Segoe UI",17,FontStyle.Bold),Location=new Point(20,12),AutoSize=true});
   status.SetBounds(22,51,346,25); Controls.Add(status); bar.SetBounds(22,83,346,18); Controls.Add(bar);
  }
  public void Report(int percent,string text) { status.Text=text; bar.Value=Math.Max(0,Math.Min(100,percent)); Refresh(); Application.DoEvents(); }
  public void Finish() {
   while(elapsed.ElapsedMilliseconds<650) { Application.DoEvents(); Thread.Sleep(15); }
   Hide();
  }
 }
 class SignalContext : ApplicationContext {
  readonly NotifyIcon tray;
  readonly Control dispatcher;
  readonly List<Beacon> beacons=new List<Beacon>();
  readonly System.Windows.Forms.Timer blink;
  NativeAlarm alarm, preview;
  volatile SignalPreferences preferences;
  readonly Icon trayIcon;
  readonly int port;
  TcpListener listener;
  NetworkPeers network;
  volatile bool stopping;
  volatile bool active;
  bool bright;
  volatile int monitorCount;
  string currentReason="";
  readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CallSignal","positions.txt");
  readonly Dictionary<string,PointF> positions=new Dictionary<string,PointF>();
  readonly Dictionary<string,string> destinations=new Dictionary<string,string>();
  public SignalContext(int port,bool autoStart,Action<int,string> progress=null) {
   if(progress==null) progress=delegate { };
   this.port=port;
   dispatcher=new Control(); var handle=dispatcher.Handle;
   progress(20,"Einstellungen werden geladen …");
   preferences=SignalPreferences.Load(); LoadPositions(); MakeBeacons();
   progress(45,"Bildschirme werden vorbereitet …");
   var menu=new ContextMenuStrip();
   menu.Items.Add("Über CallSignal",null,delegate { MessageBox.Show("CallSignal · Version "+CallSignalBuild.Version,"Über CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Information); });
   var startupItem=new ToolStripMenuItem("Mit Windows starten");
   menu.Items.Add(startupItem);
   bool startupOk=!autoStart || StartupManager.Initialize(port);
   startupItem.Checked=StartupManager.Enabled;
   startupItem.Click+=delegate {
    bool ok=StartupManager.SetEnabled(!StartupManager.Enabled,port);
    startupItem.Checked=StartupManager.Enabled;
    if(!ok) MessageBox.Show("Die Autostart-Einstellung konnte nicht geändert werden.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Warning);
   };
   menu.Items.Add("Signal testen",null,delegate { ActivateSignal(); });
   menu.Items.Add("Ton testen",null,delegate { PlayAlarm(true); });
   var updateItem=new ToolStripMenuItem("Nach Updates suchen"); menu.Items.Add(updateItem);
   string available=null;
   updateItem.Click+=delegate {
    if(available==null) { CheckUpdates(delegate(string tag) { available=tag; updateItem.Text=tag==null?"Nach Updates suchen":"Update "+tag+" installieren"; if(tag==null) MessageBox.Show("Keine neuere Version gefunden oder GitHub ist nicht erreichbar.","CallSignal"); }); return; }
    if(MessageBox.Show("Version "+available+" herunterladen und installieren?","CallSignal Update",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
    string tagToInstall=available;
    ThreadPool.QueueUserWorkItem(delegate {
     try {
      string file=UpdateChecker.Download(tagToInstall);
      Post(delegate { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file,"--update"){UseShellExecute=true}); });
     } catch(Exception ex) { Post(delegate { MessageBox.Show("Update fehlgeschlagen.\n"+ex.Message,"CallSignal"); }); }
    });
   };
   menu.Items.Add("Weboberfläche öffnen",null,delegate { System.Diagnostics.Process.Start("http://localhost:"+port+"/"); });
   menu.Items.Add("Netzwerkzugriff reparieren",null,delegate {
    string helper=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CallSignal","Deinstallieren.exe");
    if(File.Exists(helper)) System.Diagnostics.Process.Start(helper,"--repair-firewall "+port);
    else MessageBox.Show("Bitte CallSignal mit dem aktuellen Installer installieren.","CallSignal");
   });
   menu.Items.Add("Signal schließen",null,delegate { Dismiss(); });
   menu.Items.Add("Positionen zurücksetzen",null,delegate { positions.Clear(); destinations.Clear(); SavePositions(); MakeBeacons(); });
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("Beenden",null,delegate { ExitThread(); });
   trayIcon=WarningArt.MakeIcon();
   progress(65,"Signalton wird vorbereitet …");
   alarm=CreateNativeAlarm(preferences);
   tray=new NotifyIcon(); tray.Icon=trayIcon; tray.Text="CallSignal "+CallSignalBuild.Version+" · Port "+port; tray.ContextMenuStrip=menu; tray.Visible=true;
   if(!startupOk) tray.ShowBalloonTip(5000,"Autostart nicht eingerichtet","Bitte im Menü neben der Uhr ‚Mit Windows starten‘ prüfen.",ToolTipIcon.Warning);
   tray.DoubleClick+=delegate { ActivateSignal(); };
   blink=new System.Windows.Forms.Timer(); blink.Interval=550;
   blink.Tick+=delegate { bright=!bright; foreach(var b in beacons) { b.Bright=bright; b.Invalidate(); } };
   Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;
   progress(85,"Netzwerkdienst wird gestartet …");
   try {
    listener=new TcpListener(IPAddress.Any,port); listener.Start(64);
    network=new NetworkPeers(port);
    var thread=new Thread(Listen); thread.IsBackground=true; thread.Start();
    tray.ShowBalloonTip(2500,"CallSignal bereit","Aufruf über http://IP:"+port+"/call (Port 80 kann entfallen).",ToolTipIcon.Info);
    CheckUpdates(delegate(string tag) {
     available=tag;
     if(tag!=null) { updateItem.Text="Update "+tag+" installieren"; tray.ShowBalloonTip(7000,"CallSignal Update verfügbar","Über das Menü neben der Uhr installieren.",ToolTipIcon.Info); }
    });
   } catch(Exception ex) {
    MessageBox.Show("Der HTTP-Port "+port+" konnte nicht geöffnet werden. Prüfen Sie, ob er bereits belegt ist.\n\n"+ex.Message,"CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Error);
   }
  }
  void DisplayChanged(object sender,EventArgs e) { Post(delegate { MakeBeacons(); }); }
  void CheckUpdates(Action<string> completed) {
   ThreadPool.QueueUserWorkItem(delegate {
    string tag=null; try { tag=UpdateChecker.Check(); } catch(Exception) {}
    Post(delegate { completed(tag); });
   });
  }
  void Post(MethodInvoker action) { try { if(!stopping && dispatcher.IsHandleCreated) dispatcher.BeginInvoke(action); } catch(InvalidOperationException) {} }
  void Listen() {
   while(!stopping) {
    try { var client=listener.AcceptTcpClient(); ThreadPool.QueueUserWorkItem(delegate { Handle(client); }); }
    catch(SocketException) { if(stopping) return; Thread.Sleep(100); }
    catch(ObjectDisposedException) { return; }
   }
  }
  void Handle(TcpClient client) {
   using(client) { try {
    client.ReceiveTimeout=3000; client.SendTimeout=3000;
    var stream=client.GetStream(); var bytes=new List<byte>(); int state=0;
    while(bytes.Count<8192 && state<4) {
     int x=stream.ReadByte(); if(x<0) return; bytes.Add((byte)x);
     state=(state==0 && x==13)?1:(state==1 && x==10)?2:(state==2 && x==13)?3:(state==3 && x==10)?4:(x==13?1:0);
    }
    string headers=Encoding.ASCII.GetString(bytes.ToArray());
    string[] lines=headers.Split(new string[]{"\r\n"},StringSplitOptions.None);
    string[] parts=lines[0].Split(' ');
    string body="Not found\n", status="404 Not Found", type="text/plain";
    if(state==4 && parts.Length>=3) {
     string[] target=parts[1].Split(new char[]{'?'},2); string path=target[0];
     string page=parts[0]=="GET"?WebPages.Render(path,monitorCount,active,port,preferences):null;
     var remote=((IPEndPoint)client.Client.RemoteEndPoint).Address;
     bool local=NetworkPeers.LocalSubnet(remote);
     bool trustedHeader=Array.Exists(lines,delegate(string line) { return line.Equals("X-CallSignal-Request: 1",StringComparison.OrdinalIgnoreCase); });
     if(parts[0]=="GET" && path=="/peers" && local && network!=null) { body=network.ListJson(); status="200 OK"; type="application/json"; }
     else if(page!=null) { body=page; status="200 OK"; type="text/html"; }
     else if((parts[0]=="GET" || parts[0]=="POST") && path=="/call" || parts[0]=="POST" && (path=="/settings" || path=="/settings/test-tone" || (local && trustedHeader && network!=null && (path=="/peers/action" || path=="/instance/name")))) {
      string form=target.Length>1?target[1]:""; bool valid=true;
      if(parts[0]=="POST") {
       int length=0;
       foreach(string line in lines) if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase)) {
        if(!Int32.TryParse(line.Substring(15).Trim(),out length) || length<0 || length>4096) valid=false;
       }
       if(valid) {
        byte[] data=new byte[length]; int offset=0;
        while(offset<length) { int n=stream.Read(data,offset,length-offset); if(n==0) { valid=false; break; } offset+=n; }
        form=Encoding.UTF8.GetString(data);
       }
      }
      if(valid) {
       try {
        var values=ReadForm(form);
        if(path=="/call") {
         Trigger(values);
        } else if(path=="/instance/name") {
         string name; values.TryGetValue("name",out name); network.Rename(name);
        } else if(path=="/peers/action") {
         string id,action; values.TryGetValue("id",out id); values.TryGetValue("action",out action);
         if(action!="rename" && action!="call") throw new ArgumentException();
         if(id=="local") {
          if(action=="rename") { string name; values.TryGetValue("name",out name); network.Rename(name); }
          else Trigger(values);
         } else network.SendTo(id,action,values);
        } else {
         var updated=SignalPreferences.Parse(values);
         dispatcher.Invoke((MethodInvoker)delegate {
          if(path=="/settings") ApplyPreferences(updated);
          else if(!PreviewTone(updated)) throw new IOException("Tonwiedergabe fehlgeschlagen.");
         });
        }
        body="OK\n"; status="200 OK";
       } catch(ArgumentException) { valid=false; }
         catch(Exception) { body="Vorgang fehlgeschlagen\n"; status="500 Internal Server Error"; }
      }
      if(!valid) { body="Ungültige Anfrage\n"; status="400 Bad Request"; }
     }
    }
    byte[] payload=Encoding.UTF8.GetBytes(body);
    byte[] response=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: "+type+"; charset=utf-8\r\nContent-Length: "+payload.Length+"\r\nConnection: close\r\n\r\n");
    stream.Write(response,0,response.Length); stream.Write(payload,0,payload.Length);
   } catch(IOException) {} catch(SocketException) {} catch(ObjectDisposedException) {} }
  }
  static Dictionary<string,string> ReadForm(string form) {
   var values=new Dictionary<string,string>();
   foreach(string item in form.Split('&')) {
    string[] pair=item.Split(new char[]{'='},2);
    string key=Uri.UnescapeDataString(pair[0].Replace('+',' '));
    values[key]=pair.Length>1?Uri.UnescapeDataString(pair[1].Replace('+',' ')):"";
   }
   return values;
  }
  void Trigger(Dictionary<string,string> values) {
   string reason; values.TryGetValue("reason",out reason); reason=CleanReason(reason);
   string priority; values.TryGetValue("priority",out priority); int level=1;
   if(priority!=null && (!Int32.TryParse(priority,out level) || level<1 || level>4)) throw new ArgumentException();
   Post(delegate { ActivateSignal(reason,level); });
  }
  static string CleanReason(string value) {
   var clean=new StringBuilder();
   foreach(char c in value??"") { if(clean.Length>=160) break; clean.Append(Char.IsControl(c)?' ':c); }
   return clean.ToString().Trim();
  }
  void MakeBeacons() {
   foreach(var b in beacons) b.Dispose(); beacons.Clear();
   foreach(var screen in Screen.AllScreens) {
    var b=new Beacon(screen.DeviceName, Dismiss, SavePosition);
    PointF p;
    string destination;
    if(positions.TryGetValue(screen.DeviceName,out p) && destinations.TryGetValue(screen.DeviceName,out destination) && Array.Exists(Screen.AllScreens,delegate(Screen s) { return s.DeviceName==destination; })) {
     var target=Array.Find(Screen.AllScreens,delegate(Screen s) { return s.DeviceName==destination; });
     var r=target.WorkingArea; b.Location=new Point(r.Left+(int)(p.X*Math.Max(0,r.Width-b.Width)),r.Top+(int)(p.Y*Math.Max(0,r.Height-b.Height)));
    } else {
     var r=screen.WorkingArea;
     int x=r.Right-b.Width-18, y=r.Bottom-b.Height-8;
     b.Location=new Point(x,y);
    }
    b.Bright=true; beacons.Add(b); if(active) { b.SetReason(currentReason,preferences.FontSize); b.Show(); b.Raise(); }
   }
   monitorCount=beacons.Count;
  }
  static NativeAlarm CreateNativeAlarm(SignalPreferences p) {
   using(var data=CreateAlarm(p)) return new NativeAlarm(data.ToArray());
  }
  static MemoryStream CreateAlarm(SignalPreferences p) {
   const int rate=44100; int duration=p.Tone=="standard"?3:p.Tone=="kurz"?1:p.Tone=="glocke"?2:p.Duration;
   int count=rate*duration;
   var mem=new MemoryStream(); var w=new BinaryWriter(mem);
   w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36+count*2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
   w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate*2); w.Write((short)2); w.Write((short)16);
   w.Write(Encoding.ASCII.GetBytes("data")); w.Write(count*2);
   double phase=0;
   for(int i=0;i<count;i++) {
    double t=(double)i/rate, cycle=t%0.5;
    double envelope=cycle<0.36?Math.Min(1,Math.Min(cycle/0.015,(0.36-cycle)/0.025)):0;
    double frequency=p.Tone=="standard"?(((int)(t/0.5)%2==0)?920:690):p.Tone=="kurz"?1100:p.Tone=="glocke"?780:p.Frequency;
    if(p.Tone=="glocke") envelope=Math.Min(1,t/0.01)*Math.Exp(-3*t);
    else if(p.Tone=="kurz") { cycle=t%0.5; envelope=cycle<0.24?Math.Min(1,Math.Min(cycle/0.015,(0.24-cycle)/0.025)):0; }
    else if(p.Tone=="custom") { cycle=t%0.5; envelope=cycle<0.4?Math.Min(1,Math.Min(cycle/0.015,(0.4-cycle)/0.025)):0; }
    phase+=2*Math.PI*frequency/rate;
    double wave=p.Tone=="glocke"?(Math.Sin(phase)*0.75+Math.Sin(phase*2.01)*0.25):Math.Sin(phase);
    w.Write((short)(28000*envelope*wave));
   }
   w.Flush(); mem.Position=0; return mem;
  }
  void PlayAlarm(bool report) {
   if(preview!=null) { preview.Dispose(); preview=null; }
   if(!alarm.Play()) {
    tray.ShowBalloonTip(5000,"Ton konnte nicht abgespielt werden","Bitte das Windows-Ausgabegerät und die Lautstärke prüfen.",ToolTipIcon.Warning);
    if(report) MessageBox.Show("Windows konnte den Signalton nicht wiedergeben. Bitte das Audio-Ausgabegerät prüfen.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Warning);
   }
  }
  void ApplyPreferences(SignalPreferences updated) {
   var replacement=CreateNativeAlarm(updated);
   try { updated.Save(); } catch { replacement.Dispose(); throw; }
   if(preview!=null) { preview.Dispose(); preview=null; }
   alarm.Dispose(); alarm=replacement; preferences=updated;
   if(active) foreach(var b in beacons) { b.SetReason(currentReason,updated.FontSize); b.Raise(); }
  }
  bool PreviewTone(SignalPreferences updated) {
   if(preview!=null) preview.Dispose();
   preview=CreateNativeAlarm(updated); return preview.Play();
  }
  void ActivateSignal() { ActivateSignal("Testsignal"); }
  void ActivateSignal(string reason) { ActivateSignal(reason,1); }
  void ActivateSignal(string reason,int priority) {
   Dismiss(); currentReason=(priority==1 || priority==4)?reason:"";
   if(priority==3) { tray.ShowBalloonTip(5000,"CallSignal",String.IsNullOrEmpty(reason)?"Neue Nachricht":reason,ToolTipIcon.Info); return; }
   active=true; bright=true;
   foreach(var b in beacons) { b.SetReason(currentReason,preferences.FontSize); b.Bright=true; b.Show(); b.Raise(); b.Invalidate(); }
   blink.Start(); if(priority==1) PlayAlarm(false);
  }
  void Dismiss() { active=false; blink.Stop(); alarm.Stop(); foreach(var b in beacons) b.Hide(); }
  void SavePosition(Beacon b) {
   int anchorX=b.Right-48, anchorY=b.Bottom-44;
   var target=Screen.FromPoint(new Point(anchorX+24,anchorY+22)); var r=target.WorkingArea;
   destinations[b.Key]=target.DeviceName;
   positions[b.Key]=new PointF(Math.Max(0,Math.Min(1,(float)(anchorX-r.Left)/Math.Max(1,r.Width-48))),Math.Max(0,Math.Min(1,(float)(anchorY-r.Top)/Math.Max(1,r.Height-44))));
   SavePositions();
  }
  void LoadPositions() { try { if(!File.Exists(settings)) return; foreach(string line in File.ReadAllLines(settings)) { var a=line.Split('|'); float x,y; if(a.Length==4 && Single.TryParse(a[2],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out x) && Single.TryParse(a[3],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out y)) { positions[a[0]]=new PointF(x,y); destinations[a[0]]=a[1]; } } } catch(IOException) {} catch(UnauthorizedAccessException) {} }
  void SavePositions() { try { Directory.CreateDirectory(Path.GetDirectoryName(settings)); var lines=new List<string>(); foreach(var kv in positions) lines.Add(kv.Key+"|"+destinations[kv.Key]+"|"+kv.Value.X.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+kv.Value.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)); File.WriteAllLines(settings,lines.ToArray()); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
  protected override void ExitThreadCore() {
   stopping=true; Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;
   if(listener!=null) listener.Stop(); if(network!=null) network.Dispose(); blink.Dispose(); if(preview!=null) preview.Dispose(); alarm.Dispose(); foreach(var b in beacons) b.Dispose(); tray.Visible=false; tray.Dispose(); trayIcon.Dispose(); dispatcher.Dispose(); base.ExitThreadCore();
  }
 }
 static class StartupManager {
  static string LinkPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"CallSignal.lnk"); } }
  static string DisabledPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CallSignal","autostart-disabled.txt"); } }
  public static bool Enabled { get { return File.Exists(LinkPath); } }
  public static bool Initialize(int port) {
   if(File.Exists(DisabledPath)) return true;
   return SetEnabled(true,port);
  }
  public static bool SetEnabled(bool enabled,int port) {
   try {
    if(enabled) {
     object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
     object link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{LinkPath});
     Type t=link.GetType();
     t.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{Application.ExecutablePath});
     t.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Application.StartupPath});
     t.InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{port==80?"":port.ToString()});
     t.InvokeMember("Description",BindingFlags.SetProperty,null,link,new object[]{"CallSignal automatisch starten"});
     t.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
     Marshal.ReleaseComObject(link); Marshal.ReleaseComObject(shell);
     if(File.Exists(DisabledPath)) File.Delete(DisabledPath);
    } else {
     Directory.CreateDirectory(Path.GetDirectoryName(DisabledPath)); File.WriteAllText(DisabledPath,"disabled");
     if(File.Exists(LinkPath)) File.Delete(LinkPath);
    }
    return Enabled==enabled;
   } catch(Exception) { return false; }
  }
 }
 sealed class NativeAlarm : IDisposable {
  [DllImport("winmm.dll",EntryPoint="PlaySoundW",ExactSpelling=true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  static extern bool PlaySound(IntPtr sound,IntPtr module,uint flags);
  GCHandle buffer;
  public NativeAlarm(byte[] data) { buffer=GCHandle.Alloc(data,GCHandleType.Pinned); }
  public bool Play() { Stop(); return PlaySound(buffer.AddrOfPinnedObject(),IntPtr.Zero,0x0001|0x0002|0x0004); }
  public void Stop() { PlaySound(IntPtr.Zero,IntPtr.Zero,0); }
  public void Dispose() { Stop(); if(buffer.IsAllocated) buffer.Free(); }
 }
 static class WarningArt {
  [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
  static PointF Toward(PointF a,PointF b,float distance) {
   float dx=b.X-a.X,dy=b.Y-a.Y, len=(float)Math.Sqrt(dx*dx+dy*dy);
   return new PointF(a.X+dx*distance/len,a.Y+dy*distance/len);
  }
  public static GraphicsPath Triangle(RectangleF r) {
   PointF[] v={new PointF(r.Left+r.Width*.5f,r.Top),new PointF(r.Right,r.Bottom),new PointF(r.Left,r.Bottom)};
   var path=new GraphicsPath(); float d=r.Width*.085f;
   for(int i=0;i<3;i++) {
    PointF prev=v[(i+2)%3],cur=v[i],next=v[(i+1)%3];
    PointF a=Toward(cur,prev,d),b=Toward(cur,next,d);
    if(i==0) path.StartFigure();
    PointF c1=new PointF(a.X+(cur.X-a.X)*2/3,a.Y+(cur.Y-a.Y)*2/3);
    PointF c2=new PointF(b.X+(cur.X-b.X)*2/3,b.Y+(cur.Y-b.Y)*2/3);
    path.AddBezier(a,c1,c2,b);
   }
   path.CloseFigure(); return path;
  }
  public static GraphicsPath Rounded(RectangleF r,float radius) {
   var p=new GraphicsPath(); float d=radius*2;
   p.AddArc(r.Left,r.Top,d,d,180,90); p.AddArc(r.Right-d,r.Top,d,d,270,90);
   p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
   p.CloseFigure(); return p;
  }
  public static void Draw(Graphics g,RectangleF r,bool bright) {
   g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var p=Triangle(r)) using(var brush=new SolidBrush(bright?Color.FromArgb(255,60,39):Color.FromArgb(155,35,23))) g.FillPath(brush,p);
   float x=r.Left+r.Width*.5f,y=r.Top,w=r.Width,h=r.Height;
   using(var p=new GraphicsPath()) using(var white=new SolidBrush(Color.White)) {
    p.StartFigure(); p.AddBezier(x-w*.055f,y+h*.36f,x-w*.055f,y+h*.27f,x+w*.055f,y+h*.27f,x+w*.055f,y+h*.36f);
    p.AddLine(x+w*.03f,y+h*.64f,x-w*.03f,y+h*.64f); p.CloseFigure(); g.FillPath(white,p);
    g.FillEllipse(white,x-w*.055f,y+h*.73f,w*.11f,w*.11f);
   }
  }
  public static Icon MakeIcon() {
   using(var bitmap=new Bitmap(32,32, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
    using(var g=Graphics.FromImage(bitmap)) { g.Clear(Color.Transparent); Draw(g,new RectangleF(1,1,30,29),true); }
    IntPtr h=bitmap.GetHicon(); try { using(var icon=Icon.FromHandle(h)) return (Icon)icon.Clone(); } finally { DestroyIcon(h); }
   }
  }
 }
 class Beacon : Form {
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
  public readonly string Key;
  public bool Bright=true;
  readonly Action dismiss; readonly Action<Beacon> save;
  Point start, origin; bool down, moved;
  string reason="";
  int bubbleHeight=88, fontSize=12;
  Font reasonFont=new Font("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Point);
  public Beacon(string key,Action dismiss,Action<Beacon> save) {
   Key=key; this.dismiss=dismiss; this.save=save;
   FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true; StartPosition=FormStartPosition.Manual; AutoScaleMode=AutoScaleMode.None;
   Size=new Size(48,44); DoubleBuffered=true; Cursor=Cursors.SizeAll;
   using(var shape=WarningArt.Triangle(new RectangleF(2,1,44,41))) Region=new Region(shape);
   var tip=new ToolTip(); tip.SetToolTip(this,"Ziehen zum Verschieben · Klicken zum Schließen"); Disposed+=delegate { tip.Dispose(); };
  }
  PointF[] Tail() { return new PointF[]{new PointF(Width-43,bubbleHeight),new PointF(Width-24,bubbleHeight+15),new PointF(Width-20,bubbleHeight)}; }
  RectangleF TriangleBounds() { return new RectangleF(Width-46,Height-43,44,41); }
  public void Raise() { SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0013); }
  void KeepInWorkingArea() {
   var r=Screen.FromPoint(new Point(Right-24,Bottom-22)).WorkingArea;
   Location=new Point(Math.Max(r.Left,Math.Min(r.Right-Width,Left)),Math.Max(r.Top,Math.Min(r.Bottom-Height-4,Top)));
  }
  public void SetReason(string value,int size) {
   reason=value??""; bool expanded=reason.Length>0;
   if(size!=fontSize) { reasonFont.Dispose(); reasonFont=new Font("Segoe UI",size,FontStyle.Regular,GraphicsUnit.Point); fontSize=size; }
   int anchorX=Right-48, anchorY=Bottom-44;
   var screen=Screen.FromPoint(new Point(anchorX+24,anchorY+22)).WorkingArea;
   var measured=TextRenderer.MeasureText(reason,reasonFont,new Size(332,600),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
   bubbleHeight=Math.Max(60,Math.Min(Math.Min(500,screen.Height-60),measured.Height+20));
   Size=expanded?new Size(360,bubbleHeight+52):new Size(48,44);
   int x=anchorX+48-Width, y=anchorY+44-Height;
   Location=new Point(Math.Max(screen.Left,Math.Min(screen.Right-Width,x)),Math.Max(screen.Top,Math.Min(screen.Bottom-Height-4,y)));
   using(var triangle=WarningArt.Triangle(TriangleBounds())) {
    var region=new Region(triangle);
    if(expanded) {
     using(var bubble=WarningArt.Rounded(new RectangleF(2,2,Width-4,bubbleHeight),12)) region.Union(bubble);
     using(var tail=new GraphicsPath()) { tail.AddPolygon(Tail()); region.Union(tail); }
    }
    Region=region;
   }
   Invalidate();
  }
  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get { var cp=base.CreateParams; cp.ExStyle|=0x08000000|0x00000080; return cp; } }
  protected override void OnPaint(PaintEventArgs e) {
   var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   if(reason.Length>0) {
    using(var white=new SolidBrush(Color.White)) {
     using(var bubble=WarningArt.Rounded(new RectangleF(2,2,Width-4,bubbleHeight),12)) g.FillPath(white,bubble);
     g.FillPolygon(white,Tail());
    }
    TextRenderer.DrawText(g,reason,reasonFont,new Rectangle(14,9,Width-28,bubbleHeight-14),Color.FromArgb(32,36,42),TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter);
   }
   WarningArt.Draw(g,TriangleBounds(),Bright);
  }
  protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left) { down=true; moved=false; start=Cursor.Position; origin=Location; Capture=true; } else if(e.Button==MouseButtons.Right) dismiss(); }
  protected override void OnMouseMove(MouseEventArgs e) { if(!down) return; var p=Cursor.Position; int dx=p.X-start.X,dy=p.Y-start.Y; if(Math.Abs(dx)+Math.Abs(dy)>4) moved=true; if(moved) { var v=SystemInformation.VirtualScreen; Location=new Point(Math.Max(v.Left,Math.Min(v.Right-Width,origin.X+dx)),Math.Max(v.Top,Math.Min(v.Bottom-Height,origin.Y+dy))); } }
  protected override void OnMouseUp(MouseEventArgs e) { if(!down || e.Button!=MouseButtons.Left) return; down=false; Capture=false; if(moved) { KeepInWorkingArea(); Raise(); save(this); } else dismiss(); }
  protected override void Dispose(bool disposing) { if(disposing && reasonFont!=null) { reasonFont.Dispose(); reasonFont=null; } base.Dispose(disposing); }
 }
}
