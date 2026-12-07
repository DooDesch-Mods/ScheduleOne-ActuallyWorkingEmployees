using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using DooDesch.Compat;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppScheduleOne.Networking;   // Lobby, ILobbyService

namespace ActuallyWorkingEmployees.Networking
{
    /// <summary>
    /// Lobby key access that works on game 0.4.7 and 0.4.8.
    ///
    /// 0.4.7: <c>Lobby.SetLobbyData</c> and <c>ILobbyService.GetLobbyData/SetLobbyData</c>.
    /// 0.4.8: both are gone from Lobby and from the interface; only the Steam implementation (SteamLobbyService) still
    /// has them. So the members are looked up by name on the lobby, then on the service object, then on the service
    /// cast to SteamLobbyService. Failures throw so the caller logs them.
    /// </summary>
    internal static class LobbyAccess
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly string[] SetName = { "SetLobbyData" };
        private static readonly string[] GetName = { "GetLobbyData" };

        internal static void SetData(Lobby lobby, string key, string value)
        {
            Resolve(lobby, SetName, 2, out object target, out MethodInfo m);
            Invoke(m, target, key, value);
        }

        /// <summary>The key's value; null when the game returns none.</summary>
        internal static string GetData(Lobby lobby, string key)
        {
            Resolve(lobby, GetName, 1, out object target, out MethodInfo m);
            return Invoke(m, target, key) as string;
        }

        private static void Resolve(Lobby lobby, string[] names, int paramCount, out object target, out MethodInfo method)
        {
            target = lobby;
            method = GameCompat.FindMethod(lobby.GetType(), names, paramCount, Inst);
            if (method != null) return;

            ILobbyService svc = lobby._lobbyService;
            if (svc == null) throw new InvalidOperationException("the lobby has no lobby service");
            target = svc;
            method = GameCompat.FindMethod(svc.GetType(), names, paramCount, Inst);
            if (method != null) return;

            Type steam = GameCompat.FindType("Il2CppScheduleOne.Networking.SteamLobbyService");
            if (steam == null) throw new MissingMethodException("no " + names[0] + " on Lobby or ILobbyService, and no SteamLobbyService type");
            target = typeof(Il2CppObjectBase).GetMethod("TryCast")?.MakeGenericMethod(steam).Invoke(svc, null);
            if (target == null) throw new InvalidOperationException("the lobby service is not a SteamLobbyService (" + svc.GetType().Name + ")");
            method = GameCompat.FindMethod(steam, names, paramCount, Inst);
            if (method == null) throw new MissingMethodException("no " + names[0] + " on Lobby, ILobbyService or SteamLobbyService");
        }

        private static object Invoke(MethodInfo m, object target, params object[] args)
        {
            try { return m.Invoke(target, args); }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                return null;
            }
        }
    }
}
