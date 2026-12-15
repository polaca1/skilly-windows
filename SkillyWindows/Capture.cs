using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;
namespace SkillyWindows;
internal sealed class Capture : IDisposable {
 readonly CaptureHealth health=new();readonly object gate=new();CancellationTokenSource? active;
 readonly System.Threading.Timer watchdog;System.Drawing.Rectangle bounds;string? displayName;
 int generation;volatile bool sending,disposed;bool configured;DateTime lastDiagnostic;TaskCompletionSource<byte[]>? snapshot;
 public event Action<byte[]>? Image;public event Action<string>? Error;public event Action<string>? Diagnostic;
 public bool Sending {get=>sending;set{if(value==sending)return;sending=value;health.Request(value,DateTimeOffset.UtcNow);Diagnostic?.Invoke(value?"Captura iniciada con la sesión":"Captura de sesión detenida");}}
 public Capture(){watchdog=new(_=>CheckHealth(),null,1000,1000);}
 [ComImport, Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IItemInterop {void CreateForWindow(nint hwnd,ref Guid iid,out nint result);void CreateForMonitor(nint monitor,ref Guid iid,out nint result);}
 [DllImport("user32.dll")] static extern nint MonitorFromPoint(System.Drawing.Point point,uint flags);
 public Task Start(nint hwnd,System.Drawing.Rectangle rectangle,string? name=null){
 if(!GraphicsCaptureSession.IsSupported())throw new NotSupportedException("Captura no compatible con este Windows.");
 lock(gate){if(disposed)throw new ObjectDisposedException(nameof(Capture));snapshot?.TrySetException(new InvalidOperationException("La pantalla compartida ha cambiado"));snapshot=null;bounds=rectangle;displayName=name;configured=true;health.Reset();health.Request(sending,DateTimeOffset.UtcNow);RestartLocked();}return Task.CompletedTask;
 }
 public async Task<byte[]> Snapshot(CancellationToken ct=default){
 TaskCompletionSource<byte[]> request;
 lock(gate){if(disposed||active==null)throw new InvalidOperationException("No hay una pantalla compartida");if(snapshot!=null)request=snapshot;else snapshot=request=new(TaskCreationOptions.RunContinuationsAsynchronously);}
 try{return await request.Task.WaitAsync(TimeSpan.FromSeconds(5),ct);}finally{lock(gate){if(ReferenceEquals(snapshot,request))snapshot=null;}}
 }
 public void Stop(){lock(gate){++generation;CancelQuietly(active);active=null;configured=false;sending=false;health.Reset();snapshot?.TrySetCanceled();snapshot=null;}Diagnostic?.Invoke("Captura detenida: recursos en liberación, sin más imágenes");}
 public void Restart(){lock(gate){if(!configured||disposed)return;health.Reset();health.Request(sending,DateTimeOffset.UtcNow);RestartLocked();}Diagnostic?.Invoke("Captura reiniciada manualmente");}
 static void CancelQuietly(CancellationTokenSource? cts){try{cts?.Cancel();}catch(ObjectDisposedException){}}
 void RestartLocked(){CancelQuietly(active);active=new();int epoch=++generation;var cts=active;_=Task.Run(()=>Run(epoch,cts));}
 void CheckHealth(){string? message=null;lock(gate){if(disposed||active==null)return;switch(health.Check(DateTimeOffset.UtcNow)){
 case CaptureDecision.Restart:message="Captura bloqueada durante 8 s: reinicio automático";RestartLocked();break;
 case CaptureDecision.Failed:message="La captura no se recupera. Pulsa Reiniciar captura o vuelve a compartir pantalla.";CancelQuietly(active);active=null;sending=false;health.Request(false,DateTimeOffset.UtcNow);break;
 }}if(message!=null){Diagnostic?.Invoke(message);Error?.Invoke(message);}}
 async Task Run(int epoch,CancellationTokenSource cts){
 IDirect3DDevice? device=null;Direct3D11CaptureFramePool? pool=null;GraphicsCaptureSession? session=null;Direct3D11CaptureFrame? latest=null;
 var ct=cts.Token;
 try{
 var source=displayName==null?null:System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==displayName);
 if(displayName!=null&&source==null)throw new InvalidOperationException("El monitor compartido se ha desconectado");
 var b=source?.Bounds??bounds;
 var factory=ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");var interop=factory.AsInterface<IItemInterop>();var iid=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
 interop.CreateForMonitor(MonitorFromPoint(new System.Drawing.Point(b.X+b.Width/2,b.Y+b.Height/2),2),ref iid,out var raw);GraphicsCaptureItem item;
 try{item=MarshalInterface<GraphicsCaptureItem>.FromAbi(raw);}finally{Marshal.Release(raw);}
 nint d=0,c=0,dx=0,rt=0;
 try{Marshal.ThrowExceptionForHR(Native.D3D11CreateDevice(0,1,0,0x20,0,0,7,out d,out _,out c));var dxIid=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d,ref dxIid,out dx));Marshal.ThrowExceptionForHR(Native.CreateDirect3D11DeviceFromDXGIDevice(dx,out rt));device=MarshalInterface<IDirect3DDevice>.FromAbi(rt);}
 finally{foreach(var p in new[]{rt,dx,c,d})if(p!=0)Marshal.Release(p);}
 var size=item.Size;pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);session=pool.CreateCaptureSession(item);session.StartCapture();DateTime last=default,nativeActivity=DateTime.UtcNow;
 using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(100));
 while(await timer.WaitForNextTickAsync(ct)){
 // A single worker owns the pool and all frame lifetimes. Drain even while silent.
 for(int i=0;i<4;i++){var next=pool.TryGetNextFrame();if(next==null)break;latest?.Dispose();latest=next;nativeActivity=DateTime.UtcNow;}
 if((sending||snapshot!=null)&&DateTime.UtcNow-nativeActivity>TimeSpan.FromSeconds(15)){
 if(epoch==generation){Diagnostic?.Invoke("Sin fotogramas nuevos durante 15 s: refrescando fuente de captura");lock(gate){if(!disposed&&epoch==generation)RestartLocked();}}return;
 }
 if(latest==null)continue;
 if(latest.ContentSize.Width>0&&latest.ContentSize.Height>0&&(latest.ContentSize.Width!=size.Width||latest.ContentSize.Height!=size.Height)){
 size=latest.ContentSize;latest.Dispose();latest=null;pool.Recreate(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);if(epoch==generation)Diagnostic?.Invoke($"Resolución cambiada a {size.Width}×{size.Height}: buffers recreados");continue;
 }
 if((!sending&&snapshot==null)||DateTime.UtcNow-last<TimeSpan.FromSeconds(1))continue;
 last=DateTime.UtcNow;TaskCompletionSource<byte[]>? encodingRequest;lock(gate)encodingRequest=snapshot;
 using var bitmap=await SoftwareBitmap.CreateCopyFromSurfaceAsync(latest.Surface);
 using var stream=new InMemoryRandomAccessStream();var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId,stream);
 encoder.SetSoftwareBitmap(bitmap);encoder.BitmapTransform.ScaledWidth=(uint)Math.Min(1280,bitmap.PixelWidth);encoder.BitmapTransform.ScaledHeight=(uint)Math.Max(1,bitmap.PixelHeight*(double)encoder.BitmapTransform.ScaledWidth/bitmap.PixelWidth);
 await encoder.FlushAsync();stream.Seek(0);using var reader=new DataReader(stream.GetInputStreamAt(0));await reader.LoadAsync((uint)stream.Size);var bytes=new byte[(int)stream.Size];reader.ReadBytes(bytes);
 if(ct.IsCancellationRequested||epoch!=Volatile.Read(ref generation))continue;
 TaskCompletionSource<byte[]>? request=null;lock(gate){if(encodingRequest!=null&&ReferenceEquals(snapshot,encodingRequest)){request=snapshot;snapshot=null;}}
 health.Frame(DateTimeOffset.UtcNow);if(request!=null)request.TrySetResult(bytes);else if(sending)Image?.Invoke(bytes);
 if(DateTime.UtcNow-lastDiagnostic>TimeSpan.FromSeconds(10)){lastDiagnostic=DateTime.UtcNow;Diagnostic?.Invoke($"Imagen local: {encoder.BitmapTransform.ScaledWidth}×{encoder.BitmapTransform.ScaledHeight}, {bytes.Length} bytes");}
 }
 }catch(OperationCanceledException){}catch(Exception e){if(!ct.IsCancellationRequested&&epoch==generation)Error?.Invoke("Captura: "+e.Message);}
 finally{latest?.Dispose();session?.Dispose();pool?.Dispose();device?.Dispose();cts.Dispose();}
 }
 public void Dispose(){lock(gate){if(disposed)return;disposed=true;watchdog.Dispose();++generation;try{active?.Cancel();}catch(ObjectDisposedException){}active=null;sending=false;snapshot?.TrySetCanceled();snapshot=null;}}
}
