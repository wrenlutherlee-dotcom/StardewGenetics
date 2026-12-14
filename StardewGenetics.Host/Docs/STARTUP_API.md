# Startup API / 启动 API

C# extensions obtain IGeneticsHostApi through SMAPI GetApi during GameLaunched and call RegisterStartup with their manifest ID and a synchronous registry callback. The host waits until the first UpdateTicked event, loads JSON packs, runs callbacks in ordinal owner order, closes registration and freezes rules. Callbacks must check every RegistrationStatus and throw on failure. JSON packs cannot depend on definitions registered later by code. Code callback dependency ordering is not implemented. GetQuery returns null until successful activation.

SMAPI's ordinary GetApi does not authenticate the calling mod. Installed-ID validation is not proof of caller identity; this startup contract is for cooperative trusted local mods, not a security boundary. No save-scoped capabilities or raw runtime are exposed. Future host authorization must not rely on self-reported IDs for remote requests.

C# 拓展在 GameLaunched 通过 SMAPI GetApi 获取 IGeneticsHostApi，使用 manifest ID 和同步注册回调调用 RegisterStartup。宿主在首次 UpdateTicked 加载 JSON、按所有者序执行回调、关闭注册并冻结规则。回调必须检查每次 RegistrationStatus，失败时抛出异常。JSON 不可依赖后续代码注册的定义；代码回调依赖排序尚未实现。成功激活前 GetQuery 返回 null。

普通 SMAPI GetApi 不认证调用模组身份，检查已安装 ID 不等于认证。本启动契约面向可信协作的本地模组，不是安全隔离边界。不开放存档级能力或原始运行时；未来远程请求不得依赖自报 ID。
