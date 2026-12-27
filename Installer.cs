using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;
using System.Drawing;
using Microsoft.Win32;

namespace CallSignalSetup {
 static class InstallPaths {
  public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CallSignal");
  public static readonly string App=Path.Combine(Root,"CallSignal.exe");
  public static readonly string Uninstaller=Path.Combine(Root,"Deinstallieren.exe");
  public static readonly string Marker=Path.Combine(Root,".callsignal-installation");
  public static readonly string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CallSignal");
  public static readonly string Disabled=Path.Combine(Data,"autostart-disabled.txt");
  public static readonly string DesktopLink=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"CallSignal.lnk");
  public static readonly string StartupLink=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"CallSignal.lnk");
  public const string MarkerText="CallSignal Desktop Installation 1";
  public const string RegistryKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\CallSignalDesktop";
  public static string FirewallMarker { get { return Path.Combine(Root,".firewall-enabled"); } }
  public static bool Installed { get { try { return File.Exists(Marker) && File.ReadAllText(Marker)==MarkerText; } catch { return false; } } }
  public static bool Same(string a,string b) { try { return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase); } catch { return false; } }
 }
 static class Links {
  static object Shell() { return Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); }
  static object Open(object shell,string path) { return shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path}); }
  public static void Create(string path) {
   object shell=Shell(),link=null;
   try {
    link=Open(shell,path); Type t=link.GetType();
    t.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{InstallPaths.App});
    t.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{InstallPaths.Root});
    t.InvokeMember("Description",BindingFlags.SetProperty,null,link,new object[]{"CallSignal"});
    t.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
   } finally { if(link!=null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link); if(Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
  }
  public static void RemoveIfOwned(string path,bool includeLegacy=false) {
   if(!File.Exists(path)) return;
   object shell=Shell(),link=null;
   try {
    link=Open(shell,path); string target=(string)link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null);
    bool legacy=includeLegacy && target!=null && target.IndexOf(@"\Documents\Codex\",StringComparison.OrdinalIgnoreCase)>=0 &&
     Array.Exists(new[]{"CallSignal.exe","CallSignal-Alarm.exe","CallSignal-Sound.exe","CallSignal-Web.exe","CallSignal-Start.exe"},delegate(string n) { return String.Equals(Path.GetFileName(target),n,StringComparison.OrdinalIgnoreCase); });
    if(InstallPaths.Same(target,InstallPaths.App) || legacy) { Marshal.ReleaseComObject(link); link=null; File.Delete(path); }
   } finally { if(link!=null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link); if(Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
  }
 }
 static class Operations {
  static readonly string[] Names={"CallSignal","CallSignal-Alarm","CallSignal-Sound","CallSignal-Web","CallSignal-Start"};
  public static bool CloseApps(bool all) {
   var found=new System.Collections.Generic.List<Process>(); int session=Process.GetCurrentProcess().SessionId;
   foreach(string name in Names) foreach(Process p in Process.GetProcessesByName(name)) {
    try { if(p.Id!=Process.GetCurrentProcess().Id && p.SessionId==session && (all || InstallPaths.Same(p.MainModule.FileName,InstallPaths.App))) found.Add(p); else p.Dispose(); } catch { p.Dispose(); }
   }
   if(found.Count==0) return true;
   if(MessageBox.Show("CallSignal läuft noch. Soll es für diesen Vorgang beendet werden?","CallSignal",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) { foreach(var p in found) p.Dispose(); return false; }
   foreach(var p in found) { try { p.Kill(); p.WaitForExit(5000); } catch(InvalidOperationException) {} finally { p.Dispose(); } }
   return true;
  }
  public static void Extract(string resource,string destination) {
   using(Stream input=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)) {
    if(input==null) throw new IOException("Installationsdatei fehlt: "+resource);
    using(var output=new FileStream(destination,FileMode.Create,FileAccess.Write,FileShare.None)) input.CopyTo(output);
   }
  }
  public static bool Firewall(bool add) {
   return FirewallRules.Run(add,80);
  }
  public static void Install(bool desktop,bool startup,bool firewall) {
   if(Directory.Exists(InstallPaths.Root) && !InstallPaths.Installed && Directory.GetFileSystemEntries(InstallPaths.Root).Length>0) throw new IOException("Der Zielordner enthält fremde Dateien. Die Installation wurde abgebrochen.");
   Directory.CreateDirectory(InstallPaths.Root); File.WriteAllText(InstallPaths.Marker,InstallPaths.MarkerText);
   Extract("CallSignalPayload",InstallPaths.App); Extract("UninstallPayload",InstallPaths.Uninstaller);
   Directory.CreateDirectory(InstallPaths.Data);
   if(desktop) Links.Create(InstallPaths.DesktopLink);
   else Links.RemoveIfOwned(InstallPaths.DesktopLink,true);
   if(startup) { Links.Create(InstallPaths.StartupLink); if(File.Exists(InstallPaths.Disabled)) File.Delete(InstallPaths.Disabled); }
   else { Links.RemoveIfOwned(InstallPaths.StartupLink,true); File.WriteAllText(InstallPaths.Disabled,"disabled"); }
   try {
    using(var key=Registry.CurrentUser.CreateSubKey(InstallPaths.RegistryKey)) {
     key.SetValue("DisplayName","CallSignal"); key.SetValue("DisplayVersion",CallSignalBuild.Version); key.SetValue("Publisher","CallSignal");
     key.SetValue("InstallLocation",InstallPaths.Root); key.SetValue("UninstallString","\""+InstallPaths.Uninstaller+"\"");
     key.SetValue("NoModify",1,RegistryValueKind.DWord); key.SetValue("NoRepair",1,RegistryValueKind.DWord);
    }
   } catch(UnauthorizedAccessException) { MessageBox.Show("Die Registrierung in den installierten Apps war nicht möglich. Verwenden Sie Deinstallieren.exe im Installationsordner.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
   if(firewall) {
    if(Firewall(true)) File.WriteAllText(InstallPaths.FirewallMarker,"enabled");
    else MessageBox.Show("Die Firewall-Regel wurde nicht eingerichtet. Der lokale Zugriff funktioniert weiterhin.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Warning);
   }
  }
  public static void Update() {
   if(!InstallPaths.Installed || !File.Exists(InstallPaths.App)) throw new IOException("Keine zugehörige CallSignal-Installation gefunden.");
   Extract("CallSignalPayload",InstallPaths.App); Extract("UninstallPayload",InstallPaths.Uninstaller);
   using(var key=Registry.CurrentUser.OpenSubKey(InstallPaths.RegistryKey,true)) {
    if(key!=null) key.SetValue("DisplayVersion",CallSignalBuild.Version);
   }
  }
  public static void Remove(bool settings) {
   if(!InstallPaths.Installed) throw new IOException("Keine zugehörige CallSignal-Installation gefunden.");
   Links.RemoveIfOwned(InstallPaths.DesktopLink); Links.RemoveIfOwned(InstallPaths.StartupLink);
   if(File.Exists(InstallPaths.FirewallMarker)) {
    if(Firewall(false)) File.Delete(InstallPaths.FirewallMarker);
    else MessageBox.Show("Die Firewall-Regel konnte nicht entfernt werden. Bitte entfernen Sie die Regel mit dem Namen CallSignal Desktop in der Windows-Firewall.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Warning);
   }
   try { Registry.CurrentUser.DeleteSubKeyTree(InstallPaths.RegistryKey,false); } catch(UnauthorizedAccessException) { }
   if(settings && Directory.Exists(InstallPaths.Data)) {
    foreach(string name in new[]{"positions.txt","preferences.txt","autostart-disabled.txt","name.txt"}) { string file=Path.Combine(InstallPaths.Data,name); if(File.Exists(file)) File.Delete(file); }
    if(Directory.GetFileSystemEntries(InstallPaths.Data).Length==0) Directory.Delete(InstallPaths.Data);
   }
   foreach(string file in new[]{InstallPaths.App,InstallPaths.Uninstaller,InstallPaths.Marker}) if(File.Exists(file)) File.Delete(file);
   if(Directory.GetFileSystemEntries(InstallPaths.Root).Length==0) Directory.Delete(InstallPaths.Root);
  }
 }
 class InstallerForm : Form {
  readonly CheckBox desktop=new CheckBox(),startup=new CheckBox(),firewall=new CheckBox(),settings=new CheckBox(),launch=new CheckBox();
  readonly Button action=new Button(),cancel=new Button(); readonly Label info=new Label(); readonly bool uninstall;
  public InstallerForm(bool uninstall) {
   this.uninstall=uninstall; Text=uninstall?"CallSignal deinstallieren":"CallSignal Setup";
   ClientSize=new Size(500,uninstall?265:370); StartPosition=FormStartPosition.CenterScreen; FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false;
   Font=new Font("Segoe UI",10); BackColor=Color.White;
   var title=new Label{Text=uninstall?"CallSignal deinstallieren":"CallSignal installieren",Font=new Font("Segoe UI",20,FontStyle.Bold),Location=new Point(24,18),AutoSize=true}; Controls.Add(title);
   info.Text=uninstall?"Programm und zugehörige Verknüpfungen entfernen.":"Installation für den aktuellen Windows-Benutzer.";
   info.Location=new Point(26,65); info.Size=new Size(450,38); Controls.Add(info);
   if(uninstall) {
    AddCheck(settings,"Gespeicherte Einstellungen ebenfalls löschen",105,false);
   } else {
    AddCheck(desktop,"Desktop-Verknüpfung erstellen",108,true);
    AddCheck(startup,"Bei Windows-Anmeldung automatisch starten",140,true);
    AddCheck(firewall,"Netzwerkzugriff im privaten Netzwerk erlauben",172,true);
    AddCheck(launch,"CallSignal nach der Installation starten",204,true);
    var location=new Label{Text="Installationsordner\n"+InstallPaths.Root,Location=new Point(26,242),Size=new Size(450,54),ForeColor=Color.DimGray}; Controls.Add(location);
   }
   int y=ClientSize.Height-52;
   action.Text=uninstall?"Deinstallieren":"Installieren"; action.SetBounds(260,y,120,34); action.BackColor=Color.FromArgb(210,47,29); action.ForeColor=Color.White; action.FlatStyle=FlatStyle.Flat; action.FlatAppearance.BorderSize=0;
   cancel.Text="Abbrechen"; cancel.SetBounds(388,y,88,34); cancel.DialogResult=DialogResult.Cancel;
   Controls.Add(action); Controls.Add(cancel); CancelButton=cancel; AcceptButton=action;
   action.Click+=delegate { Execute(); };
  }
  void AddCheck(CheckBox box,string label,int y,bool value) { box.Text=label; box.Checked=value; box.SetBounds(26,y,450,28); Controls.Add(box); }
  void Execute() {
   try {
    if(uninstall) {
     if(!InstallPaths.Installed) { MessageBox.Show("Keine zugehörige CallSignal-Installation gefunden.",Text); return; }
     if(!Operations.CloseApps(false)) return;
     string self=Application.ExecutablePath;
     if(InstallPaths.Same(self,InstallPaths.Uninstaller)) {
      string temp=Path.Combine(Path.GetTempPath(),"CallSignal-Remove-"+Guid.NewGuid().ToString("N")+".exe");
      File.Copy(self,temp); Process.Start(temp,"--finish "+Process.GetCurrentProcess().Id+" "+(settings.Checked?"1":"0")); Close(); return;
     }
     Operations.Remove(settings.Checked); MessageBox.Show("CallSignal wurde deinstalliert.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Information); Close();
    } else {
     if(!Operations.CloseApps(true)) return;
     Operations.Install(desktop.Checked,startup.Checked,firewall.Checked);
     MessageBox.Show(NetworkAddresses.InstallationMessage(),"CallSignal erfolgreich installiert",MessageBoxButtons.OK,MessageBoxIcon.Information);
     if(launch.Checked) Process.Start(InstallPaths.App); Close();
    }
   } catch(Exception ex) { MessageBox.Show(ex.Message,"CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Error); }
  }
 }
 class UpdateForm : Form {
  readonly Button action=new Button(),cancel=new Button(); readonly CheckBox firewall=new CheckBox();
  public UpdateForm() {
   Text="CallSignal aktualisieren"; ClientSize=new Size(465,225); StartPosition=FormStartPosition.CenterScreen;
   FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false; BackColor=Color.White; Font=new Font("Segoe UI",10);
   Controls.Add(new Label{Text="CallSignal aktualisieren",Font=new Font("Segoe UI",19,FontStyle.Bold),Location=new Point(22,16),AutoSize=true});
   Controls.Add(new Label{Text="Programmdateien werden ersetzt. Einstellungen, Verknüpfungen und Firewall-Regeln bleiben erhalten.",Location=new Point(24,62),Size=new Size(414,52)});
   firewall.Text="Firewall für privaten Netzwerkzugriff reparieren"; firewall.Checked=true; firewall.SetBounds(24,118,420,28); Controls.Add(firewall);
   action.Text="Aktualisieren"; action.SetBounds(230,173,125,34); Controls.Add(action);
   cancel.Text="Abbrechen"; cancel.SetBounds(362,173,90,34); cancel.DialogResult=DialogResult.Cancel; Controls.Add(cancel); CancelButton=cancel; AcceptButton=action;
   action.Click+=delegate {
    try {
     if(!InstallPaths.Installed) { MessageBox.Show("Keine zugehörige CallSignal-Installation gefunden.","CallSignal"); return; }
     bool restart=false;
     foreach(var p in Process.GetProcessesByName("CallSignal")) { try { if(InstallPaths.Same(p.MainModule.FileName,InstallPaths.App)) restart=true; } catch {} finally { p.Dispose(); } }
     if(!Operations.CloseApps(false)) return;
     Operations.Update();
     if(firewall.Checked) {
      if(Operations.Firewall(true)) File.WriteAllText(InstallPaths.FirewallMarker,"enabled");
      else MessageBox.Show("Die Firewall konnte nicht eingerichtet werden. Bitte die Administratorabfrage prüfen.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Warning);
     }
     MessageBox.Show("CallSignal wurde erfolgreich auf Version "+CallSignalBuild.Version+" aktualisiert.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Information);
     if(restart) Process.Start(InstallPaths.App); Close();
    } catch(Exception ex) { MessageBox.Show(ex.Message,"CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Error); }
   };
  }
 }
 static class Program {
  static void CleanTemporaryCopy() {
   string self=Application.ExecutablePath;
   if(!InstallPaths.Same(Path.GetDirectoryName(self),Path.GetTempPath()) || !Path.GetFileName(self).StartsWith("CallSignal-Remove-",StringComparison.OrdinalIgnoreCase)) return;
   try {
    var cmd=new ProcessStartInfo("cmd.exe","/d /c ping 127.0.0.1 -n 4 >nul & del /f /q \"%CALLSIGNAL_CLEANUP%\"");
    cmd.UseShellExecute=false; cmd.CreateNoWindow=true; cmd.WindowStyle=ProcessWindowStyle.Hidden;
    cmd.EnvironmentVariables["CALLSIGNAL_CLEANUP"]=self; Process.Start(cmd);
   } catch { }
  }
  [STAThread] static int Main(string[] args) {
   if(args.Length==4 && args[0]=="--firewall-elevated") {
    int port; if(!Int32.TryParse(args[2],out port) || (args[3]!="add" && args[3]!="remove")) return 1;
    try { return FirewallRules.Elevated(args[1],port,args[3]=="add"); } catch { return 1; }
   }
   if(args.Length==2 && args[0]=="--repair-firewall") {
    Application.EnableVisualStyles(); int port;
    bool ok=Int32.TryParse(args[1],out port) && FirewallRules.Run(true,port);
    if(ok && InstallPaths.Installed) { try { File.WriteAllText(InstallPaths.FirewallMarker,"enabled"); } catch(IOException) {} }
    MessageBox.Show(ok?"Die Firewall-Regeln wurden eingerichtet. Das Netzwerk muss als privat eingestuft sein.":"Die Firewall-Regeln konnten nicht eingerichtet werden. Bitte Administratorrechte und Windows-Richtlinien prüfen.","CallSignal",MessageBoxButtons.OK,ok?MessageBoxIcon.Information:MessageBoxIcon.Warning);
    return ok?0:1;
   }
   if(args.Length>0 && args[0]=="--verify") {
#if UNINSTALLER
    return 0;
#else
    foreach(string n in new[]{"CallSignalPayload","UninstallPayload"}) using(Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) { if(s==null || s.ReadByte()!=77 || s.ReadByte()!=90) return 1; }
    return 0;
#endif
   }
   Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
#if !UNINSTALLER
   if(args.Length==1 && args[0]=="--update") { Application.Run(new UpdateForm()); return 0; }
#endif
   if(args.Length==3 && args[0]=="--finish") {
    try {
     int pid=Int32.Parse(args[1]); try { using(var p=Process.GetProcessById(pid)) { if(!p.WaitForExit(10000)) throw new IOException("Die Deinstallation konnte nicht fortgesetzt werden."); } } catch(ArgumentException) {}
     Operations.Remove(args[2]=="1"); MessageBox.Show("CallSignal wurde deinstalliert.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Information);
    } catch(Exception ex) { MessageBox.Show(ex.Message,"CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Error); }
    CleanTemporaryCopy(); return 0;
   }
#if UNINSTALLER
   Application.Run(new InstallerForm(true));
#else
   Application.Run(new InstallerForm(false));
#endif
   return 0;
  }
 }
}
