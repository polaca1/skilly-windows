namespace SkillyWindows;
internal enum ControlMode { Guide, Mouse, PointerClick, Auto }
internal static class ControlPolicy {
 public static bool Allows(ControlMode mode,string action)=> action=="point_at"||
  action=="move_mouse"&&(mode is ControlMode.Mouse or ControlMode.Auto)||(action=="click_at"||action=="type_text"||action=="scroll_at")&&(mode is ControlMode.Mouse or ControlMode.PointerClick or ControlMode.Auto);
 public static bool ValidPoint(double x,double y)=>double.IsFinite(x)&&double.IsFinite(y)&&x>=0&&x<=1000&&y>=0&&y<=1000;
 public static int InitialKey(int preferred,int count)=>preferred>=0&&preferred<count?preferred:0;
 public static int SelectKey(int count,int start,ISet<int> attempted){for(int i=0;i<count;i++){int index=((start+i)%count+count)%count;if(!attempted.Contains(index))return index;}return -1;}
 public static bool ConfigurationError(string s)=>new[]{"NOT_FOUND","unsupported model","not supported","INVALID_ARGUMENT","404","1007"}.Any(x=>s.Contains(x,StringComparison.OrdinalIgnoreCase));
 public static string KeyStatus(string s)=>new[]{"429","RESOURCE_EXHAUSTED","quota"}.Any(x=>s.Contains(x,StringComparison.OrdinalIgnoreCase))?"Cuota agotada":
  new[]{"billing","credit","balance"}.Any(x=>s.Contains(x,StringComparison.OrdinalIgnoreCase))?"Facturación / saldo":
  new[]{"401","403","API_KEY_INVALID","PERMISSION_DENIED","UNAUTHENTICATED"}.Any(x=>s.Contains(x,StringComparison.OrdinalIgnoreCase))?"Clave rechazada":
  ConfigurationError(s)?"Modelo o configuración incompatible":"Conexión fallida";
}
