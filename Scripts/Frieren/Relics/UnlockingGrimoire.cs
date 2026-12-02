using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace FrierenMod.Scripts.Relics;

public sealed class UnlockingGrimoire : CountingFrierenRelic
{
    public override RelicRarity Rarity => RelicRarity.Event;

    public override Task AfterObtained()
    {
        Counter = 1;
        return Task.CompletedTask;
    }

    public override Task AfterCombatVictory(CombatRoom room)
    {
        if (room.RoomType == RoomType.Elite && !room.IsPreFinished)
        {
            Counter++;
            Flash();
        }
        return Task.CompletedTask;
    }

    private static UnlockingGrimoire? ChargedBook(IRunState run) =>
        run.Players.OrderBy(player => player.NetId).Select(player => player.GetRelic<UnlockingGrimoire>())
            .FirstOrDefault(book => book is { Counter: > 0, IsMelted: false });

    [HarmonyPatch(typeof(MapTravel), nameof(MapTravel.GetTravelablePointsFrom))]
    private static class AllowAlternateRoute
    {
        private static void Postfix(IRunState runState, MapPoint currentPoint, ref IEnumerable<MapPoint> __result)
        {
            if (ChargedBook(runState) != null)
                __result = runState.Map.GetPointsInRow(currentPoint.coord.row + 1);
        }
    }

    [HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterMapCoord))]
    private static class SpendOnTravel
    {
        private static void Prefix(RunManager __instance, MapCoord coord)
        {
            var run = __instance.DebugOnlyGetState();
            if (run?.CurrentMapPoint is not { } current || coord.row != current.coord.row + 1 ||
                run.VisitedMapCoords.Contains(coord) || current.Children.Any(point => point.coord == coord) ||
                !run.Map.GetPointsInRow(coord.row).Any(point => point.coord == coord))
                return;

            // 原生自由行动已允许的路线无需借书。扣费在进入房间和自动存档前完成。
            if (ChargedBook(run) is not { } book || Hook.ShouldAllowFreeTravel(run)) return;
            book.Counter--;
            book.Flash();
        }
    }
}
