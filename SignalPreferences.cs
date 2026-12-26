using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CallSignal {
 sealed class SignalPreferences {
  public readonly int FontSize, Frequency, Duration;
  public readonly string Tone;
  public static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CallSignal","preferences.txt");
  public SignalPreferences(int fontSize,string tone,int frequency,int duration) {
   FontSize=fontSize; Tone=tone; Frequency=frequency; Duration=duration;
  }
  public static SignalPreferences Default { get { return new SignalPreferences(12,"standard",920,3); } }
  static int Number(IDictionary<string,string> values,string key,int min,int max) {
   int n; string s;
   if(!values.TryGetValue(key,out s) || !Int32.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out n) || n<min || n>max) throw new ArgumentException("Ungültiger Wert für "+key+".");
   return n;
  }
  public static SignalPreferences Parse(IDictionary<string,string> values) {
   string tone; if(!values.TryGetValue("tone",out tone) || Array.IndexOf(new[]{"standard","kurz","glocke","custom"},tone)<0) throw new ArgumentException("Ungültiger Ton.");
   return new SignalPreferences(Number(values,"fontSize",10,24),tone,Number(values,"frequency",250,2000),Number(values,"duration",1,5));
  }
  public static SignalPreferences Load() {
   try {
    if(!File.Exists(FilePath)) return Default;
    var values=new Dictionary<string,string>();
    foreach(string line in File.ReadAllLines(FilePath)) { var pair=line.Split(new char[]{'='},2); if(pair.Length==2) values[pair[0]]=pair[1]; }
    return Parse(values);
   } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
   return Default;
  }
  public void Save() {
   Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
   File.WriteAllText(FilePath,"fontSize="+FontSize+"\ntone="+Tone+"\nfrequency="+Frequency+"\nduration="+Duration+"\n");
  }
 }
}
