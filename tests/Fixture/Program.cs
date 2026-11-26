using System;
using MainTimezones;

int checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAILED: " + description);
    checks++;
}
DateTime reference = new DateTime(2026, 10, 6, 23, 45, 0, DateTimeKind.Utc);
var livePlugin = new Plugin();
var lifecycleFlags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
typeof(Plugin).GetMethod("Awake", lifecycleFlags)!.Invoke(livePlugin, null);
Check(livePlugin.Logger.Errors.Count == 0, "real Harmony enables every plugin patch on the API fixture: " + string.Join("\n", livePlugin.Logger.Errors));
var session = new EFT.UI.Matchmaker.TestSession { GetCurrentLocationTime = reference };
var settings = new EFT.RaidSettings { SelectedLocation = new JsonType.LocationSettings.Location { Id = "Woods" } };
var fixturePanel = new EFT.UI.Matchmaker.LocationConditionsPanel();
fixturePanel.Set(session, settings, true);
Check(fixturePanel.FirstDisplayedTime == reference.AddHours(2), "panel receives its offset before the first render");
Check(fixturePanel.GetCurrentLocationTime == reference.AddHours(2) && session.GetCurrentLocationTime == reference, "menu display is shifted without mutating the session");
settings.SelectedLocation = new JsonType.LocationSettings.Location { Id = "Shoreline" };
Check(fixturePanel.GetCurrentLocationTime == reference.AddHours(4), "switching maps replaces the menu offset");
settings.SelectedLocation = new JsonType.LocationSettings.Location { Id = "my_custom_map" };
Check(livePlugin.Config.Contains("Map offsets (hours)", "my_custom_map"), "selecting a custom map creates its config entry");
livePlugin.Config.Set("Map offsets (hours)", "my_custom_map", 1.5);
Check(fixturePanel.GetCurrentLocationTime == reference.AddMinutes(90), "custom map entry is used by the menu");
var fixtureBackend = new EFT.GameDateTime(reference);
var fixtureRaid = new EFT.BaseLocalGame<EFT.EftGamePlayerOwner> { BackendClock = fixtureBackend, Location = new JsonType.LocationSettings.Location { Id = "Woods" } };
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == reference.AddHours(2), "actual plugin callback shifts the raid clock");
Check(fixtureRaid.GameWorld.GameDateTime.Calculate() == reference.AddHours(2) && fixtureRaid.SkyClock.Calculate() == reference.AddHours(2), "world and sky share the shifted clock");
Check(fixtureBackend.Calculate() == reference, "actual plugin leaves backend time unchanged");
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == reference.AddHours(2), "reinitializing weather does not accumulate offsets");
fixtureRaid.Location.Id = "Shoreline";
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == reference.AddHours(4), "destination map uses its own zone");
fixtureRaid.Location.Id = "factory4_day";
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == EFT.UI.Matchmaker.LocationConditionsPanel.FactoryDayTime, "Factory day display and raid match");
fixtureRaid.Location.Id = "factory4_night";
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == EFT.UI.Matchmaker.LocationConditionsPanel.FactoryNightTime, "Factory night display and raid match");
fixtureRaid.Location.Id = "Woods";
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings { IsRandomTime = true });
Check(fixtureRaid.GameDateTime.Calculate().Hour == 7, "random time is respected by default");
livePlugin.Config.Set("General", "Respect random time", false);
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings { IsRandomTime = true });
Check(fixtureRaid.GameDateTime.Calculate().Hour == 9, "optional offset of randomized raid time");
livePlugin.Config.Set("General", "Enabled", false);
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == reference && fixturePanel.GetCurrentLocationTime == reference, "disabled mod leaves menu and new raids unchanged");
livePlugin.Config.Set("General", "Enabled", true);
fixtureRaid.Location.Id = "hideout";
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == reference, "hideout is never shifted");
fixtureRaid.Location.Id = "Woods";
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings { HourOfDay = 0 });
Check(fixtureRaid.GameDateTime.Calculate() == reference.AddHours(2), "single-player ignores HourOfDay, as the game does");
Check(livePlugin.Logger.Errors.Count == 0, "no plugin errors in fixture scenarios");
settings.SelectedLocation = new JsonType.LocationSettings.Location { Id = "bad=map" };
Check(fixturePanel.GetCurrentLocationTime == reference, "a map ID BepInEx rejects as a config key keeps vanilla menu time");
fixtureRaid.Location.Id = "bad=map";
fixtureRaid.InitWeather(new EFT.TimeAndWeatherSettings());
Check(fixtureRaid.GameDateTime.Calculate() == reference, "a map ID BepInEx rejects as a config key keeps vanilla raid time");
Check(livePlugin.Logger.Errors.Count == 1, "a rejected map ID is reported once, not on every frame");
typeof(Plugin).GetMethod("OnDestroy", lifecycleFlags)!.Invoke(livePlugin, null);
Check(fixturePanel.GetCurrentLocationTime == reference, "shutdown removes patches");

// Use the Fika API fixture with the real Harmony handlers. The original Fika
// packet wire order and clock assignments are verified against its release DLL.
BepInEx.Bootstrap.Chainloader.PluginInfos.Add("com.fika.core", new BepInEx.PluginInfo { Instance = new Fika.Core.FikaPlugin() });
BepInEx.Bootstrap.Chainloader.PluginInfos.Add("com.fika.headless", new BepInEx.PluginInfo { Instance = new Fika.Headless.FikaHeadlessPlugin() });
var fikaPlugin = new Plugin();
typeof(Plugin).GetMethod("Awake", lifecycleFlags)!.Invoke(fikaPlugin, null);
Check(fikaPlugin.Logger.Errors.Count == 0, "optional Fika adapter enables its patches");
Fika.Core.Main.Utils.FikaBackendUtils.IsServer = true;
fikaPlugin.Config.Set("Map offsets (hours)", "woods", 1.5);
var host = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings());
var hostController = (Fika.Core.Main.GameMode.HostGameController)host.GameController;
Check(host.GameDateTime.Calculate() == reference.AddMinutes(90), "Fika host applies the map offset");
Check(ReferenceEquals(hostController.GameDateTime, host.GameDateTime), "host controller retains the shifted clock that Fika serializes");
Check(fixtureBackend.Calculate() == reference, "Fika host does not alter backend clock");

EFT.GameDateTime WireClock(EFT.GameDateTime clock)
{
    using (var stream = new System.IO.MemoryStream())
    {
        using (var writer = new System.IO.BinaryWriter(stream, System.Text.Encoding.UTF8, true))
        {
            writer.Write(clock.StatedRealDateTime.ToBinary());
            writer.Write(clock.StatedGameDateTime.ToBinary());
            writer.Write(clock.TimeFactor);
            writer.Write(clock.TimeFactorMod);
        }
        stream.Position = 0;
        using (var reader = new System.IO.BinaryReader(stream))
        {
            DateTime real = DateTime.FromBinary(reader.ReadInt64());
            DateTime game = DateTime.FromBinary(reader.ReadInt64());
            return new EFT.GameDateTime(game) { StatedRealDateTime = real, TimeFactor = reader.ReadSingle(), TimeFactorMod = reader.ReadSingle() };
        }
    }
}

var transmittedClock = WireClock(hostController.GameDateTime);
Fika.Core.Main.Utils.FikaBackendUtils.IsServer = false;
fikaPlugin.Config.Set("Map offsets (hours)", "woods", -10d);
var client = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings());
Check(client.GameDateTime.Calculate() == reference, "joining client skips its conflicting local offset");
Check(transmittedClock.StatedGameDateTime == reference.AddMinutes(90), "host offset survives Fika clock wire roundtrip");
DateTime deployTime = new DateTime(2026, 10, 6, 20, 0, 0, DateTimeKind.Utc);
TimeSpan raidDuration = TimeSpan.FromMinutes(45);
client.GameController.SetClientTime(deployTime, raidDuration, transmittedClock);
Check(client.GameDateTime.Calculate() == host.GameDateTime.Calculate(), "host and client raid clocks match despite different configs");
Check(ReferenceEquals(client.GameDateTime, client.GameWorld.GameDateTime) && ReferenceEquals(client.GameDateTime, client.SkyClock), "client sky and world use the same received clock");
Check(client.GameController.GameTime == deployTime && client.GameController.SessionTime == raidDuration, "deployment and raid-duration fields are preserved");
Check(transmittedClock.TimeFactor == host.GameDateTime.TimeFactor && transmittedClock.TimeFactorMod == host.GameDateTime.TimeFactorMod, "host time flow survives synchronization");
client.GameController.SetClientTime(deployTime, raidDuration, transmittedClock);
Check(client.GameDateTime.Calculate() == reference.AddMinutes(90), "duplicate host sync never adds another offset");

// Fika keeps polling InformationPacket while players load. Every reply is a new clock built
// from the host's stated values, so it lags the host; Fika ignores all but the first.
EFT.GameDateTime.RealtimeSinceStartup = 60;
var laterPacket = WireClock(hostController.GameDateTime);
Check(laterPacket.Calculate() < host.GameDateTime.Calculate(), "fixture: a later packet's clock lags the host, as in EFT");
client.GameController.SetClientTime(deployTime, raidDuration, laterPacket);
Check(ReferenceEquals(client.GameDateTime, transmittedClock) && ReferenceEquals(client.SkyClock, transmittedClock), "later host packets never rebind the sky to a lagging copy");
Check(client.SkyClock.Calculate() == host.GameDateTime.Calculate() && client.GameWorld.GameDateTime.Calculate() == host.GameDateTime.Calculate(), "client sky and world stay in step with the host after a minute of polling");
EFT.GameDateTime.RealtimeSinceStartup = 0;

// A reconnect creates a new Fika game and controller, which accept the new host clock.
var reconnectClient = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings());
var reconnectClock = new EFT.GameDateTime(reference.AddMinutes(104)) { TimeFactor = 1, TimeFactorMod = 0.5f };
reconnectClient.GameController.SetClientTime(deployTime, raidDuration, reconnectClock);
Check(ReferenceEquals(reconnectClient.GameDateTime, reconnectClock) && ReferenceEquals(reconnectClient.SkyClock, reconnectClock), "reconnect binds the new clock everywhere");
Check(reconnectClient.GameDateTime.TimeFactor == 1 && reconnectClient.GameDateTime.TimeFactorMod == 0.5f, "reconnect preserves custom time flow");
fikaPlugin.Config.Set("General", "Enabled", false);
var disabledClient = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings());
disabledClient.GameController.SetClientTime(deployTime, raidDuration, transmittedClock);
Check(ReferenceEquals(disabledClient.SkyClock, transmittedClock), "client follows host even when its local mod toggle is disabled");
Fika.Core.Main.Utils.FikaBackendUtils.IsServer = true;
var disabledHost = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings());
Check(disabledHost.GameDateTime.Calculate() == reference, "host enable setting controls the raid offset");
fikaPlugin.Config.Set("General", "Enabled", true);

// Fika.Headless hosts with HeadlessGame.Create, never CoopGame or BaseLocalGame.InitWeather.
EFT.GameDateTime HeadlessClock(string map, bool random = false, EFT.GameWorld world = null, int hour = -1)
{
    var game = Fika.Headless.Classes.GameMode.HeadlessGame.Create(world ?? new EFT.GameWorld(), fixtureBackend,
        new JsonType.LocationSettings.Location { Id = map }, new EFT.TimeAndWeatherSettings { IsRandomTime = random, HourOfDay = hour }, 0.02f);
    return game.InformationPacketClock;
}
Fika.Core.Main.Utils.FikaBackendUtils.IsServer = true;
Fika.Core.Main.Utils.FikaBackendUtils.IsHeadless = true;
var headlessWorld = new EFT.GameWorld();
var headlessHostClock = HeadlessClock("Shoreline", world: headlessWorld);
Check(headlessHostClock.Calculate() == reference.AddHours(4), "headless host applies its map config");
Check(Fika.Headless.Classes.GameMode.HeadlessGame.CreatedEventTime == reference.AddHours(4), "headless clock is already shifted when FikaGameCreatedEvent fires");
Check(ReferenceEquals(headlessWorld.GameDateTime, headlessHostClock) && ReferenceEquals(TODSkyProvider.Instance.CurrentTime.GameDateTime, headlessHostClock), "headless world, sky and synchronized clock are the same shifted clock");
Check(fixtureBackend.Calculate() == reference, "headless host leaves the backend clock unchanged");
Check(HeadlessClock("Shoreline", hour: 14).Calculate() == new DateTime(2026, 10, 6, 14, 45, 0, DateTimeKind.Utc), "headless respects a chosen start hour by default");
Check(HeadlessClock("factory4_night").Calculate() == EFT.UI.Matchmaker.LocationConditionsPanel.FactoryNightTime, "headless Factory offset matches the preview");
Check(HeadlessClock("Woods", random: true).Calculate().Hour == 7, "headless random time is respected by default");
Check(HeadlessClock("hideout").Calculate() == reference, "headless hideout is never shifted");
fikaPlugin.Config.Set("General", "Enabled", false);
Check(HeadlessClock("Shoreline").Calculate() == reference, "headless enable setting controls the raid offset");
fikaPlugin.Config.Set("General", "Enabled", true);
var headlessWire = WireClock(headlessHostClock);
Fika.Core.Main.Utils.FikaBackendUtils.IsHeadless = false;
Fika.Core.Main.Utils.FikaBackendUtils.IsServer = false;
var headlessClient = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Shoreline", new EFT.TimeAndWeatherSettings());
Check(headlessClient.GameDateTime.Calculate() == reference, "the player who hosted on a headless is a joining client");
headlessClient.GameController.SetClientTime(deployTime, raidDuration, headlessWire);
Check(headlessClient.GameDateTime.Calculate() == reference.AddHours(4) && ReferenceEquals(headlessClient.SkyClock, headlessWire), "human client receives headless host time");
headlessClient.GameController.SetClientTime(deployTime, raidDuration, headlessWire);
Check(headlessClient.GameDateTime.Calculate() == reference.AddHours(4), "repeated headless sync never adds another offset");

Fika.Core.Main.Utils.FikaBackendUtils.IsServer = true;
var nextMap = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Lighthouse", new EFT.TimeAndWeatherSettings());
Check(nextMap.GameDateTime.Calculate() == reference.AddHours(6), "transit destination uses its map's offset without accumulating the previous one");
fikaPlugin.Config.Set("Map offsets (hours)", "woods", 1.5);
var chosenHour = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings { HourOfDay = 14 });
Check(chosenHour.GameDateTime.Calculate() == new DateTime(2026, 10, 6, 14, 45, 0, DateTimeKind.Utc), "Fika host respects a chosen start hour by default");
fikaPlugin.Config.Set("General", "Respect custom start hour", false);
chosenHour = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings { HourOfDay = 14 });
Check(chosenHour.GameDateTime.Calculate() == new DateTime(2026, 10, 6, 16, 15, 0, DateTimeKind.Utc), "optional offset of a chosen Fika start hour");
Check(HeadlessClock("Woods", hour: 14).Calculate() == new DateTime(2026, 10, 6, 16, 15, 0, DateTimeKind.Utc), "optional offset of a chosen headless start hour");
fikaPlugin.Config.Set("General", "Respect custom start hour", true);
var randomHost = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings { IsRandomTime = true });
Check(randomHost.GameDateTime.Calculate().Hour == 7, "randomized Fika host clock respects host setting");
fikaPlugin.Config.Set("General", "Respect random time", false);
randomHost = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "Woods", new EFT.TimeAndWeatherSettings { IsRandomTime = true });
Check(randomHost.GameDateTime.Calculate() == new DateTime(2026, 10, 6, 9, 0, 0, DateTimeKind.Utc), "optional offset on randomized host clock");
var factoryHost = Fika.Core.Main.GameMode.CoopGame.Create(fixtureBackend, "factory4_night", new EFT.TimeAndWeatherSettings());
Check(factoryHost.GameDateTime.Calculate() == EFT.UI.Matchmaker.LocationConditionsPanel.FactoryNightTime, "Factory coop offset matches preview");
Check(fikaPlugin.Logger.Errors.Count == 0, "no errors across Fika host/client/reconnect scenarios");
typeof(Plugin).GetMethod("OnDestroy", lifecycleFlags)!.Invoke(fikaPlugin, null);
BepInEx.Bootstrap.Chainloader.PluginInfos.Clear();
Console.WriteLine($"PASS: {checks} real-Harmony plugin callback checks on the API fixture.");

