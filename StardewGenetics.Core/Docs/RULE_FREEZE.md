# Rule freeze / 规则冻结

GeneticsCore.FreezeRules closes direct registration on definition, reproduction, development, permission, engineering, carrier, recipe, mutation, interaction, trait, dosage, phenotype, binding and effect execution registries. It is idempotent and does not freeze save state. Host calls it after all startup registration and before computing the final runtime revision. This is a one-way registration guard, not a sandbox or a guarantee that custom delegates are immutable. Host must freeze effective configuration and use serial startup. Tests added but not executed.

GeneticsCore.FreezeRules 关闭定义、生殖、发育、权限、工程、承载物、配方、突变、互作、性状、剂量、表型、绑定及效果执行注册表的直接注册。可重复调用，不冻结存档状态。宿主在全部启动注册完成后、计算最终运行修订号前调用。此为单向注册保护，不是沙箱，也不保证自定义委托不可变。宿主须冻结有效配置并串行启动。已添加测试但未执行。
