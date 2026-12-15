namespace SkillyWindows;
// Keeps the WebSocket reader free to receive corrections/cancellations while a task runs.
internal sealed class VoiceToolQueue : IDisposable {
 sealed record Work(CancellationTokenSource Cancel,TaskCompletionSource<string> Completion);
 readonly object sync=new();readonly Dictionary<string,Work> calls=[];readonly SemaphoreSlim serial=new(1);bool disposed;
 public Task<string> Run(string id,Func<CancellationToken,Task<string>> handler,CancellationToken connection){
 Work work;lock(sync){if(calls.TryGetValue(id,out var previous))return previous.Completion.Task;if(disposed)return Task.FromCanceled<string>(new CancellationToken(true));work=new(CancellationTokenSource.CreateLinkedTokenSource(connection),new(TaskCreationOptions.RunContinuationsAsynchronously));calls[id]=work;}
 _=Execute(work,handler);return work.Completion.Task;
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
