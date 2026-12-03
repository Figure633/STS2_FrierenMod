using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using FrierenMod.Scripts.Cards;
using FrierenMod.Scripts.Characters;
using MegaCrit.Sts2.Core.HoverTips;

namespace FrierenMod.Scripts.Relics;
public sealed class GamblerCoin : FrierenRelic
{
    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool HasUponPickupEffect => true;
    public override bool IsAllowedAtNeow(Player player) =>
        player.Character is Frieren && base.IsAllowedAtNeow(player);

    protected override string BigIconPath => PackedIconPath;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => base.ExtraHoverTips.Concat(HoverTipFactory.FromCardWithCardHoverTips<HonestLiving>());
    public override async Task AfterObtained()
    {
        await PlayerCmd.LoseGold(Owner.Gold,Owner,GoldLossType.Lost);
        CardCmd.PreviewCardPileAdd(await CardPileCmd.Add(Owner.RunState.CreateCard<HonestLiving>(Owner),PileType.Deck));
    }
}
