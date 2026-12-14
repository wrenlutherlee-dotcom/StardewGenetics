# Calculation replay / 计算重放

A trusted host may supply CalculationRandom with a persistent secret of at least 32 bytes. HMAC-SHA256 derives a request-local System.Random seed from save ID, domain, request ID and request fingerprint. Journaled engineering and direct reproduction use it when configured. The host must preserve the secret separately, prevent client-controlled retry identities and include code/runtime versions in the rules revision. System.Random is not a cross-runtime stable algorithm and its seed space is limited. This is not a cryptographic random generator for gameplay outcomes. Pollination, arbitrary custom handlers, external inventory and durable transaction receipts remain outside this guarantee.

可信宿主可提供至少 32 字节的持久秘密以构造 CalculationRandom。HMAC-SHA256 根据存档 ID、领域、请求 ID 和请求指纹派生请求级 System.Random 种子。配置后日志化工程和直接生殖使用该机制。宿主须独立保存秘密、防止客户端操纵重试身份，并将代码及运行时版本纳入规则修订号。System.Random 不保证跨运行时版本稳定且种子空间有限，不是用于玩法结果的密码学随机生成器。授粉、自定义处理器、外部库存及持久事务回执尚不在保证范围内。
