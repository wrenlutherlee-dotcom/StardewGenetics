# Request fingerprint / 请求指纹

The canonical request hash includes operation ID, explicit rules revision, ordered genetic inputs, identity, data version, chromosome counts, allele order, sparse positions, lineage, annotations, optional host input identities and parameters. Dictionary order is normalized; sequence order is retained. JournaledOperations.CalculateCanonical computes from the same snapshot it executes.

规范请求指纹包含操作 ID、显式规则修订号、有序遗传输入、身份、数据版本、染色体计数、等位基因顺序、稀疏位置、家系、标记、可选宿主输入身份及参数。字典顺序规范化，序列顺序保留。CalculateCanonical 从实际执行的同一快照计算指纹。

Limitations: rules revision and host identities remain caller responsibilities. Equivalent dense and explicit maps can hash differently by design; this is request identity, not genotype equivalence. No automatic registry-wide rules hash, resource transaction, durable storage or compile verification yet.

限制：规则修订号和宿主身份仍由调用方负责。等价连续与显式映射可能产生不同指纹，这是请求身份而非基因型等价判定。尚无自动全注册表规则哈希、资源事务、持久存储或编译验证。
