# Static review 01 / 静态审查 01

Reviewed kernel import/export, direct reproduction, reproduction eligibility, chromosome editing, sparse phase test and standalone project definition. The kernel now explicitly rejects unsupported copy positions and exports the current definition fingerprint (not a complete rules fingerprint). Direct reproduction no longer accepts a boolean as proof of pollination; use PollinationService. The legacy transferConfirmed parameter remains for source compatibility during alpha and is ignored for pollination.

审查旧内核导入导出、直接生殖、生殖资格、染色体编辑、稀疏相位测试及独立项目定义。旧内核显式拒绝不支持的副本位置，导出当前定义指纹（并非完整规则指纹）。直接生殖不再接受布尔值作为授粉凭据，须使用 PollinationService。Alpha 阶段暂保留 transferConfirmed 参数，授粉时不再采用。

Remaining risks: legacy adapter still has separate rules and may throw on unsupported parents; pollination state is not durable; old copied tests require compile verification; no unified sparse offspring policy. This is a partial static review, not a successful build or complete audit.

剩余风险：旧适配器仍有独立规则且可能对不支持的亲本抛异常；授粉状态尚未持久化；复制的旧测试需要编译验证；尚无统一稀疏子代策略。本次仅为部分静态审查，不代表编译成功或完整审核。
