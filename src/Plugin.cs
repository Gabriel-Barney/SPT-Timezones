using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using EFT;
using EFT.UI.Matchmaker;
using HarmonyLib;

namespace MainTimezones
{
    [BepInPlugin(Id, "Main Timezones", "1.2.0")]
    [BepInDependency("com.SPT.core")]
    [BepInDependency("com.fika.core", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(FikaHeadlessCompatibility.PluginId, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "local.main.timezones";
        // Fika's own marker for "no start hour chosen" (CoopGame.Create and HeadlessGame.Create).
        private const int NoCustomHour = -1;
        private static Plugin instance;
        private Harmony harmony;
        private ConfigEntry<bool> modEnabled;
        private ConfigEntry<bool> respectRandomTime;
        private ConfigEntry<bool> respectCustomHour;
        private ConfigEntry<double> customMapDefault;
        private readonly Dictionary<string, ConfigEntry<double>> offsets = new Dictionary<string, ConfigEntry<double>>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> rejectedMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly ConditionalWeakTable<LocationConditionsPanel, RaidSettings> panels = new ConditionalWeakTable<LocationConditionsPanel, RaidSettings>();
        private readonly ClockShifts<GameDateTime> clocks = new ClockShifts<GameDateTime>();
        private FieldInfo statedTime;
        private FikaCompatibility fika;
        private FikaHeadlessCompatibility headless;
        // HeadlessGame.Create's settings, kept for DoWeatherThings, which Create calls.
        private TimeAndWeatherSettings? headlessSettings;

        private void Awake()
        {
            instance = this;
            modEnabled = Config.Bind("General", "Enabled", true, "Use separate map time zones. Changes affect the next raid; an active raid keeps its clock.");
            respectRandomTime = Config.Bind("General", "Respect random time", true, "Leave the game's random-time option unchanged. When false, shift random raid times too.");
            respectCustomHour = Config.Bind("General", "Respect custom start hour", true, "Fika only: leave a raid start hour chosen in Fika's raid settings unchanged. When false, shift a chosen hour by the map offset too.");
            customMapDefault = Config.Bind("General", "New map default offset hours", 0d,
                new ConfigDescription("Starting offset for newly discovered custom maps. Each discovered map gets its own editable entry.", new AcceptableValueRange<double>(-23.99, 23.99)));
            foreach (MapDefault map in MapDefaults.All) BindMap(map.Id, map.Hours, map.Name);

            harmony = new Harmony(Id);
            try
            {
                // Validate every required member before enabling any patch.
                Type localGame = typeof(BaseLocalGame<EftGamePlayerOwner>);
                statedTime = RequireField(typeof(GameDateTime), "<StatedGameDateTime>k__BackingField", typeof(DateTime));
                MethodInfo initWeather = RequireMethod(localGame, "InitWeather", new[] { typeof(TimeAndWeatherSettings) });
                MethodInfo panelSet = RequireMethod(typeof(LocationConditionsPanel), "Set", new[] { typeof(IMatchmakerSession<RaidSettings>), typeof(RaidSettings), typeof(bool) });
                MethodInfo panelTime = RequireGetter(typeof(LocationConditionsPanel), "GetCurrentLocationTime");
                MethodInfo dayTime = RequireGetter(typeof(LocationConditionsPanel), "FactoryDayTime");
                MethodInfo nightTime = RequireGetter(typeof(LocationConditionsPanel), "FactoryNightTime");
                MethodInfo selectedMap = RequireMethod(typeof(RaidSettings), "set_SelectedLocation", new[] { typeof(JsonType.LocationSettings.Location) });
                fika = FikaCompatibility.Discover();

                Patch(initWeather, nameof(AfterInitWeather), false);
                Patch(panelSet, nameof(BeforePanelSet), true);
                Patch(panelTime, nameof(AfterPanelTime), false);
                Patch(dayTime, nameof(AfterFactoryDayTime), false);
                Patch(nightTime, nameof(AfterFactoryNightTime), false);
                Patch(selectedMap, nameof(AfterSelectedMap), false);
                if (fika != null)
                {
                    Patch(fika.ReceiveTime, nameof(AfterFikaClientTime), false);
                    Logger.LogInfo("Fika " + fika.Version + " detected: only the raid host applies offsets; clients use the host's synchronized clock.");
                    EnableHeadless();
                }
                Logger.LogInfo("Main Timezones 1.2.0 loaded for SPT 4.1.6. Map offsets are available in the F12 configuration menu.");
            }
            catch (Exception ex)
            {
                harmony.UnpatchSelf();
                Logger.LogError("Main Timezones could not enable its patches. Vanilla time remains active. " + ex);
            }
        }

        // A headless API mismatch only disables headless-hosted offsets. Player-hosted
        // Fika raids and single-player raids keep working.
        private void EnableHeadless()
        {
            try
            {
                headless = FikaHeadlessCompatibility.Discover();
                if (headless == null) return;
                Patch(headless.CreateGame, nameof(BeforeHeadlessGameCreate), true);
                Patch(headless.ApplyWeather, nameof(AfterHeadlessWeather), false);
                Logger.LogInfo("Fika headless " + headless.Version + " detected: headless-hosted raids use this installation's map offsets.");
            }
            catch (Exception ex)
            {
                // A leftover Create prefix only records settings; nothing reads them now.
                headless = null;
                Logger.LogError("Fika headless was detected but its raid-clock API is not recognized. Headless-hosted raids keep vanilla time. " + ex);
            }
        }

        private void OnDestroy()
        {
            harmony?.UnpatchSelf();
            if (ReferenceEquals(instance, this)) instance = null;
        }

        private void Patch(MethodInfo target, string handler, bool prefix)
        {
            var patch = new HarmonyMethod(typeof(Plugin).GetMethod(handler, BindingFlags.Static | BindingFlags.NonPublic)) { priority = Priority.Last };
            if (prefix) harmony.Patch(target, prefix: patch); else harmony.Patch(target, postfix: patch);
        }

        private static FieldInfo RequireField(Type type, string name, Type fieldType)
        {
            FieldInfo field = AccessTools.Field(type, name);
            if (field == null || field.FieldType != fieldType) throw new MissingFieldException(type.FullName, name);
            return field;
        }

        private static MethodInfo RequireMethod(Type type, string name, Type[] parameters)
        {
            MethodInfo method = AccessTools.Method(type, name, parameters);
            if (method == null) throw new MissingMethodException(type.FullName, name);
            return method;
        }

        private static MethodInfo RequireGetter(Type type, string property)
        {
            MethodInfo method = AccessTools.PropertyGetter(type, property);
            if (method == null || method.ReturnType != typeof(DateTime)) throw new MissingMethodException(type.FullName, "get_" + property);
            return method;
        }

        // Returns null when BepInEx rejects the map ID as a config key (for example a custom
        // map ID containing '=' or '['). That map then keeps vanilla time instead of throwing
        // inside the menu and raid patches.
        private ConfigEntry<double> BindMap(string id, double hours, string name)
        {
            id = MapDefaults.CanonicalId(id);
            lock (offsets)
            {
                ConfigEntry<double> entry;
                if (offsets.TryGetValue(id, out entry)) return entry;
                if (rejectedMaps.Contains(id)) return null;
                try
                {
                    entry = Config.Bind("Map offsets (hours)", id, hours,
                        new ConfigDescription(name + ": hours ahead of (+) or behind (-) SPT's normal clock. Fractions work: 1.5 = 1 hour 30 minutes. Changes apply to the next raid.",
                            new AcceptableValueRange<double>(-23.99, 23.99)));
                }
                catch (ArgumentException ex)
                {
                    rejectedMaps.Add(id);
                    Logger.LogError("Map ID '" + id + "' cannot be stored as a config entry, so it keeps vanilla time. " + ex.Message);
                    return null;
                }
                offsets.Add(id, entry);
                return entry;
            }
        }

        private double Offset(string id)
        {
            id = MapDefaults.CanonicalId(id);
            if (id.Length == 0 || id == "hideout") return 0;
            ConfigEntry<double> entry = BindMap(id, MapDefaults.Normalize(customMapDefault.Value), "Custom map " + id);
            return entry == null ? 0 : MapDefaults.Normalize(entry.Value);
        }

        private bool SkipsChosenTime(TimeAndWeatherSettings settings, bool fikaGame)
        {
            if (respectRandomTime.Value && settings.IsRandomTime) return true;
            // Vanilla SPT ignores HourOfDay, so it only means a chosen hour inside Fika.
            return fikaGame && respectCustomHour.Value && settings.HourOfDay != NoCustomHour;
        }

        private static void AfterSelectedMap(JsonType.LocationSettings.Location __0)
        {
            if (instance != null && __0 != null) instance.Offset(__0.Id);
        }

        private static void BeforePanelSet(LocationConditionsPanel __instance, RaidSettings __1)
        {
            if (instance == null) return;
            instance.panels.Remove(__instance);
            if (__1 != null) instance.panels.Add(__instance, __1);
        }

        private static void AfterPanelTime(LocationConditionsPanel __instance, ref DateTime __result)
        {
            if (instance == null || !instance.modEnabled.Value) return;
            RaidSettings settings;
            if (instance.panels.TryGetValue(__instance, out settings))
                __result = MapDefaults.Shift(__result, instance.Offset(settings.SelectedLocation?.Id ?? settings.LocationId));
        }

        private static void AfterFactoryDayTime(ref DateTime __result)
        {
            if (instance != null && instance.modEnabled.Value) __result = MapDefaults.Shift(__result, instance.Offset("factory4_day"));
        }

        private static void AfterFactoryNightTime(ref DateTime __result)
        {
            if (instance != null && instance.modEnabled.Value) __result = MapDefaults.Shift(__result, instance.Offset("factory4_night"));
        }

        private static void AfterInitWeather(BaseLocalGame<EftGamePlayerOwner> __instance, TimeAndWeatherSettings __0)
        {
            if (instance == null || !instance.modEnabled.Value) return;
            // A joining client must never apply its local settings to a coop clock.
            // Fika's existing InformationPacket already carries the host's shifted base.
            if (instance.fika != null && !instance.fika.MayShift(__instance)) return;
            if (instance.SkipsChosenTime(__0, instance.fika != null && instance.fika.IsCoopGame(__instance))) return;
            string id = __instance.Location?.Id;
            if (string.IsNullOrWhiteSpace(id) || MapDefaults.CanonicalId(id) == "hideout") return;
            // Never modify the backend session clock. InitWeather creates a fresh raid clock
            // and shares it with GameWorld, the sky, watches and bots.
            GameDateTime clock = __instance.GameDateTime;
            if (clock == null) return;
            try
            {
                double hours = instance.Offset(id);
                if (instance.ShiftStated(clock, hours))
                    instance.Logger.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "Map {0}: {1:+0.##;-0.##;0} hours; local raid time {2:HH:mm:ss}.", id, hours, clock.Calculate()));
            }
            catch (Exception ex)
            {
                instance.Logger.LogError("Could not shift the raid clock for " + id + ": " + ex);
            }
        }

        private static void BeforeHeadlessGameCreate(TimeAndWeatherSettings __3)
        {
            if (instance != null) instance.headlessSettings = __3;
        }

        // DoWeatherThings builds the final headless clock and shares it with the host
        // controller, GameWorld and the sky. Shifting it here, still inside HeadlessGame.Create,
        // happens before Fika raises FikaGameCreatedEvent, as on a player host. Joining
        // players receive this clock from HeadlessGameController.
        private static void AfterHeadlessWeather(object __instance, bool __0)
        {
            if (instance == null || instance.headless == null || __instance == null) return;
            TimeAndWeatherSettings? created = instance.headlessSettings;
            instance.headlessSettings = null;
            if (!instance.modEnabled.Value) return;
            TimeAndWeatherSettings settings = created ?? new TimeAndWeatherSettings { HourOfDay = NoCustomHour };
            settings.IsRandomTime = __0;
            if (instance.SkipsChosenTime(settings, true)) return;
            string id = null;
            try
            {
                id = instance.headless.LocationId(__instance);
                if (string.IsNullOrWhiteSpace(id) || MapDefaults.CanonicalId(id) == "hideout") return;
                GameDateTime clock = instance.headless.Clock(__instance);
                if (clock == null) return;
                double hours = instance.Offset(id);
                if (instance.ShiftStated(clock, hours))
                    instance.Logger.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "Map {0}: {1:+0.##;-0.##;0} hours; headless raid time {2:HH:mm:ss}.", id, hours, clock.Calculate()));
            }
            catch (Exception ex)
            {
                instance.Logger.LogError("Could not shift the headless raid clock for " + id + ": " + ex);
            }
        }

        private bool ShiftStated(GameDateTime clock, double hours)
        {
            return clocks.ApplyOnce(clock, hours, shift =>
                statedTime.SetValue(clock, MapDefaults.Shift((DateTime)statedTime.GetValue(clock), shift)));
        }

        private static void AfterFikaClientTime(object __instance)
        {
            if (instance == null || instance.fika == null) return;
            try
            {
                BaseLocalGame<EftGamePlayerOwner> game = instance.fika.ReceivingGame(__instance);
                if (game == null || game.GameDateTime == null) return;
                // Fika keeps only the first host clock it receives (_timeSet) and assigns it to
                // the game and GameWorld, but not the sky. Later InformationPackets build newer,
                // lagging copies that Fika ignores, so bind the sky to the accepted clock rather
                // than the packet's. The accepted clock already contains the offset.
                TOD_Time skyTime = TODSkyProvider.Instance?.CurrentTime;
                if (skyTime == null || ReferenceEquals(skyTime.GameDateTime, game.GameDateTime)) return;
                skyTime.GameDateTime = game.GameDateTime;
                instance.Logger.LogInfo("Fika host clock received for " + game.Location?.Id + "; world and sky use host time.");
            }
            catch (Exception ex)
            {
                instance.Logger.LogError("Could not bind the synchronized Fika clock: " + ex);
            }
        }
    }
}
