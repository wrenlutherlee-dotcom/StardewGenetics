# Species mapping / 物种映射

JSON packs may declare Bindings after Species, or trusted C# extensions may call RegisterBinding during startup. A binding maps AdapterId, ObjectId and Role to an owned SpeciesId. For Stardew inventory items use AdapterId "stardew", the qualified item ID, and Role "item". Seed and harvested item IDs can map to the same species. Duplicate keys are rejected. When discovery receives the frozen mapping registry, bound items without a mapping block the scan; unbound items remain ordinary. Actual game ID existence, crop/plant roles, generic gamete carriers, and runtime fingerprint inclusion for code registrations remain pending. No gameplay writes.

JSON 内容包可声明 Bindings，或可信 C# 拓展在启动期调用 RegisterBinding。映射将 AdapterId、ObjectId、Role 关联至自身命名空间的 SpeciesId。星露谷库存物品使用 stardew、限定物品 ID、item；种子与收获物可映射同一物种。重复键拒绝注册。发现容器时传入冻结映射目录，已绑定但无映射的物品阻止扫描，未绑定物品仍视为普通物品。实际游戏 ID 存在性、植株角色、通用配子载体及代码注册的运行时指纹尚待处理。未开放玩法写入。
