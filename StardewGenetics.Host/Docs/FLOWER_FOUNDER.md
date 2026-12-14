# Flower founder matching / 花色初始基因匹配

FlowerFounderSelection evaluates declared, untracked individual candidates through the same phenotype and effect handlers used for live flowers. Only exact RGB matches of the requested species are returned. Multiple matches remain available; the caller must choose using a declared population policy and host random source, then register the founder in a transaction. No nearest-color fallback, automatic enumeration, deduplication, viability policy or existing crop writes are implemented. Candidate lists are limited to 10,000; providers must supply bounded valid candidates and pure effect handlers.

FlowerFounderSelection 使用与活体花朵相同的性状及效果处理器评估声明的未登记个体候选，仅返回指定物种且 RGB 完全一致的候选。多个匹配项全部保留，调用方须按声明的群体策略及主机随机源选择，再通过事务登记始祖。本轮不实现近似颜色回退、自动枚举、去重、存活策略或已有植株写入。候选上限为 10000，提供者须提供有限合法候选及纯效果处理器。
