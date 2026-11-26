// Test-only Fika API shape. Released-binary IL contracts are checked separately.
#nullable disable
using System;
using System.Runtime.CompilerServices;
using EFT;

namespace Fika.Core
{
    public sealed class FikaPlugin : BepInEx.BaseUnityPlugin { public const string FikaVersion = "2.4.3"; }
}
namespace Fika.Core.Main.Utils
{
    public static class FikaBackendUtils
    {
        public static bool IsServer { get; set; }
        public static bool IsHeadless { get; set; }
    }
}
namespace Fika.Core.Main.GameMode
{
    public sealed class CoopGame : BaseLocalGame<EftGamePlayerOwner>
    {
        public BaseGameController GameController;
        public static CoopGame Create(GameDateTime backend, string map, TimeAndWeatherSettings weather)
        {
            // Like Fika: a chosen hour replaces the backend clock before BaseLocalGame.Create.
            if (weather.HourOfDay != -1)
            {
                DateTime b = backend.StatedGameDateTime;
                backend = new GameDateTime(new DateTime(b.Year, b.Month, b.Day, weather.HourOfDay, b.Minute, b.Second, b.Millisecond, b.Kind));
            }
            var game = new CoopGame { BackendClock = backend, Location = new JsonType.LocationSettings.Location { Id = map } };
            game.InitWeather(weather);
            game.GameController = Utils.FikaBackendUtils.IsServer
                ? new HostGameController(game, game.GameDateTime)
                : new BaseGameController(game, false);
            return game;
        }
    }
    public class BaseGameController
    {
        private readonly BaseLocalGame<EftGamePlayerOwner> _abstractGame;
        private bool _timeSet;
        public bool IsServer { get; }
        public DateTime GameTime;
        public TimeSpan SessionTime;
        public BaseGameController(BaseLocalGame<EftGamePlayerOwner> game, bool host) { _abstractGame = game; IsServer = host; }
        // Like Fika 2.4.x: only the first host clock is accepted, and the sky is not touched.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SetClientTime(DateTime gameTime, TimeSpan sessionTime, GameDateTime gameDateTime)
        {
            if (_timeSet) return;
            _timeSet = true;
            GameTime = gameTime;
            SessionTime = sessionTime;
            _abstractGame.GameDateTime = gameDateTime;
            _abstractGame.GameWorld.GameDateTime = gameDateTime;
        }
    }
    public sealed class HostGameController : BaseGameController
    {
        public GameDateTime GameDateTime { get; set; }
        public HostGameController(CoopGame game, GameDateTime clock) : base(game, true) { GameDateTime = clock; }
    }
}
namespace Fika.Headless
{
    public sealed class FikaHeadlessPlugin : BepInEx.BaseUnityPlugin { }
}
namespace Fika.Headless.Classes.GameMode
{
    // Mirrors Fika.Headless 1.5.3: an AbstractGame (not BaseLocalGame) whose Create builds
    // its own clock and whose DoWeatherThings shares one clock between the controller,
    // GameWorld and the sky. Fixed factory times are constants, not the panel getters.
    public sealed class HeadlessGame
    {
        private static readonly System.Collections.Generic.Dictionary<string, DateTime> factoryTimes = new System.Collections.Generic.Dictionary<string, DateTime>
        {
            { "factory4_day", new DateTime(2016, 8, 4, 15, 28, 0, DateTimeKind.Utc) },
            { "factory4_night", new DateTime(2016, 8, 4, 3, 28, 0, DateTimeKind.Utc) }
        };
        public static DateTime CreatedEventTime;
        private JsonType.LocationSettings.Location _location;
        public GameWorld GameWorld { get; private set; }
        public GameDateTime GameDateTime { get; set; }
        public GameDateTime InformationPacketClock => GameDateTime;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static HeadlessGame Create(GameWorld gameWorld, GameDateTime dateTime, JsonType.LocationSettings.Location location, TimeAndWeatherSettings timeAndWeather, float fixedDeltaTime)
        {
            var game = new HeadlessGame { GameWorld = gameWorld, _location = location };
            if (timeAndWeather.HourOfDay != -1)
            {
                DateTime b = dateTime.StatedGameDateTime;
                dateTime = new GameDateTime(new DateTime(b.Year, b.Month, b.Day, timeAndWeather.HourOfDay, b.Minute, b.Second, b.Millisecond, b.Kind)) { StatedRealDateTime = dateTime.StatedRealDateTime, TimeFactor = dateTime.TimeFactor };
            }
            game.GameDateTime = dateTime;
            game.DoWeatherThings(timeAndWeather.IsRandomTime, timeAndWeather.IsRandomTime);
            // FikaGameCreatedEvent: listeners may read the clock at this point.
            CreatedEventTime = game.GameDateTime.Calculate();
            return game;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DoWeatherThings(bool isRandomTime, bool isRandomWeather)
        {
            DateTime start;
            if (isRandomTime) start = new DateTime(2016, 4, 30, 7, 30, 0, DateTimeKind.Utc);
            else if (!factoryTimes.TryGetValue(_location.Id, out start)) start = GameDateTime.Calculate();
            GameDateTime = new GameDateTime(start) { StatedRealDateTime = GameDateTime.StatedRealDateTime, TimeFactor = GameDateTime.TimeFactor };
            GameWorld.GameDateTime = GameDateTime;
            TODSkyProvider.Instance.CurrentTime.GameDateTime = GameDateTime;
        }
    }
}
