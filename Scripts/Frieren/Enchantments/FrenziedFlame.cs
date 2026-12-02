using BaseLib.Abstracts;
using FrierenMod.Scripts.Cards;
using FrierenMod.Scripts.Mechanics;
using FrierenMod.Scripts.Shared.Compatibility;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Enchantments;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;

namespace FrierenMod.Scripts.Enchantments;

public sealed class FrenziedFlame : CustomEnchantmentModel
{
    protected override string CustomIconPath => "res://FrierenMod/images/enchantments/FrenziedFlame.png";
    public override bool HasExtraCardText => true;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Mana>();

    public override async Task OnPlay(PlayerChoiceContext context, CardPlay? play)
    {
        if (play?.Card != Card || Status != EnchantmentStatus.Normal || Card.CombatState == null) return;
        Status = EnchantmentStatus.Disabled;
        var hand = Card.Owner.PlayerCombatState!.Hand.Cards.Where(card => card != Card).ToArray();
        foreach (var card in hand)
            await GameApi.Exhaust(context, card);
        await ManaCmd.Generate(Card.Owner, PileType.Hand, hand.Length);
    }
}
