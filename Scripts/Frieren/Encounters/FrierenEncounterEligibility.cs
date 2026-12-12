using FrierenMod.Scripts.Characters;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace FrierenMod.Scripts.Encounters;

// 原生 Act 会缓存候选池；每次取池时按当前队伍过滤，不能把角色条件缓存到全局模型中。
[HarmonyPatch(typeof(ActModel), nameof(ActModel.AllBossEncounters), MethodType.Getter)]
public static class FrierenEncounterEligibility
{
    public static bool IsFrierenRun(IRunState? run)
    {
        if (run is not { Players.Count: > 0 }) return false;
        int count = run.Players.Count(p => p.Character is Frieren);
        return count > 0 && (count == run.Players.Count || FrierenRunRules.AllowMixed(run));
    }
    private static void Postfix(ref IEnumerable<EncounterModel> __result) {
        if (!IsFrierenRun(RunManager.Instance.DebugOnlyGetState()))
            __result = __result.Where(e => e is not SpiegelFrierenEncounter and not AuraEncounter);
    }

    [HarmonyPatch(typeof(ActModel), nameof(ActModel.ValidateRoomsAfterLoad))]
    private static class RepairSavedBoss
    {
        private static void Postfix(ActModel __instance, Rng rng) {
            if (IsFrierenRun(RunManager.Instance.DebugOnlyGetState())) return;
            if (__instance.BossEncounter is SpiegelFrierenEncounter or AuraEncounter)
                __instance.SetBossEncounter(rng.NextItem(__instance.AllBossEncounters.Where(e => e.Id != __instance.SecondBossEncounter?.Id)));
            if (__instance.SecondBossEncounter is SpiegelFrierenEncounter or AuraEncounter)
                __instance.SetSecondBossEncounter(rng.NextItem(__instance.AllBossEncounters.Where(e => e.Id != __instance.BossEncounter.Id)));
        }
    }
}
