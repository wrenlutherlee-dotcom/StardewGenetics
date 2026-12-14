# Batch API / 批次 API

Resources exposes authorized batch origin queries, including authorization of source references. BatchTransactionSession is a separate host-created capability for split, merge and consume. Requests are owner-scoped, fingerprinted, revision checked and committed through CoreTransactions with an event draft. Host authorization must cover source, destination, quantities and gameplay permissions. This is not yet wired into IStardewGeneticsApi or game inventory; it is a core-only transaction entry point.

Resources 提供授权后的批次来源查询，同时检查来源引用权限。BatchTransactionSession 是宿主独立创建的拆分、合并和消耗能力，按所有者隔离请求、计算指纹、检查修订号，并通过 CoreTransactions 提交及生成事件。宿主授权必须覆盖来源、目标、数量和玩法权限。尚未接入 IStardewGeneticsApi 或游戏库存，仅为核心事务入口。
