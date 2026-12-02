using BaseLib.Abstracts;
using FrierenMod.Scripts.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Enchantments;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace FrierenMod.Scripts.Enchantments;

public sealed class OneMore : CustomEnchantmentModel
{
    private HashSet<Creature> _possibleKills = [];

    public const string MaskIconPath = "res://FrierenMod/images/enchantments/OneMore.png";
    protected override string CustomIconPath => MaskIconPath;
    public override bool HasExtraCardText => true;
    public override bool CanEnchantCardType(CardType type) => type == CardType.Attack;

    public override Task AfterDamageGiven(PlayerChoiceContext context, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? cardSource)
    {
        if (Status == EnchantmentStatus.Normal && cardSource != null && cardSource == Card &&
            dealer == Card.Owner.Creature && target.IsEnemy && target.IsDead && result.WasTargetKilled &&
            target.Powers.All(power => power.ShouldOwnerDeathTriggerFatal()))
            _possibleKills.Add(target);
        return Task.CompletedTask;
    }

    public override async Task AfterDeath(PlayerChoiceContext context, Creature creature, CardModel? source, bool wasRemovalPrevented,
        float deathAnimLength)
    {
        if (!_possibleKills.Remove(creature) || wasRemovalPrevented || creature.IsAlive ||
            Status != EnchantmentStatus.Normal)
            return;

        // 伤害先登记归属，死亡确认后再兑现，复活和代伤不会抢占本场机会。
        Status = EnchantmentStatus.Disabled;
        _possibleKills.Clear();
        var owner = Card.Owner.Creature;
        await PowerCmd.Apply<OneMoreTurnPower>(context, owner, 1, owner, Card);
    }

    public override Task AfterCardPlayed(PlayerChoiceContext context, CardPlay play)
    {
        if (play.Card == Card) _possibleKills.Clear();
        return Task.CompletedTask;
    }

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _possibleKills = [];
    }
}
