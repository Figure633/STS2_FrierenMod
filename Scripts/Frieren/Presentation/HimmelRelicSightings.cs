using FrierenMod.Scripts.Relics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace FrierenMod.Scripts.Presentation;

internal static class HimmelRelicSightings
{
    internal static void Record(RelicModel? relic, Player? player)
    {
        if (relic is not (HimmelGravestone or StatueOfHimmel or MirroredLotusRing)) return;
        if (player != null && FrierenAchievements.Applies(player))
            SlotBackStore.RecordHimmelRelic(relic.Id.Entry);
    }

    private static Player? LocalPlayer => LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState());

    [HarmonyPatch(typeof(RelicReward), nameof(RelicReward.MarkContentAsSeen))]
    private static class RewardShown
    {
        private static void Postfix(RelicReward __instance) => Record(__instance.Relic, __instance.Player);
    }

    [HarmonyPatch(typeof(NEventOptionButton), nameof(NEventOptionButton._Ready))]
    private static class EventOptionShown
    {
        private static void Postfix(NEventOptionButton __instance) => Record(__instance.Option.Relic, __instance.Event.Owner);
    }

    [HarmonyPatch(typeof(NTreasureRoomRelicHolder), nameof(NTreasureRoomRelicHolder.Initialize))]
    private static class TreasureShown
    {
        private static void Postfix(RelicModel relic) => Record(relic, LocalPlayer);
    }

    [HarmonyPatch(typeof(NMerchantRelic), "UpdateVisual")]
    private static class ShopSlotShown
    {
        private static void Postfix(NMerchantRelic __instance) => Record((__instance.Entry as MerchantRelicEntry)?.Model, LocalPlayer);
    }

    [HarmonyPatch(typeof(NChooseARelicSelection), nameof(NChooseARelicSelection.ShowScreen))]
    private static class SelectionShown
    {
        private static void Postfix(IReadOnlyList<RelicModel> relics)
        {
            foreach (var relic in relics) Record(relic, LocalPlayer);
        }
    }

    // 图鉴批量登记的是无主原型；只有属于本机玩家的实例才作为获得或读档的补充入口。
    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.MarkRelicAsSeen))]
    private static class OwnedRelicSeen
    {
        private static void Postfix(RelicModel relic)
        {
            if (relic.IsMutable) Record(relic, relic.Owner);
        }
    }
}
