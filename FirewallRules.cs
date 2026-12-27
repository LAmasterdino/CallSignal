using System;
using System.Diagnostics;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace CallSignalSetup {
 static class FirewallRules {
  const int DiscoveryPort=47831;
  static string Name(string sid) { return "CallSignal Desktop "+sid; }
  static int Netsh(string arguments) {
   var start=new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"netsh.exe"),"advfirewall firewall "+arguments);
   start.UseShellExecute=false; start.CreateNoWindow=true; start.RedirectStandardOutput=true;
   using(var process=Process.Start(start)) { process.StandardOutput.ReadToEnd(); process.WaitForExit(); return process.ExitCode; }
  }
  static bool Valid(string sid,int port) {
   return sid!=null && Regex.IsMatch(sid,@"^S-1-[0-9]+(?:-[0-9]+)+$") && port>0 && port<=65535;
  }
  public static int Elevated(string sid,int port,bool add) {
   if(!Valid(sid,port)) return 1;
   var principal=new WindowsPrincipal(WindowsIdentity.GetCurrent());
   if(!principal.IsInRole(WindowsBuiltInRole.Administrator)) return 1;
   string name=Name(sid);
   if(!add) {
    Netsh("delete rule name=\""+name+"\"");
    Netsh("delete rule name=\""+name+" TCP\"");
    Netsh("delete rule name=\""+name+" UDP\"");
    return 0;
   }
   string scope=" dir=in action=allow profile=private remoteip=localsubnet";
   Netsh("delete rule name=\""+name+" TCP\"");
   Netsh("delete rule name=\""+name+" UDP\"");
   int tcp=Netsh("add rule name=\""+name+" TCP\" protocol=TCP localport="+port+scope);
   int udp=Netsh("add rule name=\""+name+" UDP\" protocol=UDP localport="+DiscoveryPort+scope);
   if(tcp!=0 || udp!=0) return 1;
   Netsh("delete rule name=\""+name+"\"");
   return 0;
  }
  public static bool Run(bool add,int port) {
   string sid=WindowsIdentity.GetCurrent().User.Value;
   if(!Valid(sid,port)) return false;
   var start=new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,
    "--firewall-elevated "+sid+" "+port+" "+(add?"add":"remove"));
   start.UseShellExecute=true; start.Verb="runas"; start.WindowStyle=ProcessWindowStyle.Hidden;
   try { using(var process=Process.Start(start)) { process.WaitForExit(); return process.ExitCode==0; } } catch { return false; }
  }
 }
}
