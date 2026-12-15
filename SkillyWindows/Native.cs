using System.Runtime.InteropServices;
namespace SkillyWindows;
internal static class Native {
 [DllImport("user32.dll", SetLastError=true)] internal static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] internal static extern bool GetCursorPos(out System.Drawing.Point point);
 [StructLayout(LayoutKind.Sequential)] internal struct MouseInput { public int dx,dy;public uint data,flags,time;public nuint extra; }
 [StructLayout(LayoutKind.Explicit)] internal struct InputUnion { [FieldOffset(0)] public MouseInput mouse; }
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
