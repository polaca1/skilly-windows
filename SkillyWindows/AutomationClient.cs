using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
namespace SkillyWindows;
internal sealed record AutomationClientOptions(TimeSpan? StartupTimeout=null,TimeSpan? CommandTimeout=null,string? DiagnosticsDirectory=null,Action<ProcessStartInfo>? ConfigureStart=null);
internal sealed class AutomationClient : IDesktopAutomation,IDisposable {
 sealed class Worker(Process process,NamedPipeServerStream pipe,string failurePath) : IDisposable {
  public Process Process {get;}=process;public NamedPipeServerStream Pipe {get;}=pipe;public string FailurePath {get;}=failurePath;public PipePeer? Peer;public bool Ready;readonly StringBuilder errors=new();
  public void Error(string? text){if(text==null)return;lock(errors){if(errors.Length<8000)errors.AppendLine(text);}}
  public async Task<string> FailureDetail(CancellationToken ct){try{await Process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMilliseconds(500),ct);}catch(TimeoutException){}catch(InvalidOperationException){}return Detail();}
  public string Detail(){string code;try{code=Process.HasExited?$"Código de salida: {Process.ExitCode} (0x{unchecked((uint)Process.ExitCode):X8})":"el auxiliar aún estaba ejecutándose";}catch{code="no se pudo leer el estado del auxiliar";}
   string stderr;lock(errors)stderr=errors.ToString();string startup="";try{if(File.Exists(FailurePath))startup=File.ReadAllText(FailurePath);if(startup.Length>12000)startup=startup[..12000];}catch{}
   return $"{code}. {stderr} {startup}".Trim();
  }
  public void Dispose(){try{if(!Process.HasExited)Process.Kill();}catch{}try{Pipe.Dispose();}catch{}Peer?.Dispose();Process.Dispose();}
 }
 readonly AutomationClientOptions options;readonly SemaphoreSlim gate=new(1);readonly object sync=new();Worker? worker;
 public event Action<string>? Diagnostic;
 public bool IsConnected {get{lock(sync)return worker?.Ready==true;}}
 public AutomationClient(AutomationClientOptions? options=null){this.options=options??new();}
 async Task<Worker> Connected(CancellationToken ct){
 Worker current;lock(sync){if(worker is {Ready:true} live&&!live.Process.HasExited)return live;StopLocked();
 string name="SkillyUIA-"+Guid.NewGuid().ToString("N");var pipe=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
 string executable=Environment.ProcessPath??throw new ControllerUnavailableException("No se pudo localizar el ejecutable de Skilly");
 string failure=Path.Combine(options.DiagnosticsDirectory??WorkerDiagnostics.DirectoryPath,"worker-failure-"+name+".txt");
 var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,StandardErrorEncoding=new UTF8Encoding(false)};
 if(string.Equals(Path.GetFileNameWithoutExtension(executable),"dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,System.Reflection.Assembly.GetEntryAssembly()!.GetName().Name+".dll"));
 start.ArgumentList.Add("--automation-worker");start.ArgumentList.Add(Environment.ProcessId.ToString());start.ArgumentList.Add(name);start.ArgumentList.Add(failure);options.ConfigureStart?.Invoke(start);
 try{var process=Process.Start(start)??throw new ControllerUnavailableException("No se pudo iniciar el auxiliar");current=worker=new(process,pipe,failure);process.ErrorDataReceived+=(_,e)=>current.Error(e.Data);process.BeginErrorReadLine();}catch(Exception e){pipe.Dispose();throw new ControllerUnavailableException("Windows no pudo crear el proceso auxiliar: "+e.Message);}
 }
 Diagnostic?.Invoke($"Iniciando auxiliar PID {current.Process.Id}, protocolo de canal {PipePeer.Protocol}");
 using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(options.StartupTimeout??TimeSpan.FromSeconds(8));
 try{
 var connect=current.Pipe.WaitForConnectionAsync(timeout.Token);var exit=current.Process.WaitForExitAsync(timeout.Token);
 var finished=await Task.WhenAny(connect,exit);if(finished==exit){await exit;timeout.Cancel();throw new ControllerUnavailableException("El controlador terminó antes de conectar. "+current.Detail());}
 await connect;current.Peer=new PipePeer(current.Pipe);var hello=await current.Peer.Read<WorkerHello>(timeout.Token);PipePeer.Validate(hello,current.Process.Id,Environment.ProcessId);current.Ready=true;
 Diagnostic?.Invoke($"Controlador conectado: PID {hello.ProcessId}, versión {hello.Version}; canal UTF-8 sin consola");return current;
 }catch(Exception e)when(ct.IsCancellationRequested){Stop();throw new OperationCanceledException("Inicio del controlador cancelado",e,ct);}
 catch(Exception e){string detail=await current.FailureDetail(ct);Stop();if(e is ControllerUnavailableException)throw;throw new ControllerUnavailableException("No se pudo iniciar el controlador. "+e.Message+". "+detail);}
 }
 public async Task<AutomationReply> Execute(AutomationCommand command,CancellationToken ct){
 await gate.WaitAsync(ct);try{
 var current=await Connected(ct);using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(options.CommandTimeout??TimeSpan.FromSeconds(command.Operation=="open_app"?14:10));
 try{await current.Peer!.Write(command,timeout.Token);return await current.Peer.Read<AutomationReply>(timeout.Token);}
 catch(Exception e)when(ct.IsCancellationRequested){Stop();throw new OperationCanceledException("Operación del controlador cancelada",e,ct);}
 catch(Exception e){string detail=await current.FailureDetail(ct);Stop();string message=$"Fallo del controlador durante {command.Operation}: {e.Message}. {detail}";Diagnostic?.Invoke(message);
 if(AgentValidation.Mutating(command.Operation))return new("uncertain",message+". La acción pudo aplicarse parcialmente; no se repetirá automáticamente.",false);
 throw new ControllerUnavailableException(message);
 }
 }finally{gate.Release();}
 }
 // Never kill browsers or applications started for the user: only our own helper.
 void StopLocked(){worker?.Dispose();worker=null;}
 public void Stop(){lock(sync)StopLocked();}
 public void Dispose()=>Stop();
}
