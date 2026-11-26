// Test-only API fixtures. The actual game contracts are checked separately with
// Mono.Cecil. Real Harmony patches the fixture to exercise the plugin callbacks.
#nullable disable
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
namespace BepInEx
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) { } }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public sealed class BepInDependency : Attribute
    {
        public enum DependencyFlags { HardDependency, SoftDependency }
        public BepInDependency(string id) { }
        public BepInDependency(string id, DependencyFlags flags) { }
    }
    public sealed class PluginInfo { public BaseUnityPlugin Instance; }
    public class BaseUnityPlugin
    {
        public Configuration.ConfigFile Config { get; } = new Configuration.ConfigFile();
        public TestLogger Logger { get; } = new TestLogger();
    }
    public sealed class TestLogger
    {
        public List<string> Errors = new List<string>();
        public void LogInfo(object message) { }
        public void LogError(object message) { Errors.Add(message.ToString()); }
    }
}
namespace BepInEx.Bootstrap
{
    public static class Chainloader { public static Dictionary<string, BepInEx.PluginInfo> PluginInfos = new Dictionary<string, BepInEx.PluginInfo>(); }
}
namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T> { public T Value; public ConfigEntry(T value) { Value = value; } }
    public sealed class ConfigDescription { public ConfigDescription(string text, object range) { } }
    public sealed class AcceptableValueRange<T> { public AcceptableValueRange(T min, T max) { } }
    public sealed class ConfigFile
    {
        private Dictionary<string, object> entries = new Dictionary<string, object>();
        public ConfigEntry<T> Bind<T>(string section, string key, T value, object description)
        {
            // BepInEx ConfigDefinition.CheckInvalidConfigChars
            if (key.IndexOfAny(new[] { '=', '\n', '\t', '\\', '"', '\'', '[', ']' }) >= 0)
                throw new ArgumentException("Cannot use any of the following characters in a config definition: = \\n \\t \\ \" ' [ ]");
            if (!entries.TryGetValue(section + "/" + key, out var entry))
                entries.Add(section + "/" + key, entry = new ConfigEntry<T>(value));
            return (ConfigEntry<T>)entry;
        }
        public void Set<T>(string section, string key, T value) { ((ConfigEntry<T>)entries[section + "/" + key]).Value = value; }
        public bool Contains(string section, string key) { return entries.ContainsKey(section + "/" + key); }
    }
}
namespace JsonType
{
    public class LocationSettings { public class Location { public string Id; } }
}
namespace EFT
{
    public class EftGamePlayerOwner { }
    public interface IMatchmakerSession<T> { DateTime GetCurrentLocationTime { get; } }
    // Like EFT: the constructor records Time.realtimeSinceStartup, and Calculate() adds the
    // real seconds elapsed since then, scaled by the time factors.
    public class GameDateTime
    {
        public static float RealtimeSinceStartup;
        private readonly float createdAt = RealtimeSinceStartup;
        public DateTime StatedGameDateTime { get; private set; }
        public DateTime StatedRealDateTime = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);
        public float TimeFactor = 7;
        public float TimeFactorMod = 1;
        public GameDateTime(DateTime time) { StatedGameDateTime = time; }
        public DateTime Calculate() { return StatedGameDateTime.AddSeconds((RealtimeSinceStartup - createdAt) * TimeFactor * TimeFactorMod); }
    }
    public class RaidSettings
    {
        public string LocationId;
        private JsonType.LocationSettings.Location location;
        public JsonType.LocationSettings.Location SelectedLocation
        {
            get => location;
            [MethodImpl(MethodImplOptions.NoInlining)]
            set { location = value; LocationId = value?.Id; }
        }
    }
    public struct TimeAndWeatherSettings
    {
        public bool IsRandomTime;
        // Fika's menu defaults this to -1 (no chosen hour); default(T) mirrors that here.
        private int hourPlusOne;
        public int HourOfDay { get => hourPlusOne - 1; set => hourPlusOne = value + 1; }
    }
    public class GameWorld { public GameDateTime GameDateTime; }
    public class BaseLocalGame<T>
    {
        private DateTime _localDateTime;
        public GameDateTime BackendClock;
        public GameDateTime GameDateTime { get; set; }
        public JsonType.LocationSettings.Location Location { get; set; }
        public GameWorld GameWorld = new GameWorld();
        public GameDateTime SkyClock => TODSkyProvider.Instance.CurrentTime.GameDateTime;
        public DateTime LocalTime => _localDateTime;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void InitWeather(TimeAndWeatherSettings settings)
        {
            _localDateTime = settings.IsRandomTime ? new DateTime(2026, 10, 6, 7, 30, 0, DateTimeKind.Utc) : BackendClock.Calculate();
            if (!settings.IsRandomTime && Location.Id == "factory4_day") _localDateTime = new DateTime(2016, 8, 4, 15, 28, 0);
            if (!settings.IsRandomTime && Location.Id == "factory4_night") _localDateTime = new DateTime(2016, 8, 4, 3, 28, 0);
            GameDateTime = new GameDateTime(_localDateTime);
            GameWorld.GameDateTime = GameDateTime;
            TODSkyProvider.Instance.CurrentTime.GameDateTime = GameDateTime;
        }
    }
}
public sealed class TOD_Time { public EFT.GameDateTime GameDateTime; }
public interface ITODSky { TOD_Time CurrentTime { get; } }
public sealed class TestSky : ITODSky { public TOD_Time CurrentTime { get; } = new TOD_Time(); }
public static class TODSkyProvider { public static ITODSky Instance = new TestSky(); }
namespace EFT.UI.Matchmaker
{
    public sealed class TestSession : EFT.IMatchmakerSession<EFT.RaidSettings>
    {
        public DateTime GetCurrentLocationTime { get; set; }
    }
    public class LocationConditionsPanel
    {
        private EFT.IMatchmakerSession<EFT.RaidSettings> session;
        public DateTime FirstDisplayedTime;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Set(EFT.IMatchmakerSession<EFT.RaidSettings> value, EFT.RaidSettings settings, bool takeFromCurrent)
        {
            session = value;
            FirstDisplayedTime = GetCurrentLocationTime;
        }
        public DateTime GetCurrentLocationTime
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => session.GetCurrentLocationTime;
        }
        public static DateTime FactoryDayTime
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => new DateTime(2016, 8, 4, 15, 28, 0);
        }
        public static DateTime FactoryNightTime
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get => new DateTime(2016, 8, 4, 3, 28, 0);
        }
    }
}
