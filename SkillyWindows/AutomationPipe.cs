using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
namespace SkillyWindows;
internal sealed class ControllerUnavailableException(string message):Exception(message);
internal sealed record WorkerHello(int Protocol,int ProcessId,int ParentId,string Version);
internal sealed class PipePeer : IDisposable {
 public const int Protocol=1;readonly StreamReader reader;readonly StreamWriter writer;
 public PipePeer(Stream stream){reader=new(stream,new UTF8Encoding(false,true),false,8192,true);writer=new(stream,new UTF8Encoding(false),8192,true);}
 public async Task Write<T>(T value,CancellationToken ct){var json=JsonSerializer.Serialize(value,AgentJson.Options);await writer.WriteLineAsync(json.AsMemory(),ct);await writer.FlushAsync(ct);}
 public async Task<T> Read<T>(CancellationToken ct,int limit=2_000_000){
 var line=await reader.ReadLineAsync(ct);if(line==null)throw new EndOfStreamException("El auxiliar cerró el canal de comunicación");if(line.Length>limit)throw new InvalidDataException($"Respuesta del auxiliar demasiado grande ({line.Length} caracteres)");
 return JsonSerializer.Deserialize<T>(line,AgentJson.Options)??throw new InvalidDataException("Respuesta JSON vacía del auxiliar");
 }
 public static void Validate(WorkerHello hello,int child,int parent){if(hello.Protocol!=Protocol||hello.ProcessId!=child||hello.ParentId!=parent||hello.Version!=ConversationLog.AppVersion)throw new ControllerUnavailableException($"Identidad o versión incompatible del auxiliar (protocolo {hello.Protocol}, versión {hello.Version}, PID {hello.ProcessId}). Reinicia Skilly con el ejecutable actualizado.");}
 public void Dispose(){try{reader.Dispose();}catch{}try{writer.Dispose();}catch{}}
}
internal static class WorkerDiagnostics {
 public static string DirectoryPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkillyWindows","Logs");
 public static void SaveFailure(string path,Exception error){try{Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.WriteAllText(path,$"Skilly {ConversationLog.AppVersion}; worker PID {Environment.ProcessId}; {DateTimeOffset.Now:O}\n{error}",new UTF8Encoding(false));}catch{}}
}
internal static class AutomationPipeHost {
 // This code deliberately never reads or changes Console encoding: the Windows GUI exe has no console.
 public static async Task Run(int parent,string name,Func<Func<AutomationCommand,AutomationReply>> factory,CancellationToken ct=default,string? version=null){
 using var pipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);
 await pipe.ConnectAsync(8000,ct);using var peer=new PipePeer(pipe);
 var handle=factory();
 await peer.Write(new WorkerHello(PipePeer.Protocol,Environment.ProcessId,parent,version??ConversationLog.AppVersion),ct);
 while(pipe.IsConnected){AutomationCommand command;try{command=await peer.Read<AutomationCommand>(ct,64000);}catch(EndOfStreamException){return;}
 AutomationReply reply;try{reply=handle(command);}catch(Exception e){reply=new("error",$"{e.GetType().Name} (0x{unchecked((uint)e.HResult):X8}): {e.Message}",false);}
 try{await peer.Write(reply,ct);}catch(IOException){return;}
 }
 }
}
