using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Localization;
using FrierenMod.Scripts.Cards;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using HarmonyLib;

public partial class Runner : Node
{
    private static MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager? _testHotkeys;
    private static bool GetTestHotkeys(ref MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager __result)
    { __result = _testHotkeys ??= new(); return false; }

    private static bool SkipGlobalHoverWindow() => false;
    private static bool ReleasePaths(ref string[] __result)
    {
        __result = [System.Environment.GetEnvironmentVariable("FRIEREN_RELEASE_INFO") ??
            Path.Combine(System.Environment.GetEnvironmentVariable("FRIEREN_STS2_DIR")!, "release_info.json")];
        return false;
    }

    private static Mod TestMod(string id, System.Reflection.Assembly assembly, ModManifest manifest)
    {
        var mod = new Mod { path = "test", state = ModLoadState.Loaded, manifest = manifest };
        if (AccessTools.Field(typeof(Mod), "assemblies") is { } many)
            many.SetValue(mod, new List<System.Reflection.Assembly> { assembly });
        else
            AccessTools.Field(typeof(Mod), "assembly").SetValue(mod, assembly);
        return mod;
    }

    private async Task Finish()
    {
        for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        foreach (var tween in GetTree().GetProcessedTweens()) tween.Kill();
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var pools = (System.Collections.IDictionary)AccessTools.Field(typeof(MegaCrit.Sts2.Core.Nodes.Pooling.NodePool), "_pools").GetValue(null);
        foreach (var pool in pools.Values)
        {
            var nodes = (System.Collections.IEnumerable)pool.GetType().GetProperty("DebugFreeObjects")!.GetValue(pool)!;
            foreach (Node node in nodes)
            {
                if (!GodotObject.IsInstanceValid(node)) continue;
                if (node is MegaCrit.Sts2.Core.Nodes.Cards.NCard card && card.IsNodeReady()) card.CardHighlight.AnimHideInstantly();
                node.Free();
            }
        }
        pools.Clear();
        _testHotkeys?.Free();
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        GetTree().Quit();
    }

    public override async void _Ready()
    {
        try
        {
            TestMode.IsOn = true;
            var gameDir = System.Environment.GetEnvironmentVariable("FRIEREN_STS2_DIR")
                ?? throw new Exception("请通过 tools/build.ps1 -Pack -EngineTests 启动测试。");
            var baseLibDir = System.Environment.GetEnvironmentVariable("FRIEREN_BASELIB_DIR")
                ?? throw new Exception("缺少 FRIEREN_BASELIB_DIR，请通过构建脚本启动测试。");
            foreach (var pack in new[] { Path.Combine(gameDir, "SlayTheSpire2.pck"), Path.Combine(baseLibDir, "BaseLib.pck") })
                if (!ProjectSettings.LoadResourcePack(pack))
                    throw new Exception("无法加载测试依赖资源包：" + pack);
            if (!ProjectSettings.LoadResourcePack(ProjectSettings.GlobalizePath("res://../../artifacts/FrierenMod/FrierenMod.pck")))
                throw new Exception("先打包 FrierenMod.pck 再运行引擎测试。");
            Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(typeof(ModelDb).Assembly);
            var mods = (List<Mod>)ModManager.Mods;
            mods.Add(TestMod("BaseLib", typeof(BaseLib.BaseLibMain).Assembly, new ModManifest { id = "BaseLib" }));
            mods.Add(TestMod("FrierenMod", typeof(Mana).Assembly, new ModManifest { id = "FrierenMod", dependencies = [new ModDependency("BaseLib", "3.4.7")] }));
            AccessTools.Property(typeof(ModManager), nameof(ModManager.State)).SetValue(null, ModManagerState.Initialized);
            AccessTools.TypeByName("MegaCrit.Sts2.Core.Modding.AssemblyInfo")?.GetMethod("Init")?.Invoke(null, null);
            new Harmony("frieren.tests.release_info").Patch(
                AccessTools.Method(typeof(MegaCrit.Sts2.Core.Debug.ReleaseInfoManager), "GetPossibleReleaseInfoPaths"),
                prefix: new HarmonyMethod(typeof(Runner), nameof(ReleasePaths)));
            BaseLib.BaseLibMain.Initialize();
            if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--save-cache-"))) SaveMetadataTests.CaptureOriginalOptions();
            if (OS.GetCmdlineUserArgs().Contains("--save-cache-before-frieren-only")) SaveMetadataTests.CacheBeforeRegistration();
            bool androidSaveTest = OS.GetCmdlineUserArgs().Contains("--save-cache-android-only");
            if (androidSaveTest) SaveMetadataTests.SimulateAndroidMetadataFailure();
            FrierenMod.Scripts.Entry.Init();
            if (OS.GetCmdlineUserArgs().Contains("--save-cache-after-frieren-only")) SaveMetadataTests.CacheBeforeRegistration();
            var initModels = AccessTools.Method(typeof(ModelDb), "Init");
            initModels.Invoke(null, initModels.GetParameters().Length == 0 ? null : [null]);
            ModelIdSerializationCache.Init();
            ModelDb.InitIds();
            GD.Print("NATIVE_SAVE_OK: " + NativeSaveTests.Run());
            SaveManager.Instance.InitSettingsData();
            SaveManager.Instance.SettingsSave.Language = "eng";
            LocManager.Initialize();
            if (OS.GetCmdlineUserArgs().Contains("--aura-boss-only"))
            {
                GD.Print("AURA_BOSS_OK: " + await AuraTests.Run());
                await Finish(); return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--beta-compat-only"))
            {
                GD.Print("BETA_COMPAT_OK: " + await BetaCompatibilityTests.Run());
                await Finish(); return;
            }
            if (OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--save-cache-")))
            {
                GD.Print("SAVE_METADATA_OK: " + await SaveMetadataTests.Run(!OS.GetCmdlineUserArgs().Contains("--save-cache-normal-only"), androidSaveTest));
                await Finish(); return;
            }
            MegaCrit.Sts2.Core.Nodes.Pooling.NodePool.Init<MegaCrit.Sts2.Core.Nodes.Cards.NCard>("res://scenes/cards/card.tscn", 0);
            MegaCrit.Sts2.Core.Nodes.Pooling.NodePool.Init<MegaCrit.Sts2.Core.Nodes.Cards.Holders.NGridCardHolder>("res://scenes/cards/holders/grid_card_holder.tscn", 0);
            new Harmony("frieren.tests.hotkeys").Patch(
                AccessTools.PropertyGetter(typeof(MegaCrit.Sts2.Core.Nodes.CommonUi.NHotkeyManager), "Instance"),
                prefix: new HarmonyMethod(typeof(Runner), nameof(GetTestHotkeys)));
            new Harmony("frieren.tests.hover_host").Patch(
                AccessTools.Method(typeof(MegaCrit.Sts2.Core.Nodes.Cards.Holders.NCardHolder), "CreateHoverTips"),
                prefix: new HarmonyMethod(typeof(Runner), nameof(SkipGlobalHoverWindow)));

            if (OS.GetCmdlineUserArgs().Contains("--commissions-only"))
            {
                GD.Print("COMMISSIONS_OK: " + await CommissionTests.Run(this));
                await Finish(); return;
            }
            if (OS.GetCmdlineUserArgs().Any(a => a is "--mp-host" or "--mp-client"))
            {
                GD.Print("MULTIPLAYER_OK: " + await MultiplayerTests.Run(this, OS.GetCmdlineUserArgs().Contains("--mp-host")));
                await Finish(); return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--combat-api-only"))
            {
                GD.Print("COMBAT_API_OK: " + await CombatTests.Run());
                await Finish(); return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--card-pool-isolation-only"))
            {
                GD.Print("CARD_POOL_ISOLATION_OK: " + await CardPoolIsolationTests.Run());
                await Finish(); return;
            }
            if (OS.GetCmdlineUserArgs().Contains("--chant-selection-only"))
            {
                GD.Print("CHANT_SELECTION_OK: " + await ChantSelectionTests.Run(this));
                await Finish(); return;
            }
            (string Language, string NativeStrike, string DrawPile, string Result)? cardTextMode =
                OS.GetCmdlineUserArgs().Contains("--traditional-chinese-card-text-only") ? ("zht", "打擊", "抽牌堆", "TRADITIONAL_CHINESE") :
                OS.GetCmdlineUserArgs().Contains("--russian-card-text-only") ? ("rus", "Удар", "Стопка добора", "RUSSIAN") :
                OS.GetCmdlineUserArgs().Contains("--korean-card-text-only") ? ("kor", "타격", "뽑을 카드 더미", "KOREAN") :
                OS.GetCmdlineUserArgs().Contains("--japanese-card-text-only") ? ("jpn", "ストライク", "山札", "JAPANESE") :
                OS.GetCmdlineUserArgs().Contains("--english-card-text-only") ? ("eng", "Strike", "Draw Pile", "ENGLISH") : null;
            if (cardTextMode is { } mode)
            {
                var textPlayer = MegaCrit.Sts2.Core.Entities.Players.Player.CreateForNewRun<FrierenMod.Scripts.Characters.Frieren>(MegaCrit.Sts2.Core.Unlocks.UnlockState.all, 1);
                var textRun = MegaCrit.Sts2.Core.Runs.RunState.CreateForTest([textPlayer], seed: "ENGLISH-CARD-TEXT");
                MegaCrit.Sts2.Core.Runs.RunManager.Instance.SetUpTest(textRun, new MegaCrit.Sts2.Core.Multiplayer.NetSingleplayerGameService());
                if (mode.Language != "eng")
                {
                    LocManager.Instance.SetLanguage(mode.Language);
                    if (LocManager.Instance.GetTable("cards").GetRawText("FRIERENMOD-STRIKE_FRIEREN.title") != mode.NativeStrike ||
                        LocManager.Instance.GetTable("frieren").GetRawText("SLOT.Draw") != mode.DrawPile)
                        throw new Exception($"未加载打包后的卡牌或魔法书文本：{mode.Language}");
                }
                GD.Print($"{mode.Result}_CARD_TEXT_OK: " +
                    await CardUiAudit.Run(this, textPlayer, [mode.Language], checkTitles: mode.Language != "eng"));
                await Finish(); return;
            }

            int count = await CombatTests.Run();
            var player = MegaCrit.Sts2.Core.Runs.RunManager.Instance.DebugOnlyGetState()!.Players[0];
            count += await CardPoolIsolationTests.Run();
            count += await ChantSelectionTests.Run(this);
            count += await CommissionTests.Run(this);
            count += await CardUiAudit.Run(this, player);
            count += await PresentationTests.Run(this, player);
            var ui = new Control { Size = new Vector2(1920, 1080) };
            AddChild(ui);
            FrierenMod.Scripts.UI.MagicBookUi.Attach(ui, player);
            ui.GetNode<Godot.Timer>("FrierenManaRefresh").EmitSignal(Godot.Timer.SignalName.Timeout);
            var hud = ui.GetNode<Control>("FrierenManaCounter");
            if (!hud.Visible) throw new Exception("战斗魔力面板未显示。");
            if (hud.Size.X > 120 || hud.Size.Y > 280 || hud.FindChildren("*", "Label", true, false).Count != 6)
                throw new Exception($"魔力计数器出现常驻长说明或占用过多画面: {hud.Size.X}x{hud.Size.Y}");
            var book = ui.GetNode<Control>("FrierenMagicBook");
            ((FrierenMod.Scripts.UI.MagicFactorButton)ui.FindChild("FrierenMagicBookButton", true, false)).EmitSignal(
                MegaCrit.Sts2.Core.Nodes.GodotExtensions.NClickableControl.SignalName.Released,
                ui.FindChild("FrierenMagicBookButton", true, false));
            if (!book.Visible) throw new Exception("魔法书按钮未打开面板。");
            ui.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            count++;
            GD.Print($"ENGINE_TESTS_OK: {count}");
            await Finish();
        }
        catch (Exception ex) { GD.PrintErr(ex.ToString()); GetTree().Quit(1); }
    }
}
