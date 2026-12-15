namespace SkillyWindows;
internal enum CaptureDecision { Wait, Restart, Failed }
internal sealed class CaptureHealth {
 readonly object gate=new();bool requested;DateTimeOffset last;int retries;
 public void Reset(){lock(gate){requested=false;retries=0;last=default;}}
 public void Request(bool value,DateTimeOffset now){lock(gate){if(value&&!requested)last=now;requested=value;}}
 public void Frame(DateTimeOffset now){lock(gate){last=now;retries=0;}}
 public CaptureDecision Check(DateTimeOffset now){lock(gate){if(!requested||now-last<TimeSpan.FromSeconds(8))return CaptureDecision.Wait;last=now;return retries++<3?CaptureDecision.Restart:CaptureDecision.Failed;}}
}
