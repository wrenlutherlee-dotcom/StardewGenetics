# Initial genetic population

Species definitions may optionally declare `InitialPopulation`. Each entry contains a positive integer relative weight and phased allele copies for every locus present in the default template. At most 10,000 entries are accepted. Entries share the species initial ploidy. Repeated entries contribute their respective weights.

Example species fields (assuming locus A permits A and a):

```json
{
  "InitialPloidy": 2,
  "InitialGenes": {"A": ["a", "a"]},
  "InitialPopulation": [
    {"Weight": 20, "Genes": {"A": ["A", "A"]}},
    {"Weight": 50, "Genes": {"A": ["A", "a"]}},
    {"Weight": 30, "Genes": {"A": ["a", "a"]}}
  ]
}
```

InitialMaterialFactory.Create retains deterministic default-template behavior. Select accepts a host-supplied random source and optional trusted predicate, then samples relative weights among matching candidates. Empty populations fall back to the default template; no match returns null. A single match does not consume randomness. Selection creates no material ID or lineage. The host must register the selected record transactionally. `CreateTrackedFounder` also accepts an optional trusted candidate predicate so the same population filtering is enforced inside the isolated registration transaction; no match fails without creating lineage or lifecycle records.

FlowerFounderSelection.Select conditions the population on exact observed RGB through the existing phenotype pipeline. No approximate-color fallback is performed. Population weights affect content and effective rule revisions but not the existing material definition fingerprint. Actual game object binding, save transactions and host random identity are separate integration work.

# 初始遗传群体

物种定义可选配置 `InitialPopulation`。每个候选包含正整数相对权重，以及默认模板所有位点的有相位等位基因副本。最多允许 10000 个候选，倍性与物种初始倍性一致。重复候选分别贡献各自权重。

配置示例见上方 JSON。权重不要求总和为 100。

InitialMaterialFactory.Create 保留确定性的默认模板行为。Select 接收宿主随机源和可选可信筛选条件，再按匹配候选相对权重抽样。空群体回退默认模板，无匹配返回 null，唯一匹配不消耗随机数。选择不生成材料 ID 或家系，宿主须通过事务登记选中记录。`CreateTrackedFounder` 也接收可选的可信候选筛选器，在隔离登记事务内部再次执行同一筛选；无匹配时失败，不创建家系或生命周期记录。

FlowerFounderSelection.Select 复用性状表达管线，按实际 RGB 精确筛选群体，不进行近似颜色回退。群体权重影响内容及有效规则版本，但不改变已有材料的定义指纹。实际游戏对象绑定、存档事务及宿主随机身份接入属于后续工作。
