namespace SkillyWindows;
internal static class LifecyclePolicy {
 public static bool CanCloseOtherInstance(int currentId,int currentSession,int candidateId,int candidateSession,string? productName)=>candidateId!=currentId&&candidateSession==currentSession&&string.Equals(productName,"SkillyWindows",StringComparison.Ordinal);
}
