# Production default / 默认生产构建

At commit 093744b all three CI jobs passed, including legacy-free compilation and runtime smoke tests. The default core build now excludes legacy reference sources. Full regression tests explicitly opt in with IncludeLegacyReference=true. Production tests continue to assert that legacy types are absent. Do not mix the two configurations in the same output directory concurrently; CI jobs use separate runners. This change is not a release or a SMAPI integration.

在提交 093744b 上三个 CI 任务全部通过，包括无旧引擎编译及运行时冒烟测试。核心默认构建现排除旧参考源码，完整回归测试显式使用 IncludeLegacyReference=true。生产测试继续检查旧类型不存在。不要在同一输出目录并发构建两种配置；CI 使用独立运行器。本次不是正式发布，也未完成 SMAPI 集成。
