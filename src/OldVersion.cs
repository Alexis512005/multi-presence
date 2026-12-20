using System.Diagnostics;
using Microsoft.Win32;

namespace MultiPresence;

/// <summary>
/// Remplace l'ancienne appli « F1 24 Rich Presence » : la ferme si elle tourne encore (les deux se disputeraient
/// le port F1 et le profil Discord) et reprend son réglage « Lancer avec Windows ».
/// </summary>
static class OldVersion
{
    public const string MutexName = "Local\\F1-24-RichPresence";
    public const string RunName = "F1 24 Rich Presence";
    static readonly string[] ProcessNames = { "F1-24-RichPresence", "F1-24-RichPresence.old" };

    /// <summary>false = elle tourne encore et l'utilisateur préfère la garder.</summary>
    public static bool Close(Func<bool> confirm) => Close(MutexName, ProcessNames, confirm);

    internal static bool Close(string mutexName, string[] processNames, Func<bool> confirm)
    {
        if (!Running(mutexName)) return true;
        if (!confirm()) return false;
        foreach (var p in processNames.SelectMany(Process.GetProcessesByName))
            using (p)
            {
                try { p.Kill(); p.WaitForExit(5000); }
                catch (Exception e) { AppLog.Write("Fermeture de l'ancienne version : " + e.Message); }
            }
        if (Running(mutexName)) { AppLog.Write("⚠️ L'ancienne version « F1 24 Rich Presence » tourne toujours"); return false; }
        AppLog.Write("Ancienne version « F1 24 Rich Presence » fermée");
        return true;
    }

    static bool Running(string mutexName)
    {
        if (!Mutex.TryOpenExisting(mutexName, out var m)) return false;
        m.Dispose();
        return true;
    }

    /// <summary>L'ancienne entrée de démarrage est remplacée par celle de cette appli.</summary>
    public static void MoveAutoStart(string runKey, string newName, string command)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKey, writable: true);
            if (key?.GetValue(RunName) == null) return;
            key.SetValue(newName, command);
            key.DeleteValue(RunName, false);
            AppLog.Write("« Lancer avec Windows » repris de l'ancienne version");
        }
        catch (Exception e) { AppLog.Write("Lancement avec Windows : " + e.Message); }
    }
}
