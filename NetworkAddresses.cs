using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

public static class NetworkAddresses {
 public static string[] LocalUrls(int port) {
  var urls=new List<string>();
  string suffix=port==80?"":":"+port;
  try {
   foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
    if(adapter.OperationalStatus!=OperationalStatus.Up || adapter.NetworkInterfaceType==NetworkInterfaceType.Loopback || adapter.NetworkInterfaceType==NetworkInterfaceType.Tunnel) continue;
    foreach(var address in adapter.GetIPProperties().UnicastAddresses) {
     var ip=address.Address;
     if(ip.AddressFamily!=AddressFamily.InterNetwork || IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any)) continue;
     string url="http://"+ip+suffix+"/";
     if(!urls.Contains(url)) urls.Add(url);
    }
   }
  } catch(NetworkInformationException) { }
  return urls.ToArray();
 }
 public static string InstallationMessage() {
  string[] urls=LocalUrls(80);
  return "CallSignal wurde erfolgreich installiert.\n\nAuf diesem PC\nhttp://localhost/\n\n"+
   (urls.Length==0?"Keine lokale Netzwerkadresse gefunden.":"Im lokalen Netzwerk\n"+String.Join("\n",urls))+
   "\n\nFür den Zugriff vom Handy müssen beide Geräte im selben Netzwerk sein und die Windows-Firewall den Zugriff erlauben.";
 }
}
