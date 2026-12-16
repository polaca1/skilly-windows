using SkillyWindows;
// The same production pipe client launches this executable as a real helper during integration checks.
if(args.Length>=4&&args[0]=="--automation-worker"){
 int parent=int.Parse(args[1]);string behavior=Environment.GetEnvironmentVariable("SKILLY_TEST_WORKER")??"normal";
 if(behavior=="bootstrap-crash"){var error=new InvalidOperationException("synthetic-startup-failure");WorkerDiagnostics.SaveFailure(args[3],error);Console.Error.WriteLine("synthetic-stderr-before-ready");Environment.ExitCode=73;return;}
 try{await AutomationPipeHost.Run(parent,args[2],()=>command=>{
 if(command.Operation=="crash_read"){WorkerDiagnostics.SaveFailure(args[3],new InvalidOperationException("synthetic-controller-crash"));Console.Error.WriteLine("synthetic-native-stderr");Environment.Exit(37);}
 if(command.Operation=="sleep_read"||command.Operation=="invoke_element")Thread.Sleep(30000);
 return new AutomationReply("observed",command.Text??"IPC listo",true);
 },version:behavior=="wrong-version"?"0.0.0":null);}catch(Exception e){WorkerDiagnostics.SaveFailure(args[3],e);Environment.ExitCode=71;}return;
}
int checks=0;
void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
Check(!ControlPolicy.Allows((ControlMode)99,"click_at"),"Invalid modes cannot click");
Check(ControlPolicy.Allows(ControlMode.Guide,"point_at"),"Guide points");
Check(!ControlPolicy.Allows(ControlMode.Guide,"click_at"),"Guide blocks clicks");
Check(!ControlPolicy.Allows(ControlMode.Guide,"move_mouse"),"Guide blocks real motion");
Check(ControlPolicy.Allows(ControlMode.Mouse,"move_mouse"),"Mouse moves");
Check(ControlPolicy.Allows(ControlMode.Mouse,"click_at"),"Mouse clicks");
Check(ControlPolicy.Allows(ControlMode.PointerClick,"click_at"),"Pointer can click");
Check(!ControlPolicy.Allows(ControlMode.PointerClick,"move_mouse"),"Pointer does not leave real mouse moved");
Check(ControlPolicy.Allows(ControlMode.Auto,"point_at"),"Auto can point");
Check(ControlPolicy.Allows(ControlMode.Auto,"move_mouse"),"Auto can move");
Check(ControlPolicy.Allows(ControlMode.Auto,"click_at"),"Auto can click");
foreach(var mode in Enum.GetValues<ControlMode>())Check(!ControlPolicy.Allows(mode,"unknown"),"Unknown tools blocked");
Check(ControlPolicy.ValidPoint(0,1000),"Boundary normalized points");
foreach(var bad in new[]{double.NaN,double.NegativeInfinity,double.PositiveInfinity,-1,1001})Check(!ControlPolicy.ValidPoint(bad,500)&&!ControlPolicy.ValidPoint(500,bad),"Invalid point rejected");
var tried=new HashSet<int>();
for(int i=0;i<3;i++){var selected=ControlPolicy.SelectKey(3,0,tried);Check(selected==i,"Automatic next key");tried.Add(selected);}
Check(ControlPolicy.SelectKey(3,0,tried)==-1,"Exhaustion terminates");
Check(ControlPolicy.SelectKey(0,0,tried)==-1,"Empty keys");
Check(ControlPolicy.SelectKey(3,2,new HashSet<int>{2})==0,"Rotation wraps");
Check(ControlPolicy.KeyStatus("429 RESOURCE_EXHAUSTED")=="Cuota agotada","Quota status");
Check(ControlPolicy.KeyStatus("billing credit exhausted")=="Facturación / saldo","Billing status");
Check(ControlPolicy.KeyStatus("API_KEY_INVALID 403")=="Clave rechazada","Auth status");
Check(ControlPolicy.KeyStatus("connection reset")=="Conexión fallida","Network not misreported as quota");
Check(ControlPolicy.ConfigurationError("404 NOT_FOUND model"),"Model errors stop futile rotation");
Check(!ControlPolicy.ConfigurationError("429 RESOURCE_EXHAUSTED"),"Quota rotates");
Check(System.Runtime.InteropServices.Marshal.SizeOf<Native.Input>()==40,"Win64 INPUT layout");
Check(System.Runtime.InteropServices.Marshal.SizeOf<Native.MouseInput>()==32,"Win64 MOUSEINPUT layout");
foreach(var mode in Enum.GetValues<ControlMode>())Check(ControlPolicy.Allows(mode,"type_text")== (mode!=ControlMode.Guide),"Typing permissions");
Check(!ControlPolicy.Allows((ControlMode)99,"type_text"),"Invalid mode blocks typing");
var keys=Native.TextInputs("á😀\r\n");
Check(keys.Length==8,"Unicode, surrogate pair and normalized newline");
Check(keys.All(k=>k.type==1&&k.value.keyboard.vk==0),"Unicode uses keyboard packets, not virtual Enter");
for(int i=0;i<keys.Length;i+=2){Check(keys[i].value.keyboard.flags==4&&keys[i+1].value.keyboard.flags==6,"Down/up Unicode pairs");Check(keys[i].value.keyboard.scan==keys[i+1].value.keyboard.scan,"Matching Unicode down/up");}
var now=DateTimeOffset.UtcNow;var health=new CaptureHealth();
Check(health.Check(now.AddMinutes(2))==CaptureDecision.Wait,"Silent capture does not restart");
health.Request(true,now);Check(health.Check(now.AddSeconds(7))==CaptureDecision.Wait,"Startup grace");
Check(health.Check(now.AddSeconds(8))==CaptureDecision.Restart,"Stall restarts");
Check(health.Check(now.AddSeconds(16))==CaptureDecision.Restart,"Retry two");
Check(health.Check(now.AddSeconds(24))==CaptureDecision.Restart,"Retry three");
Check(health.Check(now.AddSeconds(32))==CaptureDecision.Failed,"Recovery terminates after repeated failures");
health.Frame(now.AddSeconds(33));Check(health.Check(now.AddSeconds(34))==CaptureDecision.Wait,"Successful frame restores health");
health.Request(false,now);Check(health.Check(now.AddHours(1))==CaptureDecision.Wait,"Pauses ignored");
health.Request(true,now.AddHours(1));Check(health.Check(now.AddHours(1).AddSeconds(2))==CaptureDecision.Wait,"Resume gets fresh grace");
var directory=Path.Combine(Path.GetTempPath(),"skilly-checks-"+Guid.NewGuid());
try{
 using(var log=new ConversationLog(directory,()=>new[]{"secret-value","key with spaces"})){
 log.Transcribe("Tú","Hola ",false);log.Transcribe("Tú","profe",true);log.Transcribe("IA","Dime",false);log.FinishTurn();log.Transcribe("IA","Otra respuesta",true);
 using(var doc=System.Text.Json.JsonDocument.Parse(log.ToJson())){var events=doc.RootElement.GetProperty("events");Check(events.GetArrayLength()==3,"Streaming fragments merged per speaker");Check(events[0].GetProperty("Text").GetString()=="Hola profe","No words lost when merging");}
 log.Add("Error","secret-value; key%20with%20spaces; https://example.test?key=unknown-key&x=1");
 string exported=log.ToJson();Check(!exported.Contains("secret-value")&&!exported.Contains("key%20with%20spaces")&&!exported.Contains("unknown-key"),"Secrets redacted from export");
 Check(!log.Render(false).Contains("Error:"),"Conversation view hides diagnostics");
 using(var doc=System.Text.Json.JsonDocument.Parse("{\"inputTranscription\":{\"text\":\"hola\"},\"outputTranscription\":{\"text\":\"respuesta\"},\"modelTurn\":{\"parts\":[{\"inlineData\":{\"data\":\"audio-base64-not-for-log\"}}]}}")){var parts=LiveTranscriptions.Read(doc.RootElement).ToArray();Check(parts.Length==2&&parts[0].Role=="Tú"&&parts[1].Role=="IA","Both transcription roles read");Check(parts.All(p=>!p.Text.Contains("base64")),"Raw audio is never logged by parser");}
 log.Save();Check(File.Exists(log.FilePath)&&!File.ReadAllText(log.FilePath).Contains("secret-value"),"Redacted log persists on disk");
 var outputPath=Path.Combine(directory,"export.txt");log.Export(outputPath);Check(File.ReadAllText(outputPath).Contains("Hola profe"),"Readable text export");
 for(int i=0;i<1100;i++)log.Add("Pantalla","frame");
 Check(log.ToJson().Contains("Hola profe"),"Full conversation retained beyond UI tail");
 }
}finally{if(Directory.Exists(directory))Directory.Delete(directory,true);}
Check(ControlPolicy.InitialKey(-1,3)==0,"Automatic initial key");
Check(ControlPolicy.InitialKey(2,3)==2,"Manual selection is tried first");
Check(ControlPolicy.InitialKey(9,3)==0,"Deleted preferred key falls back");
Check(ControlPolicy.SelectKey(3,ControlPolicy.InitialKey(2,3),new HashSet<int>{2})==0,"Selected key failure rotates to next and wraps");
foreach(var mode in Enum.GetValues<ControlMode>())Check(ControlPolicy.Allows(mode,"scroll_at")== (mode!=ControlMode.Guide),"Scrolling blocked in Guide, enabled in action modes");
Check(Native.WheelDelta("down",3)==-360,"Scroll down sign");
Check(Native.WheelDelta("up",2)==240,"Scroll up sign");
foreach(var (direction,steps) in new[]{("down",0),("up",9),("left",1)}){bool rejected=false;try{Native.WheelDelta(direction,steps);}catch(ArgumentException){rejected=true;}Check(rejected,"Invalid scroll rejected before movement");}
Check(LifecyclePolicy.CanCloseOtherInstance(10,1,20,1,"SkillyWindows"),"Explicit exit includes other Skilly in same session");
Check(!LifecyclePolicy.CanCloseOtherInstance(10,1,10,1,"SkillyWindows"),"Current process uses graceful shutdown");
Check(!LifecyclePolicy.CanCloseOtherInstance(10,1,20,2,"SkillyWindows"),"Other Windows sessions excluded");
Check(!LifecyclePolicy.CanCloseOtherInstance(10,1,20,1,"OtherApp"),"Other products excluded");
Check(!LifecyclePolicy.CanCloseOtherInstance(10,1,20,1,null),"Unidentified process excluded");
// Chrome and Steam are deliberately given misleading titles: process identity wins.
var chrome=new AppWindow("wc","Steam — página en Chrome","chrome",100,true,new Box(0,0,1000,800));
var steam=new AppWindow("ws","Google Chrome","steam",200,false,new Box(0,0,1000,800));
var edit=new UiNode("s1:e1","Buscar","Edit","search",true,false,false,"",["Value"],new Box(10,10,200,40));
var chromeState=new DesktopObservation("s1",[chrome,steam],"wc",[edit],"chrome","Steam — página en Chrome");
var steamState=chromeState with {ForegroundProcess="steam",ForegroundTitle="Google Chrome",WindowId="ws"};
Check(ApplicationIdentity.ExplicitTarget("ve a Chrome")=="chrome","Chrome intent recognized");
Check(ApplicationIdentity.Canonical("GOOGLE CHROME")=="chrome","Chrome alias recognized");
Check(!ApplicationIdentity.AllowsWindow("chrome",steam),"A Steam window named Chrome is rejected");
Check(ApplicationIdentity.AllowsWindow("chrome",chrome),"Chrome process remains Chrome with Steam in its title");
Check(!ApplicationIdentity.NativeFocusVerified("chrome",steamState),"Wrong foreground app cannot verify Chrome");
Check(ApplicationIdentity.NativeFocusVerified("chrome",chromeState),"Correct native foreground verifies Chrome");
Check(AgentValidation.CurrentElement(chromeState,"s0:e1")==null,"Previous observation IDs rejected");
string Status(string json)=>System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("status").GetString()!;
AgentRunner Runner(FakeDesktop desk,FakeBrain brain,Func<ControlMode>? currentMode=null)=>new(desk,brain,currentMode??(()=>ControlMode.Auto),_=>Task.FromResult<byte[]?>(null),()=>new Box(0,0,1000,800));
{
 var desk=new FakeDesktop(chromeState){OnCommand=c=>c.Operation=="open_app"?new("verified","Windows says Steam",true,steamState):new("observed","",true,chromeState)};var brain=new FakeBrain(new AgentDecision("done","Chrome opened"));using var runner=Runner(desk,brain);
 string result=await runner.Run("ve a Steam","ve a Chrome",CancellationToken.None);
 Check(Status(result)=="not_verified","Even a native reply claiming success cannot confirm Steam as Chrome");
 Check(desk.Commands.Last().Text=="chrome","Microphone transcript overrides a wrong voice-model paraphrase");
 Check(brain.Calls==0,"Simple app switching does not consume reasoning API calls");
}
{
 var desk=new FakeDesktop(chromeState){OnCommand=c=>new(c.Operation=="open_app"?"verified":"observed","Chrome verified",true,chromeState)};var brain=new FakeBrain(new AgentDecision("done",""));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("ve a Chrome","ve a Chrome",CancellationToken.None))=="verified","Correct Chrome activation is accepted");
}
{
 var desk=new FakeDesktop(chromeState);var brain=new FakeBrain(new AgentDecision("activate_window","voy a Chrome",WindowId:"ws"));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("en Chrome busca el botón","",CancellationToken.None))=="blocked","Planner selecting Steam for Chrome is blocked");
 Check(desk.Commands.All(c=>c.Operation=="observe"),"Wrong app never receives input");
}
{
 var desk=new FakeDesktop(chromeState);var brain=new FakeBrain(new AgentDecision("write_element","texto",WindowId:"wc",ElementId:"s0:e1",Text:"hola"));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("escribe hola","",CancellationToken.None))=="blocked","Stale element does not receive writing");
}
{
 var secretState=chromeState with {Elements=[edit with {Password=true}]};var desk=new FakeDesktop(secretState);var brain=new FakeBrain(new AgentDecision("write_element","texto",WindowId:"wc",ElementId:edit.Id,Text:"hola"));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("escribe hola","",CancellationToken.None))=="blocked","Password control is excluded from automation");
}
{
 ControlMode currentMode=ControlMode.Auto;var desk=new FakeDesktop(chromeState);var brain=new FakeBrain(new AgentDecision("invoke_element","clic",WindowId:"wc",ElementId:edit.Id)){OnDecide=()=>currentMode=ControlMode.Guide};using var runner=Runner(desk,brain,()=>currentMode);
 Check(Status(await runner.Run("pulsa Buscar","",CancellationToken.None))=="blocked","Changing to Guide during planning blocks the action");
 Check(desk.Commands.Count==1,"No input after mode restriction");
}
{
 var desk=new FakeDesktop(chromeState);var brain=new FakeBrain(new AgentDecision("done","ya he escrito"));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("en Chrome escribe hola","",CancellationToken.None))=="not_verified","Model cannot declare writing completed just because Chrome has focus");
}
{
 var desk=new FakeDesktop(chromeState){OnCommand=c=>c.Operation=="observe"?new("observed","",true,chromeState):new("uncertain","timeout; action may have applied",false,chromeState)};var brain=new FakeBrain(new AgentDecision("invoke_element","clic",WindowId:"wc",ElementId:edit.Id));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("pulsa Buscar","",CancellationToken.None))=="uncertain","Unknown outcome remains unknown");
 Check(brain.Calls==1&&desk.Commands.Count==2,"Timed-out input is never automatically repeated");
}
{
 var desk=new FakeDesktop(chromeState);var brain=new FakeBrain(new AgentDecision("invoke_element","clic",WindowId:"wc",ElementId:edit.Id)){WaitForCancellation=true};using var runner=Runner(desk,brain);var task=runner.Run("pulsa Buscar","",CancellationToken.None);
 for(int i=0;i<100&&brain.Calls==0;i++)await Task.Delay(5);runner.CancelCurrent();
 Check(Status(await task)=="cancelled","Stop cancels reasoning before an action");Check(desk.Stopped&&desk.Commands.Count==1,"Stop terminates automation helper without sending queued input");
}
{
 var after=chromeState with{SnapshotId="s2",Elements=[edit with{Id="s2:e1",Value="hola"}]};var desk=new FakeDesktop(chromeState){OnCommand=c=>c.Operation=="observe"?new("observed","",true,chromeState):new("verified","Texto del control comprobado",true,after)};var brain=new FakeBrain(new AgentDecision("write_element","escribir",WindowId:"wc",ElementId:edit.Id,Text:"hola"),new AgentDecision("done","terminado",EvidenceElementId:"s2:e1"));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("escribe hola","",CancellationToken.None))=="verified","Verified writing plus fresh evidence permits completion");
}
var apiDir=Path.Combine(Path.GetTempPath(),"skilly-api-"+Guid.NewGuid());
try{
 var settings=new Settings{FileOverride=Path.Combine(apiDir,"settings.json"),Keys=[new(){Name="one",Secret="offline-key-one"},new(){Name="two",Secret="offline-key-two"}],ReasoningModel="gemini-4-hydrogen"};
 using(var handler=new FakeHttp(System.Net.HttpStatusCode.TooManyRequests,System.Net.HttpStatusCode.OK))using(var http=new System.Net.Http.HttpClient(handler))using(var provider=new ReasoningClient(settings,http)){
 var decision=await provider.Decide("observa",ControlMode.Auto,chromeState,[],null,CancellationToken.None);
 Check(decision.Action=="done","Structured decision parsed; thought text ignored");
 Check(handler.Requests.Select(r=>r.Key).SequenceEqual(new[]{"offline-key-one","offline-key-two"}),"Reasoning API rotates keys on quota");
 Check(settings.Keys[0].ReasoningStatus=="Cuota agotada"&&settings.Keys[1].ReasoningStatus=="Disponible","Separate reasoning key states stored");
 Check(handler.Requests.All(r=>r.Path.EndsWith("gemini-4-hydrogen:generateContent")),"Reasoning uses independent model endpoint");
 using var payload=System.Text.Json.JsonDocument.Parse(handler.Requests.Last().Body);Check(payload.RootElement.GetProperty("generationConfig").TryGetProperty("responseJsonSchema",out _),"JSON schema sent to API");
 }
 using(var handler=new FakeHttp(System.Net.HttpStatusCode.BadRequest))using(var http=new System.Net.Http.HttpClient(handler))using(var provider=new ReasoningClient(settings,http)){
 bool rejected=false;try{await provider.Decide("observa",ControlMode.Auto,chromeState,[],null,CancellationToken.None);}catch(Exception){rejected=true;}
 Check(rejected&&handler.Requests.Count==1,"Invalid model/configuration is reported without cycling every key");
 }
 using(var handler=new FakeHttp(System.Net.HttpStatusCode.OK){DecisionJson="{\"action\":\"run_shell\",\"message\":\"bad\"}"})using(var http=new System.Net.Http.HttpClient(handler))using(var provider=new ReasoningClient(settings,http)){
 bool rejected=false;try{await provider.Decide("observa",ControlMode.Auto,chromeState,[],null,CancellationToken.None);}catch(InvalidOperationException){rejected=true;}Check(rejected,"Unknown tool from provider is rejected");
 }
}finally{if(Directory.Exists(apiDir))Directory.Delete(apiDir,true);}
{
 using var queue=new VoiceToolQueue();int executions=0;var release=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
 var first=queue.Run("same",async ct=>{Interlocked.Increment(ref executions);return await release.Task.WaitAsync(ct);},CancellationToken.None);
 var duplicate=queue.Run("same",_=>Task.FromResult("must not execute"),CancellationToken.None);release.SetResult("once");
 Check(await first=="once"&&await duplicate=="once"&&executions==1,"Duplicate voice tool IDs execute exactly once, including while pending");
}
{
 using var queue=new VoiceToolQueue();var entered=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);int actions=0;
 var old=queue.Run("old",async ct=>{entered.SetResult(true);await Task.Delay(Timeout.Infinite,ct);actions++;return "never";},CancellationToken.None);
 await entered.Task;queue.Cancel(new[]{"old"});bool cancelled=false;try{await old;}catch(OperationCanceledException){cancelled=true;}
 Check(cancelled&&actions==0,"Server cancellation stops pending action without blocking transcript reception");
 Check(await queue.Run("next",_=>Task.FromResult("new task"),CancellationToken.None)=="new task","A new user task runs after the old one cancels");
}
{
 var desk=new FakeDesktop(chromeState);var brain=new FakeBrain(new AgentDecision("visual_click","clic",WindowId:"wc",X:500,Y:500));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("pulsa ese botón","",CancellationToken.None))=="blocked"&&desk.Commands.Count==1,"Visual clicking is blocked when no actual image was provided");
}
Check(AgentValidation.Supported("move_pointer")&&AgentValidation.Mutating("move_pointer"),"Pointer motion is supported as a real action");
{
 var desk=new FakeDesktop(chromeState){OnCommand=c=>c.Operation=="observe"?new("observed","",true,chromeState):new("verified","Posición de cursor comprobada",true,chromeState,new Box(499,399,1,1))};
 var brain=new FakeBrain(new AgentDecision("move_pointer","mover",WindowId:"wc",X:500,Y:500),new AgentDecision("done","movido"));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("mueve el ratón hacia abajo","",CancellationToken.None))=="verified","Native cursor verification permits completing a movement");
}
{
 var desk=new FakeDesktop(chromeState);var brain=new FakeBrain(new AgentDecision("move_pointer","mover",WindowId:"wc",X:500,Y:500));using var runner=Runner(desk,brain,()=>ControlMode.Guide);
 Check(Status(await runner.Run("mueve el ratón","",CancellationToken.None))=="blocked"&&desk.Commands.Count==1,"Guide blocks physical cursor movement");
}
{
 int writes=0,applied=0;var refreshed=chromeState with{SnapshotId="s2",Elements=[edit with{Id="s2:e1"}]};var final=chromeState with{SnapshotId="s3",Elements=[edit with{Id="s3:e1",Value="hola"}]};
 var desk=new FakeDesktop(chromeState){OnCommand=c=>{if(c.Operation=="observe")return new("observed","",true,chromeState);if(++writes==1)return new("stale","No input sent; refreshed",false,refreshed);applied++;return new("verified","Texto comprobado",true,final);}};
 var brain=new FakeBrain(new AgentDecision("write_element","escribir",WindowId:"wc",ElementId:"s1:e1",Text:"hola"),new AgentDecision("write_element","relocalizar",WindowId:"wc",ElementId:"s2:e1",Text:"hola"),new AgentDecision("done","hecho",EvidenceElementId:"s3:e1"));using var runner=Runner(desk,brain);
 Check(Status(await runner.Run("escribe hola","",CancellationToken.None))=="verified","A native stale precondition may refresh and replan");
 Check(writes==2&&applied==1,"Safe stale retry applies text only once, unlike an uncertain result");
}
{
 using var queue=new VoiceToolQueue();int executions=0;
 Task<string> Fail(CancellationToken ct){executions++;return Task.FromResult("{\"status\":\"controller_unavailable\",\"retryable\":false}");}
 var first=await queue.Run("id-1",ct=>queue.RunTurn(10,Fail,ct),CancellationToken.None);
 var retry=await queue.Run("id-2",ct=>queue.RunTurn(10,Fail,ct),CancellationToken.None);
 Check(Status(first)=="controller_unavailable"&&Status(retry)=="already_processed"&&executions==1,"Different call IDs cannot retry a failed task within the same spoken turn");
 await queue.Run("id-3",ct=>queue.RunTurn(11,Fail,ct),CancellationToken.None);Check(executions==2,"An explicit new spoken request may try again");
}
var ipcDir=Path.Combine(Path.GetTempPath(),"skilly-pipe-"+Guid.NewGuid());
try{
 using(var client=new AutomationClient(new(DiagnosticsDirectory:ipcDir))){
 var unicode="Chromé 😀 · línea 1\nsegunda línea con \"comillas\"";
 var reply=await client.Execute(new("list_windows",Text:unicode),CancellationToken.None);
 Check(reply.Status=="observed"&&reply.Message==unicode,"Real child process exchanges UTF-8 JSON with emoji, accents and newline");
 Check(client.IsConnected,"Readiness handshake verified for actual child PID and version");
 var second=await client.Execute(new("list_windows",Text:"second request"),CancellationToken.None);Check(second.Message=="second request","Persistent pipe handles subsequent commands");client.Stop();Check(!client.IsConnected,"Stopping disposes the owned pipe/worker");
 }
 using(var client=new AutomationClient(new(DiagnosticsDirectory:ipcDir,ConfigureStart:s=>s.Environment["SKILLY_TEST_WORKER"]="bootstrap-crash"))){
 string message="";try{await client.Execute(new("list_windows"),CancellationToken.None);}catch(ControllerUnavailableException e){message=e.Message;}
 Check(message.Contains("73")&&message.Contains("synthetic-startup-failure")&&message.Contains("synthetic-stderr-before-ready"),"Startup exit code, stderr and bootstrap failure are retained instead of generic EOF");
 Check(!client.IsConnected,"Crashing bootstrap leaves no connected worker");
 }
 using(var client=new AutomationClient(new(DiagnosticsDirectory:ipcDir,ConfigureStart:s=>s.Environment["SKILLY_TEST_WORKER"]="wrong-version"))){
 bool rejected=false;try{await client.Execute(new("list_windows"),CancellationToken.None);}catch(ControllerUnavailableException e){rejected=e.Message.Contains("incompatible");}Check(rejected,"An incompatible helper cannot receive automation commands");
 }
 using(var client=new AutomationClient(new(DiagnosticsDirectory:ipcDir))){
 string message="";try{await client.Execute(new("crash_read"),CancellationToken.None);}catch(ControllerUnavailableException e){message=e.Message;}
 Check(message.Contains("37")&&message.Contains("synthetic-controller-crash"),"Read-side process death reports its real exit/diagnostic");
 }
 using(var client=new AutomationClient(new(CommandTimeout:TimeSpan.FromMilliseconds(200),DiagnosticsDirectory:ipcDir))){
 var reply=await client.Execute(new("invoke_element"),CancellationToken.None);Check(reply.Status=="uncertain"&&!reply.Verified,"A mutation timeout is uncertain and cannot be auto-retried");Check(!client.IsConnected,"Timeout terminates just the automation worker");
 var recovered=await client.Execute(new("list_windows"),CancellationToken.None);Check(recovered.Status=="observed","A later explicit request starts a clean worker");
 }
 using(var client=new AutomationClient(new(DiagnosticsDirectory:ipcDir))){
 await client.Execute(new("list_windows"),CancellationToken.None);using var cancelled=new CancellationTokenSource(150);bool stopped=false;
 try{await client.Execute(new("sleep_read"),cancelled.Token);}catch(OperationCanceledException){stopped=true;}
 Check(stopped&&!client.IsConnected,"User cancellation unblocks a real pipe read and stops its child process");
 }
}finally{if(Directory.Exists(ipcDir))Directory.Delete(ipcDir,true);}
{
 using var queue=new VoiceToolQueue();int executions=0;
 Task<string> Done(CancellationToken ct){executions++;return Task.FromResult("{\"status\":\"verified\",\"message\":\"Chrome estaba activo\"}");}
 await queue.Run("one",ct=>queue.RunTurn(12,Done,ct,"abre Chrome"),CancellationToken.None);
 var duplicate=await queue.Run("two",ct=>queue.RunTurn(12,Done,ct,"abre Chrome"),CancellationToken.None);
 Check(Status(duplicate)=="already_processed"&&executions==1,"A repeated success is labelled as a previous result, not a fresh verification");
 await queue.Run("corrected",ct=>queue.RunTurn(12,Done,ct,"abre Chrome y busca hola"),CancellationToken.None);
 Check(executions==2,"A genuinely completed transcription is not confused with an earlier partial request");
}
Console.WriteLine($"{checks} comprobaciones correctas.");
