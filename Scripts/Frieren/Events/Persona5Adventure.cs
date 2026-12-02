using FrierenMod.Scripts.Enchantments;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace FrierenMod.Scripts.Events;

public sealed class Persona5Adventure : FrierenStoryEvent
{
    protected override string[] Portraits => ["Previewp5r"];

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var deck = Owner!.Deck.Cards;
        return [
            Choice("CALLING_CARD", SendCallingCard, deck.Any(card => card.IsUpgradable)),
            new(this, deck.Any(ModelDb.Enchantment<OneMore>().CanEnchant) ? FormBonds : null,
                $"{Id.Entry}.pages.INITIAL.options.BONDS", HoverTipFactory.FromEnchantment<OneMore>()),
            Choice("SLEEP", Sleep)
        ];
    }

    private Task SendCallingCard()
    {
        var candidates = Owner!.Deck.Cards.Where(card => card.IsUpgradable).ToList();
        var upgraded = new List<CardModel>(2);
        while (upgraded.Count < 2 && candidates.Count > 0)
        {
            int index = Rng.NextInt(candidates.Count);
            upgraded.Add(candidates[index]);
            candidates.RemoveAt(index);
        }
        CardCmd.Upgrade(upgraded, CardPreviewStyle.EventLayout);
        Finish("CALLING_CARD", 0);
        return Task.CompletedTask;
    }

    private async Task FormBonds()
    {
        var card = (await CardSelectCmd.FromDeckForEnchantment(Owner!, ModelDb.Enchantment<OneMore>(), 1,
            new CardSelectorPrefs(CardSelectorPrefs.EnchantSelectionPrompt, 1))).FirstOrDefault();
        if (card != null)
        {
            CardCmd.Enchant<OneMore>(card, 1);
            var animation = NCardEnchantVfx.Create(card);
            if (animation != null) NRun.Instance?.GlobalUi.CardPreviewContainer.AddChildSafely(animation);
        }
        Finish("BONDS", 0);
    }

    private async Task Sleep()
    {
        await CreatureCmd.Heal(Owner!.Creature, 15);
        Finish("SLEEP", 0);
    }
}
