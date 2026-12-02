using FrierenMod.Scripts.Enchantments;
using FrierenMod.Scripts.Relics;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace FrierenMod.Scripts.Events;

public sealed class EldenRingAdventure : FrierenStoryEvent
{
    private const int MaxHpCost = 10;

    protected override string[] Portraits => ["PreviewelderRing"];

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var player = Owner!;
        bool canEnchant = player.Creature.MaxHp > MaxHpCost &&
            player.Deck.Cards.Any(ModelDb.Enchantment<FrenziedFlame>().CanEnchant);
        return [
            new(this, player.GetRelic<UnlockingGrimoire>() == null ? FindBook : null,
                $"{Id.Entry}.pages.INITIAL.options.BOOK", HoverTipFactory.FromRelic<UnlockingGrimoire>()),
            new(this, canEnchant ? SpeakToMelina : null,
                $"{Id.Entry}.pages.INITIAL.options.MELINA", HoverTipFactory.FromEnchantment<FrenziedFlame>()),
            CardChoice<Cards.CometAzur>("COMET", LearnComet)
        ];
    }

    private async Task FindBook()
    {
        await RelicCmd.Obtain<UnlockingGrimoire>(Owner!);
        Finish("BOOK", 0);
    }

    private async Task SpeakToMelina()
    {
        var player = Owner!;
        var choice = (await CardSelectCmd.FromDeckForEnchantment(player, ModelDb.Enchantment<FrenziedFlame>(), 1,
            new CardSelectorPrefs(CardSelectorPrefs.EnchantSelectionPrompt, 1))).FirstOrDefault();
        if (choice != null)
        {
            await CreatureCmd.LoseMaxHp(new ThrowingPlayerChoiceContext(), player.Creature, MaxHpCost, false);
            CardCmd.Enchant<FrenziedFlame>(choice, 1);
            var animation = NCardEnchantVfx.Create(choice);
            if (animation != null) NRun.Instance?.GlobalUi.CardPreviewContainer.AddChildSafely(animation);
        }
        Finish("MELINA", 0);
    }

    private async Task LearnComet()
    {
        await AddCard<Cards.CometAzur>();
        Finish("COMET", 0);
    }
}
