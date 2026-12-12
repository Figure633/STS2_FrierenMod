using System.Reflection;
using System.Runtime.CompilerServices;
using BaseLib.Utils;
using FrierenMod.Scripts.Presentation;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace FrierenMod.Scripts.Encounters;

// 与原生 LobbyBeginRunMessage 使用同一条可靠有序通道，在生成房间前送达。
public struct FrierenLobbyRules : INetMessage, IPacketSerializable
{
    public bool AllowMixed;
    public bool AllowOtherBosses;
    public bool ShouldBroadcast => false;
    public bool ShouldBuffer => true;
    public NetTransferMode Mode => NetTransferMode.Reliable;
    public LogLevel LogLevel => LogLevel.VeryDebug;
    public void Serialize(PacketWriter writer) { writer.WriteBool(AllowMixed); writer.WriteBool(AllowOtherBosses); }
    public void Deserialize(PacketReader reader) { AllowMixed = reader.ReadBool(); AllowOtherBosses = reader.ReadBool(); }
}

internal static class FrierenRunRules
{
    // 未写入字段的旧存档仍按原来的全队限制筛选，不回填本机设置。
    private static readonly SavedSpireField<Player, bool> Mixed = new(() => false, "FrierenMixedParty");
    private static readonly SavedSpireField<Player, bool> OtherBosses = new(() => false, "FrierenOtherBosses");
    public static bool AllowMixed(IRunState run) => Mixed.Get(run.Players[0]);
    public static bool AllowOtherBosses(IRunState run) => run.Players.Count == 1
        ? PresentationSettings.AllowOtherActTwoBosses : OtherBosses.Get(run.Players[0]);

    // 大厅清理可能早于跑局初始化，配置随大厅对象保留到新局创建，不能跨局复用。
    private sealed class Pending
    {
        public FrierenLobbyRules? Rules;
        public NetClientGameService? Client;
        public void Receive(FrierenLobbyRules rules, ulong sender)
        {
            if (Client?.HostNetId == sender) Rules ??= rules;
        }
    }
    private static readonly ConditionalWeakTable<StartRunLobby, Pending> Lobbies = new();

    [HarmonyPatch]
    private static class Listen
    {
        // 每日挑战的构造器也会调用这个基础构造器。
        private static MethodBase TargetMethod() => AccessTools.GetDeclaredConstructors(typeof(StartRunLobby))
            .Where(c => !c.IsStatic).MinBy(c => c.GetParameters().Length)!;

        private static void Postfix(StartRunLobby __instance)
        {
            if (__instance.NetService is not NetClientGameService client) return;
            var pending = new Pending { Client = client };
            Lobbies.Add(__instance, pending);
            client.RegisterMessageHandler<FrierenLobbyRules>(pending.Receive);
        }
    }

    [HarmonyPatch(typeof(StartRunLobby), nameof(StartRunLobby.CleanUp))]
    private static class StopListening
    {
        private static void Prefix(StartRunLobby __instance)
        {
            if (!Lobbies.TryGetValue(__instance, out var pending) || pending.Client is not { } client) return;
            client.UnregisterMessageHandler<FrierenLobbyRules>(pending.Receive);
            pending.Client = null;
        }
    }

    [HarmonyPatch(typeof(StartRunLobby), "BeginRunForAllPlayers")]
    private static class SendBeforeStart
    {
        private static void Prefix(StartRunLobby __instance)
        {
            if (__instance.NetService.Type != NetGameType.Host || Lobbies.TryGetValue(__instance, out _)) return;
            var rules = new FrierenLobbyRules {
                AllowMixed = PresentationSettings.AllowMixedParty,
                AllowOtherBosses = PresentationSettings.AllowOtherActTwoBosses
            };
            Lobbies.Add(__instance, new Pending { Rules = rules });
            __instance.NetService.SendMessage(rules);
        }
    }

    [HarmonyPatch(typeof(RunManager), nameof(RunManager.SetUpNewMultiplayer))]
    private static class SaveAtStart
    {
        private static void Prefix(RunState state, StartRunLobby lobby)
        {
            if (!Lobbies.TryGetValue(lobby, out var pending) || pending.Rules is not { } rules)
                throw new InvalidOperationException("未收到房主的芙莉莲联机设置，请检查双方模组版本。");
            foreach (var player in state.Players)
            {
                Mixed.Set(player, rules.AllowMixed);
                OtherBosses.Set(player, rules.AllowOtherBosses);
            }
        }
    }
}
