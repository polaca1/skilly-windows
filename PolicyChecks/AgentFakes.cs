using SkillyWindows;
using System.Net;
using System.Text.Json;
internal sealed class FakeDesktop(DesktopObservation initial) : IDesktopAutomation {
 public List<AutomationCommand> Commands {get;}=[];
 public bool Stopped {get;private set;}
 public Func<AutomationCommand,AutomationReply>? OnCommand {get;set;}
 public Task<AutomationReply> Execute(AutomationCommand command,CancellationToken ct){ct.ThrowIfCancellationRequested();Commands.Add(command);return Task.FromResult(OnCommand?.Invoke(command)??new AutomationReply("observed","Estado de prueba",true,initial));}
 public void Stop()=>Stopped=true;
}
internal sealed class FakeBrain(params AgentDecision[] decisions) : IReasoningModel {
 public int Calls {get;private set;}
 public Action? OnDecide {get;set;}
 public bool WaitForCancellation {get;set;}
 public async Task<AgentDecision> Decide(string request,ControlMode mode,DesktopObservation state,IReadOnlyList<string> history,byte[]? image,CancellationToken ct){Calls++;OnDecide?.Invoke();if(WaitForCancellation)await Task.Delay(Timeout.Infinite,ct);return decisions[Math.Min(Calls-1,decisions.Length-1)];}
}
internal sealed class FakeHttp(params HttpStatusCode[] responses) : HttpMessageHandler {
 public List<(string Key,string Body,string Path)> Requests {get;}=[];
 public string DecisionJson {get;set;}="{\"action\":\"done\",\"message\":\"hecho\"}";
 protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
 string key=request.Headers.GetValues("x-goog-api-key").Single();string body=await request.Content!.ReadAsStringAsync(ct);Requests.Add((key,body,request.RequestUri!.AbsolutePath));var code=responses[Math.Min(Requests.Count-1,responses.Length-1)];
 var payload=code==HttpStatusCode.OK?JsonSerializer.Serialize(new{candidates=new[]{new{content=new{parts=new object[]{new{text="not JSON; internal thought",thought=true},new{text=DecisionJson}}}}}}):code==HttpStatusCode.BadRequest?"{\"error\":{\"status\":\"INVALID_ARGUMENT\"}}":"{\"error\":{\"status\":\"RESOURCE_EXHAUSTED\"}}";
 return new(code){Content=new StringContent(payload,System.Text.Encoding.UTF8,"application/json")};
 }
}
