using System.Runtime.InteropServices;
namespace SkillyWindows;
internal static class Native {
 [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] static extern bool AttachThreadInput(uint first,uint second,bool attach);
 [DllImport("user32.dll")] static extern bool BringWindowToTop(nint hwnd);
 [StructLayout(LayoutKind.Sequential)] struct Message {public nint Window;public uint Id;public nuint WParam;public nint LParam;public uint Time;public int X,Y;public uint Private;}
 [DllImport("user32.dll",EntryPoint="PeekMessageW")] static extern bool PeekMessage(out Message message,nint hwnd,uint min,uint max,uint remove);
 internal static void BringForeground(nint hwnd){
 ShowWindowAsync(hwnd,9);if(SetForegroundWindow(hwnd)&&GetForegroundWindow()==hwnd)return;
 PeekMessage(out _,0,0,0,0);uint current=GetCurrentThreadId(),foreground=GetWindowThreadProcessId(GetForegroundWindow(),out _),target=GetWindowThreadProcessId(hwnd,out _);bool joinedForeground=false,joinedTarget=false;
 try{if(foreground!=0&&foreground!=current)joinedForeground=AttachThreadInput(current,foreground,true);if(target!=0&&target!=current&&target!=foreground)joinedTarget=AttachThreadInput(current,target,true);BringWindowToTop(hwnd);SetForegroundWindow(hwnd);}
 finally{if(joinedTarget)AttachThreadInput(current,target,false);if(joinedForeground)AttachThreadInput(current,foreground,false);}
 }

 [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
 [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
 [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(nint hwnd,int command);
 [DllImport("user32.dll")] internal static extern nint WindowFromPoint(System.Drawing.Point point);
 [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd,uint flags);
 internal static string ForegroundProcess(){try{GetWindowThreadProcessId(GetForegroundWindow(),out var pid);return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName;}catch{return "";}}

 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint hwnd,System.Text.StringBuilder text,int count);
 internal static string ForegroundTitle(){var text=new System.Text.StringBuilder(512);GetWindowText(GetForegroundWindow(),text,text.Capacity);return text.ToString();}
 internal static int WheelDelta(string direction,int steps){if(steps<1||steps>8||direction is not ("up" or "down"))throw new ArgumentException("Desplazamiento inválido: up/down, 1..8 pasos");return (direction=="up"?1:-1)*120*steps;}
 internal static void Scroll(string direction,int steps){var input=new Input{type=0,value=new InputUnion{mouse=new MouseInput{flags=0x800,data=unchecked((uint)WheelDelta(direction,steps))}}};if(SendInput(1,new[]{input},Marshal.SizeOf<Input>())!=1)throw new InvalidOperationException("Windows no permitió el desplazamiento");}

 [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
 [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd,out uint process);
 [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
 [StructLayout(LayoutKind.Sequential)] internal struct KeyboardInput {public ushort vk,scan;public uint flags,time;public nuint extra;}
 internal static Input[] TextInputs(string text){
 var inputs=new List<Input>();
 foreach(char c in text.Replace("\r\n","\n").Replace('\r','\n')){
 inputs.Add(new Input{type=1,value=new InputUnion{keyboard=new KeyboardInput{scan=c,flags=4}}});
 inputs.Add(new Input{type=1,value=new InputUnion{keyboard=new KeyboardInput{scan=c,flags=6}}});
 }
 return inputs.ToArray();
 }
 internal static bool ModifiersDown()=>new[]{0x10,0x11,0x12,0x5B,0x5C}.Any(k=>GetAsyncKeyState(k)<0);
 internal static async Task<int> TypeText(string text,nint target,Func<bool> permitted){
 var inputs=TextInputs(text);int sent=0;
 while(sent<inputs.Length){
 if(!permitted()||GetForegroundWindow()!=target||ModifiersDown())throw new InvalidOperationException($"Escritura detenida después de {sent/2} unidades de texto: cambió el foco, el modo o la sesión, o hay teclas modificadoras pulsadas. No repitas el texto completo automáticamente.");
 int count=Math.Min(64,inputs.Length-sent);
 // Do not yield halfway through a surrogate pair (emoji).
 if(sent+count<inputs.Length&&char.IsHighSurrogate((char)inputs[sent+count-2].value.keyboard.scan))count-=2;
 var batch=inputs.AsSpan(sent,count).ToArray();uint actual=SendInput((uint)batch.Length,batch,Marshal.SizeOf<Input>());
 if(actual!=(uint)batch.Length){if(actual%2==1)SendInput(1,new[]{batch[(int)actual]},Marshal.SizeOf<Input>());throw new InvalidOperationException($"Windows no permitió completar la escritura ({(sent+actual)/2} unidades enviadas). No repitas el texto automáticamente.");}
 sent+=count;await Task.Delay(12);
 }
 return sent/2;
 }
 [DllImport("user32.dll", SetLastError=true)] internal static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] internal static extern bool GetCursorPos(out System.Drawing.Point point);
 [StructLayout(LayoutKind.Sequential)] internal struct MouseInput { public int dx,dy;public uint data,flags,time;public nuint extra; }
 [StructLayout(LayoutKind.Explicit)] internal struct InputUnion { [FieldOffset(0)] public MouseInput mouse; [FieldOffset(0)] public KeyboardInput keyboard; }
 [StructLayout(LayoutKind.Sequential)] internal struct Input { public uint type;public InputUnion value; }
 [DllImport("user32.dll",SetLastError=true)] internal static extern uint SendInput(uint count,Input[] inputs,int size);
 internal static void Click(){
 var inputs=new[]{new Input{type=0,value=new InputUnion{mouse=new MouseInput{flags=2}}},new Input{type=0,value=new InputUnion{mouse=new MouseInput{flags=4}}}};
 if(SendInput(2,inputs,Marshal.SizeOf<Input>())!=2){SendInput(1,new[]{inputs[1]},Marshal.SizeOf<Input>());throw new InvalidOperationException("Windows no permitió el clic. Puede ser una ventana con privilegios superiores.");}
 }

 [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint h,int id,uint mod,uint key);
 [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint h,int id);
 [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] internal static extern nint GetStyle(nint h,int index);
 [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")] internal static extern nint SetStyle(nint h,int index,nint value);
 [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
 [DllImport("user32.dll")] internal static extern bool SetWindowDisplayAffinity(nint h,uint affinity);
 [DllImport("d3d11.dll")] internal static extern int D3D11CreateDevice(nint adapter,int type,nint software,uint flags,nint levels,uint count,uint sdk,out nint device,out uint level,out nint context);
 [DllImport("d3d11.dll")] internal static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi,out nint device);
}
