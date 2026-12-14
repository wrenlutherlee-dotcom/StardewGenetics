# Alpha development contract / Alpha 开发契约

The published preview is a reference implementation, not a compatibility target. Core may change data formats, configuration and APIs before stabilization. Existing preview code and releases are untouched. Unknown or unsupported data must be rejected without destructive replacement. Generic migration capability remains planned; no preview-specific migrations are required.

已发布预览版仅作为玩法与技术参考，不作为兼容目标。核心稳定前允许修改数据格式、配置及接口。原预览版代码和发布文件不动。未知或不支持的数据应拒绝读取并保留原文，不得破坏性替换。保留通用迁移能力规划，不维护预览版专用迁移。

This commit removes historical regrowth hashes, legacy locus remapping and historical default-template recognition. Current genome format requires explicit chromosome data. The temporary alpha schema identifier changes namespace but is still a partial fingerprint. Lineage localization cleanup, unified data contracts and complete semantic fingerprints remain pending. Existing compatibility tests for current rule changes remain relevant. No build or test execution has been verified.

本次移除历史再生位点哈希、旧位点映射及历史默认模板识别。当前基因组格式要求显式染色体数据。临时 Alpha 规则标识更换命名空间，但仍是部分指纹。家系本地化清理、统一数据契约和完整语义指纹仍待实现。当前规则变更的兼容测试仍有效。尚未验证编译和测试。
