using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CallSignal {
 sealed class NetworkPeers : IDisposable {
  const int DiscoveryPort=47831;
  const string Query="CallSignal/1?"; const string Reply="CallSignal/1!";
  readonly int port;
  readonly object gate=new object();
  readonly Dictionary<string,Peer> peers=new Dictionary<string,Peer>();
  readonly string nameFile;
  UdpClient udp; volatile bool stopped; string name;
  public sealed class Peer {
   public string id { get; set; }
   public string name { get; set; }
   public string address { get; set; }
   internal DateTime seen;
  }
  public NetworkPeers(int port,string dataDirectory=null) {
   this.port=port; name=Environment.MachineName;
   nameFile=Path.Combine(dataDirectory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CallSignal"),"name.txt");
   try { if(File.Exists(nameFile)) name=ValidateName(File.ReadAllText(nameFile)); } catch(IOException) {} catch(ArgumentException) {} catch(UnauthorizedAccessException) {}
   try {
    udp=new UdpClient(new IPEndPoint(IPAddress.Any,DiscoveryPort)); udp.EnableBroadcast=true;
    var thread=new Thread(Receive); thread.IsBackground=true; thread.Start();
   } catch(SocketException) { if(udp!=null) udp.Close(); udp=null; }
  }
  static string ValidateName(string value) {
   value=(value??"").Trim();
   if(value.Length<1 || value.Length>48) throw new ArgumentException("Der Name muss 1 bis 48 Zeichen lang sein.");
   foreach(char c in value) if(Char.IsControl(c)) throw new ArgumentException("Ungültiger Name.");
   return value;
  }
  public void Rename(string value) {
   value=ValidateName(value);
   lock(gate) { Directory.CreateDirectory(Path.GetDirectoryName(nameFile)); File.WriteAllText(nameFile,value); name=value; }
  }
  static IEnumerable<Tuple<IPAddress,IPAddress>> Interfaces() {
   foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
    if(adapter.OperationalStatus!=OperationalStatus.Up || adapter.NetworkInterfaceType==NetworkInterfaceType.Loopback || adapter.NetworkInterfaceType==NetworkInterfaceType.Tunnel) continue;
    foreach(var u in adapter.GetIPProperties().UnicastAddresses)
     if(u.Address.AddressFamily==AddressFamily.InterNetwork && u.IPv4Mask!=null) yield return Tuple.Create(u.Address,u.IPv4Mask);
   }
  }
  public static bool LocalSubnet(IPAddress address) {
   if(IPAddress.IsLoopback(address)) return true;
   if(address.AddressFamily!=AddressFamily.InterNetwork) return false;
   try {
    byte[] b=address.GetAddressBytes();
    foreach(var pair in Interfaces()) {
     byte[] a=pair.Item1.GetAddressBytes(), m=pair.Item2.GetAddressBytes(); bool match=true;
     for(int i=0;i<4;i++) if((a[i]&m[i])!=(b[i]&m[i])) match=false;
     if(match) return true;
    }
   } catch(NetworkInformationException) {}
   return false;
  }
  void Send(string message,IPEndPoint endpoint) {
   try { byte[] data=Encoding.UTF8.GetBytes(message); if(udp!=null) udp.Send(data,data.Length,endpoint); } catch(SocketException) {} catch(ObjectDisposedException) {}
  }
  void Receive() {
   while(!stopped) {
    try {
     IPEndPoint from=new IPEndPoint(IPAddress.Any,0); byte[] data=udp.Receive(ref from);
     if(data.Length>400 || !LocalSubnet(from.Address)) continue;
     string message=Encoding.UTF8.GetString(data);
     if(message==Query) {
      string localName; lock(gate) localName=name;
      Send(Reply+port+":"+Convert.ToBase64String(Encoding.UTF8.GetBytes(localName)),from);
     } else if(message.StartsWith(Reply,StringComparison.Ordinal)) {
      string[] parts=message.Substring(Reply.Length).Split(':'); int p;
      if(parts.Length!=2 || !Int32.TryParse(parts[0],out p) || p<1 || p>65535) continue;
      string n=ValidateName(Encoding.UTF8.GetString(Convert.FromBase64String(parts[1])));
      string id=from.Address+":"+p;
      lock(gate) peers[id]=new Peer{id=id,name=n,address="http://"+id+"/",seen=DateTime.UtcNow};
     }
    } catch(FormatException) {} catch(ArgumentException) {} catch(SocketException) { if(stopped) return; } catch(ObjectDisposedException) { return; }
   }
  }
  public string ListJson() {
   if(udp!=null) {
    try {
     foreach(var pair in Interfaces()) {
      byte[] a=pair.Item1.GetAddressBytes(), m=pair.Item2.GetAddressBytes();
      for(int i=0;i<4;i++) a[i]=(byte)(a[i]|(~m[i]));
      Send(Query,new IPEndPoint(new IPAddress(a),DiscoveryPort));
     }
    } catch(NetworkInformationException) {}
    Thread.Sleep(450);
   }
   lock(gate) {
    var list=new List<Peer>(); list.Add(new Peer{id="local",name=name,address=""});
    foreach(var p in peers.Values) if((DateTime.UtcNow-p.seen).TotalSeconds<20 && !IsSelf(p.id)) list.Add(p);
    return new JavaScriptSerializer().Serialize(new { instances=list, discovery=udp!=null });
   }
  }
  bool IsSelf(string id) {
   foreach(var url in NetworkAddresses.LocalUrls(port)) if(new Uri(url).Authority==id || (port==80 && new Uri(url).Host+":80"==id)) return true;
   return false;
  }
  public void SendTo(string id,string action,Dictionary<string,string> values) {
   Peer peer;
   lock(gate) { if(!peers.TryGetValue(id,out peer) || (DateTime.UtcNow-peer.seen).TotalSeconds>=20) throw new ArgumentException("Installation nicht gefunden. Bitte aktualisieren."); }
   var uri=new Uri(peer.address+(action=="rename"?"instance/name":"call"));
   if(!LocalSubnet(IPAddress.Parse(uri.Host))) throw new ArgumentException("Installation außerhalb des lokalen Netzwerks.");
   var form=new List<string>();
   foreach(var kv in values) if(kv.Key=="name" || kv.Key=="reason" || kv.Key=="priority") form.Add(Uri.EscapeDataString(kv.Key)+"="+Uri.EscapeDataString(kv.Value??""));
   byte[] data=Encoding.UTF8.GetBytes(String.Join("&",form));
   var request=(HttpWebRequest)WebRequest.Create(uri); request.Proxy=null; request.AllowAutoRedirect=false; request.Method="POST"; request.Timeout=3000; request.ReadWriteTimeout=3000;
   request.Headers["X-CallSignal-Request"]="1"; request.ContentType="application/x-www-form-urlencoded"; request.ContentLength=data.Length;
   using(var output=request.GetRequestStream()) output.Write(data,0,data.Length);
   using(var response=(HttpWebResponse)request.GetResponse()) if(response.StatusCode!=HttpStatusCode.OK) throw new IOException("Installation antwortet nicht.");
  }
  public void Dispose() { stopped=true; if(udp!=null) udp.Close(); }
 }
}
