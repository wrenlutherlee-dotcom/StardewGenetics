# Material lifecycle / 材料生命周期

GeneticRecord has an optional MaterialId independent of lineage. LifecycleService tracks a material or homogeneous batch, quantity, creation/update time and current state. Host supplies clock ID, monotonic tick and event ID; service assigns ordered sequence. Sale and transfer are nonterminal, consumption/destruction/death terminal. History levels control retained state events, not lineage deletion. Default nonterminal transitions are permissive; extension states and additional transitions can be registered.

GeneticRecord 新增独立于家系的可选 MaterialId。LifecycleService 跟踪材料或同质批次、数量、创建/更新时间及当前状态。宿主提供时钟 ID、单调时间刻度与事件 ID；服务分配顺序号。出售和转移非终止，消耗/销毁/死亡终止。历史等级控制状态事件保留，不删除家系。默认非终止状态转换宽松，可注册拓展状态和额外转换。

Prototype only: no persistent journal, batch split/merge, genotype change events, pruning, host hooks or transaction integration. Protected currently retains events like Detailed, not a retention guarantee. Off still retains material state and event IDs. Tests not executed.

仅原型：尚无持久化日志、批次拆合、基因型变化事件、清理、宿主钩子或事务接入。Protected 当前与 Detailed 一样保留事件，尚无永久保留保证。Off 仍保留材料状态及事件 ID。未执行测试。
