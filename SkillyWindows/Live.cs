using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
namespace SkillyWindows;
internal sealed class Live : IDisposable {
 readonly object userTextGate=new();readonly StringBuilder userText=new();bool newUtterance=true;long userRevision;
 public string LastUserRequest{get{lock(userTextGate)return userText.ToString();}}
 VoiceToolQueue? toolQueue;CancellationTokenSource? connectionCancel;
 readonly Settings settings; readonly SemaphoreSlim sendLock=new(1); CancellationTokenSource? cancel;
 ClientWebSocket? socket; WaveInEvent? mic; WaveOutEvent? output; BufferedWaveProvider? speaker;
 DateTime lastSpeech; bool speaking; bool stopping;volatile bool ready;int audioBusy;readonly SemaphoreSlim imageGate=new(1);int generation;int imageSequence;
 readonly HashSet<int> failed=[]; public bool IsRunning=>cancel!=null&&!stopping;
 public event Action<string>? Status;public event Action<string,string>? Diagnostic;public event Action<string,string,bool>? Transcript;public event Action? TurnFinished;public event Action<bool>? Speech;public Func<string,JsonElement,CancellationToken,string,Task<string>>? Tool;
 byte[]? lastImageBytes;DateTime lastImage;public int ImageSequence=>imageSequence;public double ImageAge=>lastImage==default?double.PositiveInfinity:(DateTime.UtcNow-lastImage).TotalSeconds;public void InvalidateImage(){lastImage=default;}public bool HasRecentImage=>DateTime.UtcNow-lastImage<TimeSpan.FromSeconds(15);
 public Live(Settings s){settings=s;}
 public async Task Start(){
 if(cancel!=null)return;if(settings.Keys.Count==0)throw new InvalidOperationException("Añade una clave API en Ajustes.");
 stopping=false;failed.Clear();settings.Active=ControlPolicy.InitialKey(settings.PreferredKey,settings.Keys.Count);cancel=new();
 speaker=new(new WaveFormat(24000,16,1)){DiscardOnBufferOverflow=true,BufferDuration=TimeSpan.FromSeconds(30)};
 output=new();output.Init(speaker);output.Play();
 await Connect();if(stopping)return;
 mic=new(){WaveFormat=new WaveFormat(16000,16,1),BufferMilliseconds=100};mic.DataAvailable+=Audio;mic.StartRecording();
 }
 async Task Connect(){
 ready=false;toolQueue?.Dispose();connectionCancel?.Cancel();connectionCancel?.Dispose();connectionCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel!.Token);toolQueue=new();speaking=false;lastSpeech=default;Interlocked.Increment(ref generation);lastImage=default;lastImageBytes=null;speaker?.ClearBuffer();
 var tried=new HashSet<int>(failed);
 while(!stopping&&tried.Count<settings.Keys.Count){
 var index=ControlPolicy.SelectKey(settings.Keys.Count,settings.Active,tried);if(index<0)break;tried.Add(index);settings.Active=index;
 try{
 using var connectTimeout=CancellationTokenSource.CreateLinkedTokenSource(cancel!.Token);connectTimeout.CancelAfter(TimeSpan.FromSeconds(15));
 socket?.Dispose();socket=new();await socket.ConnectAsync(new Uri("wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent?key="+Uri.EscapeDataString(settings.Keys[index].Secret)),connectTimeout.Token);
 Diagnostic?.Invoke("Instrucciones",Instructions());
 await Send(new {setup=new {model="models/"+settings.Model,generationConfig=new {responseModalities=new[]{"AUDIO"}},inputAudioTranscription=new {},outputAudioTranscription=new {},systemInstruction=new {parts=new[]{new {text=Instructions()}}},tools=new[]{new {functionDeclarations=Declarations()}}}});

 var first=await Receive(connectTimeout.Token);if(first.TryGetProperty("error",out var err))throw new Exception(err.ToString());
 if(!first.TryGetProperty("setupComplete",out _))throw new Exception("Gemini no confirmó la sesión: "+first);
 Diagnostic?.Invoke("Conexión",$"Sesión {generation}, modelo {settings.Model}, clave #{index+1} ({settings.Keys[index].Name}). Contexto nuevo al reconectar. Instrucciones {AssistantInstructions.Revision}.");ready=true;settings.Keys[index].Status="Disponible";settings.Save();Status?.Invoke("Conectado · "+settings.Keys[index].Name);_=Loop(index,toolQueue!,connectionCancel!.Token,generation);return;
 }catch(Exception e){if(stopping)return;bool rotate=!ControlPolicy.ConfigurationError(e.Message);settings.Keys[index].Status=ControlPolicy.KeyStatus(e.Message);settings.Save();Status?.Invoke(settings.Keys[index]+" · "+Clean(e.Message));if(!rotate)throw new Exception(Clean(e.Message));failed.Add(index);settings.Active=(index+1)%settings.Keys.Count;}
 }
 throw new Exception("Ninguna clave disponible. Revisa los estados en Ajustes.");
 }
 string Instructions()=>AssistantInstructions.Build(settings.Language);
 static object[] Declarations()=>[
 new {name="perform_task",description="Delegar la petición literal del usuario al cerebro de razonamiento y al controlador verificable de Windows. Espera al resultado; no anuncies éxito por adelantado.",parameters=new{type="OBJECT",properties=new{request=new{type="STRING",description="Petición completa del usuario, conservando el nombre exacto de la aplicación y la acción"}},required=new[]{"request"}}},
 new {name="get_context",description="Consulta modo y sesión sin realizar acciones",parameters=new{type="OBJECT",properties=new{}}},
 new {name="set_mode",description="Cambiar modo solo por petición explícita del usuario",parameters=new{type="OBJECT",properties=new{mode=new{type="STRING",@enum=new[]{"auto","guide","mouse","pointer_click"}}},required=new[]{"mode"}}}
 ];
 string Clean(string s){foreach(var k in settings.Keys)if(k.Secret.Length>0)s=s.Replace(k.Secret,"[clave oculta]");return s;}
 async Task Loop(int index,VoiceToolQueue queue,CancellationToken connection,int epoch){try{while(!stopping){var root=await Receive(connection);if(root.TryGetProperty("error",out var error))throw new Exception(error.ToString());
 if(root.TryGetProperty("serverContent",out var content)){
 foreach(var part in LiveTranscriptions.Read(content)){
 if(part.Role=="Tú")lock(userTextGate){if(newUtterance){userText.Clear();userRevision++;newUtterance=false;}userText.Append(part.Text);if(part.Finished)newUtterance=true;}
 Transcript?.Invoke(part.Role,part.Text,part.Finished);
 }
 if(content.TryGetProperty("turnComplete",out var complete)&&complete.ValueKind==JsonValueKind.True)TurnFinished?.Invoke();
 if(content.TryGetProperty("interrupted",out var interrupted)&&interrupted.GetBoolean()){speaker?.ClearBuffer();queue.Cancel();Diagnostic?.Invoke("Voz","Respuesta interrumpida: tareas anteriores canceladas");}
 if(content.TryGetProperty("modelTurn",out var turn)&&turn.TryGetProperty("parts",out var parts))foreach(var part in parts.EnumerateArray())if(part.TryGetProperty("inlineData",out var data)){var b=Convert.FromBase64String(data.GetProperty("data").GetString()!);speaker?.AddSamples(b,0,b.Length);}
 }
 if(root.TryGetProperty("toolCallCancellation",out var cancellation)&&cancellation.TryGetProperty("ids",out var ids)){queue.Cancel(ids.EnumerateArray().Select(i=>i.GetString()??""));Diagnostic?.Invoke("Cancelación de funciones",cancellation.ToString());}
 if(root.TryGetProperty("toolCall",out var tool))foreach(var call in tool.GetProperty("functionCalls").EnumerateArray()){
 _=ExecuteTool(call.Clone(),queue,connection,epoch,LastUserRequest);
 }

 }}catch(Exception e){if(stopping)return;ready=false;Speech?.Invoke(false);failed.Add(index);settings.Keys[index].Status=ControlPolicy.KeyStatus(e.Message);settings.Save();Diagnostic?.Invoke("Error de sesión",Clean(e.ToString()));Status?.Invoke(settings.Keys[index]+" · Reconectando automáticamente…");
 if(ControlPolicy.ConfigurationError(e.Message)){Status?.Invoke(Clean(e.Message));Stop();return;}
 settings.Active=(index+1)%settings.Keys.Count;try{await Connect();}catch(Exception ex){Status?.Invoke(Clean(ex.Message));Stop();}}}

 async Task ExecuteTool(JsonElement call,VoiceToolQueue queue,CancellationToken connection,int epoch,string userRequest){
 try{
 string id=call.GetProperty("id").GetString()??"";string name=call.GetProperty("name").GetString()??"";var args=call.GetProperty("args").Clone();Diagnostic?.Invoke("Función solicitada",Clean(call.GetRawText()));
 string result;
 try{result=await queue.Run(id,async ct=>{
 if(name=="perform_task"){
 var input=await StableUserRequest(ct);userRequest=input.Text;
 if(string.IsNullOrWhiteSpace(userRequest))return Tool==null?"Herramienta no disponible":await Tool(name,args,ct,userRequest);
 return await queue.RunTurn(input.Revision,token=>Tool==null?Task.FromResult("Herramienta no disponible"):Tool(name,args,token,userRequest),ct,userRequest);
 }
 return Tool==null?"Herramienta no disponible":await Tool(name,args,ct,userRequest);
 },connection);}
 catch(OperationCanceledException){Diagnostic?.Invoke("Función cancelada",id);return;}
 catch(Exception e){result=Clean(e.Message);}
 if(stopping||connection.IsCancellationRequested||epoch!=generation)return;result=Clean(result);
 Diagnostic?.Invoke("Resultado de función",Clean($"{id}: {result}"));
 await Send(new {toolResponse=new {functionResponses=new[]{new {id,name,response=new {result}}}}},epoch);
 }catch(Exception e){if(!stopping&&!connection.IsCancellationRequested)Diagnostic?.Invoke("Error de función",Clean(e.Message));}
 }

 async Task<(long Revision,string Text)> StableUserRequest(CancellationToken ct){
 string previous=LastUserRequest;int stable=0;
 for(int i=0;i<8;i++){await Task.Delay(80,ct);string current=LastUserRequest;if(current.Length>0&&current==previous){if(++stable>=2){lock(userTextGate)return(userRevision,userText.ToString());}}else stable=0;previous=current;}
 lock(userTextGate)return(userRevision,userText.ToString());
 }

 async Task<JsonElement> Receive(CancellationToken? token=null){using var stream=new System.IO.MemoryStream();var b=new byte[32768];WebSocketReceiveResult r;do{r=await socket!.ReceiveAsync(new ArraySegment<byte>(b),token??cancel!.Token);if(r.MessageType==WebSocketMessageType.Close)throw new Exception($"Gemini cerró la conexión: {(int?)socket.CloseStatus} {socket.CloseStatusDescription}");stream.Write(b,0,r.Count);if(stream.Length>16000000)throw new Exception("Respuesta demasiado grande");}while(!r.EndOfMessage);using var doc=JsonDocument.Parse(stream.ToArray());return doc.RootElement.Clone();}
 async Task<bool> Send(object data,int? epoch=null){var ct=cancel?.Token??new CancellationToken(true);await sendLock.WaitAsync(ct);try{if(epoch.HasValue&&(!ready||epoch.Value!=generation))return false;var connection=socket;if(connection?.State!=WebSocketState.Open)return false;using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(10));try{await connection.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(data)),WebSocketMessageType.Text,true,timeout.Token);}catch{connection.Abort();throw;}return true;}finally{sendLock.Release();}}
 async void Audio(object? sender,WaveInEventArgs e){if(!ready||Interlocked.Exchange(ref audioBusy,1)!=0)return;int epoch=generation;try{double sum=0;for(int i=0;i<e.BytesRecorded-1;i+=2){double v=BitConverter.ToInt16(e.Buffer,i)/32768.0;sum+=v*v;}if(Math.Sqrt(sum/(e.BytesRecorded/2))>.018)lastSpeech=DateTime.UtcNow;bool active=DateTime.UtcNow-lastSpeech<TimeSpan.FromMilliseconds(700);if(active!=speaking){speaking=active;if(active)lock(userTextGate){userText.Clear();newUtterance=true;}Speech?.Invoke(active);Diagnostic?.Invoke("Voz",active?"Voz detectada":"Silencio detectado; pantalla sigue activa durante la sesión");}await Send(new {realtimeInput=new {audio=new {mimeType="audio/pcm;rate=16000",data=Convert.ToBase64String(e.Buffer,0,e.BytesRecorded)}}},epoch);}catch(Exception ex){if(!stopping)Status?.Invoke(Clean(ex.Message));}finally{Volatile.Write(ref audioBusy,0);}}
 public async Task<bool> Image(byte[] bytes,bool force=false){
 if(!ready)return false;int epoch=generation;
 if(!await imageGate.WaitAsync(force?TimeSpan.FromSeconds(5):TimeSpan.Zero))return false;
 try{if(!ready||epoch!=generation)return false;if(ReferenceEquals(bytes,lastImageBytes)&&HasRecentImage)return true;if(await Send(new {realtimeInput=new {video=new {mimeType="image/jpeg",data=Convert.ToBase64String(bytes)}}},epoch)){lastImage=DateTime.UtcNow;lastImageBytes=bytes;Interlocked.Increment(ref imageSequence);Diagnostic?.Invoke("Pantalla enviada",$"Imagen #{imageSequence}, JPEG {bytes.Length} bytes, conexión {epoch}, bajo demanda={force}");return true;}return false;}
 catch(Exception e){if(!stopping)Status?.Invoke(Clean(e.Message));return false;}finally{imageGate.Release();}
 }

 public void Stop(){ready=false;stopping=true;toolQueue?.Dispose();connectionCancel?.Cancel();cancel?.Cancel();mic?.StopRecording();mic?.Dispose();mic=null;output?.Dispose();output=null;socket?.Abort();socket?.Dispose();socket=null;cancel?.Dispose();cancel=null;speaking=false;Speech?.Invoke(false);}
 public void Dispose()=>Stop();
}
