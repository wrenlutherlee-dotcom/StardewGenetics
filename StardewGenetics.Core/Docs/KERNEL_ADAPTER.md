# Reference kernel adapter / 参考遗传引擎适配器

The adapter builds a single-species reference engine from registered schema and initial template, canonicalizes allele IDs against engine definitions, and exposes initial material, gamete extraction and genetic-content cloning through new contracts. It reuses the existing segregation/recombination implementation. It does not yet execute reproduction eligibility, fusion, clone mutation, lineage or viability. It intentionally omits rule fingerprints because the registered fingerprint does not yet cover adapter parameters.

适配器从已注册结构与初始模板构造单物种参考引擎，将等位基因 ID 解析为引擎定义，并通过新契约提供初始材料、配子提取和遗传内容复制。复用现有分离及重组算法。尚未接入生殖资格、融合、克隆突变、家系及存活判定。由于注册指纹尚未覆盖适配器参数，暂不输出指纹。

Limitations: contiguous chromosome numbers, initial ploidy >= 2, reference-engine validation constraints (including reserved locus names), no seed outcome or engineering flags, no cross-species operations. Only ordinary individual inputs are intended; the new contract cannot yet represent every engine state losslessly. This is not a public stable API. Build/tests not verified.

限制：染色体编号连续，初始倍性至少为二，受参考引擎校验约束（包括保留位点名称），无成种结果及工程标记，无跨物种操作。仅面向普通个体输入；新契约尚不能无损表达所有引擎状态。不是稳定公开 API。编译和测试未验证。
