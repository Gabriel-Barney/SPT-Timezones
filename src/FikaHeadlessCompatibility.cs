using System;
using System.Reflection;
using BepInEx.Bootstrap;
using EFT;
using HarmonyLib;

namespace MainTimezones
{
    // Optional integration with the Fika headless host. No Fika.Headless assembly reference
    // is embedded. These names are validated against Fika.Headless 1.5.3 in tests.
    //
    // The headless host does not run CoopGame or BaseLocalGame.InitWeather. Its HeadlessGame
    // (an AbstractGame) builds the raid clock in HeadlessGame.Create, which then calls
    // DoWeatherThings. That replaces the clock with one shared by the host controller,
    // GameWorld and the sky, before Create raises FikaGameCreatedEvent. HeadlessGameController
    // later sends that controller clock to every joining player.
    internal sealed class FikaHeadlessCompatibility
    {
        public const string PluginId = "com.fika.headless";
        private readonly MethodInfo clockGetter;
        private readonly FieldInfo location;
        public readonly MethodInfo CreateGame;
        public readonly MethodInfo ApplyWeather;
        public readonly string Version;

        private FikaHeadlessCompatibility(Assembly assembly)
        {
            Type headlessGame = assembly.GetType("Fika.Headless.Classes.GameMode.HeadlessGame", true);
            clockGetter = AccessTools.PropertyGetter(headlessGame, "GameDateTime");
            location = AccessTools.Field(headlessGame, "_location");
            ApplyWeather = AccessTools.DeclaredMethod(headlessGame, "DoWeatherThings", new[] { typeof(bool), typeof(bool) });
            foreach (MethodInfo method in headlessGame.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (method.Name != "Create" || method.ReturnType != headlessGame) continue;
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length >= 4
                    && parameters[0].ParameterType == typeof(GameWorld)
                    && parameters[1].ParameterType == typeof(GameDateTime)
                    && parameters[2].ParameterType == typeof(JsonType.LocationSettings.Location)
                    && parameters[3].ParameterType == typeof(TimeAndWeatherSettings))
                {
                    if (CreateGame != null) throw new NotSupportedException("Fika headless exposes more than one matching HeadlessGame.Create.");
                    CreateGame = method;
                }
            }
            if (CreateGame == null
                || ApplyWeather == null || ApplyWeather.IsStatic || ApplyWeather.ReturnType != typeof(void)
                || location == null || location.IsStatic || location.FieldType != typeof(JsonType.LocationSettings.Location)
                || clockGetter == null || clockGetter.IsStatic || clockGetter.ReturnType != typeof(GameDateTime))
                throw new NotSupportedException("This Fika headless version does not expose the expected raid-clock API.");
            Version = assembly.GetName().Version.ToString(3);
        }

        public static FikaHeadlessCompatibility Discover()
        {
            BepInEx.PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue(PluginId, out info) || info.Instance == null) return null;
            return new FikaHeadlessCompatibility(info.Instance.GetType().Assembly);
        }

        public GameDateTime Clock(object headlessGame)
        {
            return headlessGame == null ? null : clockGetter.Invoke(headlessGame, null) as GameDateTime;
        }

        public string LocationId(object headlessGame)
        {
            return (location.GetValue(headlessGame) as JsonType.LocationSettings.Location)?.Id;
        }
    }
}
