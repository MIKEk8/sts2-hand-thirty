using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace HandThirty;

// The game discovers mod INetAction types and registers them with its action queue.
public struct NetHandLimitChange : INetAction
{
    internal byte Limit;
    internal bool InCombat;

    public void Serialize(PacketWriter writer)
    {
        writer.WriteByte(Limit);
        writer.WriteBool(InCombat);
    }

    public void Deserialize(PacketReader reader)
    {
        Limit = reader.ReadByte();
        InCombat = reader.ReadBool();
    }

    public GameAction ToGameAction(Player player) => new ChangeHandLimitAction(player.NetId, Limit, InCombat);
}

internal sealed class ChangeHandLimitAction(ulong owner, int limit, bool inCombat) : GameAction
{
    public override ulong OwnerId => owner;

    public override GameActionType ActionType =>
        inCombat ? GameActionType.CombatPlayPhaseOnly : GameActionType.NonCombat;

    protected override Task ExecuteAction()
    {
        CoopHandLimit.ApplyHostChange(owner, limit);
        return Task.CompletedTask;
    }

    public override INetAction ToNetAction() => new NetHandLimitChange
    {
        Limit = checked((byte)limit),
        InCombat = inCombat
    };

    public override string ToString() => $"HandThirty change hand limit to {limit}";
}
