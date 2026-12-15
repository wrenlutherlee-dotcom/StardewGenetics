namespace StardewGenetics.Host;

/// <summary>联合事务完成后执行的宿主实体收尾；失败时必须保持会话隔离。</summary>
internal interface IHostPostCommitAction
{
    bool TryComplete();
}
