using BaseLib.Abstracts;
using FrierenMod.Scripts.Mechanics;
using FrierenMod.Scripts.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.ValueProps;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;

namespace FrierenMod.Scripts.Monsters;

public sealed class AuraSoldier : CustomMonsterModel
{
    private bool _released;
    private bool? _guardNext;
    private bool _pairedStrike;
    private bool _applyWeak;
    public bool GuardFirst { get; set; }
    public bool Enhanced => AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 1, 0) == 1;
    public int AttackDamage => Enhanced ? 9 : 7;
    public int GuardAmount => Enhanced ? 12 : 10;
    public override int MinInitialHp => 40;
    public override int MaxInitialHp => 40;
    public override string CustomVisualPath => "res://FrierenMod/scenes/aura_soldier_combat.tscn";
    public override Task AfterAddedToRoom() => PowerCmd.Apply<AuraSoulPower>(new ThrowingPlayerChoiceContext(), Creature, 1, Creature, null);

    private Aura? Leader => CombatState.Enemies.FirstOrDefault(c => c.IsAlive && c.Monster is Aura)?.Monster as Aura;

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var strike = new MoveState("STRIKE", Strike, new SingleAttackIntent(() => AttackDamage), new SoldierDebuffIntent());
        var guard = new MoveState("GUARD", Guard, new DefendIntent());
        strike.FollowUpState = guard;
        guard.FollowUpState = strike;
        return new MonsterMoveStateMachine([strike, guard], GuardFirst ? guard : strike);
    }

    // 只在行动实际执行后推进轮换。冥想时双攻，保留两人的普通攻防顺序和下一种负面。
    internal void PlanMove(Aura aura, bool bothAlive)
    {
        if (MoveStateMachine == null || NextMove.Id is not ("STRIKE" or "GUARD")) return;
        bool meditate = aura.NextMove.Id == "MEDITATE";
        _pairedStrike = meditate && bothAlive;
        _applyWeak = _pairedStrike ? GuardFirst : aura.WeakNext;
        string id = !meditate && (_guardNext ?? GuardFirst) ? "GUARD" : "STRIKE";
        if (NextMove.Id != id)
            SetMoveImmediate((MoveState)MoveStateMachine.States[id], forceTransition: true);
    }

    private async Task Strike(IReadOnlyList<Creature> targets)
    {
        if (!_pairedStrike)
        {
            _guardNext = true;
            if (Leader is { } aura) aura.WeakNext = !_applyWeak;
        }

        await DamageCmd.Attack(AttackDamage).FromMonster(this).WithHitFx("vfx/vfx_attack_slash").Execute(null);
        var context = new ThrowingPlayerChoiceContext();
        if (_applyWeak)
            await PowerCmd.Apply<WeakPower>(context, targets, 1, Creature, null);
        else
            await PowerCmd.Apply<FrailPower>(context, targets, 1, Creature, null);
    }

    private async Task Guard(IReadOnlyList<Creature> targets)
    {
        _guardNext = false;
        if (Leader is { } aura)
            await CreatureCmd.GainBlock(aura.Creature, GuardAmount, ValueProp.Unpowered, null);
    }

    private sealed class SoldierDebuffIntent : DebuffIntent
    {
        protected override LocString GetIntentDescription(IEnumerable<Creature> targets, Creature owner)
        {
            var description = new LocString("monsters", "FRIERENMOD-AURA_SOLDIER.strikeDebuff");
            var power = owner.Monster is AuraSoldier { _applyWeak: true }
                ? ModelDb.Power<WeakPower>().Title
                : ModelDb.Power<FrailPower>().Title;
            description.Add("Power", power);
            return description;
        }
    }

    public override async Task AfterDeath(PlayerChoiceContext context, Creature creature, MegaCrit.Sts2.Core.Models.CardModel? source, bool prevented, float animLength)
    {
        if (creature != Creature || prevented || _released) return;
        _released = true;
        if (Leader is not { } aura) return;
        await aura.ChangeMana(-AuraSoulPower.ManaLossPerPlayer * aura.PlayerCount);
        foreach (var player in CombatState.Players.Where(p => p.Creature.IsAlive))
            await ManaCmd.Generate(player, PileType.Discard, 10, previewTime: 0.15f, fastAnimation: true);
        // 死亡只结算资源；召唤资格留给下一次正常行动选择，不改写已公布的意图。
    }
}
