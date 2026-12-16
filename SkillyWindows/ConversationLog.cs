using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace SkillyWindows;
internal sealed record LogEntry(long Id,DateTimeOffset Time,string Kind,string Text);
internal sealed class ConversationLog : IDisposable {
 readonly object gate=new(),diskGate=new();readonly List<LogEntry> entries=[];
 readonly Dictionary<string,long> partials=[];readonly Func<IEnumerable<string>> secrets;
 readonly System.Threading.Timer timer;long nextId;int dirty;bool disposed;string? lastError;
 public const string AppVersion="0.6.1";
 public string FilePath {get;}
 public string? LastError {get{lock(gate)return lastError;}}
 public event Action? Changed;
 public ConversationLog(string directory,Func<IEnumerable<string>> secrets){
 this.secrets=secrets;FilePath=Path.Combine(directory,$"conversation-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
 timer=new(_=>{if(Interlocked.Exchange(ref dirty,0)!=0)Save();},null,1000,1000);
 }
 public void Add(string kind,string text){lock(gate){if(disposed)return;entries.Add(new(++nextId,DateTimeOffset.Now,kind,Limit(text)));Schedule();}Changed?.Invoke();}
 public void Transcribe(string role,string fragment,bool finished){
 lock(gate){if(disposed)return;var index=partials.TryGetValue(role,out var id)?entries.FindIndex(x=>x.Id==id):-1;
 if(index>=0)entries[index]=entries[index] with{Text=Limit(entries[index].Text+fragment)};
 else if(fragment.Length>0){var entry=new LogEntry(++nextId,DateTimeOffset.Now,role,Limit(fragment));entries.Add(entry);partials[role]=entry.Id;}
 if(finished)partials.Remove(role);Schedule();}Changed?.Invoke();
 }
 public void FinishTurn(){lock(gate)partials.Clear();}
 static string Limit(string text)=>text.Length>32000?text[..32000]+" [texto truncado]":text;
 void Schedule()=>Interlocked.Exchange(ref dirty,1);
 public string Redact(string text){
 foreach(var secret in secrets().Where(s=>!string.IsNullOrEmpty(s)).OrderByDescending(s=>s.Length)){
 text=text.Replace(secret,"[clave oculta]",StringComparison.Ordinal).Replace(Uri.EscapeDataString(secret),"[clave oculta]",StringComparison.Ordinal);
 }
 text=Regex.Replace(text,@"AIza[0-9A-Za-z_-]{30,}|gh[pousr]_[0-9A-Za-z]{30,}","[clave oculta]");
 return Regex.Replace(text,@"([?&](?:key|api_key)=)[^&\s""']+","$1[clave oculta]",RegexOptions.IgnoreCase);
 }
 LogEntry[] Snapshot(){lock(gate)return entries.Select(e=>e with{Text=Redact(e.Text)}).ToArray();}
 public string Render(bool diagnostic=true,int maxEntries=500)=>string.Join(Environment.NewLine,Snapshot().Where(e=>diagnostic||e.Kind is "Tú" or "IA" or "Resultado").TakeLast(maxEntries).Select(e=>$"[{e.Time:HH:mm:ss}] {e.Kind}: {e.Text}"));
 public string ToJson()=>JsonSerializer.Serialize(new{schemaVersion=1,appVersion=AppVersion,exportedAt=DateTimeOffset.Now,events=Snapshot()},new JsonSerializerOptions{WriteIndented=true});
 public void Export(string path){lock(diskGate)File.WriteAllText(path,Path.GetExtension(path).Equals(".txt",StringComparison.OrdinalIgnoreCase)?Render(true,int.MaxValue):ToJson(),new System.Text.UTF8Encoding(false));}
 public void Save(){lock(diskGate){try{Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);var temp=FilePath+".tmp";File.WriteAllText(temp,ToJson(),new System.Text.UTF8Encoding(false));File.Move(temp,FilePath,true);lock(gate)lastError=null;}catch(Exception e){lock(gate)lastError=e.Message;}}}
 public void Dispose(){lock(gate){if(disposed)return;disposed=true;timer.Change(Timeout.Infinite,Timeout.Infinite);}timer.Dispose();Save();}
}
internal static class LiveTranscriptions {
 public static IEnumerable<(string Role,string Text,bool Finished)> Read(JsonElement content){
 foreach(var (key,role) in new[]{("inputTranscription","Tú"),("outputTranscription","IA")}){
 if(!content.TryGetProperty(key,out var item)||item.ValueKind!=JsonValueKind.Object)continue;
 string text=item.TryGetProperty("text",out var t)&&t.ValueKind==JsonValueKind.String?t.GetString()??"":"";
 bool finished=item.TryGetProperty("finished",out var f)&&f.ValueKind==JsonValueKind.True;
 yield return(role,text,finished);
 }
 }
}
