using FrierenMod.Scripts.Ancients;
using FrierenMod.Scripts.Characters;
using FrierenMod.Scripts.Encounters;
using FrierenMod.Scripts.Events;
using FrierenMod.Scripts.Presentation;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.Unlocks;

// 走原生大厅开局消息和 SetUpNewMultiplayer，双方设置相反，房主使用铁甲战士。
internal sealed class MixedLobbyTests : IStartRunLobbyListener
{
    private bool started;
    public void PlayerConnected(StartRunLobbyPlayer player) { }
    public void PlayerChanged(StartRunLobbyPlayer player) { }
    public void AscensionChanged() { }
    public void SeedChanged() { }
    public void ModifiersChanged() { }
    public void GameModeChanged() { }
    public void MaxAscensionChanged() { }
    public void RemotePlayerDisconnected(StartRunLobbyPlayer player) { }
    public void BeginRun(string seed, List<ActModel> acts, IReadOnlyList<ModifierModel> modifiers) => started = true;
    public void LocalPlayerDisconnected(NetErrorInfo info) { }

    public static async Task Run(INetGameService service, bool host, string mode, Func<string, Task> barrier,
        Func<Func<bool>, string, Task> wait, Action<bool, string> check)
    {
        bool enabled = mode != "Off", random = mode == "Random";
        LocalContext.NetId = service.NetId;
        check(!PresentationSettings.AllowMixedParty, "混合队伍默认关闭");
        var p1 = Player.CreateForNewRun<Ironclad>(UnlockState.all, 1);
        var p2 = Player.CreateForNewRun<Frieren>(UnlockState.all, 2);
        const string seed = "MIXED_LOBBY";
        var run = RunState.CreateForTest([p1, p2], seed: seed);
        PresentationSettings.AllowMixedParty = host == enabled;
        PresentationSettings.AllowOtherActTwoBosses = host == random;
        check(!FrierenEncounterEligibility.IsFrierenRun(run), "旧混合存档不读当前设置");
        var listener = new MixedLobbyTests();
        var lobby = new StartRunLobby(GameMode.Standard, false, service, listener, 2);
        foreach (var player in run.Players)
            lobby.Players.Add(new StartRunLobbyPlayer { id = player.NetId, character = player.Character,
                unlockState = UnlockState.all.ToSerializable(), slotId = (int)player.NetId - 1, isModded = true });
        await barrier("lobby-ready");
        if (host) AccessTools.Method(typeof(StartRunLobby), "BeginRunForAllPlayers").Invoke(lobby, [seed, new List<ModifierModel>()]);
        await wait(() => listener.started, "原生开局消息");
        lobby.CleanUp(false);
        PresentationSettings.AllowMixedParty = !enabled;
        PresentationSettings.AllowOtherActTwoBosses = !random;
        RunManager.Instance.SetUpNewMultiplayer(run, lobby, false);
        service.SetBufferMessages(false);
        run.CurrentActIndex = 2;
        check(ModelDb.Event<DemonArmyAttack>().IsAllowed(run) == enabled, "第三幕事件只看房主开局选项");
        check(ModelDb.AncientEvent<Serie>().IsValidForAct(run.Acts[2]) == enabled, "赛莉耶与事件使用同一资格");
        check(run.Acts[1].AllBossEncounters.Any(e => e is AuraEncounter) == enabled &&
            run.Acts[2].AllBossEncounters.Any(e => e is SpiegelFrierenEncounter) == enabled, "两个Boss池");
        if (enabled && !random)
            check(run.Acts[1].BossEncounter is AuraEncounter && run.Acts[2].BossEncounter is SpiegelFrierenEncounter, "固定Boss");
        var stats = SaveManager.Instance.Progress.GetOrCreateAncientStats(ModelDb.AncientEvent<Serie>().Id);
        stats.CharStats.Clear();
        if (!host) stats.CharStats.Add(new AncientCharacterStats { Character = p2.Character.Id, Wins = 1 });
        await barrier("serie-ready");
        await SerieFirstVisit.Ensure(run, 2);
        await barrier("serie-done");
        check(SerieFirstVisit.Decision.Get(p1) == (enabled ? 2 : 0) && (run.Acts[2].Ancient is Serie) == enabled, "房主首次遇见赛莉耶");
        if (enabled)
        {
            foreach (var player in run.Players) SerieFirstVisit.Decision.Set(player, 0);
            stats.CharStats.Clear();
            if (host) stats.CharStats.Add(new AncientCharacterStats { Character = p1.Character.Id, Wins = 1 });
            await barrier("return-ready");
            await SerieFirstVisit.Ensure(run, 2);
            await barrier("return-done");
            check(SerieFirstVisit.Decision.Get(p1) == 1, "房主使用铁甲战士见过赛莉耶后不再强制首遇");
        }
        var writer = new PacketWriter();
        RunManager.Instance.ToSave(null).Serialize(writer);
        var reader = new PacketReader();
        reader.Reset(writer.Buffer);
        var packet = new SerializableRun();
        packet.Deserialize(reader);
        var restored = RunState.FromSerializable(packet);
        check(FrierenEncounterEligibility.IsFrierenRun(restored) == enabled &&
            SerieFirstVisit.Decision.Get(restored.Players[0]) == (enabled ? 1 : 0), "网络存档保留队伍资格和赛莉耶首遇");
        var rules = AccessTools.TypeByName("FrierenMod.Scripts.Encounters.FrierenRunRules");
        check((bool)AccessTools.Method(rules, "AllowOtherBosses").Invoke(null, [restored])! == random, "读档保留房主Boss池选择");
    }
}
