# Batch origin / 批次来源

Split and merge now record structured source IDs and contributed quantities independently of optional history. The snapshot validates unique origin sequences, existing material references, positive quantities and strictly earlier parent origins. This preserves batch ancestry even with HistoryLevel.Off. It does not record all consumption deltas independently of history, nor expose a public inventory API yet.

拆分和合并独立于可选历史记录保存结构化来源 ID 及贡献数量。快照校验来源序号唯一、材料引用存在、数量为正、父批次来源序号严格早于子批次。即使 HistoryLevel.Off 也保留批次祖先关系。尚未独立记录所有消耗变化，也未开放公共库存 API。
