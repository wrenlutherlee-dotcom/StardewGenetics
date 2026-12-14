# Data recovery / 数据恢复

Recovery rules match exact owner, format and version. Current and unrecognized origins are preserved. Fingerprint mismatch alone never authorizes regeneration. Regenerate creates current individual material, removes lineage, material identity and annotations; the host must assign a new founder at G0 and new material ID. Migrate uses an explicit transform. Replacement must pass strict current validation. Special gametes are preserved for extension-specific handling. Raw input is returned for backup.

恢复规则精确匹配所有者、格式及版本。当前及未知来源保留。仅指纹不一致绝不授权重建。Regenerate 生成当前个体材料并清除家系、材料身份和注解；宿主必须登记新始祖 G0 及新材料 ID。Migrate 使用显式转换。替换数据必须通过当前严格校验。特殊配子保留供拓展处理。返回原始输入供备份。

This is a preparation API, not a save migration implementation. Base must identify actual preview formats, preserve vanilla assets and flower appearance where possible, handle special items, reset legacy global lineage/history stores, back up data and atomically write the current origin marker. Lazy recovery of unloaded items and idempotent commit remain host responsibilities. Tests not executed.

这是准备接口而非实际存档迁移。Base 必须识别真实预览格式，保留原版资产及可匹配的花色，处理特殊物品，重置旧全局家系及历史库，备份并原子写入当前来源标记。未加载物品的延迟恢复及幂等提交仍由宿主负责。未运行测试。
