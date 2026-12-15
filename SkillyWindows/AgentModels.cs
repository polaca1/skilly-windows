using System.Text.Json;
using System.Text.RegularExpressions;
namespace SkillyWindows;
internal static class AgentJson {public static readonly JsonSerializerOptions Options=new(JsonSerializerDefaults.Web){WriteIndented=false};}
internal sealed record Box(double X,double Y,double Width,double Height){public bool Contains(double x,double y)=>Width>0&&Height>0&&x>=X&&x<X+Width&&y>=Y&&y<Y+Height;}
internal sealed record AppWindow(string Id,string Title,string Process,int ProcessId,bool Foreground,Box Bounds);
internal sealed record UiNode(string Id,string Name,string Type,string AutomationId,bool Enabled,bool Offscreen,bool Password,string? Value,string[] Patterns,Box Bounds,string State="");
internal sealed record DesktopObservation(string SnapshotId,AppWindow[] Windows,string? WindowId,UiNode[] Elements,string ForegroundProcess,string ForegroundTitle,bool Truncated=false);
internal sealed record AutomationCommand(string Operation,string? WindowId=null,string? SnapshotId=null,string? ElementId=null,string? Text=null,bool Replace=false,string? Direction=null,int Steps=3,int X=0,int Y=0,bool RestoreCursor=false,bool MoveCursor=false);
internal sealed record AutomationReply(string Status,string Message,bool Verified,DesktopObservation? Observation=null,Box? Target=null);
internal sealed record AgentDecision(string Action,string Message,string? WindowId=null,string? ElementId=null,string? App=null,string? Text=null,bool Replace=false,string? Direction=null,int Steps=3,double X=0,double Y=0,string? EvidenceElementId=null);
internal interface IDesktopAutomation {Task<AutomationReply> Execute(AutomationCommand command,CancellationToken ct);void Stop();}
internal interface IReasoningModel {Task<AgentDecision> Decide(string request,ControlMode mode,DesktopObservation observation,IReadOnlyList<string> history,byte[]? image,CancellationToken ct);}
internal static class ApplicationIdentity {
 static readonly (string Process,string[] Aliases)[] Known=[("chrome",["chrome","google chrome"]),("steam",["steam"]),("msedge",["edge","microsoft edge"]),("explorer",["explorador","explorador de archivos","file explorer"]),("notepad",["bloc de notas","notepad"]),("firefox",["firefox"])];
 public static string? Canonical(string? value){if(string.IsNullOrWhiteSpace(value))return null;var clean=value.Trim().ToLowerInvariant();if(clean.EndsWith(".exe"))clean=clean[..^4];foreach(var (process,aliases) in Known)if(clean==process||aliases.Contains(clean))return process;return null;}
 public static string? ExplicitTarget(string request){var found=Known.Where(k=>k.Aliases.Any(a=>Regex.IsMatch(request,@"(?<!\p{L})"+Regex.Escape(a)+@"(?!\p{L})",RegexOptions.IgnoreCase))).Select(k=>k.Process).Distinct().ToArray();return found.Length==1?found[0]:null;}
 public static bool Matches(string? expected,string actual){var process=actual.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?actual[..^4]:actual;return expected==null||string.Equals(expected,process,StringComparison.OrdinalIgnoreCase)||(expected=="steam"&&process.Equals("steamwebhelper",StringComparison.OrdinalIgnoreCase));}
 public static bool AllowsWindow(string? expected,AppWindow? window)=>window!=null&&Matches(expected,window.Process);
 public static bool NativeFocusVerified(string expected,DesktopObservation observation)=>Matches(expected,observation.ForegroundProcess);
}
internal static class AgentValidation {
 public static bool Mutating(string action)=>action is "activate_window" or "open_app" or "invoke_element" or "write_element" or "scroll_element" or "visual_click" or "move_pointer";
 public static bool Supported(string action)=>action is "observe" or "activate_window" or "open_app" or "invoke_element" or "write_element" or "scroll_element" or "point_element" or "visual_click" or "move_pointer" or "done" or "ask";
 public static bool ValidText(string? text)=>!string.IsNullOrEmpty(text)&&text.Length<=4000&&!text.Any(c=>char.IsControl(c)&&c!='\r'&&c!='\n'&&c!='\t');
 public static UiNode? CurrentElement(DesktopObservation observation,string? id)=>observation.Elements.FirstOrDefault(e=>e.Id==id);
}
