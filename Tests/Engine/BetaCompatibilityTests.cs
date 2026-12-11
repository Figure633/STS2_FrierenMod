using FrierenMod.Scripts.Characters;
using FrierenMod.Scripts.Powers;
using FrierenMod.Scripts.Presentation;
using FrierenMod.Scripts.Shared.Compatibility;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;
using MegaCrit.Sts2.Core.ValueProps;

public static class BetaCompatibilityTests
{
    public static async Task<int> Run()
    {
        var stats = new CharacterStats();
        var standard = AccessTools.Property(typeof(CharacterStats), "StandardStats");
        var standardStats = standard?.GetValue(stats) ?? stats;
        SetStats(standardStats, 3, 1, 2600);
        if (standard != null)
            SetStats(AccessTools.Property(typeof(CharacterStats), "BlitzStatsMultiplayer").GetValue(stats)!, 2, 4, 1500);
        var totals = ((long Wins, long Losses, long Fastest))AccessTools.Method(
            typeof(NewSlotBackAchievements), "ReadRunTotals").Invoke(null, [stats])!;
        Check(totals == (standard == null ? (3L, 1L, 2600L) : (5L, 5L, 1500L)), "卡背战绩未正确读取");

        var player = Player.CreateForNewRun<Frieren>(UnlockState.all, 1);
        var run = RunState.CreateForTest([player], seed: "FRIEREN-BETA-COMPAT");
        RunManager.Instance.SetUpTest(run, new NetSingleplayerGameService());
        MegaCrit.Sts2.Core.Context.LocalContext.NetId = 1;
        var combat = new CombatState(runState: run);
        combat.AddPlayer(player);
        var enemy = combat.CreateCreature(ModelDb.Monster<Axebot>().ToMutable(), CombatSide.Enemy, null);
        combat.AddCreature(enemy);
        CombatManager.Instance.SetUpCombat(combat);
        CombatTestState.SetInProgress(true);
        var context = new ThrowingPlayerChoiceContext();
        await PowerCmd.Apply<AuraElegancePower>(context, enemy, 4, enemy, null);
        var power = enemy.GetPower<AuraElegancePower>()!;

        var hook = AccessTools.DeclaredMethod(typeof(AbstractModel), "ModifyHpLostAfterOstyLate");
        bool supportsPreview = hook.GetParameters().Length == 6;
        if (supportsPreview)
        {
            var timing = hook.GetParameters()[5].ParameterType;
            foreach (var preview in new[] { "Immediate", "Poison" })
            {
                decimal previewDamage = (decimal)hook.Invoke(power, [enemy, 8m, ValueProp.Unpowered, player.Creature, null,
                    Enum.Parse(timing, preview)])!;
                Check(previewDamage == 5 && power.StoredMana == 3, "伤害预览消耗了魔力或显示了错误伤害");
            }
            await power.AfterModifyingHpLostAfterOsty();
            Check(power.StoredMana == 3, "伤害预览污染了待结算魔力");
        }

        int before = enemy.CurrentHp;
        await GameApi.Damage(context, enemy, 8, ValueProp.Unpowered, player.Creature, null);
        Check(before - enemy.CurrentHp == 5 && power.StoredMana == 0 && power.LastAbsorbed == 3,
            "实伤未恰好扣除 3 点魔力并抵消 3 点伤害");
        return supportsPreview ? 3 : 2;
    }

    private static void SetStats(object stats, int wins, int losses, long fastest)
    {
        AccessTools.Property(stats.GetType(), "TotalWins").SetValue(stats, wins);
        AccessTools.Property(stats.GetType(), "TotalLosses").SetValue(stats, losses);
        AccessTools.Property(stats.GetType(), "FastestWinTime").SetValue(stats, fastest);
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }
}
