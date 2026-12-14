# Chromosome segregation / 染色体分离

Whole homolog indices are shuffled once per chromosome and reused across linked loci. Complete mode returns complementary products, single mode returns one sampled product, partial mode returns two products plus explicit residual material. Odd splitting chooses one shared lower/upper orientation. Nondisjunction moves all homologs to one product in this prototype; gene interactions can modify its probability. Partial loss chance diverts whole homologs into residual material, not silent deletion.

每条染色体只打乱一次同源副本索引，连锁位点共用索引。完全模式返回互补产物，普通模式返回一个抽样产物，不完全模式返回两个产物及显式残留。奇数分离共用上下取整方向。原型不分离将整组同源副本移至一侧，基因互作可修正概率。不完全分离概率将整条副本转入残留，而非静默删除。

Prototype decisions: nominal product ploidy is maximum chromosome copy count; empty products are genetic records, not empty physical carriers. No crossover, targeted split, partial chromosome segments, lineage/abnormality annotation or reproduction/engineering integration yet. Nondisjunction event is returned separately. Existing kernel remains unchanged. Build/tests not verified.

原型决定：产物名义倍性取最大染色体副本数；空产物是遗传记录，不是空实体承载物。尚无交换重组、定向分离、染色体片段、家系/异常标注及生殖工程接入。不分离事件独立返回。旧运算引擎未改。编译测试未验证。
