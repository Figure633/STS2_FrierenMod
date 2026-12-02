using FrierenMod.Scripts.Mechanics;
using FrierenMod.Scripts.Shared.Compatibility;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace FrierenMod.Scripts.Cards;

public sealed class CometAzur() : LegendaryCard(2, CardType.Attack, CardRarity.Event, TargetType.AnyEnemy)
{
    private static readonly PileType[] PaymentOrder = [PileType.Discard, PileType.Draw, PileType.Hand];

    public override string CustomBannerMaterialPath => "res://materials/cards/banners/card_banner_ancient_mat.tres";

    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(22, ValueProp.Move), new DynamicVar("Mana", 3)];

    protected override async Task OnPlay(PlayerChoiceContext context, CardPlay play)
    {
        ArgumentNullException.ThrowIfNull(play.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play).Targeting(play.Target).Execute(context);
    }

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || Pile?.Type != PileType.Discard || Owner.Creature.IsDead ||
            CombatState is not { } combat || CombatManager.Instance.IsOverOrEnding ||
            !participants.Contains(Owner.Creature) || !combat.HittableEnemies.Any() ||
            !Hook.ShouldPlay(combat, this, out _, AutoPlayType.Default))
            return;

        int cost = (int)DynamicVars["Mana"].BaseValue;
        var mana = PaymentOrder.SelectMany(pile => ManaCmd.InPile(Owner, pile)).Take(cost).ToArray();
        if (mana.Length != cost) return;

        foreach (var card in mana)
            await GameApi.Exhaust(context, card);
        await CardCmd.AutoPlay(context, this, null);
    }

    protected override void OnUpgrade() => DynamicVars["Mana"].UpgradeValueBy(-1);
}
