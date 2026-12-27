using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace CallSignal {
 static class UpdateChecker {
  const string Api="https://api.github.com/repos/LAmasterdino/CallSignal/releases/latest";
  const string Releases="https://github.com/LAmasterdino/CallSignal/releases/download/";
  static Version Normalize(Version v) { return new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision)); }
  public static string Check() {
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   string json=Encoding.UTF8.GetString(Read(Api,2*1024*1024));
   var data=new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string,object>;
   if(data==null || !data.ContainsKey("tag_name")) return null;
   string tag=Convert.ToString(data["tag_name"]); Version latest,current;
   if(!Version.TryParse(tag.TrimStart('v','V'),out latest) || !Version.TryParse(CallSignalBuild.Version,out current)) return null;
   return Normalize(latest)>Normalize(current)?tag:null;
  }
  static byte[] Read(string url,int limit) {
   var request=(HttpWebRequest)WebRequest.Create(url); request.UserAgent="CallSignal/"+CallSignalBuild.Version;
   request.Timeout=15000; request.ReadWriteTimeout=15000;
   using(var response=(HttpWebResponse)request.GetResponse()) {
    string host=response.ResponseUri.DnsSafeHost.ToLowerInvariant();
    if(response.ResponseUri.Scheme!="https" || !(host=="api.github.com" || host=="github.com" || host=="release-assets.githubusercontent.com" || host=="objects.githubusercontent.com" || host=="github-releases.githubusercontent.com")) throw new IOException("Ungültiges Download-Ziel.");
    if(response.ContentLength>limit) throw new IOException("Download zu groß.");
    using(var input=response.GetResponseStream()) using(var output=new MemoryStream()) {
     byte[] buffer=new byte[16384]; int n;
     while((n=input.Read(buffer,0,buffer.Length))>0) { if(output.Length+n>limit) throw new IOException("Download zu groß."); output.Write(buffer,0,n); }
     return output.ToArray();
    }
   }
  }
  public static string Download(string tag) {
   Version parsed; if(!Version.TryParse(tag.TrimStart('v','V'),out parsed) || tag!="v"+parsed.ToString()) throw new IOException("Ungültige Version.");
   string prefix=Releases+tag+"/CallSignal-Setup-Offline.exe";
   string expected=Encoding.ASCII.GetString(Read(prefix+".sha256",4096)).Trim().Split(' ','\t','\r','\n')[0].ToUpperInvariant();
   byte[] file=Read(prefix,50*1024*1024);
   using(var sha=SHA256.Create()) if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=expected) throw new IOException("Die Prüfsumme stimmt nicht überein.");
   string dir=Path.Combine(Path.GetTempPath(),"CallSignal-Update-"+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(dir); string path=Path.Combine(dir,"CallSignal-Setup-Offline.exe");
   File.WriteAllBytes(path,file); return path;
  }
 }
}
