namespace StardewGenetics.Persistence;

/// <summary>跨玩家物品交接阶段；不确定状态不得自动补发或回滚。</summary>
public enum GeneBankTransferPhase
{
    Prepared, HandoffStarted, HandoffConfirmed, Committed, Cancelled, RecoveryRequired
}

/// <summary>独立事务状态机。调用方必须持久化阶段并验证物品交接证据。</summary>
public sealed class GeneBankTransfer
{
    /// <summary>事务标识。</summary>
    public Guid Id { get; }
    /// <summary>请求玩家标识。</summary>
    public long PlayerId { get; }
    /// <summary>当前事务阶段。</summary>
    public GeneBankTransferPhase Phase { get; private set; }

    /// <summary>创建尚未转移物品的事务。</summary>
    public GeneBankTransfer(Guid id, long playerId)
    {
        if (id == Guid.Empty) throw new ArgumentException(nameof(id));
        Id = id;
        PlayerId = playerId;
        Phase = GeneBankTransferPhase.Prepared;
    }

    /// <summary>仅允许合法阶段迁移；终态不能重新执行。</summary>
    public bool TryAdvance(GeneBankTransferPhase next)
    {
        if (!CanAdvance(Phase, next)) return false;
        Phase = next;
        return true;
    }

    /// <summary>验证已保存阶段的合法迁移。</summary>
    public static bool CanAdvance(GeneBankTransferPhase current, GeneBankTransferPhase next) =>
        (current, next) switch
        {
            (GeneBankTransferPhase.Prepared, GeneBankTransferPhase.HandoffStarted or GeneBankTransferPhase.Cancelled) => true,
            (GeneBankTransferPhase.HandoffStarted, GeneBankTransferPhase.HandoffConfirmed or GeneBankTransferPhase.RecoveryRequired) => true,
            (GeneBankTransferPhase.HandoffConfirmed, GeneBankTransferPhase.Committed or GeneBankTransferPhase.RecoveryRequired) => true,
            _ => false
        };

    /// <summary>连接中断时，仅未开始交接的事务可以直接取消。</summary>
    public void Interrupt()
    {
        if (Phase == GeneBankTransferPhase.Prepared) TryAdvance(GeneBankTransferPhase.Cancelled);
        else if (Phase == GeneBankTransferPhase.HandoffStarted || Phase == GeneBankTransferPhase.HandoffConfirmed)
            TryAdvance(GeneBankTransferPhase.RecoveryRequired);
    }
}
