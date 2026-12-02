using FrierenMod.Scripts.Enchantments;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace FrierenMod.Scripts.Powers;

public sealed class OneMoreTurnPower : FrierenPower
{
    private bool _takingTurn;

    public override string CustomPackedIconPath => OneMore.MaskIconPath;
    public override string CustomBigIconPath => OneMore.MaskIconPath;

    public override bool ShouldTakeExtraTurn(Player player)
    {
        if (player != Owner.Player || Amount <= 0) return false;

        // 原生同一次换边只给一回合。先让其他额外回合效果结算，再使用这一层。
        _takingTurn = Owner.CombatState?.IterateHookListeners()
            .Any(model => model is not OneMoreTurnPower && model.ShouldTakeExtraTurn(player)) != true;
        return _takingTurn;
    }

    public override async Task AfterTakingExtraTurn(Player player)
    {
        if (player != Owner.Player || !_takingTurn) return;
        _takingTurn = false;
        await PowerCmd.Decrement(this);
    }
}
