using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;
namespace SkillyWindows;
internal sealed class Capture : IDisposable {
 IDirect3DDevice? device; Direct3D11CaptureFramePool? pool; GraphicsCaptureSession? session;
 DateTime last; int busy;
 public event Action<byte[]>? Image;
 public event Action<string>? Error;
 public bool Sending {get;set;}
 [ComImport, Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IItemInterop { void CreateForWindow(nint hwnd,ref Guid iid,out nint result); void CreateForMonitor(nint monitor,ref Guid iid,out nint result); }
 [DllImport("user32.dll")] static extern nint MonitorFromPoint(System.Drawing.Point point,uint flags);
 public Task Start(nint hwnd,System.Drawing.Rectangle bounds) {
 if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException("Captura no compatible con este Windows.");
 var factory=ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
 var interop=factory.AsInterface<IItemInterop>();
 var iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
 interop.CreateForMonitor(MonitorFromPoint(new System.Drawing.Point(bounds.X+1,bounds.Y+1),2),ref iid,out var raw);
 GraphicsCaptureItem item;
 try{item=MarshalInterface<GraphicsCaptureItem>.FromAbi(raw);}finally{Marshal.Release(raw);}
 Dispose();
 nint d=0,c=0,dx=0,rt=0;
 try {
 Marshal.ThrowExceptionForHR(Native.D3D11CreateDevice(0,1,0,0x20,0,0,7,out d,out _,out c));
 var dxIid=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d,ref dxIid,out dx));
 Marshal.ThrowExceptionForHR(Native.CreateDirect3D11DeviceFromDXGIDevice(dx,out rt));device=MarshalInterface<IDirect3DDevice>.FromAbi(rt);
 } finally {foreach(var p in new[]{rt,dx,c,d})if(p!=0)Marshal.Release(p);}
 pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,item.Size);
 pool.FrameArrived+=OnFrame;session=pool.CreateCaptureSession(item);session.StartCapture();return Task.CompletedTask;
 }
 async void OnFrame(Direct3D11CaptureFramePool sender,object args) {
 using var frame=sender.TryGetNextFrame();if(frame==null||!Sending||DateTime.UtcNow-last<TimeSpan.FromSeconds(1)||Interlocked.Exchange(ref busy,1)!=0)return;
 last=DateTime.UtcNow;
 try {
 using var bitmap=await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
 using var stream=new InMemoryRandomAccessStream();var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId,stream);
 encoder.SetSoftwareBitmap(bitmap);encoder.BitmapTransform.ScaledWidth=(uint)Math.Min(1280,bitmap.PixelWidth);encoder.BitmapTransform.ScaledHeight=(uint)Math.Max(1,bitmap.PixelHeight*(double)encoder.BitmapTransform.ScaledWidth/bitmap.PixelWidth);
 await encoder.FlushAsync();stream.Seek(0);using var reader=new DataReader(stream.GetInputStreamAt(0));await reader.LoadAsync((uint)stream.Size);var bytes=new byte[(int)stream.Size];reader.ReadBytes(bytes);Image?.Invoke(bytes);
 }catch(Exception e){Error?.Invoke(e.Message);}finally{Volatile.Write(ref busy,0);}
 }
 public void Dispose(){session?.Dispose();pool?.Dispose();device?.Dispose();session=null;pool=null;device=null;}
}
