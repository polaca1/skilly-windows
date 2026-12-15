using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;
namespace SkillyWindows;
public partial class App : System.Windows.Application {
 readonly Settings settings=Settings.Load();readonly Capture capture=new();readonly List<Overlay> overlays=[];
 ConversationLog log=null!;string[] knownSecrets=[];TextBox conversation=null!;TextBlock captureState=null!;DateTime lastPreview;int logDirty;bool showDiagnostics;
 Forms.NotifyIcon? tray;Window panel=null!;TextBlock status=null!;System.Windows.Controls.Image preview=null!;Live? live; bool running,busy;
 Forms.Screen? selectedScreen;string hotkeyError="";ControlMode mode=ControlMode.Auto;ComboBox modeList=null!;TextBlock keyState=null!;bool syncingMode;
 protected override void OnStartup(StartupEventArgs e){base.OnStartup(e);knownSecrets=settings.Keys.Select(k=>k.Secret).ToArray();
 log=new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkillyWindows","Logs"),()=>knownSecrets);
 log.Changed+=()=>Interlocked.Exchange(ref logDirty,1);
 log.Add("Inicio",$"Skilly {ConversationLog.AppVersion}; {Environment.OSVersion}; .NET {Environment.Version}; modelo {settings.Model}");
 foreach(var s in Forms.Screen.AllScreens)log.Add("Monitor",$"{s.DeviceName}: {s.Bounds}; principal={s.Primary}");
 DispatcherUnhandledException+=(_,args)=>{log.Add("Error de interfaz",args.Exception.ToString());System.Windows.MessageBox.Show(args.Exception.Message,"Skilly · Error");args.Handled=true;};BuildPanel();
 foreach(var s in Forms.Screen.AllScreens){var o=new Overlay(s);o.Show();overlays.Add(o);}ApplyColor();
 tray=new(){Icon=System.Drawing.SystemIcons.Information,Text="Skilly Windows",Visible=true,ContextMenuStrip=new()};
 tray.ContextMenuStrip.Items.Add("Abrir",null,(_,_)=>ShowPanel());tray.ContextMenuStrip.Items.Add("Iniciar / parar",null,async(_,_)=>await SafeToggle());tray.ContextMenuStrip.Items.Add("Salir",null,(_,_)=>Quit());tray.DoubleClick+=(_,_)=>ShowPanel();
 capture.Image+=bytes=>{Dispatcher.BeginInvoke(()=>{lastPreview=DateTime.UtcNow;var bitmap=new System.Windows.Media.Imaging.BitmapImage();bitmap.BeginInit();bitmap.StreamSource=new System.IO.MemoryStream(bytes);bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;bitmap.EndInit();bitmap.Freeze();preview.Source=bitmap;});if(live!=null)_=live.Image(bytes);};capture.Error+=s=>{log.Add("Error de captura",s);SetStatus(s);};capture.Diagnostic+=s=>log.Add("Captura",s);
 ShowPanel();Register();
 var refresh=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
 refresh.Tick+=(_,_)=>{keyState.Text=string.Join("\n",settings.Keys.Select((k,i)=>$"{(live?.IsRunning==true&&i==settings.Active?"● ":"")}{k.Name}: {k.Status}"));if(running&&live?.IsRunning!=true){running=false;}
 captureState.Text=!capture.Sending?"Pantalla pausada · se reanuda al hablar":lastPreview==default?"Esperando primera imagen…":$"Captura activa · última imagen hace {(DateTime.UtcNow-lastPreview).TotalSeconds:F0} s";
 if(Interlocked.Exchange(ref logDirty,0)==1){var atEnd=conversation.VerticalOffset>=conversation.ExtentHeight-conversation.ViewportHeight-25;conversation.Text=log.Render(showDiagnostics);if(atEnd)conversation.ScrollToEnd();}
 if(log.LastError is string error)captureState.Text+=" · No se pudo guardar el registro: "+error;};refresh.Start();
 }
 void SetStatus(string s){log.Add("Estado",s);Dispatcher.BeginInvoke(()=>status.Text=s);}
 void ShowPanel(){panel.Show();panel.Activate();}
 void Register(){var h=new WindowInteropHelper(panel).EnsureHandle();Native.UnregisterHotKey(h,1);Native.UnregisterHotKey(h,2);if(!Native.RegisterHotKey(h,2,0x4003,0x1B))SetStatus("Ctrl+Alt+Esc está ocupado. Usa Iniciar / parar para detener la sesión.");hotkeyError=Native.RegisterHotKey(h,1,settings.Modifiers|0x4000,settings.HotKey)?"":"Atajo ocupado. Elige otro en Ajustes.";if(hotkeyError!="")SetStatus(hotkeyError);}
 void BuildPanel(){
 panel=new Window{Title="Skilly Windows 0.4 · Profe",Width=Math.Min(720,SystemParameters.WorkArea.Width-40),Height=Math.Min(940,SystemParameters.WorkArea.Height-40),MinWidth=500,MinHeight=500,WindowStartupLocation=WindowStartupLocation.CenterScreen};
 var root=new StackPanel{Margin=new Thickness(20)};panel.Content=new ScrollViewer{Content=root};
 root.Children.Add(new TextBlock{Text="Tu profe en pantalla",FontSize=26,FontWeight=FontWeights.Bold});
 root.Children.Add(new TextBlock{Text="Selecciona una pantalla completa al compartir. Ctrl+Alt+Espacio inicia o para.\nLa pantalla solo se envía al hablar. Elige cómo puede actuar el profe.\nCtrl+Alt+Esc detiene el control y la sesión.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,12)});
 status=new TextBlock{Text="Preparado. Añade tu clave API en Ajustes.",TextWrapping=TextWrapping.Wrap};root.Children.Add(status);
 root.Children.Add(new TextBlock{Text="Nuestra conversación",FontSize=18,Margin=new Thickness(0,12,0,6)});
 conversation=new TextBox{Height=230,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};root.Children.Add(conversation);
 var details=new CheckBox{Content="Mostrar también acciones, pantalla y errores",Margin=new Thickness(0,6,0,6)};details.Checked+=(_,_)=>{showDiagnostics=true;Interlocked.Exchange(ref logDirty,1);};details.Unchecked+=(_,_)=>{showDiagnostics=false;Interlocked.Exchange(ref logDirty,1);};root.Children.Add(details);
 AddButton(root,"Marcar aquí una respuesta incorrecta",()=>{log.Add("Fallo marcado por el usuario","Revisar la conversación y las acciones inmediatamente anteriores a este momento");SetStatus("Fallo marcado en el registro para revisarlo después.");return Task.CompletedTask;});
 root.Children.Add(new TextBlock{Text="Registro local de texto, acciones y errores. No se envía automáticamente. Expórtalo y adjúntalo en el chat para que podamos revisar los fallos.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gray});
 AddButton(root,"Exportar conversación y diagnóstico",()=>{var dialog=new Microsoft.Win32.SaveFileDialog{FileName=$"Skilly-diagnostico-{DateTime.Now:yyyyMMdd-HHmmss}.json",Filter="Registro JSON (*.json)|*.json|Texto legible (*.txt)|*.txt"};if(dialog.ShowDialog(panel)==true){log.Export(dialog.FileName);SetStatus("Registro exportado. Revísalo y adjúntalo en el chat.");}return Task.CompletedTask;});
 AddButton(root,"Abrir carpeta de registros",()=>{log.Save();System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.GetDirectoryName(log.FilePath)!){UseShellExecute=true});return Task.CompletedTask;});
 modeList=new ComboBox{ItemsSource=new[]{"Solo señalar (sin clics)","Ratón real y escritura","Puntero con clics y escritura","Automático (elige la función según tu petición)"},SelectedIndex=3,Margin=new Thickness(0,12,0,8)};
 modeList.SelectionChanged+=(_,_)=>{if(!syncingMode)SetMode((ControlMode)modeList.SelectedIndex);};root.Children.Add(modeList);
 keyState=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};root.Children.Add(keyState);
 var monitorList=new ComboBox{ItemsSource=Forms.Screen.AllScreens.Select((s,i)=>$"Monitor {i+1} · {s.Bounds.Width}×{s.Bounds.Height} · {s.DeviceName}").ToArray(),SelectedIndex=0};root.Children.Add(monitorList);
 AddButton(root,"1 · Compartir pantalla",async()=>{if(running||busy){SetStatus("Para la sesión antes de cambiar de pantalla.");return;}try{capture.Sending=false;selectedScreen=Forms.Screen.AllScreens[monitorList.SelectedIndex];await capture.Start(new WindowInteropHelper(panel).Handle,selectedScreen.Bounds,selectedScreen.DeviceName);log.Add("Pantalla seleccionada",$"{selectedScreen.DeviceName}: {selectedScreen.Bounds}");SetStatus("Pantalla seleccionada. Vista previa de prueba durante 5 segundos.");capture.Sending=true;await Task.Delay(5000);if(!running)capture.Sending=false;}catch(Exception ex){SetStatus(ex.Message);}});
 AddButton(root,"2 · Iniciar / parar conversación",Toggle);
 AddButton(root,"Reiniciar captura",()=>{capture.Restart();return Task.CompletedTask;});
 AddButton(root,"Probar puntero en todos los monitores",async()=>{foreach(var s in Forms.Screen.AllScreens){Point(s.Bounds.X+s.Bounds.Width/2,s.Bounds.Y+s.Bounds.Height/2,"Puntero de prueba");await Task.Delay(1100);}});
 AddButton(root,"Ajustes y claves API",()=>{OpenSettings();return Task.CompletedTask;});
 preview=new(){Height=190,Stretch=Stretch.Uniform,Margin=new Thickness(0,15,0,5)};root.Children.Add(preview);
 captureState=new TextBlock{Text="Sin captura",TextWrapping=TextWrapping.Wrap};root.Children.Add(captureState);

 panel.Closing+=(_,e)=>{e.Cancel=true;panel.Hide();};
 var source=HwndSource.FromHwnd(new WindowInteropHelper(panel).EnsureHandle());source.AddHook((nint h,int msg,nint wp,nint lp,ref bool handled)=>{if(msg==0x312){if(wp==2)StopSession();else _=SafeToggle();handled=true;}return 0;});
 }
 static void AddButton(Panel panel,string title,Func<Task> action){var b=new Button{Content=title,Padding=new Thickness(10),Margin=new Thickness(0,7,0,0)};b.Click+=async(_,_)=>{try{await action();}catch(Exception e){System.Windows.MessageBox.Show(e.Message,"Skilly");}};panel.Children.Add(b);}
 async Task SafeToggle(){try{await Toggle();}catch(Exception e){SetStatus(e.Message);}}
 void StopSession(){live?.Dispose();live=null;running=false;capture.Sending=false;foreach(var o in overlays)o.Clear();SetStatus("Sesión y control detenidos.");}
 void SetMode(ControlMode value,bool announce=true){mode=value;syncingMode=true;modeList.SelectedIndex=(int)value;syncingMode=false;if(announce)SetStatus("Modo: "+modeList.SelectedItem);}
 async Task<string> HandleTool(Live expected,string name,System.Text.Json.JsonElement args){return await Dispatcher.InvokeAsync(async()=>{
 if(!ReferenceEquals(live,expected)||live?.IsRunning!=true)return "Sesión detenida. No se ejecutó la acción.";
 if(name=="get_mode")return mode switch{ControlMode.Guide=>"guide",ControlMode.Mouse=>"mouse",ControlMode.PointerClick=>"pointer_click",_=>"auto"};
 if(name=="set_mode"){
 var value=args.GetProperty("mode").GetString();
 var next=value switch{"auto"=>ControlMode.Auto,"guide"=>ControlMode.Guide,"mouse"=>ControlMode.Mouse,"pointer_click"=>ControlMode.PointerClick,_=>throw new InvalidOperationException("Modo no válido")};
 SetMode(next);return "Modo cambiado a "+value;
 }
 if(!ControlPolicy.Allows(mode,name))return "Acción bloqueada en el modo actual. El usuario debe pedir explícitamente otro modo.";
 if(selectedScreen==null||!live.HasRecentImage)return "No hay imagen reciente de una pantalla compartida. Pide al usuario que comparta pantalla o hable para actualizarla.";
 if(name=="type_text"){
 var text=args.GetProperty("text").GetString()??"";if(text.Length==0||text.Length>4000||text.Any(c=>char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t'))return "Texto vacío, demasiado largo (máximo 4000) o con caracteres de control no permitidos";
 var target=Native.GetForegroundWindow();Native.GetWindowThreadProcessId(target,out var process);
 if(target==0||process==(uint)Environment.ProcessId)return "Selecciona primero el campo de texto en la aplicación destino, no en Skilly";
 int count=await Native.TypeText(text,target,()=>ReferenceEquals(live,expected)&&expected.IsRunning&&ControlPolicy.Allows(mode,"type_text"));return $"Enviadas {count} unidades UTF-16 al campo activo. No se ha pulsado Enter. Verifica el resultado; la aplicación puede rechazar la entrada.";
 }
 var source=Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==selectedScreen.DeviceName);if(source==null)return "El monitor compartido se ha desconectado";selectedScreen=source;
 var x=args.GetProperty("x").GetDouble();var y=args.GetProperty("y").GetDouble();if(!ControlPolicy.ValidPoint(x,y))return "Coordenadas inválidas";
 var b=selectedScreen.Bounds;int px=b.X+(int)(x/1000*(b.Width-1)),py=b.Y+(int)(y/1000*(b.Height-1));
 string label=args.TryGetProperty("etiqueta",out var t)?t.GetString()??"":"";
 Point(px,py,label);if(name=="point_at")return "Señalado sin hacer clic";
 if(!Native.GetCursorPos(out var previous))return "No se pudo consultar la posición del ratón";
 if(!Native.SetCursorPos(px,py))return "Windows no permitió mover el ratón";
 try{if(name=="click_at")Native.Click();}finally{if(mode==ControlMode.PointerClick)Native.SetCursorPos(previous.X,previous.Y);}
 return name=="click_at"?"Clic izquierdo realizado":"Ratón movido";
 }).Task.Unwrap();}
 async Task Toggle(){if(busy)return;busy=true;try{if(running&&live?.IsRunning==true){StopSession();return;}
 log.FinishTurn();log.Add("Sesión",$"Iniciando; modo {mode}; modelo {settings.Model}; {settings.Keys.Count} claves configuradas");
 live?.Dispose();live=new(settings);live.Diagnostic+=(kind,text)=>log.Add(kind,text);live.Transcript+=log.Transcribe;live.TurnFinished+=log.FinishTurn;live.Status+=SetStatus;live.Speech+=active=>capture.Sending=active;
 var current=live;live.Tool=(name,args)=>HandleTool(current,name,args);
 try{await current.Start();if(ReferenceEquals(live,current)&&current.IsRunning){running=true;SetStatus("Escuchando · Ctrl+Alt+Espacio para parar");}}catch{current.Dispose();if(ReferenceEquals(live,current))live=null;throw;}
 }finally{busy=false;}}
 void Point(int x,int y,string label){foreach(var o in overlays)o.Clear();var screens=Forms.Screen.AllScreens;for(int i=0;i<screens.Length&&i<overlays.Count;i++)if(screens[i].Bounds.Contains(x,y)){overlays[i].PointAt(x,y,label);break;}}
 void ApplyColor(){foreach(var o in overlays)o.SetColor(settings.Color);}
 void OpenSettings(){var w=new Window{Title="Ajustes · claves locales",Width=540,Height=680,Owner=panel};var p=new StackPanel{Margin=new Thickness(18)};w.Content=new ScrollViewer{Content=p};
 p.Children.Add(new TextBlock{Text="Selección automática: prueba las claves en orden y salta las que fallan.\nLas claves se guardan solo en tu perfil local de Windows.\nNo compartas el archivo settings.json.",TextWrapping=TextWrapping.Wrap});
 var list=new ListBox{Height=150,ItemsSource=settings.Keys};p.Children.Add(list);list.SelectedIndex=settings.Active;
 var name=new TextBox{Text="Mi clave",Margin=new Thickness(0,8,0,0)};p.Children.Add(name);var secret=new PasswordBox{Margin=new Thickness(0,8,0,0)};p.Children.Add(secret);name.IsEnabled=secret.IsEnabled=!(running||busy);
 AddButton(p,"Añadir clave",()=>{if(!running&&!busy&&!string.IsNullOrWhiteSpace(secret.Password)){settings.Keys.Add(new(){Name=name.Text,Secret=secret.Password.Trim()});knownSecrets=knownSecrets.Concat(new[]{secret.Password.Trim()}).Distinct().ToArray();secret.Clear();list.Items.Refresh();settings.Save();}return Task.CompletedTask;});

 AddButton(p,"Eliminar seleccionada",()=>{if(!running&&!busy&&list.SelectedIndex>=0){settings.Keys.RemoveAt(list.SelectedIndex);settings.Active=0;list.Items.Refresh();settings.Save();}return Task.CompletedTask;});
 TextBox Field(string label,string value){p.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,10,0,3)});var t=new TextBox{Text=value};p.Children.Add(t);return t;}
 var language=Field("Idioma",settings.Language);var color=Field("Color del puntero (#RRGGBB)",settings.Color);var model=Field("Modelo Gemini Live",settings.Model);
 var shortcut=Field("Atajo (pulsa la combinación aquí)","Ctrl+Alt+Space");uint mods=settings.Modifiers,key=settings.HotKey;
 shortcut.PreviewKeyDown+=(_,e)=>{e.Handled=true;var k=e.Key==System.Windows.Input.Key.System?e.SystemKey:e.Key;var m=System.Windows.Input.Keyboard.Modifiers;if(k is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt or System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift)return;mods=(uint)(((m&System.Windows.Input.ModifierKeys.Alt)!=0?1:0)|((m&System.Windows.Input.ModifierKeys.Control)!=0?2:0)|((m&System.Windows.Input.ModifierKeys.Shift)!=0?4:0));key=(uint)System.Windows.Input.KeyInterop.VirtualKeyFromKey(k);shortcut.Text=$"{m} + {k}";};
 AddButton(p,"Guardar",()=>{if(running||busy){System.Windows.MessageBox.Show("Para la sesión antes de editar ajustes.");return Task.CompletedTask;}try{_=(System.Windows.Media.Color)ColorConverter.ConvertFromString(color.Text);if(mods==0)throw new Exception("Usa Ctrl, Alt o Mayús en el atajo.");settings.Language=language.Text;settings.Color=color.Text;settings.Model=model.Text.Trim().Replace("models/","");settings.Modifiers=mods;settings.HotKey=key;settings.Save();ApplyColor();Register();if(hotkeyError.Length>0)throw new Exception(hotkeyError);w.Close();}catch(Exception ex){System.Windows.MessageBox.Show(ex.Message);}return Task.CompletedTask;});var refresh=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};refresh.Tick+=(_,_)=>list.Items.Refresh();refresh.Start();w.Closed+=(_,_)=>refresh.Stop();w.ShowDialog();
 }
 void Quit(){Native.UnregisterHotKey(new WindowInteropHelper(panel).Handle,1);Native.UnregisterHotKey(new WindowInteropHelper(panel).Handle,2);live?.Dispose();capture.Dispose();tray?.Dispose();log.Add("Cierre","Aplicación cerrada");log.Dispose();Shutdown();}
}
