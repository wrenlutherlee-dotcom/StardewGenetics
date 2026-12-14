# Scoped registration / 作用域注册

RegistrationSession issues owner-bound IGeneticsRegistry capabilities. IDs must begin with the exact owner namespace plus a dot. Core namespace is reserved. Reproduction and development target owned species; mutation, interaction and trait rules target owned schemas. Species may reference shared schemas. Recipes may reference existing operations. Closing the session revokes all its issued capabilities.

RegistrationSession 提供绑定所有者的 IGeneticsRegistry 能力。ID 必须以准确所有者命名空间及点号开头。core 命名空间保留。生殖及发育针对自有物种；突变、互作及性状规则针对自有结构。物种可引用共享结构，配方可引用已有操作。关闭会话使其全部已发出能力失效。

Host must authenticate owner IDs, allocate non-overlapping namespaces, create only one registration session and avoid direct mutable registry access after closure. This is not a global registry freeze or sandbox. Cross-pack modification requires a future explicit grant mechanism; registration is not atomic across packs. Tests added but not executed.

宿主须确认所有者身份、分配互不重叠命名空间、仅创建一个注册会话，并在关闭后避免直接访问可变注册表。这并非全局冻结或安全沙箱。跨包修改需未来显式授权机制；内容包注册尚非原子操作。已添加测试但未执行。
