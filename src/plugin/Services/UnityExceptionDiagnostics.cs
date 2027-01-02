using UnityEngine;

namespace TeamBonk.Services
{
    /// <summary>Stack traces for the client's stackless NRE storm; empty frames mean native game code. Delete once attributed.</summary>
    internal static class UnityExceptionDiagnostics
    {
        private static bool hooked;

        /// <summary>No log callback: <c>Application.LogCallback</c> differs between stripped-libs and runtime interop (MissingMethodException).</summary>
        internal static void Hook()
        {
            if (hooked)
            {
                return;
            }
            hooked = true;

            Application.SetStackTraceLogType(LogType.Exception, StackTraceLogType.ScriptOnly);
            Application.SetStackTraceLogType(LogType.Error, StackTraceLogType.ScriptOnly);

            // OB-15: stacks only reach Unity's Player.log, not LogOutput.log.
            Plugin.Log.LogInfo(
                "[unity-exc] Stack traces go to Unity's player log, NOT to LogOutput.log. " +
                $"To attribute an exception storm, copy this file: {ResolvePlayerLogPath()}");
        }

        /// <summary>OB-15.</summary>
        internal static string ResolvePlayerLogPath()
        {
            try
            {
                var persistent = Application.persistentDataPath;
                if (!string.IsNullOrEmpty(persistent))
                {
                    return System.IO.Path.Combine(persistent, "Player.log");
                }
            }
            catch
            {
                // Falls through to the documented default below.
            }

            return @"%USERPROFILE%\AppData\LocalLow\Ved\Megabonk\Player.log";
        }
    }
}
