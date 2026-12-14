# Generic carrier mappings / 通用载体映射

A binding may specify CarrierDefinitionId with SpeciesId set to an empty string. The carrier definition must exist and belong to the registering owner. JSON registration now loads bindings after carriers. CarrierBindingValidation delegates to CarrierService, accepting empty carriers or compatible genetic content regardless of species. The effective rule fingerprint includes these mappings. This is a declaration and validation contract only: inventory scanning still rejects bound generic carriers until carrier-aware observation is integrated. No physical carrier identity, loading/unloading or inventory writes are enabled.

映射可设置 CarrierDefinitionId，同时将 SpeciesId 设为空字符串。承载物定义须存在并属于注册者。JSON 映射注册移至承载物定义之后。CarrierBindingValidation 复用 CarrierService，允许空载体或符合容量与类型要求的遗传材料，不限定物种。有效规则指纹包含这些映射。目前仅建立声明和校验契约；载体感知扫描接入前，库存扫描仍拒绝已绑定的通用载体。未启用实体载体身份、装卸或库存写入。
