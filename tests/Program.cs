using MainTimezones;
using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Globalization;

int checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAILED: " + description);
    checks++;
}

string sptRoot = args[0];
string projectRoot = args[1];
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.Combine(sptRoot, "BepInEx", "core"));
resolver.AddSearchDirectory(Path.Combine(sptRoot, "EscapeFromTarkov_Data", "Managed"));
resolver.AddSearchDirectory(Path.Combine(sptRoot, "BepInEx", "plugins", "spt"));
var readerParameters = new ReaderParameters { AssemblyResolver = resolver };
DateTime reference = new DateTime(2026, 10, 6, 23, 45, 0, DateTimeKind.Utc);
Check(MapDefaults.Shift(reference, 2) == new DateTime(2026, 10, 7, 1, 45, 0, DateTimeKind.Utc), "positive offset crosses midnight");
Check(MapDefaults.Shift(reference.Date.AddMinutes(15), -2).Day == 5, "negative offset crosses previous midnight");
Check(MapDefaults.Shift(reference, 1.5) - reference == TimeSpan.FromMinutes(90), "fractional offset");
Check(MapDefaults.Shift(reference, 0) == reference, "zero offset restores vanilla time");
Check(MapDefaults.Shift(reference, -6).Kind == DateTimeKind.Utc, "preserve UTC kind");
Check(MapDefaults.Shift(DateTime.SpecifyKind(reference, DateTimeKind.Unspecified), 2).Kind == DateTimeKind.Unspecified, "preserve factory clock kind");
Check(MapDefaults.Normalize(double.NaN) == 0 && MapDefaults.Normalize(double.PositiveInfinity) == 0, "invalid config values cannot break a clock");
Check(MapDefaults.Normalize(-100) == -23.99 && MapDefaults.Normalize(100) == 23.99, "offset range");
Check(MapDefaults.CanonicalId("  RezervBase  ") == "rezervbase" && MapDefaults.CanonicalId(null!) == "", "case-insensitive IDs");
Check(MapDefaults.All.Select(m => m.Id).Distinct().Count() == MapDefaults.All.Length, "unique map config entries");
Check(MapDefaults.All.Single(m => m.Id == "sandbox").Hours == MapDefaults.All.Single(m => m.Id == "sandbox_high").Hours, "Ground Zero level variants share their starting zone");
Check(MapDefaults.All.Single(m => m.Id == "factory4_day").Hours == MapDefaults.All.Single(m => m.Id == "factory4_night").Hours, "Factory starting zones preserve day/night separation");
string[] outdoor = { "bigmap", "woods", "shoreline", "interchange", "rezervbase", "lighthouse", "tarkovstreets", "sandbox", "terminal", "icebreaker" };
Check(MapDefaults.All.Where(m => outdoor.Contains(m.Id)).Select(m => (m.Hours + 24) % 24).Distinct().Count() == outdoor.Length, "distinct default outdoor times");
foreach (var map in MapDefaults.All)
{
    var row = File.ReadLines(Path.Combine(projectRoot, "config", "local.main.timezones.cfg"))
        .Single(line => line.StartsWith(map.Id + " = ", StringComparison.Ordinal));
    Check(double.Parse(row.Split('=')[1], CultureInfo.InvariantCulture) == map.Hours, "packaged config matches " + map.Id);
}

var shifts = new ClockShifts<object>();
var firstRaid = new object();
var secondRaid = new object();
var backendTime = reference;
var firstTime = reference;
var secondTime = reference;
Check(shifts.ApplyOnce(firstRaid, 4, hours => firstTime = MapDefaults.Shift(firstTime, hours)), "first raid applies offset");
Check(!shifts.ApplyOnce(firstRaid, 4, hours => firstTime = MapDefaults.Shift(firstTime, hours)), "repeated initialization cannot accumulate offsets");
Check(firstTime == reference.AddHours(4), "first raid shifted exactly once");
Check(shifts.ApplyOnce(secondRaid, -6, hours => secondTime = MapDefaults.Shift(secondTime, hours)), "a new raid gets its own offset");
Check(secondTime == reference.AddHours(-6) && firstTime == reference.AddHours(4), "switching maps does not change an earlier clock");
Check(backendTime == reference, "backend clock is unchanged");
Check(!shifts.ApplyOnce(firstRaid, 10, _ => throw new Exception()), "settings changes do not jump an active raid clock");
Check(!shifts.ApplyOnce(null!, 4, _ => throw new Exception()), "missing clock is ignored");
var failedClock = new object();
try { shifts.ApplyOnce(failedClock, 4, _ => throw new InvalidOperationException()); } catch (InvalidOperationException) { }
Check(shifts.ApplyOnce(failedClock, 4, _ => { }), "failed application can be retried");
var parallelClock = new object();
int applications = 0;
Parallel.For(0, 30, _ => shifts.ApplyOnce(parallelClock, 2, _ => Interlocked.Increment(ref applications)));
Check(applications == 1, "concurrent initialization applies exactly once");

using var game = AssemblyDefinition.ReadAssembly(Path.Combine(sptRoot, "EscapeFromTarkov_Data", "Managed", "Assembly-CSharp.dll"), readerParameters);
TypeDefinition GameType(string name) => game.MainModule.Types.Single(type => type.FullName == name);
MethodDefinition Method(TypeDefinition type, string name, params string[] parameters)
{
    var method = type.Methods.SingleOrDefault(m => m.Name == name && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(parameters));
    Check(method != null && method.HasBody, "game method exists: " + type.FullName + "." + name);
    return method!;
}

var clockType = GameType("EFT.GameDateTime");
var baseGame = GameType("EFT.BaseLocalGame`1");
var panel = GameType("EFT.UI.Matchmaker.LocationConditionsPanel");
var statedField = clockType.Fields.Single(f => f.Name == "<StatedGameDateTime>k__BackingField");
Check(statedField.FieldType.FullName == "System.DateTime" && !statedField.IsInitOnly, "raid base time is writable");
Method(clockType, "Calculate");
var clockCtor = clockType.Methods.Single(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 4);
Check(clockCtor.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "get_realtimeSinceStartup"), "a clock copy starts counting when it is built, so a later copy lags the original");
var init = Method(baseGame, "InitWeather", "EFT.TimeAndWeatherSettings");
Method(panel, "Set", "EFT.IMatchmakerSession`1<EFT.RaidSettings>", "EFT.RaidSettings", "System.Boolean");
Method(panel, "get_GetCurrentLocationTime");
Method(panel, "get_FactoryDayTime");
Method(panel, "get_FactoryNightTime");
Method(GameType("EFT.RaidSettings"), "set_SelectedLocation", "JsonType.LocationSettings/Location");
Check(init.Body.Instructions.Any(i => i.OpCode == OpCodes.Newobj && i.Operand is MethodReference m && m.DeclaringType.FullName == "EFT.GameDateTime"), "InitWeather creates an independent clock");
Check(init.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.DeclaringType.FullName == "EFT.GameWorld" && f.Name == "GameDateTime"), "raid clock assigned to game world");
Check(init.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.DeclaringType.FullName == "TOD_Time" && f.Name == "GameDateTime"), "raid clock assigned to sky");
var calculate = Method(clockType, "Calculate");
Check(calculate.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "get_StatedGameDateTime"), "Calculate reads shifted base time");
var nativeFactory = Method(baseGame, ".ctor");
Check(!nativeFactory.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name.StartsWith("get_Factory")), "factory display patches cannot double-shift the raid constructor");

using var plugin = AssemblyDefinition.ReadAssembly(Path.Combine(projectRoot, "src", "bin", "Release", "net472", "MainTimezones.dll"), readerParameters);
Check(plugin.Name.Version == new Version(1, 2, 0, 0), "plugin assembly version");
Check(!plugin.MainModule.AssemblyReferences.Any(a => a.Name == "Fika.Core"), "Fika is optional at assembly-load time");
Check(!plugin.MainModule.AssemblyReferences.Any(a => a.Name.StartsWith("SPTarkov.Server")), "standalone client plugin");
var pluginType = plugin.MainModule.Types.Single(t => t.FullName == "MainTimezones.Plugin");
var dependency = pluginType.CustomAttributes.Single(a => a.AttributeType.FullName == "BepInEx.BepInDependency" && (string)a.ConstructorArguments[0].Value == "com.fika.core");
Check((int)dependency.ConstructorArguments[1].Value == 2, "Fika soft dependency ensures plugin load order without requiring Fika");
var headlessDependency = pluginType.CustomAttributes.Single(a => a.AttributeType.FullName == "BepInEx.BepInDependency" && (string)a.ConstructorArguments[0].Value == "com.fika.headless");
Check((int)headlessDependency.ConstructorArguments[1].Value == 2, "Fika headless soft dependency ensures load order without requiring headless");
Check(!plugin.MainModule.AssemblyReferences.Any(a => a.Name == "Fika.Headless"), "Fika headless is optional at assembly-load time");
string[] testedFika = { "2.4.3", "2.4.6" };

if (args.Length > 2 && !string.IsNullOrEmpty(args[2]))
{
    using var fika = AssemblyDefinition.ReadAssembly(args[2], readerParameters);
    TypeDefinition FikaType(string name) => fika.MainModule.Types.Single(t => t.FullName == name);
    var fikaVersion = FikaType("Fika.Core.FikaPlugin").Fields.Single(f => f.Name == "FikaVersion").Constant;
    Check(testedFika.Contains((string)fikaVersion), "tested Fika release version (" + fikaVersion + ")");
    var coop = FikaType("Fika.Core.Main.GameMode.CoopGame");
    Check(coop.BaseType.FullName == "EFT.BaseLocalGame`1<EFT.EftGamePlayerOwner>", "Fika coop game uses the patched local game specialization");
    var backend = FikaType("Fika.Core.Main.Utils.FikaBackendUtils");
    var hostRole = Method(backend, "get_IsServer");
    Check(hostRole.IsStatic && hostRole.ReturnType.FullName == "System.Boolean", "Fika host-role getter signature");
    var controller = FikaType("Fika.Core.Main.GameMode.BaseGameController");
    Check(controller.Fields.Any(f => f.Name == "_abstractGame" && f.FieldType.FullName == "EFT.AbstractGame"), "Fika controller game reference");
    var serverFlag = Method(controller, "get_IsServer");
    Check(!serverFlag.IsStatic && serverFlag.ReturnType.FullName == "System.Boolean", "Fika controller authority signature");
    var sync = Method(controller, "SetClientTime", "System.DateTime", "System.TimeSpan", "EFT.GameDateTime");
    Check(sync.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "set_GameDateTime"), "Fika sync replaces the coop clock");
    Check(sync.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.DeclaringType.FullName == "EFT.GameWorld" && f.Name == "GameDateTime"), "Fika sync replaces the world clock");
    Check(!sync.Body.Instructions.Any(i => i.Operand is FieldReference f && f.DeclaringType.FullName == "TOD_Time" && f.Name == "GameDateTime"), "Fika sync requires an explicit sky clock rebind in this release");
    var syncStart = sync.Body.Instructions.Take(4).ToList();
    Check(syncStart[1].OpCode == OpCodes.Ldfld && syncStart[1].Operand is FieldReference timeSet && timeSet.Name == "_timeSet" && syncStart[3].OpCode == OpCodes.Ret,
        "Fika keeps only the first host clock, so the sky must follow the accepted clock, not each packet");
    bool ChosenHourCheck(MethodDefinition m) => m.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldfld && i.Operand is FieldReference f && f.Name == "HourOfDay"
        && i.Next != null && i.Next.OpCode == OpCodes.Ldc_I4_M1);
    Check(ChosenHourCheck(coop.Methods.Single(m => m.IsStatic && m.Name == "Create" && m.Parameters.Count == 19)), "Fika host treats HourOfDay other than -1 as a chosen start hour");
    var create = coop.Methods.Single(m => m.IsStatic && m.Name == "Create" && m.Parameters.Count == 19);
    var createInstructions = create.Body.Instructions.ToList();
    int baseCreation = createInstructions.FindIndex(i => i.Operand is MethodReference m && m.Name == "Create" && m.DeclaringType.FullName == "EFT.BaseLocalGame`1<EFT.EftGamePlayerOwner>");
    int hostCreation = createInstructions.FindIndex(i => i.OpCode == OpCodes.Newobj && i.Operand is MethodReference m && m.DeclaringType.FullName == "Fika.Core.Main.GameMode.HostGameController");
    Check(baseCreation >= 0 && hostCreation > baseCreation, "host clock is captured after InitWeather applies its offset");
    var hostController = FikaType("Fika.Core.Main.GameMode.HostGameController");
    var hostClock = Method(hostController, "get_GameDateTime");
    Check(hostClock.ReturnType.FullName == "EFT.GameDateTime", "host exposes the clock used for synchronization");
    var serializers = FikaType("Fika.Core.Networking.FikaSerializationExtensions");
    var serialize = Method(serializers, "PutGameDateTime", "Fika.Core.Networking.LiteNetLib.Utils.NetDataWriter", "EFT.GameDateTime");
    foreach (string name in new[] { "get_StatedRealDateTime", "get_StatedGameDateTime", "get_TimeFactor" })
        Check(serialize.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == name), "Fika wire format reads " + name);
    Check(serialize.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "TimeFactorMod"), "Fika wire format includes TimeFactorMod");
    var information = FikaType("Fika.Core.Networking.Packets.Backend.InformationPacket");
    Check(information.Fields.Any(f => f.Name == "GameDateTime" && f.FieldType.FullName == "EFT.GameDateTime"), "Fika information packet carries raid clock");
    var clientCallbacks = FikaType("Fika.Core.Networking.FikaClient").Methods.Where(m => m.HasBody);
    Check(clientCallbacks.Any(m => m.Body.Instructions.Any(i => i.Operand is MethodReference target && target.Name == "SetClientTime")), "incoming Fika packet uses the patched client time method");
    Console.WriteLine("Verified released Fika " + fikaVersion + " clock API and serialization contracts.");

    string? headlessPath = args.Length > 3 && !string.IsNullOrEmpty(args[3]) ? args[3] : null;
    if (headlessPath != null)
    {
        resolver.AddSearchDirectory(Path.GetDirectoryName(args[2])!);
        using var headless = AssemblyDefinition.ReadAssembly(headlessPath, readerParameters);
        TypeDefinition HeadlessType(string name) => headless.MainModule.GetTypes().Single(t => t.FullName == name);
        var headlessPlugin = HeadlessType("Fika.Headless.FikaHeadlessPlugin");
        var headlessInfo = headlessPlugin.CustomAttributes.Single(a => a.AttributeType.FullName == "BepInEx.BepInPlugin");
        string headlessVersion = (string)headlessInfo.ConstructorArguments[2].Value;
        Check((string)headlessInfo.ConstructorArguments[0].Value == "com.fika.headless", "Fika headless plugin ID");
        Check(headlessVersion == "1.5.3", "tested Fika headless release version is 1.5.3");

        var headlessGame = HeadlessType("Fika.Headless.Classes.GameMode.HeadlessGame");
        Check(headlessGame.BaseType.FullName == "EFT.AbstractGame", "headless host is not a BaseLocalGame, so InitWeather never runs there");
        var creates = headlessGame.Methods.Where(m => m.Name == "Create" && m.IsStatic && m.ReturnType.FullName == headlessGame.FullName).ToList();
        Check(creates.Count == 1, "one headless game factory");
        var headlessCreate = creates[0];
        string[] leading = { "EFT.GameWorld", "EFT.GameDateTime", "JsonType.LocationSettings/Location", "EFT.TimeAndWeatherSettings" };
        Check(headlessCreate.IsPublic && headlessCreate.Parameters.Take(4).Select(p => p.ParameterType.FullName).SequenceEqual(leading), "headless factory signature used by the patch");
        var createBody = headlessCreate.Body.Instructions;
        Check(!createBody.Any(i => i.Operand is MethodReference m && m.Name == "InitWeather"), "headless factory bypasses InitWeather");
        int ownClock = createBody.ToList().FindIndex(i => i.Operand is MethodReference m && m.Name == "set_GameDateTime" && m.DeclaringType.FullName == headlessGame.FullName);
        int weather = createBody.ToList().FindIndex(i => i.Operand is MethodReference m && m.Name == "DoWeatherThings");
        Check(ownClock >= 0 && weather > ownClock, "headless factory finalizes its clock in DoWeatherThings before returning");
        int createdEvent = createBody.ToList().FindIndex(i => i.Operand is MethodReference m && m.Name == "DispatchEvent" && m is GenericInstanceMethod g && g.GenericArguments[0].Name == "FikaGameCreatedEvent");
        Check(createdEvent > weather, "DoWeatherThings (patched) runs before FikaGameCreatedEvent");
        var weatherArgs = createBody.Skip(Math.Max(0, weather - 6)).Take(Math.Min(6, weather))
            .Where(i => i.OpCode == OpCodes.Ldfld && i.Operand is FieldReference).Select(i => ((FieldReference)i.Operand).Name).ToArray();
        Check(weatherArgs.SequenceEqual(new[] { "IsRandomTime", "IsRandomWeather" }), "DoWeatherThings' first argument is TimeAndWeatherSettings.IsRandomTime: " + string.Join(",", weatherArgs));
        Check(ChosenHourCheck(headlessCreate), "headless treats HourOfDay other than -1 as a chosen start hour");
        var doWeatherMethod = headlessGame.Methods.Single(m => m.Name == "DoWeatherThings");
        Check(!doWeatherMethod.IsStatic && doWeatherMethod.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[] { "System.Boolean", "System.Boolean" }), "DoWeatherThings signature used by the patch");
        Check(headlessGame.Fields.Any(f => f.Name == "_location" && !f.IsStatic && f.FieldType.FullName == "JsonType.LocationSettings/Location"), "headless map field used by the patch");
        Check(headless.MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m.Body.Instructions.Any(i => i.Operand is MethodReference r && r.Name == "DoWeatherThings"))
            .Select(m => m.DeclaringType.Name + "." + m.Name).SequenceEqual(new[] { "HeadlessGame.Create" }), "DoWeatherThings only runs inside HeadlessGame.Create");

        var clockGetter = headlessGame.Methods.Single(m => m.Name == "get_GameDateTime");
        Check(!clockGetter.IsStatic && clockGetter.ReturnType.FullName == "EFT.GameDateTime", "headless clock getter signature");
        Check(clockGetter.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "get_GameDateTime" && m.DeclaringType.FullName == "Fika.Core.Main.GameMode.HostGameController"), "headless clock is the host controller clock");
        var doWeather = headlessGame.Methods.Single(m => m.Name == "DoWeatherThings").Body.Instructions;
        Check(doWeather.Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.DeclaringType.FullName == "EFT.GameWorld" && f.Name == "GameDateTime"), "headless world receives the controller clock");
        Check(doWeather.Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.DeclaringType.FullName == "TOD_Time" && f.Name == "GameDateTime"), "headless sky receives the controller clock");
        Check(!doWeather.Any(i => i.Operand is MethodReference m && m.Name.StartsWith("get_Factory")), "headless Factory times cannot be double-shifted by the menu patches");

        var replacers = headless.MainModule.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m.Body.Instructions.Any(i =>
            (i.Operand is MethodReference r && r.Name == "set_GameDateTime") ||
            (i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f && f.Name == "GameDateTime" && (f.DeclaringType.FullName == "EFT.GameWorld" || f.DeclaringType.FullName == "TOD_Time"))))
            .Select(m => m.DeclaringType.Name + "." + m.Name).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Check(replacers.SequenceEqual(new[] { "HeadlessGame.Create", "HeadlessGame.DoWeatherThings", "HeadlessGame.set_GameDateTime" }, StringComparer.Ordinal),"no later headless code replaces the shifted clock: " + string.Join(", ", replacers));

        var headlessController = HeadlessType("Fika.Headless.Classes.GameMode.HeadlessGameController");
        Check(headlessController.BaseType.FullName == "Fika.Core.Main.GameMode.HostGameController", "headless controller is a Fika host controller");
        var announce = headlessController.Methods.Single(m => m.Name == "WaitForHeadlessInit").Body.Instructions.ToList();
        int readClock = announce.FindIndex(i => i.Operand is MethodReference m && m.Name == "get_GameDateTime" && m.DeclaringType.FullName == "Fika.Core.Main.GameMode.HostGameController");
        Check(readClock >= 0 && announce[readClock + 1].OpCode == OpCodes.Stfld && announce[readClock + 1].Operand is FieldReference packet && packet.DeclaringType.FullName == "Fika.Core.Networking.Packets.Backend.InformationPacket" && packet.Name == "GameDateTime", "headless sends the shifted host clock to joining players");
        Console.WriteLine("Verified released Fika headless " + headlessVersion + " clock API.");
    }
}
Console.WriteLine($"PASS: {checks} regression and installed-game compatibility checks.");

