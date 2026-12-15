using System.Diagnostics;
using System.Text.Json;
namespace SkillyWindows;
internal sealed class AutomationClient : IDesktopAutomation,IDisposable {
 readonly SemaphoreSlim gate=new(1);readonly object sync=new();Process? process;
 Process GetProcess(){lock(sync){if(process is {HasExited:false})return process;StopLocked();
 var executable=Environment.ProcessPath??throw new InvalidOperationException("No se pudo localizar el ejecutable de Skilly");var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new System.Text.UTF8Encoding(false),StandardOutputEncoding=new System.Text.UTF8Encoding(false),StandardErrorEncoding=new System.Text.UTF8Encoding(false)};
 if(string.Equals(System.IO.Path.GetFileNameWithoutExtension(executable),"dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(System.IO.Path.Combine(AppContext.BaseDirectory,System.Reflection.Assembly.GetEntryAssembly()!.GetName().Name+".dll"));
 start.ArgumentList.Add("--automation-worker");start.ArgumentList.Add(Environment.ProcessId.ToString());
 process=Process.Start(start)??throw new InvalidOperationException("No se pudo iniciar el controlador de accesibilidad");process.ErrorDataReceived+=(_,_)=>{};process.BeginErrorReadLine();return process;}}
 public async Task<AutomationReply> Execute(AutomationCommand command,CancellationToken ct){
 await gate.WaitAsync(ct);try{var worker=GetProcess();using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(command.Operation=="open_app"?14:10));
 try{await worker.StandardInput.WriteLineAsync(JsonSerializer.Serialize(command,AgentJson.Options).AsMemory(),timeout.Token);await worker.StandardInput.FlushAsync(timeout.Token);
 var response=await worker.StandardOutput.ReadLineAsync(timeout.Token);if(response==null||response.Length>2_000_000)throw new InvalidOperationException("Respuesta del controlador vacía o demasiado grande");return JsonSerializer.Deserialize<AutomationReply>(response,AgentJson.Options)??throw new InvalidOperationException("Respuesta de accesibilidad no válida");
 }catch(OperationCanceledException)when(!ct.IsCancellationRequested){Stop();return new("uncertain","El proveedor de accesibilidad excedió el tiempo de espera. Se cerró el controlador; no se repetirá la acción automáticamente.",false);}catch{Stop();throw;}
 }finally{gate.Release();}}
 // Kill only our helper: applications opened for the user must remain open.
 void StopLocked(){if(process==null)return;try{if(!process.HasExited)process.Kill();}catch{}process.Dispose();process=null;}
 public void Stop(){lock(sync)StopLocked();}
 public void Dispose()=>Stop();
}
