namespace SkillyWindows;
// Keeps the WebSocket reader free to receive corrections/cancellations while a task runs.
internal sealed class VoiceToolQueue : IDisposable {
 sealed record Work(CancellationTokenSource Cancel,TaskCompletionSource<string> Completion);
 readonly object sync=new();readonly Dictionary<string,Work> calls=[];readonly Dictionary<(long Revision,string Request),Lazy<Task<string>>> turns=[];readonly SemaphoreSlim serial=new(1);bool disposed;
 public Task<string> Run(string id,Func<CancellationToken,Task<string>> handler,CancellationToken connection){
 Work work;lock(sync){if(calls.TryGetValue(id,out var previous))return previous.Completion.Task;if(disposed)return Task.FromCanceled<string>(new CancellationToken(true));work=new(CancellationTokenSource.CreateLinkedTokenSource(connection),new(TaskCreationOptions.RunContinuationsAsynchronously));calls[id]=work;}
 _=Execute(work,handler);return work.Completion.Task;
 }
 public async Task<string> RunTurn(long revision,Func<CancellationToken,Task<string>> handler,CancellationToken ct,string request=""){
 Lazy<Task<string>> result;bool duplicate;var key=(revision,request.Trim());
 lock(sync){duplicate=turns.TryGetValue(key,out result!);if(!duplicate){result=new(()=>CaptureTurn(handler,ct),LazyThreadSafetyMode.ExecutionAndPublication);turns[key]=result;}}
 string value=await result.Value;if(!duplicate)return value;
 string previous=value;try{using var document=System.Text.Json.JsonDocument.Parse(value);if(document.RootElement.TryGetProperty("message",out var message))previous=message.GetString()??value;}catch(System.Text.Json.JsonException){}
 return System.Text.Json.JsonSerializer.Serialize(new{status="already_processed",message="No he repetido la acción. Resultado anterior de esta petición: "+previous,retryable=false});
 }
 static async Task<string> CaptureTurn(Func<CancellationToken,Task<string>> handler,CancellationToken ct){
 try{ct.ThrowIfCancellationRequested();return await handler(ct);}catch(OperationCanceledException){return "{\"status\":\"cancelled\",\"message\":\"Tarea cancelada; no se repetirá sin una nueva petición.\",\"retryable\":false}";}catch(Exception e){return System.Text.Json.JsonSerializer.Serialize(new{status="error",message=e.Message,retryable=false});}
 }
 async Task Execute(Work work,Func<CancellationToken,Task<string>> handler){bool entered=false;var ct=work.Cancel.Token;
 try{await serial.WaitAsync(ct);entered=true;ct.ThrowIfCancellationRequested();string result=await handler(ct);ct.ThrowIfCancellationRequested();work.Completion.TrySetResult(result);}
 catch(OperationCanceledException){work.Completion.TrySetCanceled(ct.IsCancellationRequested?ct:new CancellationToken(true));}
 catch(Exception e){work.Completion.TrySetException(e);}
 finally{if(entered)serial.Release();work.Cancel.Dispose();}
 }
 public void Cancel(IEnumerable<string>? ids=null){Work[] pending;lock(sync){var requested=ids?.ToHashSet();pending=calls.Where(kv=>(requested==null||requested.Contains(kv.Key))&&!kv.Value.Completion.Task.IsCompleted).Select(kv=>kv.Value).ToArray();}foreach(var w in pending)try{w.Cancel.Cancel();}catch(ObjectDisposedException){}}
 public void Dispose(){lock(sync)disposed=true;Cancel();}
}
