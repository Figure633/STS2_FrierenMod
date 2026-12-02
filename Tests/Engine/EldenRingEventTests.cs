using FrierenMod.Scripts.Cards;
using FrierenMod.Scripts.Characters;
using FrierenMod.Scripts.Enchantments;
using FrierenMod.Scripts.Events;
using FrierenMod.Scripts.Mechanics;
using FrierenMod.Scripts.Relics;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Unlocks;

public static class EldenRingEventTests
{
    public static async Task<int> Run(Node root)
    {
        int checks = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            checks++;
            GD.Print("PASS 艾尔登法环：" + label);
        }

        SaveManager.Instance.InitPrefsDataForTest();
        SaveManager.Instance.PrefsSave.FastMode = MegaCrit.Sts2.Core.Settings.FastModeType.Instant;
        LocalContext.NetId = 1;
        var player = Player.CreateForNewRun<Frieren>(UnlockState.all, 1);
        var run = RunState.CreateForTest([player], seed: "ELDEN-RING");
        var manager = RunManager.Instance;
        manager.SetUpTest(run, new NetSingleplayerGameService());

        var canonical = ModelDb.Event<EldenRingAdventure>();
        Check(ModelDb.AllSharedEvents.Contains(canonical) && canonical.IsAllowed(run), "加入芙莉莲的随机事件池");
        LocManager.Instance.SetLanguage("zhs");
        async Task<EldenRingAdventure> Begin()
        {
            var story = (EldenRingAdventure)canonical.ToMutable();
            await CombatTestState.BeginEvent(story, player);
            return story;
        }
        var story = await Begin();
        var preview = story.CurrentOptions[2].HoverTips.OfType<CardHoverTip>().Single().Card;
        Check(preview is CometAzur { Rarity: CardRarity.Rare } && !FrierenCardAvailability.IsRandomCandidate(preview) &&
            story.CurrentOptions.Count == 3 && story.Description!.GetFormattedText().Contains("黄金树") &&
            !story.Description.GetFormattedText().Contains("LOC_ERR") &&
            story.CurrentOptions.All(option => !option.Description.GetFormattedText().Contains("LOC_ERR")),
            "三个选项和原生赠卡预览正常");

        if (OS.GetCmdlineUserArgs().Contains("--ui-snapshot"))
            await Snapshot(root, story);
        story = await Begin();
        await story.CurrentOptions[0].Chosen();
        var book = player.GetRelic<UnlockingGrimoire>()!;
        Check(story.IsFinished && book.Counter == 1, "开锁魔法书初始充能1次");
        var current = new MapPoint(1, 0);
        var map = new MockCraftedActMap(3, 3, current, new MapPoint(1, 3));
        map.Put(1, 1);
        map.Put(2, 1);
        var linked = map.GetPoint(1, 1)!;
        var unlinked = map.GetPoint(2, 1)!;
        current.AddChildPoint(linked);
        run.Map = map;
        run.AddVisitedMapCoord(current.coord);
        var spend = AccessTools.Method(typeof(UnlockingGrimoire).GetNestedType("SpendOnTravel",
            System.Reflection.BindingFlags.NonPublic), "Prefix");
        Check(MapTravel.GetTravelablePointsFrom(run, current).Contains(unlinked), "有充能时原生地图开放未连线的下一层地点");
        spend.Invoke(null, [manager, linked.coord]);
        Check(book.Counter == 1, "走原线路无消耗");
        spend.Invoke(null, [manager, unlinked.coord]);
        Check(book.Counter == 0 && !MapTravel.GetTravelablePointsFrom(run, current).Contains(unlinked), "另选路线扣费，耗尽后恢复原线路");
        var elite = new CombatRoom(ModelDb.AllEncounters.First(encounter => encounter.RoomType == RoomType.Elite).ToMutable(), run);
        await book.AfterCombatVictory(elite);
        Check(book.Counter == 1, "精英胜利恢复1次充能");

        story = await Begin();
        var selector = new TestCardSelector();
        using var selection = CombatTestState.UseSelector(selector);
        var chosen = player.Deck.Cards.First(card => ModelDb.Enchantment<FrenziedFlame>().CanEnchant(card));
        selector.PrepareToSelect([chosen]);
        var maxHp = player.Creature.MaxHp;
        await story.CurrentOptions[1].Chosen();
        Check(story.IsFinished && player.Creature.MaxHp == maxHp - 10 && chosen.Enchantment is FrenziedFlame,
            "梅琳娜路线扣10点最大生命并赋予癫火");
        story = await Begin();
        await story.CurrentOptions[2].Chosen();
        Check(story.IsFinished && player.Deck.Cards.OfType<CometAzur>().Count() == 1, "彗星亚兹勒进入永久牌组");

        var room = new CombatRoom(ModelDb.Encounter<TurretOperatorWeak>().ToMutable(), run);
        run.PushRoom(room);
        var combat = room.CombatState;
        combat.AddPlayer(player);
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, null);
        combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(500);
        enemy.SetCurrentHpInternal(500);
        CombatManager.Instance.SetUpCombat(combat);
        CombatTestState.SetInProgress(true);
        var context = new ThrowingPlayerChoiceContext();
        var comet = combat.CreateCard<CometAzur>(player);
        await CardPileCmd.Add(comet, PileType.Discard);
        await ManaCmd.Generate(player, PileType.Discard, 1);
        await ManaCmd.Generate(player, PileType.Draw, 1);

        var beforeTurnEnd = AccessTools.Method(typeof(Hook), "BeforeSideTurnEnd") ??
            AccessTools.Method(typeof(Hook), "BeforeTurnEnd");
        Task EndTurn() => (Task)beforeTurnEnd.Invoke(null, [combat, CombatSide.Player, new[] { player.Creature }])!;
        await EndTurn();
        Check(enemy.CurrentHp == 500 && ManaCmd.Total(player) == 2, "魔力不够时不消耗、不打出");
        await ManaCmd.Generate(player, PileType.Hand, 2);
        await EndTurn();
        Check(enemy.CurrentHp == 478 && comet.Pile?.Type == PileType.Discard &&
            !ManaCmd.InPile(player, PileType.Discard).Any() && !ManaCmd.InPile(player, PileType.Draw).Any() &&
            ManaCmd.InPile(player, PileType.Hand).Count() == 1, "按弃抽手顺序消耗3张，造成22伤害并进入弃牌堆");
        CardCmd.Upgrade(comet);
        await ManaCmd.Generate(player, PileType.Draw, 1);
        await EndTurn();
        Check(enemy.CurrentHp == 456 && ManaCmd.Total(player) == 0, "升级后仅消耗2张魔力，伤害保持22");

        var attack = combat.CreateCard<StrikeFrieren>(player);
        CardCmd.Enchant<FrenziedFlame>(attack, 1);
        await CardPileCmd.Add(attack, PileType.Hand);
        await CardPileCmd.Add(combat.CreateCard<DefendFrieren>(player), PileType.Hand);
        await CardPileCmd.Add(combat.CreateCard<DefendFrieren>(player), PileType.Hand);
        await attack.OnPlayWrapper(context, enemy, false, new ResourceInfo
            { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, true);
        Check(ManaCmd.InPile(player, PileType.Hand).Count() == 2 &&
            player.PlayerCombatState!.ExhaustPile.Cards.OfType<DefendFrieren>().Count() == 2, "癫火消耗全部余牌，补同量魔力");
        await CardPileCmd.Add(attack, PileType.Hand);
        await attack.OnPlayWrapper(context, enemy, false, new ResourceInfo
            { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, true);
        Check(ManaCmd.InPile(player, PileType.Hand).Count() == 2, "癫火同一场战斗只触发一次");
        CombatTestState.SetInProgress(false);
        CombatManager.Instance.Reset(true);
        manager.CleanUp();
        return checks;
    }

    private static async Task Snapshot(Node root, EldenRingAdventure story)
    {
        var hide = MegaCrit.Sts2.Core.Debug.DebugHotkey.hideEventUi;
        if (!InputMap.HasAction(hide)) InputMap.AddAction(hide);
        var host = new Control { Size = new Vector2(1920, 1080) };
        root.AddChild(host);
        var layout = story.CreateScene().Instantiate<NEventLayout>();
        host.AddChild(layout);
        story.SetNode(layout);
        layout.SetEvent(story);
        layout.SetTitle(story.Title.GetFormattedText());
        layout.SetDescription(story.Description!.GetFormattedText());
        layout.AddOptions(story.CurrentOptions);
        layout.OnSetupComplete();
        for (int i = 0; i < 5; i++) await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
        foreach (var tween in root.GetTree().GetProcessedTweens()) tween.CustomStep(10);
        await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
        root.GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://../../artifacts/elden-ring-event.png"));
        layout.ClearOptions();
        host.QueueFree();
        await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
