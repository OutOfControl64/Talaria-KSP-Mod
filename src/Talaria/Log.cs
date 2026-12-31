namespace Talaria {

// Everything the mod logs carries this prefix, so that nothing in KSP.log can
// be mistaken for a Principia message.
internal static class Log {
  private const string prefix = "[Talaria] ";

  public static void Info(string message) =>
      UnityEngine.Debug.Log(prefix + message);

  public static void Warning(string message) =>
      UnityEngine.Debug.LogWarning(prefix + message);

  public static void Error(string message) =>
      UnityEngine.Debug.LogError(prefix + message);
}

}  // namespace Talaria
