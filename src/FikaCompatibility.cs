using System;
using System.Reflection;
using BepInEx.Bootstrap;
using EFT;
using HarmonyLib;

namespace MainTimezones
{
    // Optional integration: no Fika assembly reference is embedded in the plugin.
    // These names are validated against the released Fika 2.4.3 and 2.4.6 binaries in tests.
    internal sealed class FikaCompatibility
    {
        private readonly Type coopGame;
        private readonly MethodInfo isServer;
        private readonly FieldInfo controllerGame;
        private readonly MethodInfo controllerIsServer;
        public readonly MethodInfo ReceiveTime;
        public readonly string Version;

        private FikaCompatibility(Assembly assembly)
        {
            coopGame = RequireType(assembly, "Fika.Core.Main.GameMode.CoopGame");
            Type backend = RequireType(assembly, "Fika.Core.Main.Utils.FikaBackendUtils");
            Type controller = RequireType(assembly, "Fika.Core.Main.GameMode.BaseGameController");
            isServer = AccessTools.PropertyGetter(backend, "IsServer");
            controllerIsServer = AccessTools.PropertyGetter(controller, "IsServer");
            controllerGame = AccessTools.Field(controller, "_abstractGame");
            ReceiveTime = AccessTools.DeclaredMethod(controller, "SetClientTime", new[] { typeof(DateTime), typeof(TimeSpan), typeof(GameDateTime) });
            if (!typeof(BaseLocalGame<EftGamePlayerOwner>).IsAssignableFrom(coopGame)
                || isServer == null || !isServer.IsStatic || isServer.ReturnType != typeof(bool)
                || controllerIsServer == null || controllerIsServer.ReturnType != typeof(bool)
                || controllerGame == null || !controllerGame.FieldType.IsAssignableFrom(coopGame)
                || ReceiveTime == null || ReceiveTime.ReturnType != typeof(void))
                throw new NotSupportedException("This Fika version does not expose the expected raid-clock API.");
            FieldInfo version = RequireType(assembly, "Fika.Core.FikaPlugin").GetField("FikaVersion", BindingFlags.Public | BindingFlags.Static);
            Version = version?.GetRawConstantValue() as string ?? assembly.GetName().Version.ToString();
        }

        public static FikaCompatibility Discover()
        {
            BepInEx.PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue("com.fika.core", out info)) return null;
            if (info.Instance == null) throw new InvalidOperationException("Fika must initialize before Main Timezones.");
            return new FikaCompatibility(info.Instance.GetType().Assembly);
        }

        private static Type RequireType(Assembly assembly, string name)
        {
            return assembly.GetType(name, true);
        }

        public bool MayShift(BaseLocalGame<EftGamePlayerOwner> game)
        {
            // Fika sets its host/client role before CoopGame calls InitWeather.
            // Headless hosts use the same IsServer API as player-hosted raids.
            return !coopGame.IsInstanceOfType(game) || (bool)isServer.Invoke(null, null);
        }

        public bool IsCoopGame(BaseLocalGame<EftGamePlayerOwner> game)
        {
            return coopGame.IsInstanceOfType(game);
        }

        public BaseLocalGame<EftGamePlayerOwner> ReceivingGame(object controller)
        {
            if ((bool)controllerIsServer.Invoke(controller, null)) return null;
            object game = controllerGame.GetValue(controller);
            return coopGame.IsInstanceOfType(game) ? (BaseLocalGame<EftGamePlayerOwner>)game : null;
        }
    }
}
