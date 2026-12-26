using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CallSignalOnlineSetup {
 static class Releases {
  public const string Latest="https://api.github.com/repos/LAmasterdino/CallSignal/releases/latest";
  public const string Installer="CallSignal-Setup-Offline.exe";
  public const string Checksum="CallSignal-Setup-Offline.exe.sha256";
  public static bool AllowedDownload(Uri uri) {
   if(uri==null || uri.Scheme!=Uri.UriSchemeHttps || !uri.IsDefaultPort) return false;
   string host=uri.DnsSafeHost.ToLowerInvariant();
   return host=="github.com" || host=="release-assets.githubusercontent.com" || host=="objects.githubusercontent.com" || host=="github-releases.githubusercontent.com";
  }
  public static string ParseHash(string value) {
   string[] parts=(value??"").Trim().Split(new char[]{' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries);
   if(parts.Length==0 || parts[0].Length!=64) throw new IOException("Ungültige SHA-256-Prüfsumme.");
   foreach(char c in parts[0]) if(!Uri.IsHexDigit(c)) throw new IOException("Ungültige SHA-256-Prüfsumme.");
   return parts[0].ToUpperInvariant();
  }
  public static Dictionary<string,string> Assets(string json,out string tag) {
   var root=new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string,object>;
   if(root==null || !root.ContainsKey("assets") || !root.ContainsKey("tag_name")) throw new IOException("GitHub liefert kein gültiges Release.");
   tag=Convert.ToString(root["tag_name"]); var result=new Dictionary<string,string>();
   var assets=root["assets"] as System.Collections.IEnumerable;
   if(assets==null) throw new IOException("Das Release enthält keine Dateien.");
   foreach(object item in assets) {
    var asset=item as Dictionary<string,object>;
    if(asset==null || !asset.ContainsKey("name") || !asset.ContainsKey("browser_download_url")) continue;
    string name=Convert.ToString(asset["name"]), url=Convert.ToString(asset["browser_download_url"]);
    Uri uri;
    if((name==Installer || name==Checksum) && Uri.TryCreate(url,UriKind.Absolute,out uri) && uri.Scheme==Uri.UriSchemeHttps && uri.IsDefaultPort && uri.DnsSafeHost.Equals("github.com",StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath.StartsWith("/LAmasterdino/CallSignal/releases/download/",StringComparison.OrdinalIgnoreCase)) result[name]=url;
   }
   if(!result.ContainsKey(Installer) || !result.ContainsKey(Checksum)) throw new IOException("Dem neuesten Release fehlen Installer oder Prüfsumme.");
   return result;
  }
 }
 class SetupForm : Form {
  readonly Label status=new Label(); readonly ProgressBar progress=new ProgressBar(); readonly Button close=new Button();
  readonly Button install=new Button(),update=new Button(),uninstall=new Button();
  bool updateRequested;
  volatile bool cancelled, running, handedOff;
  volatile HttpWebRequest current;
  public SetupForm() {
   Text="CallSignal Online-Setup"; ClientSize=new Size(480,195); StartPosition=FormStartPosition.CenterScreen;
   FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false; BackColor=Color.White; Font=new Font("Segoe UI",10);
   Controls.Add(new Label{Text="CallSignal Setup",Font=new Font("Segoe UI",19,FontStyle.Bold),Location=new Point(22,16),AutoSize=true});
   status.SetBounds(24,62,430,45); status.Text="Installation, Update oder Deinstallation auswählen."; Controls.Add(status);
   progress.SetBounds(24,110,430,18); progress.Style=ProgressBarStyle.Marquee; progress.Visible=false; Controls.Add(progress);
   install.Text="Installieren"; install.SetBounds(24,125,125,36); Controls.Add(install);
   update.Text="Aktualisieren"; update.SetBounds(157,125,130,36); Controls.Add(update);
   uninstall.Text="Deinstallieren"; uninstall.SetBounds(295,125,155,36); Controls.Add(uninstall);
   install.Click+=delegate { BeginDownload(false); };
   update.Click+=delegate {
    if(!File.Exists(InstalledApp)) { MessageBox.Show("Keine installierte CallSignal-Version gefunden. Bitte zuerst installieren.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Information); return; }
    BeginDownload(true);
   };
   uninstall.Click+=delegate {
    string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CallSignal","Deinstallieren.exe");
    if(!File.Exists(file)) { MessageBox.Show("Keine installierte CallSignal-Version gefunden.","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Information); return; }
    try { Process.Start(new ProcessStartInfo(file){UseShellExecute=true}); Close(); }
    catch(Exception ex) { MessageBox.Show(ex.Message,"CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Error); }
   };
   close.Text="Schließen"; close.SetBounds(346,160,108,32); Controls.Add(close); close.Click+=delegate { Close(); };
   FormClosing+=delegate(object sender,FormClosingEventArgs e) {
    if(running && !handedOff) { cancelled=true; var request=current; if(request!=null) request.Abort(); e.Cancel=true; status.Text="Abbruch …"; }
   };
  }
  static string InstalledApp { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CallSignal","CallSignal.exe"); } }
  void BeginDownload(bool updateMode) {
    updateRequested=updateMode;
    running=true; install.Enabled=false; update.Enabled=false; uninstall.Enabled=false; progress.Visible=true; close.Text="Abbrechen";
    status.Text="Neuestes GitHub-Release wird ermittelt …";
    var thread=new Thread(DownloadAndStart); thread.IsBackground=true; thread.Start();
  }
  void Ui(MethodInvoker action) { try { if(!IsDisposed && IsHandleCreated) BeginInvoke(action); } catch(InvalidOperationException) {} }
  void Status(string text,int percent) {
   Ui(delegate { status.Text=text; progress.Style=percent<0?ProgressBarStyle.Marquee:ProgressBarStyle.Continuous; if(percent>=0) progress.Value=Math.Min(100,percent); });
  }
  void Download(string address,Stream destination,int maxBytes,bool showProgress) {
   Uri uri=new Uri(address);
   for(int redirects=0;redirects<6;redirects++) {
    if(cancelled) throw new OperationCanceledException();
    if(uri.Scheme!=Uri.UriSchemeHttps || !uri.IsDefaultPort || (uri.DnsSafeHost!="api.github.com" && !Releases.AllowedDownload(uri))) throw new IOException("Nicht erlaubtes Download-Ziel.");
    var request=(HttpWebRequest)WebRequest.Create(uri); current=request; request.AllowAutoRedirect=false;
    request.UserAgent="CallSignal-Setup/"+CallSignalBuild.Version; request.Timeout=30000; request.ReadWriteTimeout=30000;
    request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
    using(var response=(HttpWebResponse)request.GetResponse()) {
     int code=(int)response.StatusCode;
     if(code>=300 && code<400) { string location=response.Headers["Location"]; if(String.IsNullOrEmpty(location)) throw new IOException("Ungültige GitHub-Weiterleitung."); uri=new Uri(uri,location); continue; }
     if(code!=200 || response.ContentLength>maxBytes) throw new IOException("Ungültige Download-Antwort.");
     using(Stream input=response.GetResponseStream()) {
      byte[] buffer=new byte[16384]; int total=0,n;
      while((n=input.Read(buffer,0,buffer.Length))>0) {
       if(cancelled) throw new OperationCanceledException();
       total+=n; if(total>maxBytes) throw new IOException("Download ist zu groß."); destination.Write(buffer,0,n);
       if(showProgress && response.ContentLength>0) Status("Installer wird heruntergeladen …",(int)(total*100L/response.ContentLength));
      }
     }
     current=null; return;
    }
   }
   throw new IOException("Zu viele Download-Weiterleitungen.");
  }
  string ReadText(string url,int max) { using(var mem=new MemoryStream()) { Download(url,mem,max,false); return Encoding.UTF8.GetString(mem.ToArray()); } }
  void DownloadAndStart() {
   string dir=null,file=null;
   try {
    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
    string tag; var assets=Releases.Assets(ReadText(Releases.Latest,2*1024*1024),out tag);
    if(updateRequested) {
     Version latest,installed;
     if(!Version.TryParse(tag.TrimStart('v','V'),out latest) || !Version.TryParse(FileVersionInfo.GetVersionInfo(InstalledApp).FileVersion,out installed)) throw new IOException("Die Versionsnummer konnte nicht geprüft werden.");
     if(latest<=installed) {
      Ui(delegate { MessageBox.Show("CallSignal ist bereits aktuell (Version "+installed+").","CallSignal",MessageBoxButtons.OK,MessageBoxIcon.Information); }); return;
     }
    }
    Status("Release "+tag+" wird geprüft …",-1);
    string expected=Releases.ParseHash(ReadText(assets[Releases.Checksum],4096));
    dir=Path.Combine(Path.GetTempPath(),"CallSignal-Setup-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
    file=Path.Combine(dir,Releases.Installer);
    using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)) Download(assets[Releases.Installer],output,50*1024*1024,true);
    string actual; using(var input=File.OpenRead(file)) using(var sha=SHA256.Create()) actual=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
    if(actual!=expected) throw new IOException("Die Prüfsumme stimmt nicht überein. Der Installer wurde nicht gestartet.");
    if(cancelled) throw new OperationCanceledException();
    using(var process=Process.Start(new ProcessStartInfo(file,updateRequested?"--update":""){UseShellExecute=true,WorkingDirectory=dir})) {
     handedOff=true; Ui(delegate { Hide(); }); process.WaitForExit();
    }
   } catch(Exception ex) {
    if(!cancelled) Ui(delegate { MessageBox.Show("Das aktuelle Release konnte nicht installiert werden.\n\n"+ex.Message,"CallSignal Online-Setup",MessageBoxButtons.OK,MessageBoxIcon.Error); });
   } finally {
    current=null;
    try { if(file!=null && File.Exists(file)) File.Delete(file); if(dir!=null && Directory.Exists(dir)) Directory.Delete(dir); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    Ui(delegate { running=false; Close(); });
   }
  }
 }
 static class Program {
  [STAThread] static int Main(string[] args) {
   if(args.Length>0 && args[0]=="--verify") {
    try { return Releases.ParseHash(new string('a',64)).Length==64 && Releases.AllowedDownload(new Uri("https://github.com/LAmasterdino/CallSignal/releases/download/v1/test")) && !Releases.AllowedDownload(new Uri("http://github.com/test"))?0:1; } catch { return 1; }
   }
   Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new SetupForm()); return 0;
  }
 }
}
