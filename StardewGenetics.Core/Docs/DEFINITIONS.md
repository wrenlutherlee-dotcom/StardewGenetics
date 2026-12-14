# Definition registry / 遗传定义注册

This alpha prototype registers versioned chromosome/locus/allele schemas and independent species templates. Multiple species can share a schema. IDs are ordinal and case-sensitive; content packs should namespace their species and schema IDs. Duplicate registrations fail without replacing existing entries. Definitions are defensively copied into read-only collections. Register schemas before species, serially during host initialization.

本 Alpha 原型注册带版本的染色体、位点及等位基因结构，并独立注册物种初始模板。多个物种可共享结构。ID 区分大小写，内容包应为物种与结构 ID 使用命名空间。重复注册拒绝且不覆盖。注册时防御性复制为只读集合。宿主初始化时串行注册，先结构后物种。

Initial templates may omit optional loci; required loci and viability belong to future rules. Positive initial ploidy is representable, not a guarantee of survival. Chromosome positions range from zero to length inclusive. No game dependency, content-pack loader, owner authorization, dynamic reload, trait/mutation/reproduction registry or engine integration yet. AlleleSpec is a candidate contract, not a replacement of the copied engine AlleleDefinition. Build/tests not verified.

初始模板允许省略可选位点；必需位点及存活条件属于后续规则。正整数初始倍性可表达，不保证存活。染色体坐标范围为零至长度（含端点）。尚未实现游戏依赖、内容包加载、所有权校验、动态重载、性状/突变/生殖注册及引擎接入。AlleleSpec 为候选契约，尚未替换复制的旧引擎 AlleleDefinition。编译和测试未验证。
