using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows.Automation;
using Microsoft.Win32;
namespace SkillyWindows;
// Runs in a disposable MTA helper process. A hung accessibility provider never blocks WPF.
internal sealed class AutomationWorker {
 readonly int parent;int version;
 readonly Dictionary<string,AutomationElement> windows=[];readonly Dictionary<string,AutomationElement> elements=[];
 DesktopObservation? last;
 public AutomationWorker(int parent){this.parent=parent;}
 public static void Run(int parent){
 Console.InputEncoding=System.Text.Encoding.UTF8;Console.OutputEncoding=new System.Text.UTF8Encoding(false);var worker=new AutomationWorker(parent);
 string? line;while((line=Console.ReadLine())!=null){AutomationReply reply;
 try{if(line.Length>64000)throw new ArgumentException("Petición demasiado grande");var command=JsonSerializer.Deserialize<AutomationCommand>(line,AgentJson.Options)??throw new ArgumentException("Petición vacía");reply=worker.Execute(command);}
 catch(Exception e){reply=new("error",e.Message,false);}
 Console.WriteLine(JsonSerializer.Serialize(reply,AgentJson.Options));Console.Out.Flush();
 }
 }
 static Box Bounds(System.Windows.Rect r)=>r.IsEmpty?new(0,0,0,0):new(r.X,r.Y,r.Width,r.Height);
 static string ProcessName(int pid){try{using var p=Process.GetProcessById(pid);return p.ProcessName;}catch{return "";}}
 static string Clip(string? text,int max=200)=>string.IsNullOrEmpty(text)?"":text.Length<=max?text:text[..max];
 AppWindow[] WindowList(){
 windows.Clear();var result=new List<AppWindow>();var foreground=Native.GetForegroundWindow();
 var roots=AutomationElement.RootElement.FindAll(TreeScope.Children,Condition.TrueCondition);
 for(int i=0;i<roots.Count&&result.Count<80;i++){try{var e=roots[i];var c=e.Current;if(c.ProcessId==parent||c.ProcessId==Environment.ProcessId||c.NativeWindowHandle==0||!Native.IsWindowVisible((nint)c.NativeWindowHandle)||string.IsNullOrWhiteSpace(c.Name))continue;
 var process=ProcessName(c.ProcessId);if(process=="explorer"&&c.ControlType!=ControlType.Window)continue;
 string id="w"+((uint)c.NativeWindowHandle).ToString("X",CultureInfo.InvariantCulture);windows[id]=e;
 result.Add(new(id,Clip(c.Name),process,c.ProcessId,(nint)c.NativeWindowHandle==foreground,Bounds(c.BoundingRectangle)));
 }catch(ElementNotAvailableException){}}
 return result.ToArray();
 }
 static string[] Patterns(AutomationElement e){var supported=e.GetSupportedPatterns();return supported.Select(p=>p.ProgrammaticName.Replace("PatternIdentifiers.Pattern","",StringComparison.Ordinal)).ToArray();}
 static bool Has(AutomationElement e,AutomationPattern pattern,out object value)=>e.TryGetCurrentPattern(pattern,out value);
 UiNode ReadNode(AutomationElement e,string id){
 var cache=new CacheRequest{TreeScope=TreeScope.Element};foreach(var property in new[]{AutomationElement.NameProperty,AutomationElement.ControlTypeProperty,AutomationElement.AutomationIdProperty,AutomationElement.IsEnabledProperty,AutomationElement.IsOffscreenProperty,AutomationElement.IsPasswordProperty,AutomationElement.BoundingRectangleProperty})cache.Add(property);
 var cached=e.GetUpdatedCache(cache);var c=cached.Cached;string? value=null;var supported=Patterns(e);string state="";
 if(!c.IsPassword&&Has(e,ValuePattern.Pattern,out var v))value=Clip(((ValuePattern)v).Current.Value,512);
 if(Has(e,TogglePattern.Pattern,out var toggle))state="toggle="+((TogglePattern)toggle).Current.ToggleState;
 if(Has(e,SelectionItemPattern.Pattern,out var item))state+=" selected="+((SelectionItemPattern)item).Current.IsSelected;
 if(Has(e,ScrollPattern.Pattern,out var scroll))state+=$" scroll={((ScrollPattern)scroll).Current.VerticalScrollPercent:F1}";
 return new(id,c.IsPassword?"[campo protegido]":Clip(c.Name),c.ControlType.ProgrammaticName.Replace("ControlType.",""),Clip(c.AutomationId),c.IsEnabled,c.IsOffscreen,c.IsPassword,value,supported,Bounds(c.BoundingRectangle),state);
 }
 DesktopObservation Observe(string? selected){
 var all=WindowList();var target=all.FirstOrDefault(w=>w.Id==selected)??all.FirstOrDefault(w=>w.Foreground)??all.FirstOrDefault();elements.Clear();string snapshot="s"+(++version);var nodes=new List<UiNode>();bool truncated=false;
 if(target!=null&&windows.TryGetValue(target.Id,out var root)){
 var queue=new Queue<(AutomationElement Element,int Depth)>();queue.Enqueue((root,0));int inspected=0;
 while(queue.Count>0&&inspected<650&&nodes.Count<300){var (e,depth)=queue.Dequeue();inspected++;
 try{var node=ReadNode(e,$"{snapshot}:e{inspected}");if(!node.Offscreen&&(!string.IsNullOrWhiteSpace(node.Name)||node.Patterns.Length>0)){nodes.Add(node);elements[node.Id]=e;}
 if(depth<11){var children=e.FindAll(TreeScope.Children,Condition.TrueCondition);for(int i=0;i<children.Count&&i<100;i++)queue.Enqueue((children[i],depth+1));if(children.Count>100)truncated=true;}
 }catch(ElementNotAvailableException){}catch(System.Runtime.InteropServices.COMException){}
 }truncated|=queue.Count>0;
 }
 return last=new(snapshot,all,target?.Id,nodes.ToArray(),Native.ForegroundProcess(),Native.ForegroundTitle(),truncated);
 }
 DesktopObservation ObserveWindows(string? selected){var all=WindowList();elements.Clear();return last=new("s"+(++version),all,all.FirstOrDefault(w=>w.Id==selected)?.Id??all.FirstOrDefault(w=>w.Foreground)?.Id,[],Native.ForegroundProcess(),Native.ForegroundTitle());}
 static string Fingerprint(DesktopObservation observation)=>observation.ForegroundProcess+"|"+observation.ForegroundTitle+"|"+string.Join(";",observation.Elements.Select(n=>$"{n.Name}|{n.Type}|{n.Value}|{n.State}|{n.Enabled}"));
 static bool Activate(AutomationElement root){var handle=(nint)root.Current.NativeWindowHandle;
 Native.BringForeground(handle);try{root.SetFocus();}catch(InvalidOperationException){}
 for(int i=0;i<8;i++){if(Native.GetForegroundWindow()==handle)return true;Thread.Sleep(60);}return false;
 }
 AutomationReply Execute(AutomationCommand command){
 if(command.Operation=="list_windows")return new("observed","Ventanas y procesos leídos",true,ObserveWindows(command.WindowId));
 if(command.Operation=="observe")return new("observed","Estado de Windows leído",true,Observe(command.WindowId));
 if(command.Operation=="open_app")return OpenApp(command.Text??"");
 if(last==null||!windows.TryGetValue(command.WindowId??"",out var root))return new("stale","Ventana no disponible; observa de nuevo",false,Observe(null));
 var window=last.Windows.First(w=>w.Id==command.WindowId);if(root.Current.ProcessId!=window.ProcessId)return new("stale","La ventana cambió de proceso",false,Observe(null));
 if(command.Operation=="activate_window"){
 bool ok=Activate(root);var observation=Observe(window.Id);bool activationVerified=ok&&observation.Windows.Any(w=>w.Id==window.Id&&w.Foreground)&&ApplicationIdentity.Matches(window.Process,observation.ForegroundProcess);
 return new(activationVerified?"verified":"not_verified",activationVerified?$"Ventana activa verificada: {window.Process}.exe · {window.Title}":"Windows no confirmó la activación de la ventana solicitada",activationVerified,observation,window.Bounds);
 }
 if(command.Operation=="move_pointer"){
 if(!window.Bounds.Contains(command.X,command.Y))return new("blocked","El punto está fuera de la ventana objetivo",false,last);
 bool moved=Native.SetCursorPos(command.X,command.Y)&&Native.GetCursorPos(out var cursor)&&cursor.X==command.X&&cursor.Y==command.Y;
 return new(moved?"verified":"not_verified",moved?$"Posición del cursor comprobada: ({command.X},{command.Y}), sin clic":"No se pudo comprobar el movimiento",moved,ObserveWindows(window.Id),new(command.X,command.Y,1,1));
 }
 if(command.Operation=="visual_click")return VisualClick(command,root,window);
 if(command.SnapshotId!=last.SnapshotId||!elements.TryGetValue(command.ElementId??"",out var element))return new("stale","El identificador del control pertenece a una observación anterior; vuelve a observar",false,Observe(window.Id));
 var node=last.Elements.First(n=>n.Id==command.ElementId);var current=element.Current;
 if(Clip(current.Name)!=node.Name&&!node.Password||current.ControlType.ProgrammaticName.Replace("ControlType.","")!=node.Type||Clip(current.AutomationId)!=node.AutomationId)return new("stale","El control cambió de identidad desde la observación. No se envió entrada",false,Observe(window.Id));
 if(current.IsPassword||!current.IsEnabled||current.IsOffscreen)return new("blocked","El control ya no está disponible o está protegido",false,Observe(window.Id));
 if(node.Password)return new("blocked","No se automatizan ni leen campos de contraseña",false,last);
 if(node.Offscreen||!node.Enabled)return new("blocked","Control no visible o deshabilitado",false,last);
 if(command.Operation=="point_element")return new("point",$"Control identificado: {node.Name}",true,last,node.Bounds);
 if(!Activate(root))return new("blocked","La ventana no pudo ponerse en primer plano. No se envió entrada",false,Observe(window.Id));
 if(command.MoveCursor&&node.Bounds.Width>0&&node.Bounds.Height>0)Native.SetCursorPos((int)(node.Bounds.X+node.Bounds.Width/2),(int)(node.Bounds.Y+node.Bounds.Height/2));
 string before=Fingerprint(Observe(window.Id));bool directVerification=false;string message;
 if(command.Operation=="write_element"){
 if(!AgentValidation.ValidText(command.Text))return new("blocked","Texto inválido o mayor de 4000 caracteres",false,last);
 if(Has(element,ValuePattern.Pattern,out var raw)){
 var pattern=(ValuePattern)raw;if(pattern.Current.IsReadOnly)return new("blocked","El campo es de solo lectura",false,last);
 if(Clip(pattern.Current.Value,512)!=node.Value)return new("stale","El texto del campo cambió desde la observación; no se sobrescribe",false,Observe(window.Id));
 var wanted=command.Replace?command.Text!:pattern.Current.Value+command.Text;pattern.SetValue(wanted);directVerification=pattern.Current.Value==wanted;message=directVerification?"Texto del control comprobado tras escribir":"No se pudo comprobar el texto escrito";
 }else if(element.Current.ControlType==ControlType.Edit&&!command.Replace){
 element.SetFocus();if(!element.Current.HasKeyboardFocus)return new("blocked","El campo editable no confirmó el foco",false,last);
 Native.TypeText(command.Text!,Native.GetForegroundWindow(),()=>element.Current.HasKeyboardFocus&&ApplicationIdentity.Matches(window.Process,Native.ForegroundProcess())).GetAwaiter().GetResult();
 if(Has(element,TextPattern.Pattern,out var text))directVerification=((TextPattern)text).DocumentRange.GetText(8000).TrimEnd('\r','\n').EndsWith(command.Text!,StringComparison.Ordinal);
 message=directVerification?"Texto del campo editable comprobado":"Entrada enviada al campo editable enfocado; no se pudo leer el resultado";
 }else return new("unsupported","Este campo no expone edición compatible. No se escribe a ciegas",false,last);
 }else if(command.Operation=="scroll_element"){
 _=Native.WheelDelta(command.Direction??"",command.Steps);AutomationElement? container=element;ScrollPattern? scroll=null;
 for(int i=0;i<10&&container!=null;i++){if(Has(container,ScrollPattern.Pattern,out var raw)){scroll=(ScrollPattern)raw;break;}if(container.Current.NativeWindowHandle==root.Current.NativeWindowHandle)break;container=TreeWalker.ControlViewWalker.GetParent(container);}
 if(scroll!=null&&scroll.Current.VerticallyScrollable){
 double position=scroll.Current.VerticalScrollPercent;for(int i=0;i<command.Steps;i++)scroll.Scroll(ScrollAmount.NoAmount,command.Direction=="down"?ScrollAmount.SmallIncrement:ScrollAmount.SmallDecrement);
 directVerification=Math.Abs(scroll.Current.VerticalScrollPercent-position)>.01;message=directVerification?$"Desplazamiento comprobado: {position:F1}% → {scroll.Current.VerticalScrollPercent:F1}%":"No cambió el desplazamiento (posible límite de la página)";
 }else{
 int px=(int)(node.Bounds.X+node.Bounds.Width/2),py=(int)(node.Bounds.Y+node.Bounds.Height/2);if(!window.Bounds.Contains(px,py))return new("blocked","Área de desplazamiento fuera de la ventana",false,last);
 Native.GetWindowThreadProcessId(Native.WindowFromPoint(new System.Drawing.Point(px,py)),out var hit);if(!ApplicationIdentity.Matches(window.Process,ProcessName((int)hit)))return new("blocked","Otra aplicación cubre el área de desplazamiento",false,last);
 Native.GetCursorPos(out var previous);if(!Native.SetCursorPos(px,py))return new("blocked","No se pudo localizar el área desplazable",false,last);try{Native.Scroll(command.Direction!,command.Steps);}finally{if(command.RestoreCursor)Native.SetCursorPos(previous.X,previous.Y);}message="Rueda enviada al área identificada; comprobación pendiente";
 }
 }else if(command.Operation=="invoke_element"){
 if(Has(element,InvokePattern.Pattern,out var invoke))((InvokePattern)invoke).Invoke();
 else if(Has(element,SelectionItemPattern.Pattern,out var selection)){((SelectionItemPattern)selection).Select();directVerification=((SelectionItemPattern)selection).Current.IsSelected;}
 else if(Has(element,TogglePattern.Pattern,out var toggle)){var p=(TogglePattern)toggle;var old=p.Current.ToggleState;p.Toggle();directVerification=p.Current.ToggleState!=old;}
 else if(Has(element,ExpandCollapsePattern.Pattern,out var expansion)){var p=(ExpandCollapsePattern)expansion;p.Expand();directVerification=p.Current.ExpandCollapseState==ExpandCollapseState.Expanded;}
 else return new("unsupported","El control no tiene patrón de invocación. Puedes usar una localización visual respaldada por la ventana y el proceso",false,last);
 message=$"Acción solicitada al control identificado «{node.Name}»";
 }else return new("unsupported","Operación no admitida",false,last);
 Thread.Sleep(200);var after=Observe(window.Id);bool changed=before!=Fingerprint(after);bool verified=directVerification||((command.Operation is "invoke_element" or "scroll_element")&&changed);
 return new(verified?"verified":"not_verified",message+(verified?"; cambio observado en Windows":"; resultado visual no comprobado, no repitas automáticamente"),verified,after,node.Bounds);
 }
 AutomationReply VisualClick(AutomationCommand command,AutomationElement root,AppWindow window){
 if(!window.Bounds.Contains(command.X,command.Y))return new("blocked","El punto está fuera de la ventana objetivo",false,last);
 if(!Activate(root))return new("blocked","La ventana solicitada no está activa",false,Observe(window.Id));
 var hit=Native.WindowFromPoint(new System.Drawing.Point(command.X,command.Y));Native.GetWindowThreadProcessId(hit,out var pid);
 if(!ApplicationIdentity.Matches(window.Process,ProcessName((int)pid)))return new("blocked","El punto pertenece a otra aplicación. No se hizo clic",false,Observe(window.Id));
 string before=Fingerprint(Observe(window.Id));Native.GetCursorPos(out var previous);if(!Native.SetCursorPos(command.X,command.Y))return new("blocked","No se pudo mover el cursor",false,last);
 try{Native.Click();}finally{if(command.RestoreCursor)Native.SetCursorPos(previous.X,previous.Y);}Thread.Sleep(250);var after=Observe(window.Id);bool changed=before!=Fingerprint(after);
 return new(changed?"verified":"not_verified",changed?"Clic en la aplicación correcta; cambio de interfaz observado":"Clic enviado a la aplicación correcta; no hay cambio comprobado",changed,after,new(command.X,command.Y,1,1));
 }
 AutomationReply OpenApp(string name){
 string? canonical=ApplicationIdentity.Canonical(name);if(canonical==null)return new("unsupported","Aplicación no reconocida. Activa una de las ventanas de la lista; no se ejecutan comandos arbitrarios",false,Observe(null));
 var list=WindowList();var existing=list.FirstOrDefault(w=>ApplicationIdentity.Matches(canonical,w.Process));
 if(existing==null){string? path=InstalledPath(canonical);if(path==null)return new("not_installed",$"No encuentro {canonical} instalado. No abriré otra aplicación en su lugar",false,Observe(null));Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
 for(int i=0;i<40&&existing==null;i++){Thread.Sleep(200);list=WindowList();existing=list.FirstOrDefault(w=>ApplicationIdentity.Matches(canonical,w.Process));}}
 if(existing==null)return new("not_verified","La aplicación no ha creado una ventana identificable. No se asume éxito",false,Observe(null));
 bool activated=Activate(windows[existing.Id]);var observation=ObserveWindows(existing.Id);bool verified=activated&&ApplicationIdentity.NativeFocusVerified(canonical,observation);
 return new(verified?"verified":"not_verified",verified?$"Verificado por Windows: {canonical}.exe está en primer plano":"La aplicación esperada no quedó en primer plano",verified,observation,existing.Bounds);
 }
 static string? InstalledPath(string process){
 string exe=process+".exe";
 foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
 using var root=RegistryKey.OpenBaseKey(hive,view);using var key=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\"+exe);if(key?.GetValue(null) is string path){path=path.Trim().Trim('"');if(System.IO.File.Exists(path)&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return path;}}
 if(process is "notepad" or "explorer"){var path=System.IO.Path.Combine(Environment.GetFolderPath(process=="explorer"?Environment.SpecialFolder.Windows:Environment.SpecialFolder.System),exe);if(System.IO.File.Exists(path))return path;}
 string[] suffixes=process switch{"chrome"=>[@"Google\Chrome\Application\chrome.exe"],"msedge"=>[@"Microsoft\Edge\Application\msedge.exe"],"steam"=>[@"Steam\steam.exe"],"firefox"=>[@"Mozilla Firefox\firefox.exe"],_=>[]};
 foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData})foreach(var suffix in suffixes){var path=System.IO.Path.Combine(Environment.GetFolderPath(folder),suffix);if(System.IO.File.Exists(path))return path;}return null;
 }
}
