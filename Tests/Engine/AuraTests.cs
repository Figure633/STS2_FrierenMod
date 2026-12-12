using FrierenMod.Scripts.Characters;
using FrierenMod.Scripts.Encounters;
using FrierenMod.Scripts.Mechanics;
using FrierenMod.Scripts.Monsters;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

public static class AuraTests
{
    public static async Task<int> Run()
    {
        int checks = 0;
        void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            checks++;
        }

        foreach (int size in new[] { 1, 2 })
        {
            var players = Enumerable.Range(1, size).Select(i => Player.CreateForNewRun<Frieren>(UnlockState.all, (ulong)i)).ToArray();
            bool enhanced = size == 2;
            var run = RunState.CreateForTest(players, ascensionLevel: enhanced ? 9 : 8, seed: "AURA-ROTATION");
            RunManager.Instance.SetUpTest(run, new NetSingleplayerGameService());
            LocalContext.NetId = 1;
            var combat = new CombatState(ModelDb.Encounter<AuraEncounter>().ToMutable(), run);
            foreach (var player in players) combat.AddPlayer(player);
            CombatManager.Instance.SetUpCombat(combat);
            CombatTestState.SetInProgress(true);
            var aura = (Aura)ModelDb.Monster<Aura>().ToMutable();
            var left = (AuraSoldier)ModelDb.Monster<AuraSoldier>().ToMutable();
            var right = (AuraSoldier)ModelDb.Monster<AuraSoldier>().ToMutable();
            right.GuardFirst = true;
            foreach (var (monster, slot) in new (MonsterModel, string)[] { (aura, "Boss"), (left, "Soldier1"), (right, "Soldier2") })
            {
                combat.AddCreature(combat.CreateCreature(monster, CombatSide.Enemy, slot));
                monster.SetUpForCombat();
                await monster.AfterAddedToRoom();
            }
            var targets = combat.PlayerCreatures;
            aura.RollMove(targets);
            left.RollMove(targets);
            right.RollMove(targets);
            Check(aura.NextMove.Id == "BARRAGE" && aura.BarrageDamage == (enhanced ? 8 : 7), "开场连击分档");
            Check(left.AttackDamage == (enhanced ? 9 : 7) && right.GuardAmount == (enhanced ? 12 : 10), "士兵攻防分档");
            Check(left.NextMove.Id == "STRIKE" && right.NextMove.Id == "GUARD", "开场一攻一防");
            var states = aura.MoveStateMachine!.States;
            var roll = (RandomBranchState)states["MEDITATION_ROLL"];
            float Chance() => roll.States.Single(s => s.stateId == "MEDITATE").GetWeight();
            Check(Chance() == 80, "双士兵冥想权重");
            await aura.PerformMove();
            await left.PerformMove();
            await right.PerformMove();
            Check(players.All(p => p.Creature.GetPowerAmount<FrailPower>() == 1), "第一次斩击施加脆弱");

            int counter = CombatTestState.RngCounter(run.Rng.MonsterAi);
            aura.RollMove(targets);
            Check(CombatTestState.RngCounter(run.Rng.MonsterAi) == counter + 1, "连击后只投一次冥想概率");

            // 固定插入冥想，按相反顺序掷士兵意图，检查冥想没有推进普通轮换。
            aura.SetMoveImmediate((MoveState)states["MEDITATE"], true);
            right.RollMove(targets);
            left.RollMove(targets);
            Check(left.IntendsToAttack && right.IntendsToAttack, "冥想双攻");
            await aura.PerformMove();
            await left.PerformMove();
            await right.PerformMove();
            Check(players.All(p => p.Creature.GetPowerAmount<FrailPower>() == 2 &&
                p.Creature.GetPowerAmount<WeakPower>() == 1), "冥想两种负面各施加一次");
            left.RollMove(targets);
            right.RollMove(targets);
            aura.RollMove(targets);
            Check(aura.NextMove.Id == "BARRAGE" && left.NextMove.Id == "GUARD" && right.NextMove.Id == "STRIKE",
                "冥想后恢复攻防，禁止连续冥想");
            // 无界面引擎只校验悬停正文，避免跨游戏版本加载原生意图图集。
            var intent = right.NextMove.Intents.OfType<DebuffIntent>().Single();
            var description = (LocString)HarmonyLib.AccessTools.Method(intent.GetType(), "GetIntentDescription")
                .Invoke(intent, [targets, right.Creature])!;
            Check(description.GetFormattedText().Contains(ModelDb.Power<WeakPower>().Title.GetFormattedText()), "下一次斩击意图显示虚弱");
            await right.PerformMove();
            Check(players.All(p => p.Creature.GetPowerAmount<WeakPower>() == 2), "下一次普通斩击施加虚弱");
            int mana = aura.Mana;
            await CreatureCmd.Kill(left.Creature);
            Check(Chance() == 25 && aura.Mana == mana - 10 * size, "单士兵冥想权重和按人数扣魔力");
            Check(players.All(p => ManaCmd.InPile(p, PileType.Discard).Count() == 10), "亡语每人获得10张魔力");
            await CreatureCmd.Kill(right.Creature);
            Check(Chance() == 0 && aura.NextMove.Id == "BARRAGE", "清场不改写已公布的连击");
            aura.RollMove(targets);
            Check(aura.NextMove.Id == "SUMMON", "清场后下次选招召唤");
            CombatTestState.SetInProgress(false);
            CombatManager.Instance.Reset(true);
            RunManager.Instance.CleanUp();
        }
        return checks;
    }
}
