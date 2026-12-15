using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Screen=System.Windows.Forms.Screen;
namespace SkillyWindows;
// One HWND per monitor keeps physical pixels and WPF DIPs separate under mixed DPI.
internal sealed class Overlay : Window {
 readonly Canvas canvas=new(); readonly StackPanel marker=new();
 readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(16)};
 readonly Screen screen; double x,y,sx,sy,tx,ty; DateTime started;
 public Overlay(Screen s) {
 screen=s; WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize; AllowsTransparency=true;
 Background=Brushes.Transparent; Topmost=true; ShowInTaskbar=false; ShowActivated=false; Content=canvas;
 marker.Children.Add(new Polygon{Points=new PointCollection{new(0,0),new(9,29),new(15,18),new(28,15)},Fill=Brushes.DeepSkyBlue,Stroke=Brushes.White,StrokeThickness=2});
 marker.Children.Add(new TextBlock{Text="Puntero de prueba",Foreground=Brushes.White,Background=Brushes.DarkSlateGray,Padding=new Thickness(7)});
 canvas.Children.Add(marker); marker.Visibility=Visibility.Hidden;
 SourceInitialized+=(_,_)=>{var h=new WindowInteropHelper(this).Handle; Native.SetStyle(h,-20,Native.GetStyle(h,-20)|0x80000|0x20|0x8000000|0x80); var b=s.Bounds; Native.SetWindowPos(h,new nint(-1),b.X,b.Y,b.Width,b.Height,0x10); Native.SetWindowDisplayAffinity(h,0x11);};
 timer.Tick+=(_,_)=>{double t=Math.Clamp((DateTime.UtcNow-started).TotalSeconds/.75,0,1); double e=1-Math.Pow(1-t,3); x=sx+(tx-sx)*e;y=sy+(ty-sy)*e-Math.Sin(t*Math.PI)*60; Canvas.SetLeft(marker,x);Canvas.SetTop(marker,y);if(t>=1)timer.Stop();};
 }
 public void SetColor(string value){try{((Polygon)marker.Children[0]).Fill=(Brush)new BrushConverter().ConvertFromString(value)!;}catch{}}
 public void PointAt(int px,int py,string label) {
 var transform=PresentationSource.FromVisual(this)!.CompositionTarget.TransformFromDevice;
 var p=transform.Transform(new System.Windows.Point(px-screen.Bounds.X,py-screen.Bounds.Y));
 ((TextBlock)marker.Children[1]).Text=label;
 sx=x;sy=y;tx=p.X;ty=p.Y;started=DateTime.UtcNow;marker.Visibility=Visibility.Visible;timer.Start();
 }
 public void Clear(){timer.Stop();marker.Visibility=Visibility.Hidden;}
}
