# Unified Alpha API / 统一 Alpha API

IStardewGeneticsApi groups Genetics, Registry, Operations, Resources and Events. GeneticsApiSession issues owner-scoped runtime capabilities and revokes save-scoped operations, resources and subscriptions on close. Read-only Genetics remains usable. Registry is closed in runtime; startup registration uses RegistrationSession separately. Event subscriptions filter exact type and check host authorization at delivery.

IStardewGeneticsApi 汇集 Genetics、Registry、Operations、Resources、Events。GeneticsApiSession 提供所有者作用域运行期能力，关闭时撤销存档级操作、资源和订阅。只读 Genetics 仍可使用。运行期 Registry 关闭；启动注册单独使用 RegistrationSession。事件订阅按准确类型过滤，投递时检查宿主授权。

Alpha only. Host must use a dedicated dispatcher per save, authenticate owners, serialize calls and recreate sessions when replacing save state. No durable event delivery, unified startup/runtime API negotiation, or stable compatibility guarantee. Tests added but not executed.

仅 Alpha。宿主须为每个存档使用独立分发器、确认所有者、串行调用，并在替换存档状态时重建会话。尚无持久事件投递、统一启动/运行期 API 协商或稳定兼容保证。已添加测试但未执行。
