using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Text.Json;
using Forms=System.Windows.Forms;
namespace SkillyWindows;
public partial class App : System.Windows.Application {
 readonly Settings settings=Settings.Load();readonly Capture capture=new();readonly List<Overlay> overlays=[];
 AutomationClient? automation;ReasoningClient? reasoning;AgentRunner? agent;int activeBrainKey=-1;
 ConversationLog log=null!;string[] knownSecrets=[];MainWindow panel=null!;Live? live;Forms.NotifyIcon? tray;
 Forms.Screen? selectedScreen;bool running,busy,quitting,syncingMode,syncingKeys,captureConfigured;long controlEpoch;
 volatile ControlMode mode=ControlMode.Auto;DateTime lastPreview;int logDirty;string[] keyLabels=[];
 System.Windows.Threading.DispatcherTimer? refresh;Mutex? singleton;bool ownsMutex;CancellationTokenSource? sessionCancel;
 string hotkeyError="";CancellationTokenSource? controlCheckCancel;bool checkingController;
 protected override async void OnStartup(StartupEventArgs e){
 base.OnStartup(e);
 if(e.Args.Length>=4&&e.Args[0]=="--automation-worker"&&int.TryParse(e.Args[1],out var parent)){
 int exit=0;try{await Task.Run(()=>AutomationPipeHost.Run(parent,e.Args[2],()=>{var controller=new AutomationWorker(parent);return controller.Execute;}));}
 catch(Exception failure){WorkerDiagnostics.SaveFailure(e.Args[3],failure);exit=71;}finally{capture.Dispose();Shutdown(exit);}return;
 }

 singleton=new Mutex(true,$"Local\\SkillyWindows-{System.Diagnostics.Process.GetCurrentProcess().SessionId}",out ownsMutex);
 if(!ownsMutex){System.Windows.MessageBox.Show("Hay otra instancia de Skilly abierta. Esta versión 0.6.1 no se ha iniciado. Cierra la anterior desde su icono de bandeja (Salir o Cerrar por completo) y abre de nuevo este ejecutable.","Skilly");capture.Dispose();Shutdown();return;}
 knownSecrets=settings.Keys.Select(k=>k.Secret).ToArray();
 log=new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkillyWindows","Logs"),()=>knownSecrets);
 log.Changed+=()=>Interlocked.Exchange(ref logDirty,1);
 log.Add("Inicio",$"Skilly {ConversationLog.AppVersion}; {Environment.OSVersion}; .NET {Environment.Version}; modelo {settings.Model}");
 foreach(var s in Forms.Screen.AllScreens)log.Add("Monitor",$"{s.DeviceName}: {s.Bounds}; principal={s.Primary}");
 DispatcherUnhandledException+=(_,args)=>{log.Add("Error de interfaz",args.Exception.ToString());SetStatus(args.Exception.Message);args.Handled=true;};
 BuildPanel();
 foreach(var s in Forms.Screen.AllScreens){var o=new Overlay(s);o.Show();overlays.Add(o);}ApplyColor();
 tray=new(){Icon=System.Drawing.SystemIcons.Information,Text="Skilly Windows",Visible=true,ContextMenuStrip=new()};
 tray.ContextMenuStrip.Items.Add("Abrir Skilly",null,(_,_)=>ShowPanel());
 tray.ContextMenuStrip.Items.Add("Parar todo",null,(_,_)=>StopSession());
 tray.ContextMenuStrip.Items.Add("Cerrar Skilly por completo",null,(_,_)=>QuitAll());tray.DoubleClick+=(_,_)=>ShowPanel();
 capture.Image+=bytes=>{UpdatePreview(bytes);var current=live;if(current!=null)_=current.Image(bytes);};
 capture.Error+=s=>{log.Add("Error de captura",s);SetStatus(s);};capture.Diagnostic+=s=>log.Add("Captura",s);
 refresh=new(){Interval=TimeSpan.FromSeconds(1)};refresh.Tick+=(_,_)=>RefreshView();refresh.Start();
 ShowPanel();Register();RefreshView();
 }
 void SetStatus(string text){log.Add("Estado",text);Dispatcher.BeginInvoke(()=>{if(!quitting)panel.StatusText.Text=log.Redact(text);});}
 void ShowPanel(){panel.Show();if(panel.WindowState==WindowState.Minimized)panel.WindowState=WindowState.Normal;panel.Activate();}
 void BuildPanel(){
 panel=new MainWindow();MainWindow=panel;
 panel.ModeSelect.ItemsSource=new[]{"Solo señalar","Ratón real y escritura","Puntero con clics y escritura","Automático"};panel.ModeSelect.SelectedIndex=(int)mode;
 panel.ModeSelect.SelectionChanged+=(_,_)=>{if(!syncingMode&&panel.ModeSelect.SelectedIndex>=0)SetMode((ControlMode)panel.ModeSelect.SelectedIndex);};
 var screens=Forms.Screen.AllScreens;panel.MonitorSelect.ItemsSource=screens.Select(s=>$"{s.DeviceName.Replace("\\\\.\\","")} · {s.Bounds.Width} × {s.Bounds.Height}").ToArray();panel.MonitorSelect.SelectedIndex=Math.Max(0,Array.FindIndex(screens,s=>s.Primary));
 panel.KeySelect.SelectionChanged+=async(_,_)=>{if(syncingKeys||panel.KeySelect.SelectedIndex<0)return;settings.PreferredKey=panel.KeySelect.SelectedIndex-1;settings.Save();log.Add("Selección de clave",settings.PreferredKey<0?"Automática":$"Preferida #{settings.PreferredKey+1}");if(live?.IsRunning==true){StopSession();await SafeRun(StartConversation);}else RefreshKeys();};
 var brains=new List<string>{"gemini-4-hydrogen", "gemini-4-carbon", "gemini-4-neon"};if(!brains.Contains(settings.ReasoningModel))brains.Add(settings.ReasoningModel);
 panel.BrainSelect.ItemsSource=brains;panel.BrainSelect.SelectedItem=settings.ReasoningModel;
 panel.BrainSelect.SelectionChanged+=(_,_)=>{if(panel.BrainSelect.SelectedItem is string model&&model!=settings.ReasoningModel){agent?.CancelCurrent();settings.ReasoningModel=model;settings.Save();SetStatus("Cerebro seleccionado: "+model+". Se usará en la próxima tarea.");}};
 panel.DetailsCheck.Checked+=(_,_)=>Interlocked.Exchange(ref logDirty,1);panel.DetailsCheck.Unchecked+=(_,_)=>Interlocked.Exchange(ref logDirty,1);
 panel.StartButton.Click+=async(_,_)=>await SafeRun(async()=>{if(live?.IsRunning==true)StopSession();else await StartConversation();});
 panel.MonitorSelect.SelectionChanged+=async(_,_)=>{if(live is {IsRunning:true}&&!busy)await SafeRun(ShareScreen);};
 panel.RestartButton.Click+=async(_,_)=>await SafeRun(async()=>{if(live is not {IsRunning:true} current){SetStatus("La captura se activa al iniciar una sesión.");return;}if(!captureConfigured)await ShareScreen();else{current.InvalidateImage();capture.Restart();capture.Sending=true;await RefreshFrame(current);}});
 panel.StopButton.Click+=(_,_)=>StopSession();panel.ExitButton.Click+=(_,_)=>QuitAll();panel.HideButton.Click+=(_,_)=>panel.Hide();
 panel.MarkButton.Click+=(_,_)=>{log.Add("Fallo marcado por el usuario","Revisar respuesta y acciones inmediatamente anteriores");SetStatus("Respuesta marcada. Puedes exportar el registro.");};
 panel.ExportButton.Click+=(_,_)=>ExportLog();panel.LogsButton.Click+=(_,_)=>{log.Save();System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.GetDirectoryName(log.FilePath)!){UseShellExecute=true});};
 panel.CheckControllerButton.Click+=async(_,_)=>await SafeRun(CheckController);
 panel.SettingsButton.Click+=(_,_)=>OpenSettings();panel.PointerButton.Click+=async(_,_)=>await SafeRun(async()=>{foreach(var s in Forms.Screen.AllScreens){if(quitting)return;Point(s.Bounds.X+s.Bounds.Width/2,s.Bounds.Y+s.Bounds.Height/2,"Puntero de prueba");await Task.Delay(750);}});
 panel.Closing+=(_,args)=>{if(!quitting){args.Cancel=true;StopSession();Dispatcher.BeginInvoke(new Action(QuitAll));}};
 var source=HwndSource.FromHwnd(new WindowInteropHelper(panel).EnsureHandle());source.AddHook((nint h,int message,nint wp,nint lp,ref bool handled)=>{if(message==0x312){if(wp==2)StopSession();else _=SafeRun(async()=>{if(live?.IsRunning==true)StopSession();else await StartConversation();});handled=true;}return 0;});
 }
 AutomationClient CreateAutomationClient(){var client=new AutomationClient();client.Diagnostic+=message=>log.Add("Controlador de Windows",message);return client;}
 async Task CheckController(){
 if(checkingController)return;
 if(agent?.IsBusy==true){SetStatus("Espera a que termine la tarea o pulsa Parar todo antes de comprobar el controlador.");return;}
 checkingController=true;controlCheckCancel?.Dispose();controlCheckCancel=new();RefreshView();
 try{automation??=CreateAutomationClient();SetStatus("Comprobando el controlador de Windows…");var reply=await automation.Execute(new("list_windows"),controlCheckCancel.Token);
 if(reply.Status!="observed")throw new ControllerUnavailableException(reply.Message);
 SetStatus($"Controlador de Windows listo: {reply.Observation?.Windows.Length??0} ventanas detectadas. Puedes iniciar la conversación.");}finally{checkingController=false;RefreshView();}
 }
 void RefreshKeys(){
 var labels=new[]{"Automática · primera disponible"}.Concat(settings.Keys.Select((k,i)=>$"{i+1} · {k.Name} · voz: {k.Status} · cerebro: {k.ReasoningStatus}")).ToArray();
 if(!labels.SequenceEqual(keyLabels)&&!panel.KeySelect.IsDropDownOpen){syncingKeys=true;panel.KeySelect.ItemsSource=labels;panel.KeySelect.SelectedIndex=Math.Clamp(settings.PreferredKey+1,0,labels.Length-1);syncingKeys=false;keyLabels=labels;}
 panel.KeyState.Text=live?.IsRunning==true&&settings.Keys.Count>settings.Active?$"En uso: {settings.Active+1} · {settings.Keys[settings.Active].Name}":$"{settings.Keys.Count} claves guardadas · {settings.Model}";
 }
 void RefreshView(){
 if(quitting)return;if(live!=null&&!live.IsRunning&&!busy){StopSession(false);return;}running=live?.IsRunning==true;RefreshKeys();panel.StartButton.IsEnabled=!busy;panel.KeySelect.IsEnabled=!busy;panel.MonitorSelect.IsEnabled=!busy;panel.RestartButton.IsEnabled=running&&!busy;panel.CheckControllerButton.IsEnabled=!busy&&!checkingController&&agent?.IsBusy!=true;
 panel.StartButton.Content=running?"Ⅱ  Parar conversación":"▶  Iniciar conversación";panel.SessionBadge.Text=busy?"Conectando…":agent?.IsBusy==true?"Ejecutando tarea":running?"En directo":"En pausa";panel.BrainState.Text=agent?.IsBusy==true?"Leyendo Windows y comprobando la tarea…":activeBrainKey>=0?$"Última clave del cerebro: {activeBrainKey+1}. Modelo {settings.ReasoningModel}":"Ventanas: control nativo. Tareas complejas: modelo de razonamiento.";
 panel.CaptureState.Text=!captureConfigured?"Sin sesión · pantalla detenida":!capture.Sending?"Preparando captura de la sesión…":lastPreview==default?"Preparando imagen…":$"Capturando · última imagen hace {(DateTime.UtcNow-lastPreview).TotalSeconds:F0} s";
 if(Interlocked.Exchange(ref logDirty,0)==1){var box=panel.Conversation;var atEnd=box.VerticalOffset>=box.ExtentHeight-box.ViewportHeight-25;var text=log.Render(panel.DetailsCheck.IsChecked==true);box.Text=string.IsNullOrWhiteSpace(text)?"Tu conversación aparecerá aquí. Inicia una sesión: el monitor elegido se compartirá automáticamente.":text;if(atEnd)box.ScrollToEnd();}
 if(log.LastError is string error)panel.CaptureState.Text+=" · Error de registro: "+error;
 }
 async Task SafeRun(Func<Task> action){try{await action();}catch(OperationCanceledException){if(!quitting)SetStatus("Operación detenida.");}catch(Exception e){log.Add("Error",e.ToString());if(!quitting)SetStatus(e.Message);}}
 void UpdatePreview(byte[] bytes){long epoch=controlEpoch;Dispatcher.BeginInvoke(()=>{if(quitting||!captureConfigured||epoch!=controlEpoch)return;lastPreview=DateTime.UtcNow;var image=new System.Windows.Media.Imaging.BitmapImage();image.BeginInit();image.StreamSource=new System.IO.MemoryStream(bytes);image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;image.EndInit();image.Freeze();panel.Preview.Source=image;});}
 async Task ShareScreen(){
 if(live is not {IsRunning:true})return;agent?.CancelCurrent();Interlocked.Increment(ref controlEpoch);live?.InvalidateImage();lastPreview=default;
 var screens=Forms.Screen.AllScreens;if(panel.MonitorSelect.SelectedIndex<0||panel.MonitorSelect.SelectedIndex>=screens.Length)throw new InvalidOperationException("Selecciona un monitor disponible");
 selectedScreen=screens[panel.MonitorSelect.SelectedIndex];capture.Sending=false;await capture.Start(new WindowInteropHelper(panel).Handle,selectedScreen.Bounds,selectedScreen.DeviceName);captureConfigured=true;capture.Sending=true;
 log.Add("Pantalla seleccionada",$"{selectedScreen.DeviceName}: {selectedScreen.Bounds}");
 if(live is {IsRunning:true} current)await RefreshFrame(current);
 SetStatus("Sesión activa. Pantalla compartida continuamente, también en silencio.");
 }
 async Task<string> RefreshFrame(Live expected){
 if(!ReferenceEquals(live,expected)||!expected.IsRunning)return "Sesión detenida";
 if(!captureConfigured)throw new InvalidOperationException("No hay una pantalla compartida");
 long epoch=controlEpoch;var ct=sessionCancel?.Token??new CancellationToken(true);var bytes=await capture.Snapshot(ct);
 if(epoch!=controlEpoch||!ReferenceEquals(live,expected)||!expected.IsRunning)return "Pantalla o sesión cambiada; imagen descartada";
 UpdatePreview(bytes);if(!await expected.Image(bytes,true))return "No se pudo enviar la imagen; resultado visual no verificado";
 return $"Imagen #{expected.ImageSequence} enviada ahora; vuelve a localizar el objetivo en ella";
 }
 async Task StartConversation(){
 if(busy||quitting)return;busy=true;RefreshView();
 try{
 if(settings.Keys.Count==0){SetStatus("Añade una clave de Gemini en Administrar claves y ajustes.");busy=false;OpenSettings();return;}
 sessionCancel?.Dispose();sessionCancel=new();log.FinishTurn();log.Add("Sesión",$"Inicio; modo {mode}; modelo {settings.Model}; principal={settings.PreferredKey}; revisión {AssistantInstructions.Revision}");
 agent?.Dispose();reasoning?.Dispose();automation?.Dispose();automation=CreateAutomationClient();reasoning=new(settings);reasoning.Diagnostic+=(kind,text)=>log.Add(kind,text);reasoning.ActiveKey+=index=>activeBrainKey=index;
 var agentSession=sessionCancel.Token;
 agent=new(automation,reasoning,()=>mode,async ct=>{if(!captureConfigured)return null;var bytes=await capture.Snapshot(ct);ct.ThrowIfCancellationRequested();agentSession.ThrowIfCancellationRequested();UpdatePreview(bytes);if(live is {IsRunning:true} activeLive)await activeLive.Image(bytes,true);return bytes;},()=>selectedScreen is { } s?new Box(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height):null);
 var ownerAgent=agent;agent.Diagnostic+=(kind,text)=>log.Add(kind,text);agent.Point+=(box,label)=>Dispatcher.BeginInvoke(()=>{if(ReferenceEquals(agent,ownerAgent)&&!agentSession.IsCancellationRequested&&!quitting&&live?.IsRunning==true&&box.Width>0&&box.Height>0)Point((int)(box.X+box.Width/2),(int)(box.Y+box.Height/2),label);});
 AutomationReply controlCheck;try{controlCheck=await automation.Execute(new("list_windows"),sessionCancel.Token);if(controlCheck.Status!="observed")throw new ControllerUnavailableException("El controlador no pudo leer las ventanas: "+controlCheck.Message);}catch{automation.Stop();agent?.CancelCurrent();throw;}
 log.Add("Autocomprobación de control",$"Canal conectado y {controlCheck.Observation?.Windows.Length??0} ventanas detectadas");
 var current=new Live(settings);live=current;current.Speech+=active=>{if(active&&ReferenceEquals(live,current))log.FinishTurn();};current.Diagnostic+=(kind,text)=>log.Add(kind,text);current.Transcript+=log.Transcribe;current.TurnFinished+=log.FinishTurn;
 current.Status+=s=>{if(ReferenceEquals(live,current))SetStatus(s);};current.Tool=(name,args,ct,userRequest)=>HandleTool(current,name,args,ct,userRequest);
 try{await current.Start();if(ReferenceEquals(live,current)&&current.IsRunning){running=true;await ShareScreen();SetStatus("Sesión activa: pantalla compartida continuamente. Puedes ocultar Skilly para trabajar.");}}
 catch{current.Dispose();if(ReferenceEquals(live,current)){live=null;capture.Stop();captureConfigured=false;}throw;}
 }finally{busy=false;RefreshView();}
 }
 void StopSession(bool announce=true){
 ++controlEpoch;controlCheckCancel?.Cancel();sessionCancel?.Cancel();agent?.CancelCurrent();automation?.Stop();var current=live;live=null;try{current?.Dispose();}catch(Exception e){log.Add("Error al detener audio",e.Message);}running=false;capture.Stop();captureConfigured=false;selectedScreen=null;panel.Preview.Source=null;lastPreview=default;
 foreach(var overlay in overlays)overlay.Clear();log.FinishTurn();if(announce)SetStatus("Todo detenido: micrófono, voz, pantalla y acciones. Puedes exportar el registro.");else log.Add("Sesión","Captura y acciones detenidas al finalizar la conexión");RefreshView();
 }
 void SetMode(ControlMode value){if(mode!=value)agent?.CancelCurrent();mode=value;syncingMode=true;panel.ModeSelect.SelectedIndex=(int)value;syncingMode=false;log.Add("Modo",value.ToString());SetStatus("Modo: "+panel.ModeSelect.SelectedItem);}
 string Context(){
 Native.GetCursorPos(out var cursor);var b=selectedScreen?.Bounds;
 return JsonSerializer.Serialize(new{mode=mode switch{ControlMode.Guide=>"guide",ControlMode.Mouse=>"mouse",ControlMode.PointerClick=>"pointer_click",_=>"auto"},screenShared=captureConfigured,image=live?.ImageSequence,imageAgeSeconds=live?.HasRecentImage==true?(double?)Math.Round(live.ImageAge,1):null,foregroundWindow=Native.ForegroundTitle(),cursor=b.HasValue?new{ x=(int)((cursor.X-b.Value.X)*1000.0/b.Value.Width),y=(int)((cursor.Y-b.Value.Y)*1000.0/b.Value.Height)}:null});
 }
 async Task<string> HandleTool(Live expected,string name,JsonElement args,CancellationToken toolCancel,string userRequest){
 if(!ReferenceEquals(live,expected)||!expected.IsRunning)return "Sesión detenida; acción cancelada";
 if(name=="perform_task"){
 var runner=agent;if(runner==null)return "Cerebro no iniciado";if(string.IsNullOrWhiteSpace(userRequest))return JsonSerializer.Serialize(new{status="needs_user",message="No recibí una transcripción completa de la petición. Repítela; no se ha ejecutado ninguna acción.",retryable=false},AgentJson.Options);
 using var linked=CancellationTokenSource.CreateLinkedTokenSource(toolCancel,sessionCancel?.Token??new CancellationToken(true));var ct=linked.Token;string request=args.GetProperty("request").GetString()??"";
 string result=await runner.Run(request,userRequest,ct);
 try{using var document=JsonDocument.Parse(result);log.Add("Resultado",document.RootElement.GetProperty("message").GetString()??result);}catch(JsonException){log.Add("Resultado",result);}
 return result;
 }
 return await Dispatcher.InvokeAsync(()=>{
 toolCancel.ThrowIfCancellationRequested();if(!ReferenceEquals(live,expected)||!expected.IsRunning)return "Sesión detenida";
 if(name=="get_context")return Context();
 if(name=="set_mode"){SetMode(args.GetProperty("mode").GetString() switch{"auto"=>ControlMode.Auto,"guide"=>ControlMode.Guide,"mouse"=>ControlMode.Mouse,"pointer_click"=>ControlMode.PointerClick,_=>throw new InvalidOperationException("Modo no válido")});return Context();}
 return "La voz no ejecuta acciones directas: delega la petición literal mediante perform_task";
 });
 }
 void Point(int x,int y,string label){foreach(var o in overlays)o.Clear();var screens=Forms.Screen.AllScreens;for(int i=0;i<screens.Length&&i<overlays.Count;i++)if(screens[i].Bounds.Contains(x,y)){overlays[i].PointAt(x,y,label);break;}}
 void ApplyColor(){foreach(var o in overlays)o.SetColor(settings.Color);}
 void Register(){var h=new WindowInteropHelper(panel).EnsureHandle();Native.UnregisterHotKey(h,1);Native.UnregisterHotKey(h,2);if(!Native.RegisterHotKey(h,2,0x4003,0x1B))SetStatus("Ctrl+Alt+Esc está ocupado. Usa Parar todo.");hotkeyError=Native.RegisterHotKey(h,1,settings.Modifiers|0x4000,settings.HotKey)?"":"Atajo ocupado. Elige otro en Ajustes.";if(hotkeyError!="")SetStatus(hotkeyError);var modifiers=new List<string>();if((settings.Modifiers&2)!=0)modifiers.Add("Ctrl");if((settings.Modifiers&1)!=0)modifiers.Add("Alt");if((settings.Modifiers&4)!=0)modifiers.Add("Shift");modifiers.Add(System.Windows.Input.KeyInterop.KeyFromVirtualKey((int)settings.HotKey).ToString());panel.ShortcutText.Text=string.Join("+",modifiers)+" · iniciar / parar     Ctrl+Alt+Esc · parar todo";}
 void ExportLog(){var dialog=new Microsoft.Win32.SaveFileDialog{FileName=$"Skilly-diagnostico-{DateTime.Now:yyyyMMdd-HHmmss}.json",Filter="Registro JSON (*.json)|*.json|Texto legible (*.txt)|*.txt"};if(dialog.ShowDialog(panel)==true){log.Export(dialog.FileName);SetStatus("Registro exportado. Revísalo y adjúntalo en el chat.");}}
 static void AddButton(Panel panel,string title,Func<Task> action){var button=new Button{Content=title,Margin=new Thickness(0,8,0,0)};button.Click+=async(_,_)=>{try{await action();}catch(Exception e){System.Windows.MessageBox.Show(e.Message,"Skilly");}};panel.Children.Add(button);}
 void QuitAll(){
 if(quitting)return;quitting=true;refresh?.Stop();StopSession();
 // The explicit exit command closes only other Skilly instances in this Windows session.
 var me=System.Diagnostics.Process.GetCurrentProcess();foreach(var p in System.Diagnostics.Process.GetProcessesByName(me.ProcessName))using(p){try{if(LifecyclePolicy.CanCloseOtherInstance(me.Id,me.SessionId,p.Id,p.SessionId,p.MainModule?.FileVersionInfo.ProductName))p.Kill();}catch(Exception e){log.Add("Cierre de instancia",e.Message);}}
 log.Add("Cierre","Cierre completo solicitado; se libera bandeja y recursos");
 try{agent?.Dispose();automation?.Dispose();reasoning?.Dispose();capture.Dispose();tray?.Dispose();Native.UnregisterHotKey(new WindowInteropHelper(panel).Handle,1);Native.UnregisterHotKey(new WindowInteropHelper(panel).Handle,2);log.Dispose();}finally{Shutdown();}
 }
 protected override void OnExit(ExitEventArgs e){agent?.Dispose();automation?.Dispose();reasoning?.Dispose();capture.Dispose();tray?.Dispose();log?.Dispose();if(ownsMutex)singleton?.ReleaseMutex();singleton?.Dispose();base.OnExit(e);}
 void OpenSettings(){var w=new Window{Title="Ajustes · claves locales",Width=540,Height=680,Owner=panel};var p=new StackPanel{Margin=new Thickness(18)};w.Content=new ScrollViewer{Content=p};
 p.Children.Add(new TextBlock{Text="Selección automática: prueba las claves en orden y salta las que fallan.\nLas claves se guardan solo en tu perfil local de Windows.\nNo compartas el archivo settings.json.",TextWrapping=TextWrapping.Wrap});
 var list=new ListBox{Height=150,ItemsSource=settings.Keys};p.Children.Add(list);list.SelectedIndex=settings.Active;
 var name=new TextBox{Text="Mi clave",Margin=new Thickness(0,8,0,0)};p.Children.Add(name);var secret=new PasswordBox{Margin=new Thickness(0,8,0,0)};p.Children.Add(secret);name.IsEnabled=secret.IsEnabled=!(running||busy);
 AddButton(p,"Añadir clave",()=>{if(!running&&!busy&&!string.IsNullOrWhiteSpace(secret.Password)){settings.Keys.Add(new(){Name=name.Text,Secret=secret.Password.Trim()});knownSecrets=knownSecrets.Concat(new[]{secret.Password.Trim()}).Distinct().ToArray();secret.Clear();list.Items.Refresh();settings.Save();}return Task.CompletedTask;});

 AddButton(p,"Eliminar seleccionada",()=>{if(!running&&!busy&&list.SelectedIndex>=0){int deleted=list.SelectedIndex;settings.Keys.RemoveAt(deleted);settings.Active=0;if(settings.PreferredKey==deleted)settings.PreferredKey=-1;else if(settings.PreferredKey>deleted)settings.PreferredKey--;list.Items.Refresh();settings.Save();}return Task.CompletedTask;});
 TextBox Field(string label,string value){p.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,10,0,3)});var t=new TextBox{Text=value};p.Children.Add(t);return t;}
 var language=Field("Idioma",settings.Language);var color=Field("Color del puntero (#RRGGBB)",settings.Color);var model=Field("Modelo de voz Gemini Live",settings.Model);var brain=Field("Modelo del cerebro (Hydrogen: nivel gratuito según proyecto; Carbon/Neon: pago)",settings.ReasoningModel);
 var shortcut=Field("Atajo (pulsa la combinación aquí)",panel.ShortcutText.Text.Split(" · ")[0]);uint mods=settings.Modifiers,key=settings.HotKey;
 shortcut.PreviewKeyDown+=(_,e)=>{e.Handled=true;var k=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;var m=System.Windows.Input.Keyboard.Modifiers;if(k is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt or System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift)return;mods=(uint)(((m&System.Windows.Input.ModifierKeys.Alt)!=0?1:0)|((m&System.Windows.Input.ModifierKeys.Control)!=0?2:0)|((m&System.Windows.Input.ModifierKeys.Shift)!=0?4:0));key=(uint)System.Windows.Input.KeyInterop.VirtualKeyFromKey(k);shortcut.Text=$"{m} + {k}";};
 AddButton(p,"Guardar",()=>{if(running||busy){System.Windows.MessageBox.Show("Para la sesión antes de editar ajustes.");return Task.CompletedTask;}try{_=(System.Windows.Media.Color)ColorConverter.ConvertFromString(color.Text);if(mods==0)throw new Exception("Usa Ctrl, Alt o Mayús en el atajo.");if(mods==3&&key==27)throw new Exception("Ctrl+Alt+Esc está reservado para Parar todo.");settings.Language=language.Text;settings.Color=color.Text;settings.Model=model.Text.Trim().Replace("models/","");settings.ReasoningModel=brain.Text.Trim().Replace("models/","");if(panel.BrainSelect.ItemsSource is List<string> options&&!options.Contains(settings.ReasoningModel)){options.Add(settings.ReasoningModel);panel.BrainSelect.Items.Refresh();}panel.BrainSelect.SelectedItem=settings.ReasoningModel;settings.Modifiers=mods;settings.HotKey=key;settings.Save();ApplyColor();Register();if(hotkeyError.Length>0)throw new Exception(hotkeyError);w.Close();}catch(Exception ex){System.Windows.MessageBox.Show(ex.Message);}return Task.CompletedTask;});var refresh=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};refresh.Tick+=(_,_)=>list.Items.Refresh();refresh.Start();w.Closed+=(_,_)=>refresh.Stop();w.ShowDialog();
 }
}
