# Lineage service / 家系服务

LineageService records independent founder identities, parent node references, operation IDs and generations. Host supplies stable unique node/family IDs. Sexual reproduction advances maximum known parental generation by one; cloning, mutation and engineering preserve generation. Cross-family reproduction defaults to a new family, optionally first-parent family. Unknown or mixed parentage does not invent a generation. Ancestor queries deduplicate nodes.

LineageService 记录独立始祖身份、亲本节点引用、操作 ID 与世代。宿主提供稳定唯一节点及家系 ID。有性生殖按已知双亲最大世代加一；克隆、突变及工程保留世代。跨家系默认创建新家系，可选继承第一亲本家系。未知或混合来源不虚构世代。祖先查询去重。

Standalone in-memory service only. Automatic lifecycle integration, persistence, stack merge, gamete lineage, transactional IDs and configurable generation policy remain pending. No compile/test execution.

目前仅独立内存服务。自动生命周期接入、持久化、堆叠合并、配子家系、事务身份及可配置世代策略仍待处理。未执行编译测试。
