using System.IO;
using System.Text.Json;
namespace SkillyWindows;
internal sealed class KeyEntry { public string Name {get;set;}="Clave"; public string Secret {get;set;}=""; public string Status {get;set;}="Sin probar"; public override string ToString()=> $"{Name} — {Status}"; }
internal sealed class Settings {
 public List<KeyEntry> Keys {get;set;}=[]; public int Active {get;set;}
 public int PreferredKey {get;set;}=-1;
 public string Language {get;set;}="español"; public string Color {get;set;}="#00BFFF";
 public string Model {get;set;}="gemini-4-live";
 public uint Modifiers {get;set;}=3;public uint HotKey {get;set;}=32;
 static readonly object diskGate=new();
 static string PathName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkillyWindows","settings.json");
 public static Settings Load(){try{return JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathName))??new();}catch{return new();}}
 public void Save(){lock(diskGate){Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);var temp=PathName+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(temp,PathName,true);}}
}
