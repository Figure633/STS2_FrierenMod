using FrierenMod.Scripts.Cards;
using FrierenMod.Scripts.Characters;
using FrierenMod.Scripts.Enchantments;
using FrierenMod.Scripts.Events;
using FrierenMod.Scripts.Powers;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Enchantments;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization;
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

public static class Persona5EventTests
{
    public static async Task<int> Run(Node root)
    {
        int checks = 0;
        void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            checks++;
            GD.Print("PASS Persona5：" + label);
        }

        SaveManager.Instance.InitPrefsDataForTest();
        SaveManager.Instance.PrefsSave.FastMode = MegaCrit.Sts2.Core.Settings.FastModeType.Instant;
        LocManager.Instance.SetLanguage("zhs");
        LocalContext.NetId = 1;
        var player = Player.CreateForNewRun<Frieren>(UnlockState.all, 1);
        var ally = Player.CreateForNewRun<Frieren>(UnlockState.all, 2);
        var run = RunState.CreateForTest([player, ally], seed: "PERSONA5-ADVENTURE");
        var manager = RunManager.Instance;
        manager.SetUpTest(run, new NetSingleplayerGameService());

        var canonical = ModelDb.Event<Persona5Adventure>();
        Check(ModelDb.AllSharedEvents.Contains(canonical) && canonical.IsAllowed(run), "加入芙莉莲的随机事件池");
        Persona5Adventure Begin()
        {
            manager.EventSynchronizer.BeginEvent(canonical);
            return (Persona5Adventure)manager.EventSynchronizer.GetLocalEvent();
        }

        var story = Begin();
        Check(story.CurrentOptions.Count == 3 && story.Title.GetFormattedText() == "冒险物语：Persona5" &&
            story.CurrentOptions.All(o => !o.Description.GetFormattedText().Contains("LOC_ERR")), "标题和三个选项正常");
        bool snapshot = OS.GetCmdlineUserArgs().Contains("--ui-snapshot");
        if (snapshot)
        {
            await Snapshot(root, story, "persona5-start.png");
            story = Begin();
        }

        var unupgraded = player.Deck.Cards.Where(card => card.IsUpgradable).ToArray();
        await story.CurrentOptions[0].Chosen();
        Check(story.IsFinished && unupgraded.Count(card => card.IsUpgraded) == 2 &&
            !ally.Deck.Cards.Any(card => card.IsUpgraded), "随机升级自己牌组的两张不同卡");
        string letter = story.Description!.GetFormattedText();
        Check(letter.Contains("[center]傲慢的游戏制作人") && letter.Contains("安东尼阁下") &&
            letter.Contains("让你亲口告白自己的罪行[/center]"), "结算页保留预告信全文及居中标签");
        if (snapshot) await Snapshot(root, story, "persona5-letter.png");

        story = Begin();
        var selector = new TestCardSelector();
        using var selection = CombatTestState.UseSelector(selector);
        var enchantment = ModelDb.Enchantment<OneMore>();
        var attack = player.Deck.Cards.First(enchantment.CanEnchant);
        Check(!player.Deck.Cards.Where(card => card.Type == CardType.Skill).Any(enchantment.CanEnchant), "羁绊附魔仅接受攻击牌");
        selector.PrepareToSelect([attack]);
        await story.CurrentOptions[1].Chosen();
        Check(story.IsFinished && attack.Enchantment is OneMore, "与伙伴培养羁绊后附魔进永久牌组");

        story = Begin();
        player.Creature.SetCurrentHpInternal(20);
        ally.Creature.SetCurrentHpInternal(20);
        await story.CurrentOptions[2].Chosen();
        Check(story.IsFinished && player.Creature.CurrentHp == 35 && ally.Creature.CurrentHp == 20, "睡觉回复自己15点生命");

        var room = new CombatRoom(ModelDb.Encounter<TurretOperatorWeak>().ToMutable(), run);
        run.PushRoom(room);
        var combat = room.CombatState;
        combat.AddPlayer(player);
        combat.AddPlayer(ally);
        Creature CreateEnemy(int hp)
        {
            var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, null);
            combat.AddCreature(enemy);
            enemy.SetMaxHpInternal(hp);
            enemy.SetCurrentHpInternal(hp);
            return enemy;
        }

        var durable = CreateEnemy(200);
        var otherKill = CreateEnemy(1);
        var firstKill = CreateEnemy(1);
        var secondKill = CreateEnemy(1);
        CombatManager.Instance.SetUpCombat(combat);
        CombatTestState.SetInProgress(true);
        var context = new ThrowingPlayerChoiceContext();
        var strike = combat.CreateCard<StrikeFrieren>(player);
        CardCmd.Enchant<OneMore>(strike, 1);
        async Task Use(CardModel card, Creature enemy)
        {
            await CardPileCmd.Add(card, PileType.Hand);
            await card.OnPlayWrapper(context, enemy, false, new ResourceInfo
                { EnergySpent = 1, EnergyValue = 1, StarsSpent = 0, StarValue = 0 }, true);
        }

        await Use(strike, durable);
        await Use(combat.CreateCard<StrikeFrieren>(player), otherKill);
        Check(!Hook.ShouldTakeExtraTurn(combat, player, out _) && strike.Enchantment?.Status == EnchantmentStatus.Normal,
            "未击杀及其它牌击杀均不消耗触发机会");
        await Use(strike, firstKill);
        var pending = player.Creature.GetPower<OneMoreTurnPower>();
        Check(firstKill.IsDead && pending?.Amount == 1 && strike.Enchantment?.Status == EnchantmentStatus.Disabled &&
            !Hook.ShouldTakeExtraTurn(combat, ally, out _), "此牌首次斩杀只为持有人预约额外回合");
        await Use(strike, secondKill);
        Check(secondKill.IsDead && pending?.Amount == 1, "同一张牌再次斩杀不重复预约");

        await PowerCmd.Apply<OpenTheWaygatePower>(context, player.Creature, 1, player.Creature, null);
        var gate = player.Creature.GetPower<OpenTheWaygatePower>()!;
        gate.PendingTurns = 1;
        Check(Hook.ShouldTakeExtraTurn(combat, player, out var source), "原生回合切换识别额外回合资格");
        await Hook.AfterTakingExtraTurn(combat, player, source!);
        Check(gate.PendingTurns == 0 && pending?.Amount == 1 && Hook.ShouldTakeExtraTurn(combat, player, out source),
            "与打开时空之门同回合触发时各兑现一次");
        await Hook.AfterTakingExtraTurn(combat, player, source!);
        Check(!Hook.ShouldTakeExtraTurn(combat, player, out _) && player.Creature.GetPower<OneMoreTurnPower>() == null,
            "额外回合兑现后清除预约");

        CombatTestState.SetInProgress(false);
        CombatManager.Instance.Reset(true);
        manager.CleanUp();
        return checks;
    }

    private static async Task Snapshot(Node root, Persona5Adventure story, string filename)
    {
        var action = MegaCrit.Sts2.Core.Debug.DebugHotkey.hideEventUi;
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        var host = new Control { Size = new Vector2(1920, 1080) };
        root.AddChild(host);
        var layout = story.CreateScene().Instantiate<NEventLayout>();
        host.AddChild(layout);
        story.SetNode(layout);
        layout.SetEvent(story);
        layout.SetTitle(story.Title.GetFormattedText());
        layout.SetDescription(story.Description!.GetFormattedText());
        layout.SetPortrait(story.CreateInitialPortrait());
        layout.AddOptions(story.CurrentOptions);
        layout.OnSetupComplete();
        for (int i = 0; i < 5; i++) await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
        foreach (var tween in root.GetTree().GetProcessedTweens()) tween.CustomStep(10);
        await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
        root.GetViewport().GetTexture().GetImage().SavePng(ProjectSettings.GlobalizePath("res://../../artifacts/" + filename));
        layout.ClearOptions();
        host.QueueFree();
        await root.ToSignal(root.GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
