# Engineering composition / 工程服务集成

GeneticsCore now registers all thirteen existing built-in engineering operations, and exposes carrier and recipe registries sharing the same definitions and operation registry. No concrete game recipes or carrier items are installed by default. RegisteredIds exposes identifiers without exposing handlers.

GeneticsCore 现注册已有十三项内置工程操作，并提供共享定义及操作注册表的承载物、配方服务。默认不安装具体游戏配方或承载物。RegisteredIds 仅公开操作 ID，不暴露处理器。

The engineering registry currently shares random generators across saves in one runtime; deterministic save-scoped random state and journal-aware recipe preparation are not implemented. Recipe output counts remain fixed, including the existing limitation for variable residuals. Transaction integration and full execution tests remain pending. Registration test added but not executed.

当前同一运行时的工程注册表跨存档共享随机数生成器；尚未实现存档级确定性随机状态及日志化配方准备。配方产出数量仍固定，包含已有的可变残余产物限制。事务接入及完整执行测试待完成。已添加注册测试但未执行。
