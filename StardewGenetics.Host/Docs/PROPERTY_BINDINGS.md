# Property bindings / 属性绑定

PropertyBindings adapts trusted getter/setter delegates for one entity to the property application contract. It snapshots observations, compares revisions and values, skips unchanged setters, and attempts reverse-order compensation on exceptions. Exceptions always require reconciliation, even if compensation succeeds. Use only reversible, side-effect-free setters under a host-owned game-thread write boundary; the private lock does not serialize external mods or prove atomicity. No actual Stardew property bindings are registered yet.

PropertyBindings 将单个实体的可信读取/写入委托适配到属性应用契约。它快照观察值、比较版本及属性、跳过无变化写入，并在异常时逆序尝试补偿。即使补偿成功，异常仍要求对账。仅应在宿主控制的游戏线程写入边界内使用可逆且无副作用的 setter；内部锁不能约束其他模组或证明原子性。目前尚未注册实际星露谷属性绑定。
